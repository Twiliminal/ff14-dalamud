using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoCollect;

// 一键练级：采集（采矿/园艺）与钓鱼。
// 只负责"按等级挑对物品/地点"，跑图、传送、采、抛竿全部交给 GBR 的 AutoGather。
internal sealed class GatherLeveling {
    private const int Band = 5;        // 采集点等级是 5 级一档
    private const int MaxItems = 4;    // 同时挂太多物品会导致跨图乱跑

    public enum Phase { Idle, Running, Blocked, Done, HandedOff }

    private readonly IPluginLog _log;
    private readonly IDataManager _data;
    private readonly IPlayerState _player;
    private readonly IClientState _client;
    private readonly ICondition _condition;
    private readonly GbrBridge _bridge;
    private readonly GearShop _gear;
    private readonly GbrRepair _repair;
    private readonly CosmicRepair _cosmicRepair;
    private readonly CosmicLeveling _cosmic;
    private readonly Func<bool, bool> _setAutoGather;
    private readonly Func<bool> _isAutoGather;
    private readonly List<string> _disabled = [];

    private Dictionary<uint, int>? _fishLevels;
    private int _appliedLevel = -1;
    private uint _appliedJob;
    private long _nextCheck;
    private Guid _baitList = Guid.Empty;
    private bool _buyingBait;
    private bool _ownsList;
    private int _baitTries;
    private uint _appliedTerritory;
    private bool _appliedDiadem;
    private bool _preferDiadem;
    private long _diademAttemptUntil;
    private long _diademRetryAt;
    private uint _lastSeenTerritory;
    private uint _gearedJob;
    private int _cosmicTries;
    private long _returnNext;
    private long _toolHoldSince;   // ICE 说「要去交宇宙工具」的起点，最多认 10 分钟
    private long _dismountNext;    // 下坐骑的节流（骑乘时每 2 秒点一次，点到为止）
    private int _dismountTries;
    private long _gearRecheckAt;   // 装备不够、买不到：隔一段时间再看一次
    private List<GbrBridge.Candidate> _appliedPicks = [];   // 当前挂着的目标（读成功率要用）
    private int _softCapLv;        // 实测成功率太低时临时压到的最高等级
    private long _softCapUntil;
    private int _lowSamples;       // 连续读到成功率偏低的次数
    private int _lastChance = -1;  // 上次读到的最低成功率（界面显示）
    private readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<string, object>? _lsCmd;
    private readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<bool>? _lsBusy;
    private const int BaitStack = 99;

    public Phase Current { get; private set; } = Phase.Idle;
    public string Status { get; private set; } = "未开始";
    public string Method { get; private set; } = "";
    public string Zone { get; private set; } = "";
    public int StartLevel { get; private set; }
    public LevelingPlan.Method Plan { get; private set; }
    public IReadOnlyList<string> CurrentItems { get; private set; } = [];
    public int CurrentGearLevel { get; private set; }
    public int CurrentNeed { get; private set; }
    public int CurrentNeedG { get; private set; }
    public int CurrentPerception { get; private set; }

    public GatherLeveling(Dalamud.Plugin.IDalamudPluginInterface pi, IPluginLog log, IDataManager data, IPlayerState player, IClientState client,
        ICondition condition, GbrBridge bridge, GearShop gear, GbrRepair repair, CosmicRepair cosmicRepair, CosmicLeveling cosmic,
        Func<bool, bool> setAutoGather, Func<bool> isAutoGather) {
        _log = log; _data = data; _player = player; _client = client; _condition = condition; _bridge = bridge;
        _gear = gear; _repair = repair; _cosmicRepair = cosmicRepair;
        _cosmic = cosmic; _setAutoGather = setAutoGather; _isAutoGather = isAutoGather;
        try {
            _lsCmd = pi.GetIpcSubscriber<string, object>("Lifestream.ExecuteCommand");
            _lsBusy = pi.GetIpcSubscriber<bool>("Lifestream.IsBusy");
        } catch (Exception ex) { _log.Warning($"[GatherLeveling] Lifestream IPC: {ex.Message}"); }
    }

    private bool LifestreamReady => _lsCmd?.HasAction == true;
    private bool LifestreamBusy {
        get { try { return _lsBusy?.HasFunction == true && _lsBusy.InvokeFunc(); } catch { return false; } }
    }

    // 让 Lifestream 走「宇宙探索」这条快捷方式（/li cosmic）：传送到次元城 → 进月面。
    private bool GoCosmic(out string how) {
        how = "";
        if (!LifestreamReady) { how = "没装 Lifestream，去不了宇宙探索"; return false; }
        if (LifestreamBusy) { how = "Lifestream 还在传送，等它完"; return false; }
        try { _lsCmd!.InvokeAction("cosmic"); how = "正在经 Lifestream 去宇宙探索"; return true; }
        catch (Exception ex) { how = "调用 Lifestream 失败：" + ex.Message; return false; }
    }

    public bool Running => Current is Phase.Running or Phase.HandedOff;
    public bool InDiademMode => _appliedDiadem;

    public void RecheckTargets() => _appliedLevel = -1;

    // 空岛模式：在空岛里练；时间到被踢出来后自动回去（需要 Lifestream + 已解锁云冠群岛）
    public bool PreferDiadem {
        get => _preferDiadem;
        set {
            if (_preferDiadem == value) return;
            _preferDiadem = value;
            _diademAttemptUntil = 0;
            _diademRetryAt = 0;
            _appliedLevel = -1;   // 下一轮重新挑物品
        }
    }
    public uint Job => _player.ClassJob.RowId;
    public int Level => _player.Level;
    public string JobName => _player.ClassJob.ValueNullable?.Name.ExtractText() ?? "?";

    private string ItemName(uint id)
        => _data.GetExcelSheet<Item>().TryGetRow(id, out var it) ? it.Name.ExtractText() : id.ToString();

    private Dictionary<uint, int> FishLevels {
        get {
            if (_fishLevels != null) return _fishLevels;
            _fishLevels = [];
            try {
                var lvTable = _data.GetExcelSheet<GatheringItemLevelConvertTable>();
                foreach (var fp in _data.GetExcelSheet<FishParameter>()) {
                    var item = fp.Item.RowId;
                    if (item == 0) continue;
                    var lvRow = fp.GatheringItemLevel.RowId;
                    if (lvRow == 0 || !lvTable.TryGetRow(lvRow, out var lv)) continue;
                    _fishLevels[item] = lv.GatheringItemLevel;
                }
            } catch (Exception ex) { _log.Warning($"[GatherLeveling] fish levels: {ex.Message}"); }
            return _fishLevels;
        }
    }

    private int FishLevel(uint itemId) => FishLevels.GetValueOrDefault(itemId, 0);

    private static unsafe int CountOf(uint itemId) {
        var im = FFXIVClientStructs.FFXIV.Client.Game.InventoryManager.Instance();
        return im == null ? 0 : im->GetInventoryItemCount(itemId) + im->GetInventoryItemCount(itemId, true);
    }

    private unsafe HashSet<uint> UnlockedAetherytes() {
        var set = new HashSet<uint>();
        try {
            var ui = UIState.Instance();
            if (ui == null) return set;
            foreach (var a in _data.GetExcelSheet<Aetheryte>()) {
                if (a.RowId == 0) continue;
                if (ui->IsAetheryteUnlocked((ushort)a.RowId)) set.Add(a.RowId);
            }
        } catch (Exception ex) { _log.Debug($"[GatherLeveling] aetherytes: {ex.Message}"); }
        return set;
    }

    public void Start() {
        var (plan, _) = LevelingPlan.Choose(Job, Level, _client.TerritoryType);
        if (plan is LevelingPlan.Method.Done) { Block("这个职业已经满级了"); return; }
        if (plan is LevelingPlan.Method.NotAJob) { Block("当前不是采集/钓鱼/制作职业，先切职业"); return; }
        if (plan is LevelingPlan.Method.CraftVendor or LevelingPlan.Method.CraftGather) {
            Block("10 级以下的生产职业用 NPC 材料练，由制作练级负责");
            return;
        }
        // 重新按开始 = 再试一次进宇宙探索
        LevelingPlan.CosmicFailed = false;
        (plan, _) = LevelingPlan.Choose(Job, Level, _client.TerritoryType);
        if (plan is LevelingPlan.Method.NeedSetup) { Block(LevelingPlan.CosmicWhyNot(Job, Level)); return; }
        if (LevelingPlan.IsCrafter(Job)) ArtisanAuto.EnsureOn(_log);   // ICE 的制作任务靠 Artisan 自动按技能
        _log.Info($"[GatherLeveling] start {JobName} Lv{Level} · {plan} · 解锁任务完成={LevelingPlan.CosmicUnlocked()} · ICE={LevelingPlan.IceLoaded()} · Artisan={LevelingPlan.ArtisanLoaded()} · Lifestream={LifestreamReady}");
        StartLevel = Level;
        _appliedLevel = -1;
        _appliedTerritory = 0;
        _lastSeenTerritory = 0;
        _appliedDiadem = false;
        _baitTries = 0;
        if (_client.TerritoryType is LevelingPlan.DiademTerritory or 886) _preferDiadem = true;
        _diademAttemptUntil = 0;
        _diademRetryAt = 0;
        _cosmicTries = 0;
        _returnNext = 0;
        _gearRecheckAt = 0;
        _softCapLv = 0; _softCapUntil = 0; _lowSamples = 0; _lastChance = -1; _appliedPicks = [];
        if (_gearedJob != Job && !PlayerGear.IsWearingFor(Job)) {
            // 身上没穿这个职业的装备才换套装。已经穿着就别换：套装会把买来的好装备换掉
            if (PlayerGear.WearFor(Job, out var how)) {
                _gearedJob = Job;
                _log.Info($"[GatherLeveling] gear: {how} · {PlayerGear.Describe(Job)}");
            } else _log.Warning($"[GatherLeveling] gear: {how}");
        }
        Current = Phase.Running;
        Status = "准备中…";
        _nextCheck = 0;
        Step();
    }

    public void Stop() {
        var was = Running;
        Current = Phase.Idle;
        Status = "已停止";
        CurrentItems = [];
        if (!was) return;
        _cosmic.Stop();
        _cosmicRepair.Stop();
        _gear.Cancel();
        _repair.Stop();
        if (_buyingBait && GbrVendor.Busy()) GbrVendor.Stop();
        _buyingBait = false;
        ReleaseList();
    }

    private void ReleaseList() {
        if (!_ownsList) return;
        try { _setAutoGather(false); } catch { }
        _bridge.Release(_disabled);
        _ownsList = false;
    }

    private void Block(string why) {
        if (Running) Stop();
        Current = Phase.Blocked;
        Status = why;
        _log.Info($"[GatherLeveling] blocked: {why}");
    }

    public void Update() {
        if (!Running) return;
        var now = Environment.TickCount64;
        if (now < _nextCheck) return;
        _nextCheck = now + 2500;
        try { Step(); } catch (Exception ex) { Block("出错：" + ex.Message); _log.Error($"[GatherLeveling] step: {ex}"); }
    }

    // 采集窗口开着的时候读真实成功率：连续两次低于 80% 就把目标档位往下压一档，
    // 让「勉强够用」由游戏自己说了算，而不是靠公式硬估。
    private void SampleChance(int level, uint job, bool diadem, long now) {
        if (diadem || job is not (16 or 17) || _appliedPicks.Count == 0) return;
        if (_softCapLv > 0 && now >= _softCapUntil) { _softCapLv = 0; _lowSamples = 0; }
        var chances = GatherChance.Read(_appliedPicks.Select(p => (p.ItemId, p.Gatherable)).ToList(), _log);
        if (chances.Count == 0) return;
        var min = chances.Values.Min();
        _lastChance = min;
        if (min >= 80) { _lowSamples = 0; return; }
        if (++_lowSamples < 2) return;
        _lowSamples = 0;
        var top = _appliedPicks.Max(p => p.Level);
        var cap = Math.Max(10, top - Band);
        if (_softCapLv == cap) { _softCapUntil = now + 20 * 60_000; return; }
        _softCapLv = cap;
        _softCapUntil = now + 20 * 60_000;
        _log.Info($"[GatherLeveling] gather chance {min}% at lv{top}, lower targets to lv{cap}");
    }

    private void Step() {
        if (_condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51] ||
            !_player.IsLoaded || _client.TerritoryType == 0 || Job == 0 || Level <= 0) {
            Status = "正在切换地图，等角色就绪后继续";
            return;
        }
        var level = Level;
        var job = Job;
        var territory = _client.TerritoryType;
        var (plan, why) = LevelingPlan.Choose(job, level, territory);
        Plan = plan; Method = why;

        var now = Environment.TickCount64;
        if (territory == LevelingPlan.DiademTerritory) {
            if (_lastSeenTerritory != territory) _preferDiadem = true;
            _diademAttemptUntil = 0;
            _diademRetryAt = 0;
        }
        _lastSeenTerritory = territory;
        if (_gear.Busy) {
            // 买装备要传送/开商店，这期间 ICE 必须停下，否则两边抢着跑
            if (plan == LevelingPlan.Method.Cosmic) _cosmic.Pause();
            if (_isAutoGather()) _setAutoGather(false);
            Status = "换装备：" + _gear.Status;
            return;
        }

        // 10 级以上一律去宇宙探索：在外面（刚开始 / 买完装备 / 修完）就经 Lifestream 进去。
        // 试 4 次进不去就停下说明原因，不再偷偷退回野外采集或花钱做 NPC 材料。
        if (plan != LevelingPlan.Method.Cosmic && _cosmic.Active) _cosmic.Stop();
        var crafter = LevelingPlan.IsCrafter(job);
        if (LevelingPlan.InCosmic()) { _cosmicTries = 0; LevelingPlan.CosmicFailed = false; }
        else if (plan is LevelingPlan.Method.GoCosmic && !_repair.Busy) {
            if (now < _returnNext) { Status = "正在去宇宙探索…（Lifestream 传送中）"; return; }
            if (Unstuck.BlocksMovement(_condition)) { Status = "等当前动作（制作/采集/读条）结束再去宇宙探索"; return; }
            if (_cosmicTries >= 4) {
                LevelingPlan.CosmicFailed = true;
                _log.Warning("[GatherLeveling] can't get into cosmic after 4 tries");
                Block("试了 4 次没能进宇宙探索" + (LevelingPlan.CosmicUnlocked() ? "（Lifestream 传送没成功，看看聊天栏的提示）" : "：可能还没解锁（任务「对未知宇宙的憧憬」，查明威）") + "，再按开始会重试");
                return;
            }
            if (GoCosmic(out var how)) {
                _cosmicTries++;
                _returnNext = now + 45_000;
                ReleaseList();
                if (_isAutoGather()) _setAutoGather(false);
                _appliedLevel = -1;
                Status = how + (_cosmicTries > 1 ? $"（第 {_cosmicTries} 次）" : "");
                _log.Info($"[GatherLeveling] go cosmic: {how} (try {_cosmicTries})");
            } else Status = how;   // Lifestream 还在忙：等下一轮，不消耗次数
            return;
        }

        switch (plan) {
            case LevelingPlan.Method.Done:
                Stop();
                Current = Phase.Done;
                Status = $"完成！{JobName} 已经 {level} 级";
                return;
            case LevelingPlan.Method.GoCosmic:
                // 在外面：上面的分支负责经 Lifestream 进去，这里只是等（修理中）
                ReleaseList();
                Current = Phase.Running;
                Status = _repair.Busy ? _repair.Status : "等待进入宇宙探索…";
                return;
            case LevelingPlan.Method.NeedSetup:
                Block(why);
                return;
            case LevelingPlan.Method.Cosmic:
                ReleaseList();
                Current = Phase.HandedOff;
                if (crafter && !LevelingPlan.ArtisanLoaded()) {
                    Block("宇宙探索的制作任务要靠 Artisan：在下面「依赖插件」里装好/启用后再开始");
                    return;
                }

                // 修理：由我们自己接管。ICE 的自修在暗物质不够时会直接把调度停掉
                // （Repair → Idle → Start → Repair 死循环），所以它的修理已在 Prepare 里关掉。
                if (_cosmicRepair.Busy) {
                    _cosmic.Pause();
                    Status = "修理：" + _cosmicRepair.Status;
                    return;
                }
                string? note = null;
                var cosmicWorn = PlayerGear.WornItems(out var cosmicMin);
                // 正在采集/读条/对话时不去修：这时停 ICE，采集窗口没人关，人走不动（12/12 20:44）。
                // 让 ICE 把这次采完，下一轮角色空下来再出发。
                var cosmicBusy = Unstuck.BlocksMovement(_condition);
                if (cosmicWorn.Count > 0 && !cosmicBusy && CosmicRepair.HasNpc(territory) && _cosmicRepair.Start(territory)) {
                    _cosmic.Pause();
                    Status = "修理：" + _cosmicRepair.Status;
                    return;
                }
                if (cosmicWorn.Count > 0 && cosmicBusy && CosmicRepair.HasNpc(territory))
                    note = $"装备耐久 {cosmicMin}%，等这次采集/动作结束再去修理";
                else if (cosmicWorn.Count > 0)   // 修不了（没 NPC / 刚失败在冷却）：不卡住，带着低耐久继续，稍后再试
                    note = $"装备耐久 {cosmicMin}%，" + (_cosmicRepair.LastError is { Length: > 0 } e ? e : "这里没有修理 NPC") + "，稍后再修";

                // 装备不够自己买：勾了「自动买装备」才动手，只买最便宜的一两件短板件
                if (_gear.Busy) {
                    _cosmic.Pause();
                    Status = "换装备：" + _gear.Status;
                    return;
                }
                // 研明威的宇宙工具：优先穿当前等级能穿的最高阶段。
                // ICE 要去交工具时反过来——交之前必须先把工具换下来（拿在手里的东西交不进去），
                // 交完新工具会出现在背包里，下一轮这里会把它穿回去。
                // ICE 的这个标志只在交完时才清；中途被打断会一直挂着，所以最多认 10 分钟
                var relicPending = _cosmic.RelicTurninPending;
                if (!relicPending) _toolHoldSince = 0;
                else if (_toolHoldSince == 0) _toolHoldSince = Environment.TickCount64;
                _gear.ToolHold = relicPending && Environment.TickCount64 - _toolHoldSince < 10 * 60_000;
                // 读条/对话/采集中不换（会把动作打断）；下一轮空下来再换
                if (!cosmicBusy && _gear.EnsureCosmicTool(job, level)) {
                    _cosmic.Pause();
                    _cosmicTries = 0; _returnNext = 0;
                    Status = "换装备：" + _gear.Status;
                    return;
                }
                // 制作必须站在地上：骑乘状态下 Artisan 每按一次技能都算一次错误，
                // 连续 5 次就自己把「制作模式」整个禁掉（12/16 00:17 就是这么停的）。
                // 等这一轮动作结束（不在读条/采集/制作中）再下坐骑，免得把动作打断。
                if (crafter && _condition[ConditionFlag.Mounted] && !cosmicBusy && now >= _dismountNext) {
                    _dismountNext = now + 2000;
                    if (IceUtil("Dismount") && ++_dismountTries <= 6) {
                        _cosmic.Pause();
                        _cosmicTries = 0; _returnNext = 0;
                        Status = "骑乘状态，先下坐骑再制作";
                        return;
                    }
                    // 下不来（ICE 不在 / 方法改名）：不要一直停着 ICE，交回给 ICE 自己走开再试
                    _dismountTries = 0;
                }

                if (crafter) {
                    // 生产：作业精度不够，做任务时耐久耗光也推不满进展（之前的死循环就是这么来的）
                    if (_gear.EnsureCraft(job, level, _cosmic.MissionActive)) {
                        _cosmic.Pause();
                        _cosmicTries = 0; _returnNext = 0;
                        Status = "换装备：" + _gear.Status;
                        return;
                    }
                    // 要出门买但手上还有任务：让 ICE 交完这单自己停下，不白丢任务
                    if (_gear.WantTrip) _cosmic.StopAfterCurrent();
                    if (_gear.Status.Length > 0) note = "装备：" + _gear.Status;
                }
                if (_gear.ToolHold && _gear.ToolStatus.Length > 0)
                    note = note == null ? _gear.ToolStatus : note + " ｜ " + _gear.ToolStatus;
                if (!crafter) {
                    // 够不够看的是「这批任务采集物自己的获得力线 + 鉴别力门槛」，不是等级换算
                    var (cosmicG, cosmicP) = CosmicNeed();
                    CurrentNeed = cosmicP;
                    CurrentNeedG = cosmicG;
                    CurrentGearLevel = PlayerGear.GearLevel();
                    var shortOfGear = (cosmicG > 0 && PlayerGear.Gathering < cosmicG)
                                   || (cosmicP > 0 && PlayerGear.Perception < cosmicP);
                    if (_gear.Enabled && shortOfGear) {
                        // 只有真的要出门买/换的时候才停 ICE。以前是每轮先停再恢复，
                        // 买到头了以后每 2.5 秒把 ICE 重启一次，任务一直被重置，人只会到处跑不挖。
                        if (_gear.Ensure(job, level, cosmicG, cosmicP)) {
                            _cosmic.Pause();
                            _cosmicTries = 0; _returnNext = 0;
                            Status = $"装备不够（获得力 {PlayerGear.Gathering}/{cosmicG}、鉴别力 {PlayerGear.Perception}/{cosmicP}）：" + _gear.Status;
                            return;
                        }
                        // 商店数据还在读 / 买到头了：ICE 照常跑，只在状态行说明
                        if (_gear.Status.Length > 0) note = "装备：" + _gear.Status;
                    }
                }
                _cosmic.Resume();

                if (!_cosmic.Update(out var cosmicStatus)) {
                    // ICE 救不回来：停下说明原因
                    _log.Warning($"[GatherLeveling] cosmic failed: {cosmicStatus}");
                    Block(cosmicStatus);
                    return;
                }
                Status = note == null ? cosmicStatus : cosmicStatus + " ｜ " + note;
                return;
            case LevelingPlan.Method.NotAJob:
            case LevelingPlan.Method.CraftVendor:
            case LevelingPlan.Method.CraftGather:
                Block(crafter ? "10 级以下的生产职业用 NPC 材料练，由制作练级负责" : "当前不是采集/钓鱼/制作职业");
                return;
        }
        Current = Phase.Running;

        if (_repair.Busy) {
            if (_isAutoGather()) _setAutoGather(false);
            Status = _repair.Status;
            return;
        }
        // 装备快坏了：会自己修就交给 GBR，否则去 NPC 修
        var worn = PlayerGear.WornItems(out var minimum);
        if (worn.Count > 0 && !GbrRepair.CanSelfRepair(worn)) {
            if (_isAutoGather()) _setAutoGather(false);
            if (territory != LevelingPlan.DiademTerritory && _repair.Start(territory)) {
                Status = _repair.Status;
                return;
            }
            // 空岛里修不了 / 修理商走不到：别原地罚站，带着低耐久继续采，过一会儿再试
            if (!_isAutoGather()) _setAutoGather(true);
            Status = territory == LevelingPlan.DiademTerritory
                ? $"装备耐久 {minimum}% · 等离开云冠群岛后找修理商"
                : $"装备耐久 {minimum}% · {(_repair.LastError.Length > 0 ? _repair.LastError : "稍后再修")}";
            if (_appliedLevel == level && _appliedJob == job) return;
        }

        if (GbrVendor.Busy()) { Status = "正在找 NPC 买鱼饵…"; return; }
        _buyingBait = false;

        var inDiadem = territory == LevelingPlan.DiademTerritory;
        var diademWindowOver = _preferDiadem && !inDiadem && _diademAttemptUntil > 0 && now >= _diademAttemptUntil;
        if (diademWindowOver) {
            PostponeDiadem(now);
            _log.Info("[GatherLeveling] Diadem entry timed out, retrying after 25 minutes in the field");
        }
        var diademRetry = _preferDiadem && !inDiadem && !_appliedDiadem && _diademAttemptUntil == 0 && now >= _diademRetryAt;

        // 换职业/升级/换地图/空岛重试 → 重新挑物品
        var gearRecheck = _gearRecheckAt > 0 && now >= _gearRecheckAt && _gear.Enabled && !_gear.Busy;
        // 正在采：看一眼采集窗口的真实成功率，太低就压一档重新挑
        var capBefore = _softCapLv;
        SampleChance(level, job, _appliedDiadem, now);
        if (_softCapLv != capBefore) _appliedLevel = -1;
        if (Status.StartsWith("采集中")) {
            var cut = Status.IndexOf(" ｜ 实测成功率", StringComparison.Ordinal);
            if (cut > 0) Status = Status[..cut];
            if (_lastChance >= 0) Status += $" ｜ 实测成功率 {_lastChance}%";
        }
        if (level != _appliedLevel || job != _appliedJob || territory != _appliedTerritory || diademWindowOver || diademRetry || gearRecheck)
            Apply(job, level, territory, now);
        else if (!_isAutoGather())
            _setAutoGather(true);   // GBR 自己停了（采完/出错）→ 重新开
    }

    // 宇宙探索：当前任务要采的那些材料，需要的获得力（成功率底线）和鉴别力（门槛）各取最高。
    private static int NeedGForLevel(int level) => PlayerGear.EnoughFor(PlayerGear.BaseGatheringForLevel(level));

    private (int NeedG, int NeedP) CosmicNeed() {
        try {
            var ice = System.AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "ICE");
            var helper = ice?.GetType("ICE.Utilities.Cosmic_Helper.CosmicHelper");
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var info = helper?.GetProperty("CurrentMissionInfo", F)?.GetValue(null);
            if (info?.GetType().GetProperty("Gathering_Min")?.GetValue(info) is not System.Collections.IDictionary gm || gm.Count == 0)
                return (NeedGForLevel(Level), NeedPerception(Job, Level));
            var ids = gm.Keys.Cast<object>().Select(Convert.ToUInt32).ToList();
            CurrentItems = ids.Select(id => $"{ItemName(id)} ×{Convert.ToInt32(gm[id])}").ToList();
            return (NeedGForLevel(Level), PlayerGear.PerceptionFor(ids));
        } catch { return (NeedGForLevel(Level), NeedPerception(Job, Level)); }
    }

    // 兜底：这个等级段、本职业在野外能挖的最高档节点要求多少鉴别力。
    private int NeedPerception(uint job, int level) {
        if (job is not (16 or 17)) return 0;
        try {
            var pool = _bridge.Candidates(job, level, FishLevel, UnlockedAetherytes(), _client.TerritoryType, false);
            var band = pool.Where(p => p.Level >= Math.Max(1, level - Band + 1)).ToList();
            if (band.Count == 0) return 0;
            // 每个采集点自己的要求：游戏表优先，GBR 的数据兜底
            var fromSheet = PlayerGear.PerceptionFor(band.Select(p => p.ItemId).Distinct());
            return Math.Max(fromSheet, band.Max(p => p.ReqPerception));
        } catch { return 0; }
    }

    private void PostponeDiadem(long now) {
        _diademAttemptUntil = 0;
        _diademRetryAt = now + 25 * 60_000;
    }

    private void Apply(uint job, int level, uint territory, long now) {
        var diadem = territory == LevelingPlan.DiademTerritory;
        var unlocked = UnlockedAetherytes();
        var maxLevel = level;

        // 空岛：在里面就一直用空岛；出来之后（时间到被踢）会隔一段时间自动再回去，回不去才在野外刷
        var wantDiadem = diadem;
        if (!diadem && _preferDiadem) {
            if (_diademAttemptUntil > 0 && now < _diademAttemptUntil) wantDiadem = true;
            else if (_diademAttemptUntil == 0 && now >= _diademRetryAt) {
                _diademAttemptUntil = now + 10 * 60_000;
                wantDiadem = true;
            }
        }

        CurrentPerception = PlayerGear.Perception;
        // 注意：这里绝不能因为「当前鉴别力不够」就把高等级的采集点筛掉。
        // 采集点由玩家等级决定，装备不够是买装备的事（见下面 Ensure）。
        List<GbrBridge.Candidate> Candidates(bool island)
            => _bridge.Candidates(job, maxLevel, FishLevel, unlocked, territory, island);
        var pool = Candidates(wantDiadem);
        if (_softCapLv > 0 && now < _softCapUntil) {
            var capped = pool.Where(p => p.Level <= _softCapLv).ToList();
            if (capped.Count > 0) pool = capped;
        }

        if (pool.Count == 0 && wantDiadem) {
            if (diadem) {
                Block($"云冠群岛没有 {JobName} {level} 级能采的目标");
                return;
            }
            PostponeDiadem(now);
            wantDiadem = false;
            pool = Candidates(false);
        }
        if (pool.Count == 0) {
            // 采集点数据全是从 GBR 的 GameData 里读的：GBR 没加载时这里是空的，
            // 不能报成「这个等级没东西可采」，那是完全不同的原因
            if (!_bridge.Available)
                Block("练级要靠 GatherBuddyReborn 提供采集点数据：它现在没加载（"
                      + (_bridge.LastError is { Length: > 0 } e ? e : "未启用")
                      + "）。在下面「依赖插件」里启用后再开始");
            else
                Block($"GatherBuddyReborn 里没有 {JobName} {level} 级能采的常驻采集点（这个等级段可能要靠任务/特定地图，或 GBR 数据还没加载完）");
            return;
        }

        // 只用能传送过去的地图（已开传送点或就是当前地图）；全都去不了才放开
        var reachable = pool.Where(p => p.Reachable).ToList();
        if (reachable.Count > 0) pool = reachable;

        // 按等级挑目标：当前等级能采的最高一档。装备好坏先不管，挑完之后再补。
        List<GbrBridge.Candidate> SelectPicks(List<GbrBridge.Candidate> from, out int topLv) {
            var top = from.Max(p => p.Level);
            topLv = top;
            var low = Math.Max(1, top - Band + 1);
            var band = from.Where(p => p.Level >= low && p.Level <= top).ToList();
            var here = band.Where(p => p.Territory == territory).ToList();
            if (here.Count > 0)
                return here.GroupBy(p => p.ItemId).Select(g => g.First())
                    .OrderByDescending(p => p.Level).Take(MaxItems).ToList();
            var home = band.GroupBy(p => p.Territory).OrderByDescending(g => g.Count())
                .ThenByDescending(g => g.Max(p => p.Level)).Select(g => g.Key).First();
            return band.Where(p => p.Territory == home).GroupBy(p => p.ItemId).Select(g => g.First())
                .OrderByDescending(p => p.Level).Take(MaxItems).ToList();
        }

        var picks = SelectPicks(pool, out var bandTop);
        CurrentGearLevel = job is 16 or 17 ? PlayerGear.GearLevel() : 0;

        // 这一档的「够用线」：基础获得力 × 65%（见 PlayerGear.EnoughRatio）。
        // 以前取九成，NPC 装备到 60 级以后根本到不了，导致每升一级都去买一遍。
        // 鉴别力只认游戏表里真有门槛的采集点（GatheringItem.PerceptionReq > 0）。
        int NeedGOf(List<GbrBridge.Candidate> set) {
            if (job is not (16 or 17)) return 0;
            var g = PlayerGear.GatheringFor(set.Select(p => p.ItemId));
            if (g <= 0) g = PlayerGear.BaseGatheringForLevel(level);
            return PlayerGear.EnoughFor(g);
        }
        int NeedPOf(List<GbrBridge.Candidate> set)
            => job is 16 or 17 && set.Count > 0 ? PlayerGear.PerceptionFor(set.Select(p => p.ItemId)) : 0;

        var needG = NeedGOf(picks);
        var needP = NeedPOf(picks);
        CurrentNeed = needP;
        CurrentNeedG = needG;
        _gearRecheckAt = 0;

        // 装备够不够：不够就先穿背包里更好的、再买最便宜能补上的那几件。
        // 采集点永远由等级决定 —— 只有连买都买不到时，才退档继续（并说明原因）。
        string? gearNote = null;
        var lacking = job is 16 or 17 && ((needG > 0 && PlayerGear.Gathering < needG) || (needP > 0 && PlayerGear.Perception < needP));
        if (lacking && !diadem) {
            var g0 = PlayerGear.Gathering;
            var p0 = PlayerGear.Perception;
            if (_gear.Enabled && (_gear.Ensure(job, level, needG, needP) || _gear.Waiting)) {
                if (_isAutoGather()) _setAutoGather(false);   // 别和买东西抢
                Status = $"装备不够（获得力 {g0}/{needG}、鉴别力 {p0}/{needP}）：" + _gear.Status;
                _appliedLevel = -1;   // 等商店数据/切图结束，下一轮重新判断，不要降档
                return;
            }
            if (_gear.Enabled && _gear.Status.Length > 0) gearNote = _gear.Status;
            var g1 = PlayerGear.Gathering;
            var p1 = PlayerGear.Perception;
            var shortG = needG > 0 && g1 < needG;
            var shortP = needP > 0 && p1 < needP;
            if ((shortG || shortP) && !_gear.HoldingForTier) {
                // 65% 是"要不要出门买"的线，不是"能不能挖"的线——商店买到底只有六七成，
                // 差几个百分点很正常，别为它降档（降档就是少经验）。只有掉到基础值一半以下、
                // 或者鉴别力门槛完全够不着（那种采集点无论如何挖不动），才退档，最多退两档。
                var baseLevel = PlayerGear.BaseGatheringForLevel(level);
                var hopeless = shortP || (baseLevel > 0 && g1 * 2 < baseLevel);
                if (hopeless) {
                    var orig = picks;
                    var dropped = 0;
                    while (dropped < 2) {
                        var low = picks.Min(x => x.Level);
                        var lower = pool.Where(x => x.Level < low).ToList();
                        if (lower.Count == 0) break;
                        picks = SelectPicks(lower, out bandTop);
                        dropped++;
                        var sg = NeedGOf(picks);
                        var sp = NeedPOf(picks);
                        needG = sg; needP = sp; CurrentNeedG = sg; CurrentNeed = sp;
                        if ((sg <= 0 || g1 >= sg) && (sp <= 0 || p1 >= sp)) break;
                    }
                    if (dropped == 0) picks = orig;
                    gearNote = dropped > 0
                        ? $"获得力 {g1} 差得远，先采 {bandTop} 级"
                        : $"获得力 {g1}（够用线 {needG}），先这么采";
                } else {
                    gearNote = $"获得力 {g1} / 够用线 {needG}，NPC 只能买到这，先采着";
                }
                _gearRecheckAt = now + 30 * 60_000;   // 过一会儿再看看有没有新装备/新金币
            }
        }

        // 钓鱼：先确认鱼饵够，不够就自动去买（买完下一轮再开钓）
        if (job == 18) {
            var baits = picks.Select(p => p.BaitId).Where(b => b != 0).Distinct().ToList();
            var low = baits.Where(b => CountOf(b) < 10).ToList();
            if (low.Count > 0) {
                if (_baitTries >= 2) {
                    // 买不到的鱼饵对应的鱼先剔掉，用身上有饵的鱼
                    picks = picks.Where(p => CountOf(p.BaitId) >= 1).ToList();
                    if (picks.Count == 0) { Block("鱼饵买不到：" + string.Join("、", low.Select(ItemName)) + "，金币不够或附近没有卖的 NPC"); return; }
                } else {
                    _baitTries++;
                    if (_isAutoGather()) _setAutoGather(false);
                    var err = GbrVendor.Buy(_log, "一键练级-鱼饵", low.Select(b => (b, BaitStack)), ref _baitList);
                    if (err == null) { _buyingBait = true; Status = "正在找 NPC 买鱼饵：" + string.Join("、", low.Select(ItemName)); return; }
                    if (err.Contains("稍等")) { Status = err; _baitTries--; return; }
                    Status = err;
                    picks = picks.Where(p => CountOf(p.BaitId) >= 1).ToList();
                    if (picks.Count == 0) { Block("没有鱼饵：" + err); return; }
                }
            } else _baitTries = 0;
        }

        var items = picks.Select(p => (p, 9999u)).ToList();
        _ownsList = true;
        var added = _bridge.ApplyLeveling(items, 0, _disabled);
        if (added <= 0) { Block("写入 GBR 采集列表失败：" + _bridge.LastError); return; }

        _setAutoGather(true);
        CurrentItems = picks.Select(p => $"{ItemName(p.ItemId)} {p.Level}级").ToList();
        _appliedPicks = picks.ToList();
        _lastChance = -1;
        _lowSamples = 0;
        _appliedLevel = level;
        _appliedJob = job;
        Zone = picks[0].TerritoryName;
        _appliedTerritory = territory;
        _appliedDiadem = wantDiadem;
        var where = wantDiadem && !diadem ? " · 去空岛，GBR 会自己传送进门" : "";
        Status = $"采集中：{Zone}{where} · {string.Join("、", picks.Select(p => ItemName(p.ItemId)))}";
        if (gearNote != null) Status += " ｜ " + gearNote;
        _log.Info($"[GatherLeveling] lv{level} {JobName}: zone {picks[0].TerritoryName} need 获得力{needG}/鉴别力{needP}"
                + $" have {PlayerGear.Gathering}/{PlayerGear.Perception} items {string.Join(",", picks.Select(p => $"{p.ItemId}({p.Level})"))}");
    }
    // 调 ICE 的工具方法（下坐骑等）。拿不到就当没这回事，不影响练级。
    private static bool IceUtil(string method) {
        try {
            var asm = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "ICE");
            var m = asm?.GetType("ICE.Utilities.Utils")
                       ?.GetMethod(method, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, Type.EmptyTypes);
            if (m == null) return false;
            m.Invoke(null, null);
            return true;
        } catch { return false; }
    }

}
