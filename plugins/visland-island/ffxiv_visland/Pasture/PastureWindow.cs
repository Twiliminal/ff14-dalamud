using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.Game.MJI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using visland.Helpers;

namespace visland.Pasture;

unsafe class PastureWindow : UIAttachedWindow {
    private readonly PastureConfig _config;
    private readonly PastureDebug _debug = new();

    public PastureWindow() : base("牧场自动化", "MJIAnimalManagement", new(400, 600)) {
        _config = Service.Config.Get<PastureConfig>();
    }

    public override void PreOpenCheck() {
        base.PreOpenCheck();
        var agent = AgentMJIAnimalManagement.Instance();
        IsOpen &= agent != null && !agent->UpdateNeeded;
    }

    public override void OnOpen() {
        if (_config.Collect != CollectStrategy.Manual) {
            var state = CalculateCollectResult();
            if (state == CollectResult.CanCollectSafely || _config.Collect == CollectStrategy.FullAuto && state == CollectResult.CanCollectWithOvercap) {
                CollectAll();
            }
        }
    }

    public override void Draw() {
        using var tabs = ImRaii.TabBar("Tabs");
        if (tabs) {
            using (var tab = ImRaii.TabItem("主页"))
                if (tab)
                    DrawMain();
            using (var tab = ImRaii.TabItem("调试"))
                if (tab)
                    _debug.Draw();
        }
    }

    private void DrawMain() {
        if (UICombo.Enum("自动收取", ref _config.Collect))
            _config.NotifyModified();
        ImGui.Separator();

        var mji = MJIManager.Instance();
        var agent = AgentMJIAnimalManagement.Instance();
        if (mji == null || mji->PastureHandler == null || mji->IslandState.Pasture.EligibleForCare == 0 || agent == null) {
            ImGui.TextUnformatted("没有可用的魔偶（还未委托或未解锁）！");
            return;
        }

        DrawGlobalOperations();
    }

    private void DrawGlobalOperations() {
        var res = CalculateCollectResult();
        if (res != CollectResult.NothingToCollect) {
            // if there's uncollected stuff - propose to collect everything
            using (ImRaii.Disabled(res == CollectResult.EverythingCapped)) {
                if (ImGui.Button("全部收取"))
                    CollectAll();
                if (res != CollectResult.CanCollectSafely) {
                    ImGui.SameLine();
                    using (ImRaii.PushColor(ImGuiCol.Text, 0xff0000ff))
                        ImGui.TextV(res == CollectResult.EverythingCapped ? "背包已满！" : "警告：部分资源会超出上限！");
                }
            }
        }
        else {
            // TODO: think about any other global operations?
            ImGui.TextV("没有可收取的东西！");
        }
    }

    private CollectResult CalculateCollectResult() {
        var mji = MJIManager.Instance();
        if (mji == null || mji->PastureHandler == null)
            return CollectResult.NothingToCollect;

        var haveNone = true;
        var anyOvercap = false;
        var allFull = true;
        foreach ((var itemId, var count) in mji->PastureHandler->AvailableMammetLeavings) {
            if (count <= 0)
                continue;
            haveNone = false;
            var inventory = Utils.NumItems(itemId);
            allFull &= inventory >= 999;
            anyOvercap |= inventory + count > 999;
        }

        return haveNone ? CollectResult.NothingToCollect : allFull ? CollectResult.EverythingCapped : anyOvercap ? CollectResult.CanCollectWithOvercap : CollectResult.CanCollectSafely;
    }

    private void CollectAll() {
        var mji = MJIManager.Instance();
        if (mji != null && mji->PastureHandler != null) {
            Service.Log.Info("Collecting everything from pasture");
            mji->PastureHandler->CollectLeavingsAll();
        }
    }
}
