using System;
using System.Linq;
using System.Reflection;

namespace AutoCollect.LimitedJobs;

// CBT 的开关 IPC 只表示模块已启用，不能证明正在刷哪一场。控制走 CBT 自带命令，
// 通过同一个 /cbt 注册程序集的公开属性读取任务实例，避免误停另一个 CBT 操作。
internal interface ICbtModule {
    bool Enabled { get; set; }
    bool Ready { get; }
    bool Running { get; }
    object? Task { get; }
    bool IsFate(object task);
    int Completed { get; }
    int? Limit { get; }
    bool SpendGemstones { get; }
    bool RunOne();
    void Stop();
}

internal sealed class CbtModule : ICbtModule {
    internal const string Key = "FateToolKit";
    private readonly Func<bool> _enabled, _ready;
    private readonly Action<bool> _enable;
    private readonly Func<string, bool> _dispatch;
    private readonly Type _grind;
    private readonly object _automation, _tool;
    private readonly PropertyInfo _current, _running, _completed, _limit;
    private readonly MethodInfo _toggle;
    private readonly Func<bool> _spending;

    public CbtModule(Assembly owner, Func<bool> enabled, Action<bool> enable, Func<bool> ready,
        Func<string,bool> dispatch) {
        _enabled = enabled;
        _enable = enable;
        _ready = ready;
        _dispatch = dispatch;
        _grind = owner.GetType("ComplexTweaks.Tweaks.FateGrind", true)!;
        var svc = _grind.BaseType!.Assembly.GetType("clib.Services.Svc", true)!;
        var manager = owner.GetType("ComplexTweaks.Services.TweakService", true)!;
        var service = svc.GetMethod("Get", BindingFlags.Public | BindingFlags.Static)!
            .MakeGenericMethod(manager).Invoke(null, null);
        _automation = svc.GetProperty("Automation")!.GetValue(null)!;
        _current = _automation.GetType().GetProperty("CurrentTask")!;
        _tool = manager.GetMethod("Find", [typeof(string)])!.Invoke(service, [Key])!;
        var type = owner.GetType("ComplexTweaks.Tweaks.FateToolKit", true)!;
        _running = type.GetProperty("Running")!;
        _completed = type.GetProperty("CompletedCount")!;
        _limit = type.GetProperty("RunUntilCompleted")!;
        _toggle = type.GetMethod("ToggleRunning", Type.EmptyTypes)!;
        var config = type.GetProperty("Config")!.GetValue(_tool)!;
        var spending = config.GetType().GetField("SpendGemstones")!;
        _spending = () => (bool)spending.GetValue(config)!;
        // 在发出启动命令前验证完整回读路径，不对结构不匹配的版本盲发命令。
        if (_toggle == null || _tool.GetType() != type)
            throw new NotSupportedException("CBT 任务接口版本不匹配");
        _ = Task; _ = Running; _ = Completed; _ = Limit; _ = SpendGemstones;
    }

    public bool Enabled { get => _enabled(); set => _enable(value); }
    public bool Ready => _ready();
    public bool Running => (bool)_running.GetValue(_tool)!;
    public object? Task => _current.GetValue(_automation);
    public bool IsFate(object task) => task.GetType() == _grind;
    public int Completed => (int)_completed.GetValue(_tool)!;
    public int? Limit => (int?)_limit.GetValue(_tool);
    public bool SpendGemstones => _spending();
    public IFateTrip FlyTo(System.Numerics.Vector3 point) =>
        CbtFlight.Start(_grind.BaseType!, _automation, () => Task, point);
    public bool RunOne() => _dispatch("/vfate run 1");
    public void Stop() {
        if (!Running) return;
        // 模块被关而命令已经注销时，只关闭刚才核对过归属的那次任务。
        var original = Task;
        try { if (Ready) _dispatch("/vfate stop"); }
        finally {
            if (Running && ReferenceEquals(Task, original)) _toggle.Invoke(_tool, null);
        }
    }
}

internal sealed class CbtFate(IRotationApi boss, Func<ICbtModule?> connect, Func<long> now, Action<string> note) {
    internal const string Preset = "CBT - DwD";
    // 只在本场 CBT 任务存在时使用。通用无目标拉怪对 BST 使用 20m 的拉怪目标，
    // 会干扰近战追击。保留 AutoTarget 选敌，移动与技能都跟随这同一个目标。
    private static readonly (string Module, string Track, string Option)[] BeastSettings = [
        (FieldRotation.Move, "Cast", "FinishMove"),
        (FieldRotation.Beast, "Targeting", "Manual"),
        // 阻止两只怪之间主动回收再召唤。战斗中失去魔兽时仍由原循环补召。
        (FieldRotation.Beast, "Resummon", "Disabled"),
        // 战前借用在国服可能持续返回 572，占据最高优先级。保留正常战斗中的魔兽操作。
        (FieldRotation.Beast, "Preborrow", "Disabled"),
        (FieldRotation.Pull, "Pull", "Disabled")
    ];
    private int _applied;
    private ICbtModule? _module;
    private object? _task;
    private bool _enabledHere, _priorOff, _confirmed, _single;
    private long _since;
    private string? _priorPreset;
    public bool Active => _task != null;

    private ICbtModule? Find() {
        try { return connect(); }
        catch (Exception ex) {
            note($"CBT 版本接口不匹配，使用 BossMod · {ex.GetBaseException().Message}");
            return null;
        }
    }

    public bool Occupied() {
        if (Active) return false;
        var m = _module ?? Find();
        return m != null && (m.Running || m.Task != null);
    }

    // 返回 false 表示没有可用的 CBT，保留不装 CBT 时的 BossMod 模式。
    public bool Begin() {
        var m = _module = Find();
        if (m == null) return false;
        if (m.Running || m.Task != null) throw new InvalidOperationException("CBT 正在执行其他任务，未接管");
        if (m.SpendGemstones) {
            note("CBT 开启了自动花费双色宝石，本场仅用 BossMod");
            return false;
        }
        if (!m.Enabled) {
            _enabledHere = true;
            m.Enabled = true;
        }
        if (!m.Enabled || !m.Ready) {
            note("CBT 的 FATE 命令未就绪，本场使用 BossMod");
            return false;
        }
        _priorOff = boss.ForceDisabled;
        _priorPreset = boss.Read(Preset);
        _single = _confirmed = false;
        _since = now();
        try {
            m.RunOne();
        } finally {
            if (m.Task is { } started && m.IsFate(started)) _task = started;
            // 命令同步切换 Running 后构造任务失败，别让 CBT 空转并拦住下一次启动。
            else if (m.Task == null && m.Running && m.Limit == 1) m.Stop();
        }
        if (!Active) {
            if (m.Running || m.Task != null) throw new InvalidOperationException("无法确认 CBT 任务归属");
            note("CBT 未接下本场临危受命，使用 BossMod");
            return false;
        }
        if (!m.Running || m.Limit != 1) {
            Stop();
            note("CBT 未进入单场模式，本场使用 BossMod");
            return false;
        }
        _single = true;
        return true;
    }

    private bool PrepareBeast() {
        var modules = boss.Modules();
        if (!modules.Contains(FieldRotation.Beast) || !modules.Contains(FieldRotation.Move) ||
            !modules.Contains(FieldRotation.Targeting)) return false;
        foreach (var (module, track, option) in BeastSettings) {
            if (module == FieldRotation.Pull && !modules.Contains(module)) break;
            if (!boss.Override(Preset, module, track, option)) return false;
            ++_applied;
        }
        return true;
    }

    private void ClearBeast() {
        while (_applied > 0) {
            var (module, track, _) = BeastSettings[--_applied];
            try { if (boss.Linked) boss.ClearOverride(Preset, module, track); }
            catch (Exception ex) { note($"无法撤销 CBT 临时选项 {track} · {ex.GetBaseException().Message}"); }
        }
        _confirmed = false;
    }

    public string? Poll(out bool fallback) {
        fallback = false;
        var m = _module!;
        if (m.Task != null && !ReferenceEquals(m.Task, _task) || m.Running && m.Limit != 1)
            return "CBT 已改为其他任务，停止一键练级";
        if (m.Completed > 0) return null; // 等待游戏移除临危受命，不重复启动。
        if (_confirmed && boss.ForceDisabled) return "BossMod 已被手动禁用，停止练级";
        if (!m.Running || m.Task == null) return "CBT 已停止，一键练级已同步停止";
        if (!m.Enabled || !m.Ready) return "CBT 已禁用，停止一键练级";
        if (boss.Active().Contains(Preset)) {
            if (!_confirmed) {
                if (!PrepareBeast()) {
                    Stop();
                    note("CBT 预设不支持驯兽师近战追击，本场已切回 BossMod");
                    fallback = true;
                    return null;
                }
                _confirmed = true;
                note("CBT 已启用 BossMod · 驯兽师近战追击，移动时暂缓兽笛");
            }
            _since = now();
            return null;
        }
        if (_confirmed) ClearBeast();
        if (now() - _since >= 6000) {
            // 无法加载 CBT 预设时，先关闭自己的任务，再用原先的临危受命预设。
            Stop();
            note("CBT 未能激活战斗预设，已释放本场并转由 BossMod 接管");
            fallback = true;
        }
        return null;
    }

    public void Stop() {
        var m = _module;
        if (m == null || _task == null) return;
        var task = _task;
        _task = null;
        ClearBeast();
        if (m.Task is { } current && !ReferenceEquals(current, task) ||
            _single && m.Running && m.Limit != 1) {
            _enabledHere = false;
            note("CBT 已由其他任务接管，保留现有任务");
            return;
        }
        // CBT 自带的 stop 会清空活动预设，先记下不属于本次的预设。
        string[] other = [];
        try {
            if (boss.Linked) other = boss.Active().Where(x => x != Preset).ToArray();
        } finally {
            // BossMod 恰好重载时，即使无法读取预设，也要把本次交给 CBT 的任务停掉。
            if (m.Running && (m.Task == null || ReferenceEquals(m.Task, task))) m.Stop();
        }
        if (boss.Linked) {
            if (boss.Active().Contains(Preset)) boss.Deactivate(Preset);
            foreach (string name in other)
                if (!boss.Active().Contains(name)) boss.Activate(name);
            if (_priorOff && boss.Active().Count == 0) boss.RestoreDisabled();
            if (!string.IsNullOrEmpty(_priorPreset) && boss.Read(Preset) != _priorPreset)
                if (!boss.RestorePreset(_priorPreset)) note("CBT 原有预设未能恢复，请检查 BossMod");
        }
        note("CBT 单场任务已释放");
    }

    public void Release() {
        try { Stop(); }
        finally {
            var m = _module;
            _module = null;
            if (_enabledHere && m != null && m.Task == null && !m.Running && m.Enabled) m.Enabled = false;
            _enabledHere = false;
        }
    }
}
