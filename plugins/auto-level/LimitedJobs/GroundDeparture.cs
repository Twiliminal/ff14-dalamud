using System;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

// 商人常在屋檐下。只用地面网格离开交互点，远处的目标仍交给原有的飞行与战斗流程。
internal sealed class GroundDeparture(uint zone, Vector3 origin) {
    private const int Clearance = 25;
    private static ReadOnlySpan<int> Directions => [0, 1, -1, 2, -2, 3, -3, 4];
    private Vector3? _exit;
    private int _attempt;
    internal bool Nearby(FieldState f) => f.Zone == zone && Horizontal(f.Position, origin) < Clearance;
    private static float Horizontal(Vector3 a, Vector3 b) => new Vector2(a.X-b.X, a.Z-b.Z).Length();
    internal static Vector3? Candidate(Vector3 from, Vector3 target, int attempt, Func<Vector3,float,float,Vector3?> floor) {
        var delta = new Vector3(target.X-from.X, 0, target.Z-from.Z);
        var forward = delta.LengthSquared() > 1 ? Vector3.Normalize(delta) : Vector3.UnitX;
        var probe = from + Vector3.Transform(forward, Matrix4x4.CreateRotationY(Directions[attempt]*MathF.PI/4)) * 32;
        return floor(probe, 5, 7) is { } p && Vector3.DistanceSquared(p, probe) <= 99 &&
            Horizontal(p, from) >= Clearance + 3 ? p : null;
    }

    internal MoveResult Move(FieldState f, Vector3 target, float radius, IFieldPath path, FieldNavigation nav) {
        if (nav.Stalled(f.Position, f.Now)) {
            nav.Cancel();
            if (_exit == null) return MoveResult.Failed;
            _exit = null;
        }
        var direct = Horizontal(origin, target) <= 32 && MathF.Abs(target.Y-origin.Y) < 5;
        if (direct) _exit = null;
        // 一帧只探一个出口，路径失败时换方向。不把到达出口当成到达临危受命。
        if (!direct && _exit == null && _attempt < Directions.Length) {
            _exit = Candidate(origin, target, _attempt++, path.NearestGround);
            if (_exit == null) return MoveResult.Waiting;
        }
        // 近处目标或探点全部不可达时沿目标的地面路线走，仍遵守北部林区的危险区限制。
        bool local = _exit.HasValue;
        if (!local && FieldFlight.Crossing(f,target) != null) { nav.Cancel(); return MoveResult.Failed; }
        var result = nav.Move(f.Position, _exit ?? target, local ? 1.8f : radius, f.Now,
            allowed: f.Zone == 154 && f.Level < 46 ? FieldFlight.Clear : null);
        if (!local || result == MoveResult.TakenOver) return result;
        if (result != MoveResult.Waiting) _exit = null;
        return MoveResult.Waiting;
    }
}

internal sealed partial class LimitedSession {
    private GroundDeparture? _departure;
    private bool NearTakeoff(FieldState f) => f.Flying && !f.Combat && _transit == null && !_changedLanding &&
        _landing is { } target && Vector3.DistanceSquared(target, _flightFrom) > 30*30 &&
        Vector3.DistanceSquared(f.Position, _flightFrom) <= 12*12;

    // 离起飞点很近就被挡住时，先退回已站过的地面，不再从屋檐下重发整条长航线。
    private void RecoverTakeoff(FieldState f) {
        _nav.Cancel();
        ClearFlight();
        _departure = new(f.Zone, _flightFrom);
        if (f.Flying) {
            _landing = _flightFrom;
            _changedLanding = true;
        }
        _game.Note("起飞点受阻，先落地并沿地面离开");
    }
    private void LeaveMerchant(FieldState f) {
        _gearLevel = 0;
        _departure = new(f.Zone, f.Position);
        _game.Note("补装已入库，先沿地面离开商人附近");
    }
}
