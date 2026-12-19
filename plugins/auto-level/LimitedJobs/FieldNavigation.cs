using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace AutoLevel.LimitedJobs;

internal interface IFieldPath {
    bool Ready { get; }
    bool Busy { get; }
    bool Walking { get; }
    Vector3? NearestGround(Vector3 point, float xz = 3, float y = 3);
    Vector3? FloorBelow(Vector3 point, float halfExtent);
    Task<List<Vector3>> Find(Vector3 from, Vector3 to, bool fly, CancellationToken token);
    void Walk(List<Vector3> route, bool fly);
    Vector3? LastPoint();
    void Stop();
}

internal enum MoveResult { Arrived, Waiting, Failed, TakenOver }

// 寻路结果只在框架线程消费。取消只涉及自己的请求，绝不全局取消 vnavmesh 的其他使用者。
internal sealed class FieldNavigation(IFieldPath path) {
    private CancellationTokenSource? _cts;
    private Task<List<Vector3>>? _task;
    private Vector3 _start, _goal, _last, _end;
    private List<Vector3>? _firstLeg;
    private long _started, _motion;
    private bool _walking;
    private Task<List<Vector3>>? _cancelled;
    public bool Owned => _task != null || _walking;
    // 跟随已停、后台又开始求路时，有可能是 vnavmesh 自行重试了刚才的路线。
    public Vector3? PendingRetry => _walking && !path.Walking && path.Busy ? _end : null;
    public bool Planning => _task is { IsCompleted:false };
    public bool External => _walking ? path.Walking && !OurDestination() :
        path.Walking || (_task == null && _cancelled is not { IsCompleted: false } && path.Busy);

    // 让 vnavmesh 继续处理正常路线。只在本次路线仍由我们跟随且角色没有移动时才介入。
    public bool Stalled(Vector3 position, long now) => _walking && path.Walking && OurDestination() &&
        now - _motion >= 1350 && Vector3.DistanceSquared(_last, position) <= 1;

    private bool OurDestination() => path.LastPoint() is { } end && Vector3.DistanceSquared(end, _end) < 0.5f;

    public void Cancel() {
        var cts = _cts;
        _cts = null;
        if (_task is { IsCompleted: false }) _cancelled = _task;
        _task = null;
        _firstLeg = null;
        var walking = _walking;
        _walking = false;
        if (cts != null) {
            try { cts.Cancel(); } finally { cts.Dispose(); }
        }
        if (walking && path.Walking && OurDestination()) path.Stop();
    }

    private void Query(Vector3 start, Vector3 end, bool fly) {
        _task = path.Find(start, end, fly, _cts!.Token);
        // 取消或停止后也观察异步异常。
        _ = _task.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    public MoveResult Move(Vector3 from, Vector3 to, float radius, long now, bool fly = false, bool chase = false,
        Vector3? via = null, Func<Vector3,Vector3,bool>? allowed = null) {
        MoveResult Reset(MoveResult result) { Cancel(); return result; }
        if (External) return Reset(MoveResult.TakenOver);
        if (Vector3.Distance(from, to) <= radius) return Reset(MoveResult.Arrived);
        if (!path.Ready) return Reset(MoveResult.Failed);
        // 追击时先走出第一段，移动中的目标不能每帧撤掉尚未返回的请求。
        if (Owned && Vector3.Distance(to, _goal) > Math.Max(2, radius * .6f) &&
            (!chase || _walking && (!path.Walking || now - _motion >= 750 || now - _started >= 1000 ||
                                    Vector3.Distance(from, _goal) < radius + .5f))) {
            Cancel();
            if (!chase) return MoveResult.Waiting;
        }
        if (_walking) {
            if (chase && !path.Walking && Vector3.DistanceSquared(_goal, to) > .25f)
                return Reset(MoveResult.Waiting);
            if (!path.Walking || now - _motion > 8500 || now - _started > 240000)
                return Reset(MoveResult.Failed);
            if (Vector3.DistanceSquared(_last, from) > 1) { _last = from; _motion = now; }
        } else if (_task == null) {
            if (_cancelled is { IsCompleted: false } && path.Busy) return MoveResult.Waiting;
            _goal = to;
            _start = from;
            _started = now;
            _cts = new();
            Query(from, via ?? to, fly);
        }
        if (_task == null || _started == now) return MoveResult.Waiting;
        if (now - _started > 35000 || _task.IsCanceled || _task.IsFaulted) {
            return Reset(MoveResult.Failed);
        } else if (_task.IsCompletedSuccessfully) {
            var route = _task.Result;
            var destination = _firstLeg == null && via.HasValue ? via.Value : _goal;
            if (route is not { Count: > 0 } || Vector3.Distance(from, _start) > 6 ||
                !route.TrueForAll(p => float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z)) ||
                Vector3.Distance(route[^1], destination) > Math.Clamp(radius - 0.3f, 1.0f, 6.0f))
                return Reset(MoveResult.Failed);
            if (via.HasValue && _firstLeg == null) {
                _firstLeg = [..route];
                Query(route[^1], _goal, fly);
                return MoveResult.Waiting;
            }
            if (_firstLeg != null) { route = [.._firstLeg, ..route]; _firstLeg = null; }
            if (allowed != null) {
                var previous = from;
                foreach (var point in route) {
                    if (!allowed(previous, point)) return Reset(MoveResult.Failed);
                    previous = point;
                }
            }
            _end = route[^1];
            _task = null;
            _cts?.Dispose();
            _cts = null;
            _last = from;
            _motion = now;
            _walking = true;
            path.Walk(route, fly);
        }
        return MoveResult.Waiting;
    }
}

internal static class FieldFlight {
    // PointOnFloor 取搜索范围内最高的一块地，先缩小范围，避免把旁边的坡顶当成脚下。
    // 脚下悬空再扩大到崖边。容许地面网格比实际脚底略高。
    internal static Vector3? GroundBelow(Vector3 here, Func<Vector3,float,Vector3?> below) {
        var close = below(here + Vector3.UnitY * .25f, .5f);
        if (close is { } p && here.Y - p.Y is >= -.25f and <= 15 &&
            Vector2.DistanceSquared(new(here.X,here.Z),new(p.X,p.Z)) <= 1) return p;
        return below(here, 3);
    }

    // 先处理悬崖下方的高差。已贴近地表却不能落地时，只尝试一次相邻的可达平地。
    // 查询上一段来路一侧，优先避免飞到目标后面。最终航线仍由 vnavmesh 计算。
    internal static Vector3? Alternate(Vector3 here, Vector3 from, Func<Vector3,float,Vector3?> below,
        Func<Vector3,Vector3?> reachable) {
        var lower = GroundBelow(here, below);
        Vector3 floor;
        if (lower is { } down && here.Y - down.Y is >= -.25f and <= 15 &&
            Vector2.DistanceSquared(new(here.X,here.Z),new(down.X,down.Z)) <= 25) {
            if (Vector3.DistanceSquared(here, down) > 2.2f * 2.2f) return down;
            floor = down;
        } else {
            // 斜坡的地面网格可能比角色高，此时向下查询会穿到地图底层。
            // 必须有一米内的可达斜面作为旁证。只搜索同高度的相邻平地，不飞向底层。
            if (reachable(here) is not { } slope || !(slope.Y - here.Y is > .25f and <= 1) ||
                !(Vector3.DistanceSquared(here, slope) <= 1)) return null;
            floor = here;
        }

        var back = new Vector3(from.X - here.X, 0, from.Z - here.Z);
        if (!(back.LengthSquared() >= 1)) return null;
        var step = Vector3.Normalize(back) * 4;
        var side = new Vector3(-step.Z, 0, step.X);
        foreach (var delta in new[] { step, side, -side, (step + side) * .707107f, (step - side) * .707107f }) {
            var probe = floor + delta;
            if (reachable(probe) is not { } p || !(Vector3.DistanceSquared(p, probe) <= 1) ||
                !(Vector2.DistanceSquared(new(p.X,p.Z),new(here.X,here.Z)) is > 2.2f * 2.2f and <= 25) ||
                !(Math.Abs(p.Y - floor.Y) <= .8f) || below(p + .08f * Vector3.UnitY, .5f) is not { } surface ||
                !(Vector3.DistanceSquared(surface, p) < .5f * .5f)) continue;
            return p;
        }
        return null;
    }

    // 黑衣森林北部林区的水晶和低级营地之间有 37、45 级野怪，低空直飞同样会引怪。
    internal static Vector3? Crossing(FieldState f, Vector3 goal) =>
        f.Zone == 154 && f.Level < 46 && f.Position.X < 40 && goal.X > 235
            ? new Vector3(156,42,183) : null;

    internal static bool Clear(Vector3 from, Vector3 to) =>
        Outside(from,to,new(112,-23,176),37) && Outside(from,to,new(60,-23,196),21) &&
        Outside(from,to,new(222,-23,143),19);

    internal static bool Outside(Vector3 start, Vector3 end, Vector3 center, float radius) {
        var v = end-start;
        var nearest = v.LengthSquared() < .001f ? start :
            start + v * Math.Clamp(Vector3.Dot(center-start,v)/v.LengthSquared(),0,1);
        return Vector3.DistanceSquared(nearest,center) >= radius*radius;
    }
}
