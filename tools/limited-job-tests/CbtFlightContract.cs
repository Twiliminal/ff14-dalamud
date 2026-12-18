using System.Numerics;
using AutoCollect.LimitedJobs;
using clib.TaskSystem;

// 用无副作用的同名测试类型核对 69.237 的方法重载、坐标和传送参数。
namespace clib.TaskSystem {
    internal readonly record struct MovementConfig(float? Radius, bool WithMount) {
        public static MovementConfig Everything => new(null,true);
        public MovementConfig WithTolerance(float? radius) => this with {Radius=radius};
        public MovementConfig WithTolerance(int wrong) => throw new InvalidOperationException();
    }
}

internal static partial class Tests {
    private class FlightWork {
        public int Cancellations;
        public void Cancel() => ++Cancellations;
    }
    private sealed class FlightMethod(Func<FlightMethod,Task> action) : FlightWork {
        public static FlightMethod From(Func<FlightMethod,Task> action,string name) => new(action);
        public Vector3 Target;
        public bool CanTeleport, CanAethernet;
        public MovementConfig Config;
        public Task Execute() => action(this);
        public Task<bool> TryMoveTo(Vector3 destination, MovementConfig cfg, bool teleport,
            Func<bool>? stop, Func<Task>? stopped, bool aethernet) {
            Target=destination;Config=cfg;CanTeleport=teleport;CanAethernet=aethernet;
            return Task.FromResult(true);
        }
    }
    private sealed class FlightQueue {
        public FlightMethod? Current;
        public void Start(FlightWork next,Action? cb,bool queue) {
            if (Current!=null || queue) throw new InvalidOperationException();
            Current=(FlightMethod)next;
            Current.Execute().GetAwaiter().GetResult();
        }
    }
    private static void CbtFlightContract() {
        var destination=new Vector3(-38.75f,7.75f,412.29236f);
        var queue=new FlightQueue();
        CbtFlight Begin() => CbtFlight.Start(typeof(FlightMethod),queue,()=>queue.Current,destination);
        var trip=Begin();
        var task=queue.Current!;
        Check(trip.State==TripState.Flying && task.Target==destination && task.Config==new MovementConfig(2f,true),
            "CBT task receives the correct endpoint, flight config and tolerance");
        Check(!task.CanTeleport && !task.CanAethernet, "no extra paid trips or aethernet");
        bool blocked=false;
        try { Begin(); } catch(InvalidOperationException) { blocked=true; }
        Check(blocked && queue.Current==task && task.Cancellations==0, "foreign trip was not overwritten");
        trip.Cancel();
        Check(task.Cancellations==1,"cancellation directed to the original request");
        queue.Current=null;
        Check(trip.State==TripState.Finished,"release when the task completes");
        var next=Begin();
        trip.Cancel();
        Check(trip.State==TripState.Replaced && task.Cancellations==1 && queue.Current!.Cancellations==0,
            "obsolete trip cannot cancel another");
        next.Cancel();
    }
}
