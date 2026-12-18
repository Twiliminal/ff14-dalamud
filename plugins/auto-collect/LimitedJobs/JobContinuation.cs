using System;

namespace AutoCollect.LimitedJobs;

internal enum NextJob { Wait, StartBlue, End }

// 只有正常到顶的连续练级可以交接。玩家手动停止、切职、试跑或重载都不会进入这里。
internal sealed class JobContinuation(ulong owner, long started, IFieldGame? manage = null) {
    private readonly BirdCare _bird = new();
    private long _requested;
    public bool Completed { get; private set; }
    public string Message { get; private set; } = "驯兽师已满级，等待切换青魔法师";
    internal static bool ShouldSwitch(uint job, bool capped, bool trial, bool enabled) =>
        job == LimitedPlan.Bst && capped && !trial && enabled;

    public NextJob Advance(FieldState f, Func<string?> equip) {
        NextJob End(string message) { Message = message; return NextJob.End; }
        if (owner != f.Character || f.Job is not (LimitedPlan.Bst or LimitedPlan.Blu) || f.Dead || f.Hp <= 0 ||
            f.Bound || f.WaitingDuty || f.Flying || f.Diving) return End("条件已变化，取消职业接续");
        if (f.Now - started > 45000) return End("未能切换青魔法师，已停止");
        if (f.Combat || f.Casting || f.Busy || f.Mounted && manage == null) return NextJob.Wait;
        if (_requested == 0) {
            if (f.Job != LimitedPlan.Bst || f.Level < LimitedPlan.Cap(f.Job)) return End("已手动切职，取消接续");
            if (manage != null && (f.Mounted || f.Companion || _bird.Recalling)) {
                var recall = _bird.Withdraw(f, manage);
                if (recall == Recall.Waiting) {
                    Message = f.Mounted ? "切青魔前下坐骑" : "切青魔前收回陆行鸟";
                    return NextJob.Wait;
                }
                if (recall == Recall.Failed) {
                    if (f.Mounted) return End("无法下坐骑，未更换套装");
                    // 不丢失后续队列。青魔路线另有独立的收回确认，绝不会带搭档引怪。
                    manage.Note("收回指令未确认，接续青魔后进入黑风海前将再次检查");
                }
            } else if (f.Companion) return End("请收回战斗陆行鸟，再手动开始青魔练级");
            if (equip() is { } error) return End(error);
            _requested = f.Now;
            Message = "等待青魔法师套装生效";
        } else if (f.Now - _requested > 10000) return End("青魔套装未生效，请检查武器与职业水晶");
        else if (f.Job == LimitedPlan.Blu && f.Now - _requested >= 1800 && f.Level > 0) {
            if (f.Level >= LimitedPlan.Cap(f.Job)) {
                Completed = true;
                return End("青魔法师已满级");
            }
            return NextJob.StartBlue;
        }
        return NextJob.Wait;
    }
}
