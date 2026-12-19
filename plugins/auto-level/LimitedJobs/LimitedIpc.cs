using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace AutoLevel.LimitedJobs;

// vnavmesh 的可取消查询与跟随、外部脚本互斥。战斗预设见 AssistIpc。
internal sealed partial class LimitedIpc(IDalamudPluginInterface pi) : IFieldPath, IBoardService, IFieldAssist, IRotationApi {
    private readonly ICallGateSubscriber<bool> _ready = pi.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
    private readonly ICallGateSubscriber<bool> _busy = pi.GetIpcSubscriber<bool>("vnavmesh.Nav.PathfindInProgress");
    // SimpleMove 在后台计算返回后，要等下一帧才会把路径交给 FollowPath。
    private readonly ICallGateSubscriber<bool> _queued = pi.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
    private readonly ICallGateSubscriber<bool> _walking = pi.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
    private readonly ICallGateSubscriber<Vector3, float, float, Vector3?> _floor =
        pi.GetIpcSubscriber<Vector3, float, float, Vector3?>("vnavmesh.Query.Mesh.NearestPointReachable");
    private readonly ICallGateSubscriber<Vector3, bool, float, Vector3?> _below =
        pi.GetIpcSubscriber<Vector3, bool, float, Vector3?>("vnavmesh.Query.Mesh.PointOnFloor");
    private readonly ICallGateSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> _find =
        pi.GetIpcSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>>("vnavmesh.Nav.PathfindCancelable");
    private readonly ICallGateSubscriber<List<Vector3>, bool, object> _walk =
        pi.GetIpcSubscriber<List<Vector3>, bool, object>("vnavmesh.Path.MoveTo");
    private readonly ICallGateSubscriber<List<Vector3>> _waypoints =
        pi.GetIpcSubscriber<List<Vector3>>("vnavmesh.Path.ListWaypoints");
    private readonly ICallGateSubscriber<object> _stop = pi.GetIpcSubscriber<object>("vnavmesh.Path.Stop");

    public bool Available => _ready.HasFunction && _busy.HasFunction && _walking.HasFunction &&
        _floor.HasFunction && _find.HasFunction && _waypoints.HasFunction && _walk.HasAction && _stop.HasAction;
    public bool Ready => _ready.InvokeFunc();
    public bool Busy => _busy.InvokeFunc() || _queued.HasFunction && _queued.InvokeFunc();
    public bool Walking => _walking.InvokeFunc();
    public Vector3? FloorBelow(Vector3 point, float halfExtent) => _below.HasFunction
        ? _below.InvokeFunc(point, false, halfExtent) : null;
    public Vector3? NearestGround(Vector3 point, float xz, float y) => _floor.InvokeFunc(point, xz, y);
    public Task<List<Vector3>> Find(Vector3 from, Vector3 to, bool fly, CancellationToken token) =>
        _find.InvokeFunc(from, to, fly, token);
    public void Walk(List<Vector3> route, bool fly) => _walk.InvokeAction(route, fly);
    public Vector3? LastPoint() => _waypoints.InvokeFunc() is { Count: > 0 } points ? points[^1] : null;
    public void Stop() => _stop.InvokeAction();

    private readonly (string Name, ICallGateSubscriber<bool> Gate)[] _scripts = [
        ("QST", pi.GetIpcSubscriber<bool>("Questionable.IsRunning")),
        ("宇宙探索", pi.GetIpcSubscriber<bool>("ICE.IsRunning")),
        ("自动采集", pi.GetIpcSubscriber<bool>("GatherBuddyReborn.IsAutoGatherEnabled")),
        ("Lifestream", pi.GetIpcSubscriber<bool>("Lifestream.IsBusy"))
    ];
    private readonly WrathGuard _guard = new();
    private readonly ICallGateSubscriber<bool> _wrath = pi.GetIpcSubscriber<bool>("WrathCombo.GetAutoRotationState");
    private readonly ICallGateSubscriber<uint, List<string>> _names =
        pi.GetIpcSubscriber<uint, List<string>>("WrathCombo.GetComboNamesForJob");
    // 卫月按键名转换 Wrath 的枚举字典，不需要附带第二份 WrathCombo.API。
    private readonly ICallGateSubscriber<string, Dictionary<string, bool>> _state =
        pi.GetIpcSubscriber<string, Dictionary<string, bool>>("WrathCombo.GetComboState");
    public string WrathInfo { get; private set; } = "未检查";

    public string? Conflict(uint job, bool ownBoard, bool service = false) {
        WrathInfo = "未检查";
        foreach (var (name, gate) in _scripts)
            if (!((ownBoard || service) && name == "Lifestream") && gate.HasFunction && gate.InvokeFunc())
                return $"{name} 正在运行，未接管";
        if (ownBoard) return null;
        if (AdActive) return "AutoDuty 正在运行，未接管";
        if (Rotation.Blocker(job) is { } blocked) return blocked;
        WrathState wrath;
        try {
            wrath = _guard.Check(job, Environment.TickCount64, _wrath.HasFunction && _wrath.InvokeFunc(),
                _names.HasFunction ? _names.InvokeFunc : null, _state.HasFunction ? _state.InvokeFunc : null);
        } catch (Exception) {
            wrath = WrathState.Unknown;
        }
        WrathInfo = wrath switch {
            WrathState.Off => "关闭",
            WrathState.Idle => $"总开关已开，本职业 {_guard.Count} 个组合均无自动输出",
            WrathState.Active => "当前职业自动输出",
            _ => "状态未知"
        };
        return wrath switch {
            WrathState.Active => $"Wrath 已开启{(job == LimitedPlan.Bst ? "驯兽师" : "青魔法师")}自动输出，请先输入 /wrath auto off 再开始",
            WrathState.Unknown => "无法读取 Wrath 当前职业设置，请输入 /wrath auto off 再开始",
            _ => null
        };
    }

    private readonly ICallGateSubscriber<bool> _stopped = pi.GetIpcSubscriber<bool>("AutoDuty.IsStopped");
    private readonly ICallGateSubscriber<bool> _looping = pi.GetIpcSubscriber<bool>("AutoDuty.IsLooping");
    private readonly ICallGateSubscriber<bool> _navigating = pi.GetIpcSubscriber<bool>("AutoDuty.IsNavigating");
    private readonly ICallGateSubscriber<uint, bool> _hasPath = pi.GetIpcSubscriber<uint, bool>("AutoDuty.ContentHasPath");
    private readonly ICallGateSubscriber<object, bool> _push = pi.GetIpcSubscriber<object, bool>("AutoDuty.PushConfigOverrides");
    private readonly ICallGateSubscriber<bool> _pop = pi.GetIpcSubscriber<bool>("AutoDuty.PopConfigOverrides");
    private readonly ICallGateSubscriber<string, string> _read = pi.GetIpcSubscriber<string, string>("AutoDuty.GetConfig");
    private readonly ICallGateSubscriber<uint, int, bool, object> _run = pi.GetIpcSubscriber<uint, int, bool, object>("AutoDuty.Run");
    private readonly ICallGateSubscriber<object> _adStop = pi.GetIpcSubscriber<object>("AutoDuty.Stop");

    public bool AdActive => (_looping.HasFunction && _looping.InvokeFunc()) ||
        (_navigating.HasFunction && _navigating.InvokeFunc()) || (_stopped.HasFunction && !_stopped.InvokeFunc());
    public bool HasBoard(uint zone) => _hasPath.HasFunction && _stopped.HasFunction && _looping.HasFunction &&
        _navigating.HasFunction && _push.HasFunction && _pop.HasFunction && _read.HasFunction &&
        _run.HasAction && _adStop.HasAction && _hasPath.InvokeFunc(zone);
    public bool Push(Dictionary<string, string> settings) => _push.InvokeFunc(settings);
    public bool BoardMode => _read.InvokeFunc("Meta.AutoDutyModeEnum") == "Looping" &&
        _read.InvokeFunc("Meta.DutyModeEnum") == "Crucible" && _read.InvokeFunc("Meta.LoopTimes") == "1";
    public void Pop() => _pop.InvokeFunc();
    public void Run(uint zone) => _run.InvokeAction(zone, 1, true);
    public void StopBoard() => _adStop.InvokeAction();
}
