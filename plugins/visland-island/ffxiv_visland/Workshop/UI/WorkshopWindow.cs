using Dalamud.Interface.Utility.Raii;
using visland.Helpers;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace visland.Workshop;

unsafe class WorkshopWindow : UIAttachedWindow {
    private readonly WorkshopConfig _config;
    private readonly WorkshopManual _manual = new();
    private readonly WorkshopOCImport _oc = new();
    private readonly WorkshopDebug _debug = new();

    public WorkshopWindow() : base("工房自动化", "MJICraftSchedule", new(500, 650)) {
        _config = Service.Config.Get<WorkshopConfig>();
    }

    public override void PreOpenCheck() {
        base.PreOpenCheck();
        var agent = AgentMJICraftSchedule.Instance();
        IsOpen &= agent != null && agent->Data != null;

        _oc.Update();
    }

    public override void Draw() {
        using var tabs = ImRaii.TabBar("Tabs");
        if (tabs) {
            using (var tab = ImRaii.TabItem("排班"))
                if (tab)
                    _oc.Draw();
            using (var tab = ImRaii.TabItem("手动排班"))
                if (tab)
                    _manual.Draw();
            using (var tab = ImRaii.TabItem("设置"))
                if (tab)
                    DrawSettings();
            using (var tab = ImRaii.TabItem("调试"))
                if (tab)
                    _debug.Draw();
        }
    }

    public override void OnOpen() {
        if (_config.AutoOpenNextDay) {
            WorkshopUtils.SetCurrentCycle(AgentMJICraftSchedule.Instance()->Data->CycleInProgress + 1);
        }
        if (_config.FavourMode == FavourMode.MinMaxFreeRestDay)
            WorkshopUtils.VoidSecondRestThisWeek();
        if (_config.AutoImport)
            _oc.LoadSeasonRecs(false, silent: true);
    }

    private void DrawSettings() {
        if (ImGui.Checkbox("打开时自动选择下一天", ref _config.AutoOpenNextDay))
            _config.NotifyModified();
        if (ImGui.Checkbox("打开时自动加载存档推荐排班", ref _config.AutoImport))
            _config.NotifyModified();

        ImGui.Separator();
        ImGui.TextUnformatted("好感度整合");
        var mode = (int)_config.FavourMode;
        var modes = new[] {
            "None — OC schedule only",
            "Replace workshop 4 — credit favours already in WS1-3",
            "Min-max — substitutions + sacrifice low-value slots",
            "Min-max + free rest day — craft on OC's second rest day",
        };
        if (ImGui.Combo("##favourMode", ref mode, modes, modes.Length)) {
            _config.FavourMode = (FavourMode)mode;
            _config.NotifyModified();
        }
        ImGui.TextWrapped(_config.FavourMode switch {
            FavourMode.None => "Loads the archived Overseas Casuals schedule as-is. Use manual favour overrides if needed.",
            FavourMode.ReplaceWorkshop4 => "Workshops 1-3 keep the archive schedule. Workshop 4 is filled from the built-in favour solver, after crediting any favour crafts already produced by the recommended agenda.",
            FavourMode.MinMax => "Tries same-duration/category substitutions first, then places remaining favours on the lowest-value workshop slots so high-cowrie days stay intact when possible.",
            FavourMode.MinMaxFreeRestDay => "Same as min-max, but turns the archive's second rest day into a crafting day (C1 stays rest) so most favours can land on a \"free\" day.",
            _ => "",
        });

        ImGui.Separator();
        if (ImGui.Checkbox("显示高级好感度覆盖控件", ref _config.UseFavourSolver))
            _config.NotifyModified();
        ImGui.TextWrapped("在排班页显示手动好感度计算/剪贴板覆盖按钮。");
    }
}
