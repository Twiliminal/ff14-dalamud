using System;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

internal readonly record struct BlueRequest(bool Sent, uint Reach = 0, uint Status = 0, bool Busy = false);

internal static class BlueAim {
    // 565 也会出现在转身前的范围预检。与其他循环一致，只让常规 UseAction 再判定，
    // 真正的视线遮挡 (562)、目标不可用 (563/564) 和射程不足 (566) 均不提交。
    public static bool CanRequest(uint result) => result is 0 or 565;

    public static bool NeedsTurn(FieldState f, Target mob) {
        if (!float.IsFinite(f.Rotation)) return false;
        var delta = new Vector2(mob.Position.X - f.Position.X, mob.Position.Z - f.Position.Z);
        if (delta.LengthSquared() < .01f) return false;
        var facing = new Vector2(MathF.Sin(f.Rotation), MathF.Cos(f.Rotation));
        return Vector2.Dot(facing, delta) < .7071f * delta.Length();
    }
}
