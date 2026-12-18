using System;
using System.Reflection;

namespace AutoCollect.LimitedJobs;

// 使用 GBR 已有修理步骤。独立跟踪本次导航，确认前额外校验国服弹窗和核算金额。
internal sealed class FieldRepair(Assembly assembly, bool self, bool travel, int estimate, uint origin, long now,
    Func<string?> prompt, Action<string> note) {
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    public Assembly Assembly { get; } = assembly;
    private readonly Type? _tasks = assembly.GetType("GatherBuddy.Crafting.CraftingTasks");
    private FieldInfo? _nav;
    private object? _owned;
    private object[] _npcs = [];
    private int _npc, _step;
    private long _stepAt = now;
    private bool _requested;
    private readonly string[] _steps = self
        ? ["TaskOpenRepairWindow", "TaskExecuteRepair", "TaskCloseRepairWindow", "TaskWaitForRepairAutoClose"]
        : ["TaskNavigateToRepairNPC","TaskInteractWithRepairNPC","TaskSelectRepairFromMenu",
            "TaskExecuteRepair","TaskCloseRepairWindow","TaskWaitForRepairAutoClose"];
    private readonly string _action = self ? "使用暗物质自行修理" : $"找修理商，预计 {estimate:N0} 金币";

    public string? Begin(object[] npcs) {
        if (!self && npcs.Length == 0) return travel ? "没有可用修理商" : "本地图无合适修理商，请开启已解锁地点的传送或手动修理";
        _npcs = npcs;
        _nav = _tasks?.GetField("_navigator", Static);
        if (_tasks == null || _nav == null || _tasks.GetMethod("ResetRepairState",Static) == null ||
            _tasks.GetMethod("StopNavigation",Static) == null) return "GBR 修理接口不兼容";
        foreach (var name in _steps) if (_tasks.GetMethod(name,Static) == null) return "GBR 修理步骤不完整";
        if (_nav.GetValue(null) != null) return "GBR 正在为其他任务寻路";
        _tasks.GetMethod("ResetRepairState", Static)!.Invoke(null,null);
        note(_action);
        return null;
    }

    public ServiceResult Poll(FieldState f) {
        ServiceResult Wait() => new(ServiceState.Waiting,_action);
        static ServiceResult Fail(string reason) => new(ServiceState.Failed,reason);
        if ((self || !travel) && f.Zone != origin) return Fail("修理期间意外切换地图");
        if (_step == _steps.Length) {
            if (f.Busy || f.Casting || f.Mounted || f.Flying || f.Wear.Raw < Wear.Full)
                return f.Now - _stepAt > 8000 ? Fail("修理未完成，请检查耐久与菜单") : Wait();
            return new(ServiceState.Finished,$"修理完成，最低耐久 {f.Wear.Percent}%");
        }
        var step = _steps[_step];
        bool navigate = step == "TaskNavigateToRepairNPC";
        if (!ReferenceEquals(_nav!.GetValue(null), _owned)) return Fail("其他 GBR 任务已接管寻路");
        if (f.Now - _stepAt > (navigate ? 100000 : 25000)) return Fail("修理超时，请检查修理商和窗口");
        var popup = prompt();
        if (popup != null) {
            if (!_requested || step != "TaskExecuteRepair") return Fail("出现其他确认窗口，未点击");
            if (popup.Length == 0) return Wait();
            if (!GearPolicy.RepairPrompt(popup, self, Math.Min(f.Wear.Gil,estimate)))
                return Fail("修理提示或金额不符，未确认");
        }
        if (step == "TaskExecuteRepair") {
            if (f.Wear.Raw < 0) return Wait();
            if (popup == null && _requested && f.Wear.Raw >= Wear.Full) {
                // 修理已完成时直接关闭窗口，避免再次点击。
                ++_step;
                _stepAt = f.Now;
                return Wait();
            }
            if (!self && f.Wear.Gil < estimate && f.Wear.Raw < Wear.Full) return Fail("剩余金币不足以修理");
            _requested = true;
        }
        object?[]? args = navigate ? [_npcs[_npc]] : step == "TaskExecuteRepair" ? [self] : null;
        var result = _tasks!.GetMethod(step,Static)!.Invoke(null,args)?.ToString();
        if (navigate) _owned = _nav.GetValue(null);
        if (result == "Retry") return Wait();
        if (result == "Abort" && _step <= 1 && !self && _npc+1 < _npcs.Length) {
            Cancel();
            ++_npc;
            _step = 0;
            _stepAt = f.Now;
            return Wait();
        }
        if (result != "Done") return Fail($"修理步骤未完成，已停止（{step}）");
        ++_step;
        _stepAt = f.Now;
        return Wait();
    }

    public void Cancel() {
        if (_owned != null && ReferenceEquals(_owned, _nav?.GetValue(null)))
            _tasks!.GetMethod("StopNavigation",Static)!.Invoke(null,null);
        _owned = null;
    }
}
