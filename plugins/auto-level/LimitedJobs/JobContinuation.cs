using System;

namespace AutoLevel.LimitedJobs;

internal enum NextJob { Wait, StartBlue, End }

// 只有正常到顶的连续练级可以交接。玩家手动停止、切职、试跑或重载都不会进入这里。
internal sealed class JobContinuation(ulong owner, long started, IFieldGame? manage = null,
    bool returnHome = false, bool recallBird = true) {
    private readonly BirdCare _bird = new();
    private long _requested, _downSince, _sent, _readyFrom = started;
    private int _attempts;
    // 重试间隔内也可能收到上一次换装的成功回读。
    public bool Requested => _attempts != 0;
    public bool Completed { get; private set; }
    public string Message { get; private set; } = "驯兽师已满级，等待切换青魔法师";
    internal static bool ShouldSwitch(uint job, bool capped, bool trial, bool enabled) =>
        job == LimitedPlan.Bst && capped && !trial && enabled;

    public NextJob Advance(FieldState f, Func<string?> equip) {
        NextJob End(string message) { Message = message; return NextJob.End; }
        if (owner != f.Character || f.Job is not (LimitedPlan.Bst or LimitedPlan.Blu) ||
            f.Bound || f.WaitingDuty || f.Job == LimitedPlan.Blu && !Requested)
            return End("角色、职业或排本状态已变化，取消接续");
        // 换装可能被打断，职业、返回点、背包和等级分别在不同帧更新。
        // 即使穿上了青魔套装，开始下一段之前仍由接续流程负责返回。
        if (f.Dead || f.Hp <= 0) {
            if (!returnHome || manage == null) return End("切职时倒地，未开启自动返回");
            if (_downSince == 0) {
                _downSince = f.Now;
                manage.Note("满级接续时倒地，先返回再确认套装");
            }
            Message = "切职中倒地，等待返回点";
            if (f.Dead && f.Hp <= 0 && f.Now - _downSince >= 1600 && (_sent == 0 || f.Now - _sent >= 30000)) {
                switch (manage.ReturnHome()) {
                    case ReturnRequest.Sent: _sent = f.Now; manage.Note("满级接续 · 已确认返回点"); break;
                    case ReturnRequest.RaiseOffered: Message = "有复活邀请，等待处理"; break;
                    case ReturnRequest.OtherDialog: Message = "等待返回点，已跳过其他确认"; break;
                }
            }
            return NextJob.Wait;
        }
        if (_downSince != 0) {
            if (f.Hp < .72f || f.Busy || f.Casting || f.Combat) { Message = "复活后等待体力恢复"; return NextJob.Wait; }
            _downSince = _sent = 0;
            _readyFrom = f.Now;
            if (Requested && f.Job == LimitedPlan.Bst) _requested = f.Now;
        }
        if (f.Combat || f.Casting || f.Busy || f.Flying || f.Diving || f.Mounted && manage == null) {
            _readyFrom = f.Now;
            Message = "等待脱战和角色空闲后接续青魔";
            return NextJob.Wait;
        }
        if (Requested && f.Job == LimitedPlan.Blu) {
            if (f.Now - _requested < 1800 || f.Level <= 0 || f.BlueEquipmentPending) {
                Message = "核对青魔法师主手与职业水晶";
                return NextJob.Wait;
            }
            if (f.Level >= LimitedPlan.Cap(f.Job)) {
                Completed = true;
                return End("青魔法师已满级");
            }
            return NextJob.StartBlue;
        }
        if (f.Now - _readyFrom > 45000 && !Requested && manage == null)
            return End("未能切换青魔法师，请检查套装");
        if (_requested == 0) {
            if (f.Job != LimitedPlan.Bst || f.Level < LimitedPlan.Cap(f.Job)) return End("已手动切职，取消接续");
            if (recallBird && manage != null && (f.Mounted || f.Companion || _bird.Recalling)) {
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
            ++_attempts;
            Message = "等待青魔法师套装生效";
        } else if (f.Now - _requested > 10000) {
            // 未换成青魔才允许重试。已换职但背包回读慢时不能再发一次换装。
            if (manage == null || _attempts >= 3) return End("青魔套装未生效，请检查武器与职业水晶");
            _requested = 0;
            _readyFrom = f.Now;
            Message = "仍为驯兽师，重新核对青魔套装";
            manage.Note(Message);
        }
        return NextJob.Wait;
    }
}
