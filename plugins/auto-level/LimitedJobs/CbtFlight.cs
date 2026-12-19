using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;

namespace AutoLevel.LimitedJobs;

internal enum TripState { Flying, Finished, Replaced }
internal interface IFateTrip {
    TripState State { get; }
    void Cancel();
}

// CBT 的 /vfate run 只接受场数，不能指定场次。单独复用 FateGrind 使用的公开移动任务，
// 让 CBT 负责起飞、寻路、降落和下坐骑。不要改它的选本范围、黑名单或换区设置。
internal sealed class CbtFlight(Func<object?> current, object task, Action cancel) : IFateTrip {
    public TripState State => current() is not { } active ? TripState.Finished :
        ReferenceEquals(active, task) ? TripState.Flying : TripState.Replaced;

    public void Cancel() {
        if (State == TripState.Flying) cancel();
    }

    public static CbtFlight Start(Type taskBase, object automation, Func<object?> current, Vector3 destination) {
        var config = taskBase.Assembly.GetType("clib.TaskSystem.MovementConfig", true)!;
        var all = config.GetProperty("Everything")!.GetValue(null);
        var move = config.GetMethod("WithTolerance", [typeof(float?)])!.Invoke(all, [2f]);
        var travel = taskBase.GetMethod("TryMoveTo", [typeof(Vector3),config,typeof(bool),typeof(Func<bool>),
            typeof(Func<Task>),typeof(bool)]);
        var make = taskBase.GetMethod("From", BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
        var start = automation.GetType().GetMethod("Start", [taskBase.BaseType!,typeof(Action),typeof(bool)]);
        var cancel = taskBase.GetMethod("Cancel", Type.EmptyTypes);
        if (move == null || travel?.ReturnType != typeof(Task<bool>) || make?.ReturnType != taskBase ||
            start == null || cancel == null)
            throw new NotSupportedException("CBT 缺少指定地点移动接口");
        // 禁止自行改用传送或以太之光。跨图费用和是否换图仍由练级设置决定。
        Func<object,Task> run = owner => (Task<bool>)travel.Invoke(owner, [destination,move,false,null,null,false])!;
        if (current() != null) throw new InvalidOperationException("CBT 正在执行其他任务");
        var trip = make.Invoke(null, [run,"AutoLevel FATE"])!;
        try {
            if (current() != null) throw new InvalidOperationException("CBT 正在执行其他任务");
            start.Invoke(automation, [trip,null,false]);
            return new(current,trip,() => cancel.Invoke(trip,null));
        } catch {
            cancel.Invoke(trip,null);
            throw;
        }
    }
}

internal sealed partial class LimitedSession {
    private IFateTrip? _trip;
    private bool _tripTried, _observedTripRoute, _blockedTakeoff, _tripStuck, _tripComputing;
    private long _tripQueryAt;
    private const long FlightQueryLimit = 35000;
    private Vector3? _tripEndpoint;
    // CBT 允许落点偏差 2 米。交还控制后只能收回先前见过的同一终点，或迟到且精确命中的路线。
    private bool SameFlightRoute {
        get {
            if (_landing is not { } goal || !_path.Walking || _path.LastPoint() is not { } end) return false;
            if (_tripEndpoint is { } seen) return Vector3.DistanceSquared(end,seen) < .5f;
            if (_tripCancelled == 0 && _trip?.State == TripState.Flying &&
                Vector3.DistanceSquared(end,goal) <= 4f) {
                _tripEndpoint = end;
                return true;
            }
            return Vector3.DistanceSquared(end,goal) < .5f;
        }
    }
    private Vector3 _tripLast;
    private long _tripMotion, _tripCancelled, _airborneAt;

    private bool TryCbtFlight(FieldState f, Vector3 destination) {
        if (_tripTried || _fate == 0 || Job != LimitedPlan.Bst || _transit != null || _enemy != 0) return false;
        _tripTried = true;
        _trip = Assist.FlyToFate(destination);
        if (_trip == null) return false;
        _observedTripRoute = _blockedTakeoff = _tripStuck = _tripComputing = false;
        _tripQueryAt = 0;
        _tripEndpoint = null;
        _tripLast = f.Position;
        _tripMotion = f.Now;
        _tripCancelled = _airborneAt = 0;
        Status = "CBT 飞往临危受命";
        _game.Note($"临危受命 {_fate} · CBT 负责本次飞行与降落");
        return true;
    }

    // vnavmesh 的全局取消会同时中断其他插件。仅在刚撤销自己的请求时保留该请求的终点。
    private void EscapePendingTrip(FieldState f) {
        var end = _tripEndpoint ?? _landing;
        _trip = null;
        BeginEscape(f,"飞行路线长时间未就绪");
        if (_escape != null) _escape.PendingEnd = end;
    }

    private void ReleaseTrip() {
        var trip = _trip;
        _trip = null;
        if (_tripCancelled == 0) trip?.Cancel();
    }

    // CBT 飞行期间 vnavmesh 的路径属于 CBT，不能再跟随一条路线或抢下坐骑。
    private bool ObserveTrip(FieldState f) {
        if (_trip == null) return false;
        var state = _trip.State;
        if (state == TripState.Replaced) {
            _trip = null;
            Stop("CBT 已切换到其他任务，停止练级");
            return true;
        }
        if (state == TripState.Finished) {
            // CBT 可能先于 vnavmesh 退出。保留原任务引用和目标，直到自己的在途结果交还。
            if (_tripComputing || _tripCancelled != 0 && (_observedTripRoute || _tripStuck)) {
                if (_path.Busy) {
                    if (AutoReturn && (_tripComputing && f.Now - _tripQueryAt >= FlightQueryLimit ||
                        _tripCancelled != 0 && f.Now - _tripCancelled >= 3000)) {
                        if (SameFlightRoute) _path.Stop();
                        EscapePendingTrip(f);
                    } else Status = "等待本次寻路完成";
                    return true;
                }
                if (SameFlightRoute) _path.Stop();
            }
            _trip = null;
            if (AutoReturn && _tripStuck && !_path.Walking) {
                BeginEscape(f,"飞行路线停滞");
                return true;
            }
            if (_blockedTakeoff && !_path.Walking && !_path.Busy) {
                RecoverTakeoff(f);
                return true;
            }
            if (f.Flying) {
                _game.Note("CBT 已交还控制，交给 vnavmesh 确认落地");
            } else {
                ClearFlight();
                _game.Note(f.InsideFate == _fate ? $"CBT 已抵达临危受命 {_fate}" : "CBT 结束移动，重新核对场次和距离");
            }
            return true;
        }
        if (_tripCancelled != 0) {
            if (f.Now - _tripCancelled > 3000) {
                // 取消后可能只有残留导航还在跟随，不接管新任务。
                if (SameFlightRoute && !_path.Busy) _path.Stop();
                if (AutoReturn && !_path.Walking && _path.Busy && (_tripStuck || _blockedTakeoff)) {
                    EscapePendingTrip(f);
                } else if (!_path.Walking && !_path.Busy) {
                    _trip = null;
                    if (AutoReturn && (_tripStuck || _blockedTakeoff)) BeginEscape(f,"CBT 移动未正常结束");
                } else Status = "等待本次导航释放";
            }
            return true;
        }
        // 初次规划可能超过 15 秒。计算阶段独立计时，只有交还可走路线后才开始计移动超时。
        // 已经起飞时的反复重算不重置停滞计时。
        if (_path.Busy && !_path.Walking && !f.Flying && !f.Combat) {
            if (!_tripComputing) _tripQueryAt = f.Now;
            _tripComputing = true;
            if (f.Now-_tripQueryAt < FlightQueryLimit && f.Now-_fateAt < 240000) {
                Status = "CBT 正在计算飞行路线";
                return true;
            }
        } else if (_tripComputing) {
            _tripComputing = false;
            _tripMotion = f.Now;
            _observedTripRoute |= SameFlightRoute;
        }
        if (Vector3.DistanceSquared(f.Position,_tripLast) > 16) {
            _tripLast = f.Position;
            _tripMotion = f.Now;
        }
        // 召唤坐骑及起跳前的等待不计入滞空。正常飞行不逐帧请求完整的路径点列表。
        if (!f.Flying) _airborneAt = 0;
        else if (_airborneAt == 0) _airborneAt = f.Now;
        var still = f.Now - Math.Max(_tripMotion, _airborneAt);
        bool probe = f.Flying && !f.Combat && !f.Casting && !f.Busy && still > 1350;
        bool following = (probe || f.Now - _tripMotion > 8500) && SameFlightRoute;
        _observedTripRoute |= following;
        _blockedTakeoff = probe && NearTakeoff(f) && (following || still > 8500);
        bool wall = AutoReturn && probe && following && _landing is { } point &&
            Vector3.DistanceSquared(f.Position,point) > 6*6;
        _tripStuck = !_blockedTakeoff && !f.Combat && (wall || f.Now-_tripMotion>8500 || f.Now-_fateAt>240000);
        if (_blockedTakeoff || _tripStuck || f.Now - _tripMotion > 8500 || f.Now - _fateAt > 240000 ||
            !f.Flying && (f.Combat || !f.Busy && !f.Events.Any(e => e.Info.Id == _fate))) {
            _tripCancelled = f.Now;
            _trip.Cancel();
            _game.Note("CBT 移动停滞、遇敌或场次结束，已请求释放本次移动");
        }
        return true;
    }
}
