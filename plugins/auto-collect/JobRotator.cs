using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoCollect;

// 生产职业轮换：一个满级了自动切下一个还没满的生产职业，接着练。
// 切职业的顺序是：装备套装 → （没有套装时）把主手武器挪进装备栏（游戏里换职业就是这么换的），
// 到了以后照 AutoDuty 的步骤穿推荐装备、存成套装 → 都不行就把这个职业跳过，别把整条练级线停掉。
// 切换前先把当前装备存成套装，免得换走以后这身装备散在背包里、再也换不回来。
internal sealed unsafe class JobRotator {
    // 制作职业：锻铁 8 … 烹调 15。按游戏里的排列顺序轮换
    public static readonly uint[] CrafterJobs = [8, 9, 10, 11, 12, 13, 14, 15];

    private readonly IPluginLog _log;
    private readonly IDataManager _data;
    private readonly IPlayerState _player;
    private readonly IClientState _client;
    private readonly ICondition _condition;

    private enum Phase { Idle, WaitingSwitch, Dressing, WaitingReady }
    private Phase _phase;
    private uint _target;
    private long _deadline;
    private int _tries;
    private string _detail = "";
    // 这轮里「切不过去」的职业：只跳过它自己，剩下的职业照练（不然一个没装备的职业会把整条线停掉）
    private readonly HashSet<uint> _skip = [];
    // 这次失败是「根本没有可用的装备」，不是「游戏暂时不接」——前者当场跳过，后者再等等
    private bool _cannot;
    // 这次是靠主手武器过去的：到了之后要补推荐装备、存套装
    private bool _dressAfter;
    // 等装备稳定下来再存套装，免得把刚发出去的换装存成半截状态
    private bool _saveAfter;
    // 这次切换从什么时候开始：角色一直忙也不能无限等
    private long _switchStart;
    // 穿推荐装备的步骤（照 AutoDuty：Setup → 等游戏算完 → Equip → 再来一遍补漏）
    private int _dressStep;
    private long _dressAt;
    private long _dressUntil;   // 最多穿 10 秒：游戏一直算不完也照样开练

    private bool _enabled;
    public bool Enabled {
        get => _enabled;
        set {
            // 重新打开时把上一轮跳过的职业放回来（用户可能已经把装备弄好了）
            if (value && !_enabled) { _skip.Clear(); _switchFails = 0; }
            _enabled = value;
        }
    }
    public bool Running => Enabled && _phase != Phase.Idle;
    public uint Target => _target;
    public string Status { get; private set; } = "";

    private readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<bool>? _iceRunning;
    private readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<uint>? _iceMission;
    private readonly IGameGui _gui;

    public JobRotator(IDalamudPluginInterface pi, IPluginLog log, IDataManager data, IPlayerState player, IClientState client, ICondition condition, IGameGui gui) {
        _log = log; _data = data; _player = player; _client = client; _condition = condition; _gui = gui;
        _iceRunning = pi.GetIpcSubscriber<bool>("ICE.IsRunning");
        _iceMission = pi.GetIpcSubscriber<uint>("ICE.CurrentMission");
    }

    public string JobName(uint jobId) {
        try {
            var sheet = _data.GetExcelSheet<ClassJob>();
            return sheet.TryGetRow(jobId, out var j) ? j.Name.ExtractText() : jobId.ToString();
        } catch { return jobId.ToString(); }
    }

    public int LevelOf(uint jobId) {
        try { return PlayerState.Instance()->GetClassJobLevel((int)jobId, false); } catch { return 0; }
    }

    // 从当前职业往后找下一个没满级的生产职业；都满了返回 0
    public uint NextJob(uint from, bool ignoreSkip = false) {
        var start = Array.IndexOf(CrafterJobs, from);
        for (var k = 1; k <= CrafterJobs.Length; k++) {
            var job = CrafterJobs[(start < 0 ? k : start + k) % CrafterJobs.Length];
            if (job == from) continue;
            if (!ignoreSkip && _skip.Contains(job)) continue;
            if (LevelOf(job) is > 0 and < 100) return job;
        }
        // 剩下只有当前职业没满：那就继续练它
        return LevelOf(from) is > 0 and < 100 && Array.IndexOf(CrafterJobs, from) >= 0 ? from : 0;
    }

    // 这一轮被跳过的职业（界面上说明为什么没练它）
    public string Skipped => string.Join("、", _skip.Select(JobName));

    public bool AllDone => CrafterJobs.All(j => LevelOf(j) >= 100);

    public void Reset() {
        _phase = Phase.Idle;
        _target = 0;
        _tries = 0;
        _detail = "";
        _abandonTries = 0;
        _abandonAt = 0;
        Status = "";
    }

    // 当前职业刚满级：开始切下一个。返回 false = 没有下一个（或不满足条件）
    public bool BeginSwitch(uint currentJob) {
        if (!Enabled) return false;
        var next = NextJob(currentJob);
        if (next == 0) {
            Status = _skip.Count > 0
                ? $"生产职业里 {Skipped} 切不过去（没有套装也没有能穿的主手），其余都练完了"
                : AllDone ? "生产职业全部满级了" : "没有找到下一个可以练的生产职业";
            Enabled = false;
            _log.Info($"[JobRotator] {Status}");
            return false;
        }
        if (next == currentJob) return false;
        // 宇宙探索那边刚停下时 ICE 还会收尾一阵：等它真的闲下来再换，不然套装切换会被拒
        if (Busy() || IceRunning()) {
            Status = "等脱离战斗/读条/制作，宇宙探索收尾后再换职业";
            return false;
        }
        // ICE 交完任务会马上接下一个：满级那一刻可能已经接了新任务。先把它放弃/汇报掉再换职业
        var mission = IceMission();
        if (mission != 0 && _abandonTries < 10) {
            var now = Environment.TickCount64;
            if (now >= _abandonAt) {
                _abandonTries++;
                _abandonAt = now + 1500;
                var r = TryIceAbandon();
                if (_abandonTries == 1) _log.Info($"[JobRotator] mission {mission} still active, abandoning before job switch ({r})");
            }
            Status = $"先结束当前宇宙任务 #{mission} 再换职业（第 {_abandonTries} 次）";
            return false;
        }
        if (mission != 0) _log.Warning($"[JobRotator] mission {mission} wouldn't end, switching anyway");
        // 先把当前装备存成套装：不然切走以后这套装备分散在背包里，换不回来（也拿不回石板）
        var saved = TrySaveGearset(currentJob, out var savedHow);
        _target = next;
        _tries = 0;
        _abandonTries = 0;
        // 套装切换一般 1~2 秒就到位；8 秒没变就重发（以前等 40 秒，看起来像卡住）
        _switchStart = Environment.TickCount64;
        _deadline = _switchStart + 8_000;
        _detail = saved ? savedHow : "";
        if (!SwitchTo(next, 0)) {
            var why = Status;
            var hard = _cannot;
            Reset();
            // 明明有装备只是游戏暂时不接 → 再试；根本没有可用装备 → 当场跳过它，换下一个职业接着练
            if (hard || ++_switchFails >= 3) {
                _skip.Add(next);
                _switchFails = 0;
                Status = $"先跳过{JobName(next)}：{why}";
                _log.Warning($"[JobRotator] skip {next}: {why}");
            } else {
                Status = why;
            }
            return false;
        }
        _phase = Phase.WaitingSwitch;
        Status = $"换职业：{JobName(currentJob)} → {JobName(next)}（Lv{LevelOf(next)}）" + (_detail.Length > 0 ? " · " + _detail : "");
        _log.Info($"[JobRotator] switch to {next}, saved gearset={saved} {savedHow}");
        return true;
    }

    private bool TrySaveGearset(uint jobId, out string how) {
        how = "";
        try {
            var gs = RaptureGearsetModule.Instance();
            if (gs == null) return false;
            // 已经有这个职业的套装就不用再存
            if (PlayerGear.FindGearset(jobId) >= 0) return false;
            if (gs->FirstEmptyGearsetSlot() < 0) { how = "套装栏满了，没保存当前装备"; return false; }
            var id = gs->CreateGearset();   // 用身上的装备新建一套，放进第一个空位
            if (id < 0) { how = $"保存套装失败（{id}）"; return false; }
            how = $"当前装备已存为套装 #{id + 1}";
            return true;
        } catch (Exception ex) { how = "保存套装失败：" + ex.Message; return false; }
    }

    // 角色在忙（战斗/读条/制作/对话/过图）：这时游戏不接换装，等它闲下来再发，别白白耗掉重试次数
    private bool Busy() =>
        _condition[ConditionFlag.InCombat] || _condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51]
        || _condition[ConditionFlag.Casting] || _condition[ConditionFlag.Crafting] || _condition[ConditionFlag.ExecutingCraftingAction]
        || _condition[ConditionFlag.OccupiedInQuestEvent] || _condition[ConditionFlag.OccupiedInEvent]
        || _condition[ConditionFlag.Occupied39];

    private int _abandonTries;
    private int _switchFails;
    private long _abandonAt;

    private bool IceRunning() {
        try { return _iceRunning?.InvokeFunc() == true; } catch { return false; }
    }

    private uint IceMission() {
        try { return _iceMission?.InvokeFunc() ?? 0; } catch { return 0; }
    }

    // 借 ICE 自己的「放弃/汇报任务」步骤（有评价就汇报，没有就放弃）。每次调用推进一步
    private static string TryIceAbandon() {
        try {
            var asm = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "ICE");
            var m = asm?.GetType("ICE.Scheduler.Tasks.Task_AbandonMission")?.GetMethod("AbandonMission",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, Type.EmptyTypes);
            if (m == null) return "ICE 没有 AbandonMission";
            return m.Invoke(null, null)?.ToString() ?? "null";
        } catch (Exception ex) { return ex.InnerException?.Message ?? ex.Message; }
    }

    // 切到目标职业。返回 true = 已经发出切换指令（过几帧看职业变没变）
    // attempt：第几次发。换主手时单双次换着用两种接口，哪种游戏认就用哪种
    private bool SwitchTo(uint jobId, int attempt) {
        _cannot = false;
        // 1. 有套装：直接穿，最稳，也顺手把石板/幻化带上
        var saved = PlayerGear.FindGearset(jobId);
        if (saved >= 0 && !PlayerGear.SavedMainInBag(saved)) {
            _dressAfter = false;
            return PlayerGear.WearFor(jobId, out _detail);
        }
        // 2. 没有套装：换主手武器——游戏里换职业就是这么换的（换武器 = 换职业）
        if (PlayerGear.SwitchByWeapon(jobId, attempt, out var how)) {
            _dressAfter = true;
            _detail = how;
            return true;
        }
        // 3. 连主手都没有：切不过去，这一轮先跳过它
        _dressAfter = false;
        _cannot = true;
        _detail = how;
        Status = $"不能切到{JobName(jobId)}：{how}";
        _log.Warning($"[JobRotator] can't switch to {jobId}: {how}");
        return false;
    }

    // 换职业/换套装时游戏可能弹「要更换职业吗」的确认框，替他点「是」
    public void WaitForWeapons() {
        if (Running && _phase == Phase.WaitingSwitch && _player.ClassJob.RowId != _target) ConfirmYesno();
    }

    private void ConfirmYesno() {
        try {
            var addon = (AtkUnitBase*)_gui.GetAddonByName("SelectYesno", 1).Address;
            if (addon == null || !addon->IsReady) return;
            addon->Close(true);
        } catch { }
    }

    // 靠主手武器过去之后：补推荐装备（副手、防具、首饰）。照 AutoDuty 的做法分步走：
    // SetupForClassJob → 等游戏算完（IsUpdating 变回 false）→ EquipRecommendedGear → 再来一遍补漏。
    // 以前是 Setup 完立刻 Equip，游戏还没算好清单，经常什么都没穿上。
    // 返回 true = 穿完了
    private bool DressStep(long now) {
        if (now < _dressAt) return false;
        try {
            var re = RecommendEquipModule.Instance();
            if (re == null) return true;
            if (re->IsUpdating) { _dressAt = now + 250; return false; }
            switch (_dressStep) {
                case 0 or 2:
                    if (!re->SetupForClassJob((byte)_target)) {
                        _log.Info($"[JobRotator] {JobName(_target)}：游戏没给出推荐装备，就穿着主手开练");
                        return true;
                    }
                    _dressStep++;
                    _dressAt = now + 300;
                    return false;
                case 1 or 3:
                    if (WeaponBags.ForRecommended(re) is { } why) { Status = why; return false; }
                    re->EquipRecommendedGear();
                    _dressStep++;
                    _dressAt = now + 1200;   // 一件件换上要点时间
                    if (_dressStep == 2) _log.Info($"[JobRotator] {JobName(_target)}：已穿推荐装备");
                    return false;
                default:
                    return true;
            }
        } catch (Exception ex) {
            _log.Debug($"[JobRotator] dress: {ex.Message}");
            return true;
        }
    }

    // 每帧调用。切过去之后再等角色就绪，然后由 Plugin 开新的一轮练级
    public bool Update() {
        if (!Enabled || _phase == Phase.Idle) return false;
        var now = Environment.TickCount64;
        if (_phase == Phase.WaitingSwitch) {
            ConfirmYesno();
            if (_player.ClassJob.RowId == _target && _player.IsLoaded && !_condition[ConditionFlag.BetweenAreas]) {
                _log.Info($"[JobRotator] now on {_target} after {(now - _switchStart) / 1000.0:F1}s");
                if (_dressAfter) {
                    _dressAfter = false;
                    _saveAfter = true;
                    _dressStep = 0;
                    _dressAt = now + 500;
                    _dressUntil = now + 10_000;
                    _phase = Phase.Dressing;
                    Status = $"已切到{JobName(_target)} Lv{LevelOf(_target)}，正在穿推荐装备";
                    return false;
                }
                _phase = Phase.WaitingReady;
                _deadline = now + 2500;
                Status = $"已切到{JobName(_target)} Lv{LevelOf(_target)}，准备开始";
                return false;
            }
            // 角色正忙（对话/读条/过图）：先别重发，等它闲下来；但最多等 60 秒
            if (now > _deadline && Busy() && now - _switchStart < 60_000) {
                _deadline = now + 2_000;
                Status = $"等角色空闲再换到{JobName(_target)}";
                return false;
            }
            if (now > _deadline && ++_tries <= 3) {
                _log.Warning($"[JobRotator] switch didn't take, retry {_tries}");
                SwitchTo(_target, _tries);
                _deadline = now + 6_000;
                return false;
            }
            if (now > _deadline) {
                var how = PlayerGear.FindGearset(_target) >= 0
                    ? "套装切换被游戏拦了（可能正在任务/战斗/读条）"
                    : _detail.Length > 0 ? _detail : "去不了这个职业";
                var failed = _target;
                _skip.Add(failed);          // 只跳过它自己，剩下的职业接着练
                _dressAfter = false;
                _phase = Phase.Idle;
                _target = 0;
                _tries = 0;
                _switchFails = 0;
                Status = $"先跳过{JobName(failed)}：{how}";
                _log.Warning($"[JobRotator] give up {failed}: {how}");
            }
            return false;
        }
        if (_phase == Phase.Dressing) {
            if (now < _dressUntil && !DressStep(now)) return false;
            _phase = Phase.WaitingReady;
            _deadline = now + 2500;
            Status = $"已切到{JobName(_target)} Lv{LevelOf(_target)}，准备开始";
            return false;
        }
        // WaitingReady：等一下让装备/职业状态稳下来，再把控制权交给练级
        if (now < _deadline) return false;
        if (_player.ClassJob.RowId != _target) { _phase = Phase.WaitingSwitch; _deadline = now + 6_000; return false; }
        if (_saveAfter) {
            _saveAfter = false;
            // 装备这会儿已经穿稳了：存成套装，ICE 自己换职业、以后再来切都靠它
            PlayerGear.SaveGearset(_target, out var gsHow);
            if (gsHow.Length > 0) { _log.Info($"[JobRotator] {JobName(_target)}：{gsHow}"); _detail = gsHow; }
        }
        _phase = Phase.Idle;
        _switchFails = 0;
        Status = $"开始练{JobName(_target)}（Lv{LevelOf(_target)}）";
        _log.Info($"[JobRotator] ready on {_target}, hand back to leveling");
        return true;
    }

    public string Describe() {
        var parts = CrafterJobs.Select(j => $"{JobName(j)}{LevelOf(j)}").ToArray();
        return string.Join(" · ", parts);
    }
}
