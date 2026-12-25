using AutoLevel.LimitedJobs;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace AutoLevel;

public sealed class AutoLevelPlugin : IDalamudPlugin {
    internal static IDalamudPluginInterface? PluginInterface;
    private readonly AutoLevelConfig _config;
    private readonly IDalamudPluginInterface _pi;
    private readonly IDataManager _data;
    private readonly IClientState _clientState;
    private readonly IPlayerState _player;
    private readonly ICondition _conditions;
    private readonly IChatGui _chat;
    private readonly IFramework _framework;
    private readonly IPluginLog _log;
    private readonly ICommandManager _cmd;
    private readonly GbrBridge _bridge;
    private readonly CraftLeveling _craft;
    private readonly LimitedController _limited;
    private GatherLeveling _gatherLevel = null!;
    private JobRotator _rotator = null!;
    private Unstuck _unstuck = null!;
    private readonly GearShop _gear;
    private readonly DepInstaller _deps;
    private readonly GbrRepair _repair;
    private readonly CosmicRepair _cosmicRepair;
    private readonly long _loadedAt = Environment.TickCount64;
    private bool _depsAutoDone, _limitedChecked;
    private bool _selectLevelTab;

    // GBR IPC (enable/disable)
    private ICallGateSubscriber<bool, object>? _gbrSetEnabled;
    private ICallGateSubscriber<bool>? _gbrIsEnabled;
    private ICallGateSubscriber<string>? _gbrStatus;

    // State
    private bool _windowOpen = true;
    private bool _running = false;
    private uint _lastTerritory = 0;
    private List<CollectItem> _items = [];
    private string _status = "就绪";
    private uint _selectedMountId = 0;
    private List<(uint Id, string Name)> _mounts = [];
    private bool _mountsLoaded = false;
    private readonly List<string> _disabledLists = [];

    private record CollectItem(uint ItemId, string Name, string Type) {
        public bool Enabled = false;
        public uint Quantity = 9999;
    }

    public AutoLevelPlugin(IDalamudPluginInterface pi, IDataManager data, IClientState clientState, IFramework framework, IPluginLog log, ICommandManager cmd, IPlayerState playerState, ICondition condition, IGameGui gameGui, IChatGui chat, IObjectTable objects, IFateTable fates, ITargetManager targets) {
        PluginInterface = pi;
        _player = playerState; _chat = chat; _conditions = condition;
        _chat.ChatMessage += OnChatMessage;
        _config = AutoLevelConfig.Load();
        _pi = pi; _data = data; _clientState = clientState; _framework = framework; _log = log; _cmd = cmd;
        _bridge = new GbrBridge(log);
        _gear = new GearShop(log, data, condition, clientState, _config);
        _deps = new DepInstaller(pi, log);
        _repair = new GbrRepair(log, clientState, condition);
        _unstuck = new Unstuck(pi, log, condition);
        _cosmicRepair = new CosmicRepair(pi, gameGui, condition, log);
        _limited = new(pi, data, clientState, playerState, condition, objects, fates, gameGui, _config, log, chat, targets, cmd);
        _craft = new CraftLeveling(log, data, playerState, _gear);
        _rotator = new JobRotator(pi, log, data, playerState, clientState, condition, gameGui);
        _gatherLevel = new GatherLeveling(pi, log, data, playerState, clientState, condition, _bridge, _gear, _repair, _cosmicRepair,
            new CosmicLeveling(pi, log, clientState, playerState, condition, _unstuck, _config),
            v => { try { _gbrSetEnabled?.InvokeAction(v); return true; } catch { return false; } },
            () => { try { return _gbrIsEnabled?.InvokeFunc() ?? false; } catch { return false; } });
        _pi.UiBuilder.Draw += Draw;
        _pi.UiBuilder.OpenMainUi += OpenMain;
        _framework.Update += OnUpdate;
        _clientState.Logout += OnLogout;
        var main = new Dalamud.Game.Command.CommandInfo(OnCommand) { HelpMessage = "打开一键练级 / 固定采集窗口（/al、/level、/craftlevel）" };
        foreach (var alias in new[] { "/al", "/autolevel", "/ac", "/autocollect" })
            _cmd.AddHandler(alias, main);
        _cmd.AddHandler("/level", new Dalamud.Game.Command.CommandInfo((_, args) => {
            if (args.Trim().Equals("stop", StringComparison.OrdinalIgnoreCase)) {
                if (_limited.Running) _limited.Stop("已手动停止", error: false);
                return;
            }
            _windowOpen = true; _selectLevelTab = true;
            if (args.Trim().Equals("start", StringComparison.OrdinalIgnoreCase)) _limited.RequestStart();
        }) { HelpMessage = "一键练级（驯兽师、青魔、采集、制作），/level start 或 stop 开始或停止设限特职练级" });
        _cmd.AddHandler("/craftlevel", new Dalamud.Game.Command.CommandInfo((_, _) => { _windowOpen = true; _selectLevelTab = true; }) { HelpMessage = "打开一键练级" });
        var version = typeof(AutoLevelPlugin).Assembly.GetName().Version?.ToString(3);
        _log.Info($"[Limited] AutoLevel {version} · 设限特职练级已就绪 · 陆行鸟{(_config.LimitedChocobo ? "自由战术" : "关闭")} · 默认停止");
        InitGbrIpc();
        _gear.SetEnabled(_config.AutoBuyGear);
        _gatherLevel.PreferDiadem = false;   // 10 级以上只走宇宙探索，空岛不再是个选项
        _craft.MinLevels = _config.CraftMinLevels;
        _rotator.Enabled = _config.RotateCrafters;
        RefreshItems();
    }

    public void Dispose() {
        _deps.Dispose();
        WeaponBags.Clear();
        if (_limited.Running) _limited.Stop("插件已卸载", error: false);
        _chat.ChatMessage -= OnChatMessage;
        _clientState.Logout -= OnLogout;
        if (_running) Stop();
        _craft.Stop();
        _gatherLevel.Stop();
        _pi.UiBuilder.Draw -= Draw;
        _cmd.RemoveHandler("/craftlevel");
        _cmd.RemoveHandler("/level");
        _pi.UiBuilder.OpenMainUi -= OpenMain;
        _framework.Update -= OnUpdate;
        foreach (var alias in new[] { "/al", "/autolevel", "/ac", "/autocollect" })
            _cmd.RemoveHandler(alias);
    }

    // 「非必要不购买」：从聊天记录里数「制作失败」，同一职业同一级连着失败两次，才让装备商店出门买
    private void OnChatMessage(Dalamud.Game.Chat.IChatMessage msg) {
        try {
            var text = msg.Message.ToString();
            if (text.Contains("制作失败")) _gear.NoteCraftFailure(_player.ClassJob.RowId, _player.Level);
        } catch { }
    }

    private void OpenMain() => _windowOpen = true;
    private void OnLogout(int type, int code) {
        WeaponBags.Clear();
        if (_limited.Running) _limited.Stop("已登出", error: false);
        if (_gatherLevel.Running) _gatherLevel.Stop();
        if (_craft.Running) _craft.Stop();
        if (_running) Stop();
    }
    private void OnCommand(string _, string __) => _windowOpen = !_windowOpen;

    private void InitGbrIpc() {
        try {
            _gbrSetEnabled = _pi.GetIpcSubscriber<bool, object>("GatherBuddyReborn.SetAutoGatherEnabled");
            _gbrIsEnabled = _pi.GetIpcSubscriber<bool>("GatherBuddyReborn.IsAutoGatherEnabled");
            _gbrStatus = _pi.GetIpcSubscriber<string>("GatherBuddyReborn.GetAutoGatherStatusText");
        } catch (Exception ex) { _log.Warning($"[AutoLevel] GBR IPC init: {ex.Message}"); }
    }

    private long _nextGbrCheck;
    private bool _gbrLoaded;
    private bool _artisanAutoDone;
    private long _artisanAutoNext;

    // GBR loaded = its IPC actually answers (subscribers exist even when GBR is off)
    private bool GbrLoaded() {
        try { return _gbrIsEnabled?.HasFunction == true; } catch { return false; }
    }

    private bool OtherLevelingBusy => _running || _craft.Running || _gatherLevel.Running || _rotator.Running ||
        _pendingSwitch != 0 || _gear.Busy || _repair.Busy || _cosmicRepair.Busy;

    private bool WaitForWeapons(long now) {
        if (!WeaponBags.Pending) return false;
        string? error;
        try {
            bool busy = !_player.IsLoaded || _conditions[ConditionFlag.BetweenAreas] ||
                _conditions[ConditionFlag.InCombat] || _conditions[ConditionFlag.Unconscious] ||
                _conditions[ConditionFlag.BetweenAreas51] || _conditions[ConditionFlag.TradeOpen] ||
                _conditions[ConditionFlag.Crafting] || _conditions[ConditionFlag.Gathering];
            error = WeaponBags.Tick(now, busy, _player.IsLoaded ? _player.ClassJob.RowId : 0, _limited.AwaitingSet);
            if (error == null) {
                if (WeaponBags.Pending && !busy) _rotator.WaitForWeapons();
                // 旧主手仍在核对时不能换第二次套装，但倒地返回必须先处理。
                return WeaponBags.Pending && !(_limited.Running && _conditions[ConditionFlag.Unconscious]);
            }
        } catch (Exception ex) { error = $"无法核实旧武器位置，已暂停。{ex.Message}"; }
        WeaponBags.Clear();
        _log.Warning($"[WeaponBags] {error}");
        if (_limited.ContinueAfterWeaponWarning(error)) return false;
        if (_limited.Running) _limited.Stop(error);
        else _chat.PrintError($"[AutoLevel] {error}");
        if (_gear.Busy) _gear.Cancel();
        if (_craft.Running) _craft.Stop();
        if (_gatherLevel.Running) _gatherLevel.Stop();
        _rotator.Reset();
        _pendingSwitch = _rotArmedJob = 0;
        return true;
    }

    private void OnUpdate(IFramework _) {
        var now = Environment.TickCount64;
        if (WaitForWeapons(now)) return;
        if (now >= _nextGbrCheck) {
            _nextGbrCheck = now + 2000;
            var loaded = GbrLoaded();
            if (loaded && !_gbrLoaded) _bridge.ClearError();
            _gbrLoaded = loaded;
        }
        var t = _clientState.TerritoryType;
        if (t != _lastTerritory) { _lastTerritory = t; RefreshItems(); }
        if (_running && _gbrStatus != null) {
            try { _status = _gbrStatus.InvokeFunc(); } catch { }
        }
        // GBR was stopped from its own UI -> release our list so it can't restart by itself
        if (_running && !IsGbrRunning()) Stop();
        // 仅延后首次请求。DepInstaller 会等卫月完成全部启动加载，再判断缺少哪些依赖。
        if (!_depsAutoDone && now - _loadedAt > 8000) { _depsAutoDone = true; _deps.InstallBundled(); }
        // Artisan 加载好后把「自动技能模式」打开一次（关着的话制作任务会停在制作界面等人按）
        if (!_artisanAutoDone && now - _loadedAt > 12000 && now >= _artisanAutoNext) {
            _artisanAutoNext = now + 10000;
            if (ArtisanAuto.EnsureOn(_log) == true || now - _loadedAt > 120000) _artisanAutoDone = true;
        }
        if (!_limitedChecked && now - _loadedAt >= 2000) {
            _limitedChecked = true;
            _limited.CheckStart(OtherLevelingBusy);
        } else if (_limited.PreviewGearPending) {
            _limited.PreviewDeathGear(OtherLevelingBusy);
        }
        if (_limited.Running || _limited.Cleaning) _limited.Update(OtherLevelingBusy);
        _gear.Update();
        _repair.Update();
        _cosmicRepair.Update();
        _craft.Update();
        _gatherLevel.Update();
        if (_craft.Running) {
            var (plan, _) = LevelingPlan.Choose(_gatherLevel.Job, _gatherLevel.Level, _clientState.TerritoryType);
            if (plan is LevelingPlan.Method.GoCosmic or LevelingPlan.Method.Cosmic) {
                _log.Info($"[Leveling] {_craft.JobName} Lv{_gatherLevel.Level} 到 10 级，改去宇宙探索");
                _craft.Stop();
                _gatherLevel.Start();
            }
        }
        CheckRotation();
        // GBR 自动采集开着时它自己有「高级脱困」，这里只管 ICE 宇宙探索 / 买装备 / 修理这些路上
        if (_gatherLevel.Running && !IsGbrRunning()) _unstuck.Update();
        else _unstuck.Reset();
    }

    private uint _pendingSwitch;       // 已经满级、正在等换过去的那个生产职业
    private uint _rotArmedJob;         // 这次确实在练的生产职业：只有它练满才自动换（手动切到满级职业不会触发）
    private long _rotatorRetryAt;

    // 生产职业练满一个 → 自动切下一个没满的，切好以后再开下一轮练级
    private void CheckRotation() {
        if (!_rotator.Enabled) { _pendingSwitch = 0; return; }
        if (_rotator.Update()) { StartAfterRotate(); return; }
        if (_rotator.Running) return;

        if (_pendingSwitch == 0) {
            var job = _gatherLevel.Job;
            if ((_craft.Running || _gatherLevel.Running) && LevelingPlan.IsCrafter(job)) _rotArmedJob = job;
            if (job != _rotArmedJob || _gatherLevel.Level < 100) return;
            var finished = _gatherLevel.Current == GatherLeveling.Phase.Done
                || (!_craft.Running && _craft.Status.StartsWith("完成！"));
            if (!finished) return;
            _pendingSwitch = job;
            _rotArmedJob = 0;
            _log.Info($"[Leveling] {_rotator.JobName(job)} 满级，自动换下一个生产职业");
            _craft.Stop();
            _gatherLevel.Stop();   // 顺带停掉 ICE / 修理 / 收尾
        }
        if (Environment.TickCount64 < _rotatorRetryAt) return;
        if (_rotator.BeginSwitch(_pendingSwitch)) _rotatorRetryAt = 0;
        else _rotatorRetryAt = Environment.TickCount64 + 3000;
    }

    private void StartAfterRotate() {
        var job = _gatherLevel.Job;
        _pendingSwitch = 0;
        _rotatorRetryAt = 0;
        var (plan, _) = LevelingPlan.Choose(job, _gatherLevel.Level, _clientState.TerritoryType);
        _log.Info($"[Leveling] 换职业完成：{_rotator.JobName(job)} Lv{_gatherLevel.Level} · {plan}");
        if (plan is LevelingPlan.Method.CraftVendor or LevelingPlan.Method.CraftGather) _craft.Start();
        else _gatherLevel.Start();
    }

    // true when GBR's auto-gather switch is on (status text can say "Idle" while it is still running)
    private bool IsGbrRunning() {
        try { return _gbrIsEnabled?.InvokeFunc() ?? false; }
        catch { return false; }
    }

    private void RefreshItems() {
        _items.Clear();
        var territory = _clientState.TerritoryType;
        if (territory == 0) return;
        var seen = new HashSet<uint>();

        var gpSheet = _data.GetExcelSheet<GatheringPoint>();
        var gpbSheet = _data.GetExcelSheet<GatheringPointBase>();
        var gitSheet = _data.GetExcelSheet<GatheringItem>();
        var itemSheet = _data.GetExcelSheet<Item>();

        foreach (var gp in gpSheet) {
            if (gp.TerritoryType.RowId != territory) continue;
            if (!gpbSheet.TryGetRow(gp.GatheringPointBase.RowId, out var gpb)) continue;
            var typeName = gpb.GatheringType.RowId switch {
                0 or 1 => "⛏ 采矿", 2 or 3 => "🌿 园艺", _ => "采集"
            };
            foreach (var gitRef in gpb.Item) {
                if (!gitSheet.TryGetRow(gitRef.RowId, out var git)) continue;
                var itemId = git.Item.RowId;
                if (itemId == 0 || !seen.Add(itemId)) continue;
                if (!itemSheet.TryGetRow(itemId, out var item)) continue;
                var name = item.Name.ExtractText();
                if (string.IsNullOrEmpty(name)) continue;
                _items.Add(new(itemId, name, typeName));
            }
        }

        var fsSheet = _data.GetExcelSheet<FishingSpot>();
        foreach (var fs in fsSheet) {
            if (fs.TerritoryType.RowId != territory) continue;
            foreach (var fishRef in fs.Item) {
                var itemId = fishRef.RowId;
                if (itemId == 0 || !seen.Add(itemId)) continue;
                if (!itemSheet.TryGetRow(itemId, out var fish)) continue;
                var name = fish.Name.ExtractText();
                if (string.IsNullOrEmpty(name)) continue;
                _items.Add(new(itemId, name, "🎣 钓鱼"));
            }
        }

        _items.Sort((a, b) => string.Compare(a.Type, b.Type, StringComparison.Ordinal));
    }

    private void LoadMounts() {
        if (_mountsLoaded) return;
        _mountsLoaded = true;
        try {
            foreach (var m in _data.GetExcelSheet<Mount>()) {
                var name = m.Singular.ExtractText();
                if (!string.IsNullOrEmpty(name)) _mounts.Add((m.RowId, name));
            }
            _mounts.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
            _selectedMountId = _bridge.CurrentMount();
            if (_selectedMountId == 0 && _mounts.Count > 0) _selectedMountId = _mounts[0].Id;
        } catch (Exception ex) { _log.Warning($"[AutoLevel] load mounts: {ex.Message}"); }
    }

    private void Start() {
        var picks = _items.Where(i => i.Enabled).Select(i => (i.ItemId, i.Quantity)).ToList();
        if (picks.Count == 0) { _status = "没有勾选任何物品"; return; }
        int added = _bridge.Apply(picks, _selectedMountId, _disabledLists);
        if (added < 0) { _status = "启动失败: " + _bridge.LastError; return; }
        try { _gbrSetEnabled!.InvokeAction(true); }
        catch (Exception ex) { _status = "GBR 启动失败: " + ex.Message; return; }
        _running = true;
        _status = $"采集中，共 {added} 种物品";
    }

    private void Stop() {
        try { _gbrSetEnabled?.InvokeAction(false); } catch { }
        _bridge.Release(_disabledLists);
        _running = false;
        _status = "已停止";
    }

    private void Draw() {
        if (!_windowOpen) return;
        ImGui.SetNextWindowSize(new Vector2(460, 620), ImGuiCond.FirstUseEver);
        if (!ImGui.Begin("🧰 一键工具", ref _windowOpen)) { ImGui.End(); return; }

        DrawNeedsBanner();

        if (ImGui.BeginTabBar("##tabs")) {
            var lvFlags = _selectLevelTab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
            _selectLevelTab = false;
            var lvOpen = true;
            if (ImGui.BeginTabItem("⬆ 一键练级", ref lvOpen, lvFlags)) { DrawLeveling(); ImGui.EndTabItem(); }

            if (ImGui.BeginTabItem("🗺 固定采集")) { DrawCollect(); ImGui.EndTabItem(); }
            ImGui.EndTabBar();
        }
        ImGui.End();
    }

    private void DrawLeveling() {
        var gl = _gatherLevel;
        var jobId = gl.Job;
        var level = gl.Level;
        if (LimitedPlan.Supports(jobId) || _limited.Running) {
            _limited.Draw(jobId, OtherLevelingBusy);
            if (_craft.Running || gl.Running) {
                if (ImGui.Button("停止原有生产或采集##limitedOther")) { _craft.Stop(); gl.Stop(); }
            }
            return;
        }
        var jobName = gl.JobName;
        var (plan, why) = LevelingPlan.Choose(jobId, level, _clientState.TerritoryType);

        ImGui.TextColored(ImGuiColors.ParsedGold, $"当前职业：{jobName}  Lv{level}");
        var stats = PlayerGear.Describe(jobId);
        if (stats.Length > 0) { ImGui.SameLine(); ImGui.TextDisabled("  " + stats); }
        ImGui.TextWrapped("方法：" + why);
        if (_gearSummaryAt < Environment.TickCount64 || _gearSummaryJob != jobId) {
            _gearSummaryAt = Environment.TickCount64 + 5000;
            _gearSummaryJob = jobId;
            _gearSummary = _gear.Summary(jobId, level);
            _repairHint = PlayerGear.RepairHint(jobId);
        }
        if (_repairHint.Length > 0) ImGui.TextColored(ImGuiColors.DalamudOrange, _repairHint);
        if (_gearSummary.Length > 0) ImGui.TextDisabled(_gearSummary);
        ImGui.Separator();

        if (plan == LevelingPlan.Method.Done) {
            ImGui.TextColored(ImGuiColors.HealerGreen, "这个职业已经满级了。切到别的采集/制作职业再来。");
            var nxt = LevelingPlan.IsCrafter(jobId) ? _rotator.NextJob(jobId) : 0;
            if (nxt != 0 && nxt != jobId) {
                ImGui.SameLine();
                if (ImGui.SmallButton($"▶ 换到{_rotator.JobName(nxt)}继续")) {
                    if (!_rotator.Enabled) {
                        _rotator.Enabled = true;
                        _config.RotateCrafters = true;
                        _config.Save();
                    }
                    _pendingSwitch = jobId;
                    _rotatorRetryAt = 0;
                    CheckRotation();
                }
            }
        } else if (plan == LevelingPlan.Method.NotAJob) {
            ImGui.TextColored(ImGuiColors.DalamudOrange, "请切换到驯兽师、青魔法师、采集或制作职业。");
        } else if (plan == LevelingPlan.Method.NeedSetup) {
            ImGui.TextColored(ImGuiColors.DalamudRed, "还差东西：" + why);
            var miss = MissingDeps(jobId, level);
            if (miss.Count > 0) {
                ImGui.SameLine();
                using (ImRaii.Disabled(_deps.Busy))
                    if (ImGui.SmallButton("一键装好/启用"))
                        _deps.InstallBundled(miss, true);
            }
        }

        bool isCraft = plan is LevelingPlan.Method.CraftVendor or LevelingPlan.Method.CraftGather;
        // 已经在跑的一边优先显示，免得开关/进出宇宙探索时按钮对不上正在跑的那个
        if (_craft.Running && !gl.Running) isCraft = true;
        else if (gl.Running && !_craft.Running) isCraft = false;
        bool busy = isCraft ? _craft.Running : gl.Running;
        var startLevel = isCraft ? _craft.StartLevel : gl.StartLevel;
        if (busy && startLevel > 0) {
            ImGui.SameLine();
            ImGui.TextDisabled($"  从 {startLevel} 级开始");
        }

        // 大按钮 + 右边的勾选（自动买装备、空岛模式）
        var btnW = Math.Max(120, ImGui.GetContentRegionAvail().X - 150);
        using (ImRaii.PushColor(ImGuiCol.Button, busy ? new Vector4(0.7f, 0.1f, 0.1f, 1) : new Vector4(0.1f, 0.6f, 0.1f, 1))) {
            using (ImRaii.Disabled(plan is LevelingPlan.Method.Done or LevelingPlan.Method.NotAJob))
                if (ImGui.Button(busy ? "⏹ 停止练级" : "▶ 一键练到 100", new Vector2(btnW, 44))) {
                    if (busy) { _craft.Stop(); gl.Stop(); }
                    else if (isCraft) _craft.Start(); else gl.Start();
                }
        }
        ImGui.SameLine();
        ImGui.BeginGroup();
        if (!LevelingPlan.IsCrafter(jobId)) {
            var buyGear = _gear.Enabled;
            if (ImGui.Checkbox("自动买装备", ref buyGear)) {
                _gear.SetEnabled(buyGear);
                _config.AutoBuyGear = buyGear;
                _config.Save();
                if (buyGear && gl.Running) gl.RecheckTargets();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("先按等级选采集点，再看装备够不够：\n获得力低于这一档的够用线、或鉴别力低于采集点门槛时，\n先穿背包里更好的，再从 NPC 买最便宜、刚好能补上的那几件，够用就停。\n采集力不够是真的采不动，所以这里照买；\n在宇宙探索里买不了（GBR 找不到出图的路），出图后再补。");
        } else {
            var buyGear = _gear.Enabled;
            if (ImGui.Checkbox("自动买装备", ref buyGear)) {
                _gear.SetEnabled(buyGear);
                _config.AutoBuyGear = buyGear;
                _config.Save();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("非必要不购买：作业精度偏低不算事，真做不动才花钱。\n同一职业同一级在聊天里连续出现 2 次「制作失败」，才出门买一趟；买完重新计数。\n平时只把背包/兵装库里更好的免费穿上，一分钱不花。\n勾上后买的是「当前能买的每个栏位最好那件」，一次够用好几级（两级内商店换代就先等等）。\n主手留给研明威的宇宙工具，不买主手。");
        }
        var useTool = _config.UseCosmicTool;
        if (ImGui.Checkbox("研明威工具升级", ref useTool)) {
            _config.UseCosmicTool = useTool;
            _config.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("勾上后优先用研明威的宇宙工具：\n· 自动穿上当前等级能穿的最高阶段；\n· 让 ICE 在进度满时自动交研究数据换下一阶段；\n· 交之前先把主手换下来（拿在手上交不进去），交完自动穿新的；\n· 兵装库满了会先把工具放进背包再穿到身上；\n· 买 NPC 装备时不买主手（主手归宇宙工具）。\n默认开着。");
        if (LevelingPlan.IsCrafter(jobId)) {
            var rot = _rotator.Enabled;
            if (ImGui.Checkbox("练满自动换下一个生产职业", ref rot)) {
                _rotator.Enabled = rot;
                _config.RotateCrafters = rot;
                _config.Save();
                if (rot) _rotator.Reset();
                _pendingSwitch = 0;
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("当前生产职业练到 100 级后：先把现在这一身存成装备套装，再换下一个没满级的\n生产职业，自己接着开练，直到 8 个生产全部满级。\n换职业要脱离战斗/读条，宇宙探索的任务会先汇报或放弃；\n没有套装的职业用「推荐装备」顶一下。");
        }
        ImGui.EndGroup();

        var status = _gear.Busy ? "换装备：" + _gear.Status
            : _cosmicRepair.Busy ? "修理：" + _cosmicRepair.Status
            : _repair.Busy ? _repair.Status
            : (isCraft ? _craft.Status : gl.Status)
              + (gl.Running && _unstuck.LastAction.Length > 0 ? " ｜ " + _unstuck.LastAction : "");
        var color = (isCraft ? _craft.Current == CraftLeveling.Phase.Blocked : gl.Current == GatherLeveling.Phase.Blocked)
            ? ImGuiColors.DalamudRed
            : busy ? ImGuiColors.HealerGreen : ImGuiColors.DalamudGrey;
        ImGui.TextColored(color, "状态：" + status);
        if (!_gear.Busy && _gear.Enabled && _gear.Status.Length > 0)
            ImGui.TextDisabled("装备：" + _gear.Status);
        if (!_gear.Busy && _config.UseCosmicTool && jobId is >= 8 and <= 18 && _gear.ToolStatus.Length > 0)
            ImGui.TextDisabled("工具：" + _gear.ToolStatus);
        if (_rotator.Status.Length > 0 && (LevelingPlan.IsCrafter(jobId) || _rotator.Running))
            ImGui.TextColored(_rotator.Running ? ImGuiColors.HealerGreen : ImGuiColors.DalamudGrey, "换职业：" + _rotator.Status);
        if (LevelingPlan.IsCrafter(jobId) && _rotator.Enabled)
            ImGui.TextDisabled("生产等级：" + _rotator.Describe());
        if (isCraft && !string.IsNullOrEmpty(_craft.Warning))
            ImGui.TextColored(ImGuiColors.DalamudOrange, _craft.Warning);

        if (!isCraft && gl.Running && gl.CurrentItems.Count > 0) {
            ImGui.Separator();
            var head = plan == LevelingPlan.Method.Cosmic ? "当前任务要采：" : $"正在采集 · {gl.Zone}：";
            ImGui.TextColored(ImGuiColors.ParsedGold, head);
            foreach (var name in gl.CurrentItems) ImGui.BulletText(name);
            if (jobId is 16 or 17)
                ImGui.TextDisabled($"获得力 {PlayerGear.Gathering}" + (gl.CurrentNeedG > 0 ? $"（够用线 {gl.CurrentNeedG}）" : "")
                    + $" · 鉴别力 {PlayerGear.Perception}" + (gl.CurrentNeed > 0 ? $"（门槛 {gl.CurrentNeed}）" : "")
                    + $" · 装备等级 {gl.CurrentGearLevel}");
        }
        if (plan == LevelingPlan.Method.Fishing)
            ImGui.TextDisabled("钓鱼：需要 AutoHook 插件负责提竿；不海钓，不挑时间/天气鱼。");
        if (plan is LevelingPlan.Method.FieldGather or LevelingPlan.Method.Diadem)
            ImGui.TextDisabled("跨地图会自动传送，只走已开的传送点；采满背包会自动停下。");
        if (plan is LevelingPlan.Method.Cosmic or LevelingPlan.Method.GoCosmic)
            ImGui.TextWrapped(LevelingPlan.IsCrafter(jobId)
                ? "开始后由 ICE 接宇宙探索的制作任务，Artisan 负责制作；材料和水晶任务给，不用买。10 级以上一律走这条，几乎不花钱。/ice 可看任务详情。"
                : "开始后由 ICE 执行宇宙探索任务。状态行显示当前步骤和任务编号，/ice 可看任务详情。");
        if (isCraft && plan is LevelingPlan.Method.CraftVendor or LevelingPlan.Method.CraftGather) {
            ImGui.Separator();
            ImGui.Checkbox("材料买不到时自动去采集", ref _craft.AllowGather);
            ImGui.Checkbox("自动买材料", ref _craft.AutoBuy);
            ImGui.TextUnformatted("换配方：");
            foreach (var (lv, label) in new[] { (3, "省钱·约每3级"), (4, "平衡·约每4~5级"), (5, "少换·约每6级") }) {
                ImGui.SameLine();
                if (ImGui.RadioButton(label, _craft.MinLevels == lv) && _craft.MinLevels != lv) {
                    _craft.MinLevels = lv;
                    _config.CraftMinLevels = lv;
                    _config.Save();
                    _craft.ResetPlan();
                }
            }
            _craft.Preview();   // 顺手把路线排出来
            var lines = _craft.PlanLines(6);
            if (lines.Count > 0) {
                ImGui.TextDisabled("路线（同一个物品连做几级，成品优先能堆 999 的）：");
                foreach (var l in lines) ImGui.BulletText(l);
            }
        }
        ImGui.Separator();
        DrawDeps();
    }

    // 当前职业/等级练级要用到的插件（InternalName）
    private static List<string> NeededDeps(uint jobId, int level) {
        var need = new List<string>();
        var crafter = LevelingPlan.IsCrafter(jobId);
        if (LimitedPlan.Supports(jobId) && level < LimitedPlan.Cap(jobId)) { need.Add("vnavmesh"); return need; }
        var fisher = jobId == 18;
        if (level >= 100 || (!crafter && !fisher && jobId is not (16 or 17))) return need;
        if (LevelingPlan.WantsCosmic(jobId, level)) {
            need.Add("ICE");
            need.Add("Lifestream");
            need.Add(crafter ? "Artisan" : "vnavmesh");
        } else {
            need.Add("GatherBuddyReborn");
            need.Add(crafter ? "AllaganItemSearch" : "vnavmesh");
        }
        if (fisher) need.Add("AutoHook");
        return need;
    }

    private List<string> MissingDeps(uint jobId, int level)
        => NeededDeps(jobId, level).Where(n => !_deps.IsLoaded(n)).ToList();

    private long _needsAt;
    private uint _needsJob;
    private int _needsLevel;
    private List<string> _needsMissing = [];
    private List<string> _needsFixable = [];
    private string _needsText = "";
    private string _needsManual = "";

    // 窗口最上面：这个职业练级还缺哪些插件，一键装好 / 启用
    private void DrawNeedsBanner() {
        var jobId = _gatherLevel.Job;
        var level = _gatherLevel.Level;
        var now = Environment.TickCount64;
        if (now >= _needsAt || jobId != _needsJob || level != _needsLevel) {
            _needsAt = now + 1500;
            _needsJob = jobId;
            _needsLevel = level;
            _needsMissing = MissingDeps(jobId, level);
            _needsFixable = _needsMissing.Where(n => _deps.IsInstalled(n) || _deps.HasBundled(n)).ToList();
            _needsText = string.Join("、", _needsMissing.Select(n => {
                var d = DepInstaller.Deps.FirstOrDefault(x => x.InternalName == n);
                var st = _deps.IsInstalled(n) ? "装了没启用" : _deps.HasBundled(n) ? "没装，安装包里有" : "没装";
                return $"{d?.Display ?? n}（{st}）";
            }));
            _needsManual = string.Join("、", _needsMissing.Except(_needsFixable)
                .Select(n => DepInstaller.Deps.FirstOrDefault(x => x.InternalName == n)?.Display ?? n));
        }
        if (_needsMissing.Count == 0) return;
        using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudRed))
            ImGui.TextWrapped($"⚠ {_gatherLevel.JobName} Lv{level} 练级还缺插件：{_needsText}");
        if (_needsFixable.Count > 0) {
            using (ImRaii.Disabled(_deps.Busy))
                if (ImGui.Button(_deps.Busy ? "正在安装/启用…" : "一键装好/启用这些插件")) {
                    _deps.InstallBundled(_needsFixable, true);
                    _needsAt = 0;
                }
        }
        if (_needsManual.Length > 0)
            ImGui.TextWrapped($"安装包里没有：{_needsManual}，请在 /xlplugins 里搜索安装后再开始。");
        if (_deps.Status.Length > 0) ImGui.TextDisabled(_deps.Status);
        ImGui.Separator();
    }

    private long _gearSummaryAt;
    private uint _gearSummaryJob;
    private string _gearSummary = "";
    private string _repairHint = "";

    // 依赖插件的状态 + 一键装好（附带的插件会自动登记进卫月并加载）
    private void DrawDeps() {
        var open = _needsMissing.Count > 0 ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None;
        if (!ImGui.CollapsingHeader("依赖插件", open)) return;
        foreach (var d in DepInstaller.Deps) {
            var ok = _deps.IsLoaded(d.InternalName);
            var installed = ok || _deps.IsInstalled(d.InternalName);
            var color = ok ? ImGuiColors.HealerGreen : installed ? ImGuiColors.DalamudGrey : ImGuiColors.DalamudRed;
            var state = ok ? "已加载" : installed ? "装了但没启用" : _deps.HasBundled(d.InternalName) ? "安装包里有，未装" : "没装";
            ImGui.TextColored(color, $"• {d.Display}：{state}");
            ImGui.SameLine();
            ImGui.TextDisabled(d.Why + (d.Required ? " · 必需" : ""));
        }
        if (_deps.Busy) ImGui.TextColored(ImGuiColors.DalamudGrey, "正在安装/加载…");
        else if (ImGui.Button("一键装好/启用全部")) _deps.InstallBundled(null, true);
        if (_deps.Status.Length > 0) ImGui.TextWrapped(_deps.Status);
    }

    private void DrawCollect() {
        if (_limited.Running) { ImGui.TextWrapped("请先停止设限特职练级"); return; }

        var territory = _clientState.TerritoryType;
        var zoneName = _data.GetExcelSheet<TerritoryType>().TryGetRow(territory, out var tz)
            ? tz.PlaceName.ValueNullable?.Name.ExtractText() ?? "?" : "?";

        ImGui.TextColored(ImGuiColors.ParsedGold, $"当前地图：{zoneName}");
        ImGui.SameLine();
        if (ImGui.SmallButton("刷新")) RefreshItems();

        ImGui.Separator();

        // mount + start/stop
        LoadMounts();
        ImGui.SetNextItemWidth(200);
        var curMount = _mounts.FirstOrDefault(m => m.Id == _selectedMountId).Name ?? "未选择";
        if (ImGui.BeginCombo("🐴 坐骑", curMount)) {
            foreach (var (id, name) in _mounts) {
                bool sel = id == _selectedMountId;
                if (ImGui.Selectable(name, sel)) _selectedMountId = id;
                if (sel) ImGui.SetItemDefaultFocus();
            }
            ImGui.EndCombo();
        }

        ImGui.Spacing();
        bool gbrOk = _gbrLoaded;
        if (!gbrOk) {
            ImGui.TextColored(ImGuiColors.DalamudRed, "GatherBuddyReborn 没有加载");
            ImGui.TextWrapped("打开 /xlsettings → 实验性 → 开发插件加载位置，把 GatherBuddyReborn.dll 那一行前面的勾打上并保存，再到 /xlplugins 启用它。");
        }
        else if (!string.IsNullOrEmpty(_bridge.LastError)) ImGui.TextColored(ImGuiColors.DalamudRed, _bridge.LastError);

        using (ImRaii.PushColor(ImGuiCol.Button, _running
                ? new Vector4(0.7f, 0.1f, 0.1f, 1)
                : new Vector4(0.1f, 0.6f, 0.1f, 1))) {
            using (ImRaii.Disabled(!gbrOk))
                if (ImGui.Button(_running ? "⏹ 停止采集" : "▶ 开始采集", new Vector2(-1, 40)))
                    { if (_running) Stop(); else Start(); }
        }
        ImGui.TextDisabled($"状态：{_status}");
        ImGui.Separator();

        // select all / none
        if (ImGui.SmallButton("全选")) _items.ForEach(i => i.Enabled = true);
        ImGui.SameLine();
        if (ImGui.SmallButton("全不选")) _items.ForEach(i => i.Enabled = false);
        ImGui.SameLine();
        ImGui.TextDisabled($"已选 {_items.Count(i => i.Enabled)}/{_items.Count}");
        ImGui.Separator();

        if (_items.Count == 0) {
            ImGui.TextDisabled("当前地图没有找到可采集物品");
        } else {
            using var child = ImRaii.Child("ItemList");
            string lastType = "";
            foreach (var item in _items) {
                if (item.Type != lastType) {
                    if (lastType != "") ImGui.Spacing();
                    ImGui.TextColored(ImGuiColors.ParsedGold, item.Type);
                    lastType = item.Type;
                }
                bool en = item.Enabled;
                if (ImGui.Checkbox($"##e{item.ItemId}", ref en)) item.Enabled = en;
                ImGui.SameLine();
                ImGui.TextUnformatted(item.Name);
                ImGui.SameLine();
                ImGui.PushItemWidth(70);
                int qty = (int)item.Quantity;
                if (ImGui.InputInt($"##q{item.ItemId}", ref qty, 0)) item.Quantity = (uint)Math.Clamp(qty, 1, 9999);
                ImGui.PopItemWidth();
                ImGui.SameLine();
                ImGui.TextDisabled("个");
            }
        }
    }
}
