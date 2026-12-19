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
    private bool _tripTried, _observedTripRoute, _blockedTakeoff;
    private bool SameFlightRoute => _landing is { } goal && _path.Walking &&
        _path.LastPoint() is { } end && Vector3.DistanceSquared(end, goal) < .5f;
    private Vector3 _tripLast;
    private long _tripMotion, _tripCancelled, _airborneAt;

    private bool TryCbtFlight(FieldState f, Vector3 destination) {
        if (_tripTried || _fate == 0 || Job != LimitedPlan.Bst || _transit != null || _enemy != 0) return false;
        _tripTried = true;
        _trip = Assist.FlyToFate(destination);
        if (_trip == null) return false;
        _observedTripRoute = _blockedTakeoff = false;
        _tripLast = f.Position;
        _tripMotion = f.Now;
        _tripCancelled = _airborneAt = 0;
        Status = "CBT 飞往临危受命";
        _game.Note($"临危受命 {_fate} · CBT 负责本次飞行与降落");
        return true;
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
            // CBT 取消和 vnavmesh 重试可能相差几帧。只收尾本次任务运行期间见过的同一终点。
            if (_tripCancelled != 0 && _observedTripRoute) {
                if (_path.Busy && f.Now - _tripCancelled < 2000) return true;
                if (SameFlightRoute) _path.Stop();
            }
            _trip = null;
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
                // CBT 迟迟不交还控制：不再等待，直接丢弃本次移动继续练级。
                _trip = null;
                _game.Note("CBT 未及时释放本次移动，已放弃并继续练级");
            }
            return true;
        }
        if (Vector3.DistanceSquared(f.Position,_tripLast) > 1) {
            _tripLast = f.Position;
            _tripMotion = f.Now;
        }
        // 召唤坐骑及起跳前的等待不计入滞空。正常飞行不逐帧请求完整的路径点列表。
        if (!f.Flying) _airborneAt = 0;
        else if (_airborneAt == 0) _airborneAt = f.Now;
        var still = f.Now - Math.Max(_tripMotion, _airborneAt);
        bool probe = NearTakeoff(f) && still > 1350;
        bool following = (probe || f.Now - _tripMotion > 8500) && SameFlightRoute;
        _observedTripRoute |= following;
        _blockedTakeoff = probe && (following || still > 8500);
        if (_blockedTakeoff || f.Now - _tripMotion > 8500 || f.Now - _fateAt > 240000 ||
            !f.Flying && (f.Combat || !f.Busy && !f.Events.Any(e => e.Info.Id == _fate))) {
            _tripCancelled = f.Now;
            _trip.Cancel();
            _game.Note("CBT 移动停滞、遇敌或场次结束，已请求释放本次移动");
        }
        return true;
    }
}
