using KeyboundAuto.Automation;
var tests = new (string Name, Func<bool> Test)[]
{
    ("Explicit KTG participation prompt can be matched", () => AutoDutyPolicy.IsParticipationPrompt("要申请参加魔光键影吗？", false, false)),
    ("Unrelated participation is rejected despite a recent KTG request", () => !AutoDutyPolicy.IsParticipationPrompt("参加另一个活动吗？", true, false)),
    ("Generic participation needs the recent KTG parent's identity", () => AutoDutyPolicy.IsParticipationPrompt("申请参加吗？", true, true)),
    ("A stale parent identity cannot authorize a generic prompt", () => !AutoDutyPolicy.IsParticipationPrompt("申请参加吗？", false, true)),
    ("KTG exit and other yes/no prompts are not mistaken for participation", () => !AutoDutyPolicy.IsParticipationPrompt("退出魔光键影吗？", true, true)),
    ("An unrelated activity title cannot identify a KTG participation prompt", () => !AutoDutyPolicy.IsDutyTitle("另一个副本")),
    ("Cancel abandon and exit participation prompts cannot click Yes", () =>
        new[] { "取消参加魔光键影吗？", "放弃参加魔光键影吗？", "退出当前队伍并参加魔光键影吗？" }
            .All(prompt => !AutoDutyPolicy.IsParticipationPrompt(prompt, true, true))),
    ("A matching recent parent cannot authorize a reverse generic prompt", () =>
        !AutoDutyPolicy.IsParticipationPrompt("取消参加吗？", true, true)),
    ("The same open application window retries at seven seconds without permanent marking", () =>
    {
        var schedule = new AutoDutyApplicationSchedule(); var t = DateTimeOffset.UnixEpoch;
        if (!schedule.CanSend(123, 4, "申请参加", t)) return false;
        schedule.MarkSent(123, 4, "申请参加", t);
        return !schedule.CanSend(123, 4, "申请参加", t.AddMilliseconds(6999))
            && schedule.CanSend(123, 4, "申请参加", t.AddSeconds(7));
    }),
    ("A retry starts a new seven-second throttle instead of sending every update", () =>
    {
        var schedule = new AutoDutyApplicationSchedule(); var t = DateTimeOffset.UnixEpoch;
        schedule.MarkSent(123, 4, "申请参加", t);
        if (!schedule.CanSend(123, 4, "申请参加", t.AddSeconds(7))) return false;
        schedule.MarkSent(123, 4, "申请参加", t.AddSeconds(7));
        return !schedule.CanSend(123, 4, "申请参加", t.AddMilliseconds(7200))
            && schedule.CanSend(123, 4, "申请参加", t.AddSeconds(14));
    }),
    ("New window identity and explicit stop clear the old application schedule", () =>
    {
        var schedule = new AutoDutyApplicationSchedule(); var t = DateTimeOffset.UnixEpoch;
        schedule.MarkSent(123, 4, "申请参加", t);
        if (!schedule.CanSend(124, 4, "申请参加", t.AddMilliseconds(1))) return false;
        if (!schedule.CanSend(123, 5, "申请参加", t.AddMilliseconds(1))) return false;
        schedule.Clear(); return schedule.CanSend(123, 4, "申请参加", t.AddMilliseconds(1));
    }),
};
var failed = 0;
foreach (var (name,test) in tests)
{
    try { if (!test()) throw new Exception("Assertion failed."); Console.WriteLine("PASS " + name); }
    catch(Exception e) { failed++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
}
Console.WriteLine($"Auto-duty prompt/schedule tests: {tests.Length-failed}/{tests.Length} passed. Pure policy only; no game UI, callbacks, targeting or keyboard actions executed.");
return failed == 0 ? 0 : 1;
