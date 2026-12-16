using KeyboundAuto.Diagnostics;

// All records in this harness are synthetic. No native APIs, game state or keyboard input.
var tests = new (string Name, Action Test)[]
{
    ("capacity partition sums to exactly 600", () =>
    { Equal(600, Enum.GetValues<JournalLane>().Sum(CaptureJournal.CapacityFor)); Equal(600, CaptureJournal.TotalCapacity); }),
    ("fresh journal exposes zero counts and drops", () =>
    { var j = new CaptureJournal(); Equal(0, j.Total); Equal(0, j.Snapshot().Length); Check(j.Counts.Values.All(x => x == 0)); Check(j.DroppedByLane.Values.All(x => x == 0)); }),
    ("ten thousand noisy HUD records cannot evict Word Input or critical events", () =>
    {
        var j = new CaptureJournal();
        j.Add(Record("synthetic-word"), JournalLane.CriticalSnapshots);
        j.Add(Record("synthetic-input"), JournalLane.CriticalSnapshots);
        j.Add(Record("synthetic-submit-event"), JournalLane.CriticalEvents);
        j.Add(Record("baseline"), JournalLane.Control);
        for (var i = 0; i < 10000; ++i) j.Add(Record($"hud-{i}"), JournalLane.General);
        var result = j.Snapshot();
        Check(result.Any(x => x.Kind == "synthetic-word")); Check(result.Any(x => x.Kind == "synthetic-input"));
        Check(result.Any(x => x.Kind == "synthetic-submit-event")); Check(result.Any(x => x.Kind == "baseline"));
        Equal(84, j.Total); Equal(80, j.Counts[JournalLane.General]); Equal(9920L, j.DroppedByLane[JournalLane.General]);
        Equal(0L, j.DroppedByLane[JournalLane.CriticalSnapshots]); Equal(0L, j.DroppedByLane[JournalLane.CriticalEvents]);
    }),
    ("each saturated lane respects its own fixed capacity", () =>
    {
        var j = new CaptureJournal();
        foreach (var lane in Enum.GetValues<JournalLane>())
            for (var i = 0; i < 1000; ++i) j.Add(Record($"{lane}-{i}"), lane);
        Equal(600, j.Total);
        foreach (var lane in Enum.GetValues<JournalLane>())
        {
            Equal(CaptureJournal.CapacityFor(lane), j.Counts[lane]);
            Equal((long)(1000 - CaptureJournal.CapacityFor(lane)), j.DroppedByLane[lane]);
        }
    }),
    ("lane FIFO evicts only its oldest entry", () =>
    {
        var j = new CaptureJournal();
        for (var i = 0; i < 81; ++i) j.Add(Record($"general-{i}"), JournalLane.General);
        var result = j.Snapshot(); Equal("general-1", result[0].Kind); Equal("general-80", result[^1].Kind);
    }),
    ("timestamp ordering wins over lane and insertion order", () =>
    {
        var j = new CaptureJournal(); j.Add(Record("late", 30), JournalLane.Control);
        j.Add(Record("early", 10), JournalLane.CriticalEvents); j.Add(Record("middle", 20), JournalLane.General);
        Equal("early,middle,late", string.Join(',', j.Snapshot().Select(r => r.Kind)));
    }),
    ("equal timestamps retain original insertion order across lanes", () =>
    {
        var j = new CaptureJournal();
        j.Add(Record("a"), JournalLane.General); j.Add(Record("b"), JournalLane.Control);
        j.Add(Record("c"), JournalLane.CriticalEvents); j.Add(Record("d"), JournalLane.CriticalSnapshots);
        Equal("a,b,c,d", string.Join(',', j.Snapshot().Select(r => r.Kind)));
    }),
    ("duplicate event records remain separate observations", () =>
    {
        var j = new CaptureJournal(); var r = Record("same-event");
        j.Add(r, JournalLane.CriticalEvents); j.Add(r, JournalLane.CriticalEvents);
        Equal(2, j.Snapshot().Length); Equal(0L, j.DroppedByLane[JournalLane.CriticalEvents]);
    }),
    ("snapshot array is detached from internal queues", () =>
    {
        var j = new CaptureJournal(); j.Add(Record("retained"), JournalLane.Control);
        var a = j.Snapshot(); a[0] = Record("tampered");
        Equal("retained", j.Snapshot()[0].Kind); j.Add(Record("later"), JournalLane.Control); Equal(1, a.Length);
    }),
    ("count snapshots stay detached after later writes", () =>
    {
        var j = new CaptureJournal(); var counts = j.Counts;
        j.Add(Record("new"), JournalLane.General); Equal(0, counts[JournalLane.General]); Equal(1, j.Counts[JournalLane.General]);
    }),
    ("drop snapshots stay detached after later evictions", () =>
    {
        var j = new CaptureJournal(); var drops = j.DroppedByLane;
        for (var i = 0; i < 81; ++i) j.Add(Record("general"), JournalLane.General);
        Equal(0L, drops[JournalLane.General]); Equal(1L, j.DroppedByLane[JournalLane.General]);
    }),
    ("control baseline survives general saturation and has explicit bounded retention", () =>
    {
        var j = new CaptureJournal(); j.Add(Record("baseline"), JournalLane.Control);
        for (var i = 0; i < 1000; ++i) j.Add(Record("hud"), JournalLane.General);
        Check(j.Snapshot().Any(r => r.Kind == "baseline"));
        for (var i = 0; i < 40; ++i) j.Add(Record($"control-{i}"), JournalLane.Control);
        Check(!j.Snapshot().Any(r => r.Kind == "baseline")); Equal(1L, j.DroppedByLane[JournalLane.Control]);
    }),
    ("invalid lanes are rejected without changing retention", () =>
    {
        var j = new CaptureJournal(); var threw = false;
        try { j.Add(Record("bad"), (JournalLane)100); } catch (ArgumentOutOfRangeException) { threw = true; }
        Check(threw); Equal(0, j.Total); Check(j.DroppedByLane.Values.All(v => v == 0));
    }),
    ("concurrent lane writers preserve bounds and exact drop counts", () =>
    {
        var j = new CaptureJournal();
        Parallel.ForEach(Enum.GetValues<JournalLane>(), lane =>
        {
            for (var i = 0; i < 2000; ++i)
            {
                j.Add(Record($"{lane}-{i}", i % 20), lane);
                if (i % 100 == 0) Check(j.Snapshot().Length <= 600);
            }
        });
        Equal(600, j.Total); Equal(600, j.Snapshot().Length);
        foreach (var lane in Enum.GetValues<JournalLane>())
        { Equal(CaptureJournal.CapacityFor(lane), j.Counts[lane]); Equal((long)(2000 - CaptureJournal.CapacityFor(lane)), j.DroppedByLane[lane]); }
        var result = j.Snapshot(); Check(result.Zip(result.Skip(1)).All(pair => pair.First.Time <= pair.Second.Time));
    }),
    ("automatic whitelist preserves faults and rejects arbitrary UI or chat controls", () =>
    {
        foreach (var kind in new[] { "probe-error", "framework-error", "input-cleanup-error", "auto-save-error", "auto-snapshot-error", "key-read-error" })
        { Check(AutomaticReportFilter.AllowsControlKind(kind)); Check(AutomaticReportFilter.IsFaultKind(kind)); }
        foreach (var kind in new[] { "baseline", "chat", "ui-change", "unknown-control" }) Check(!AutomaticReportFilter.AllowsControlKind(kind));
    }),
    ("write ticket stays pending until worker completion and is published once", () =>
    {
        var ticket = new ReportWriteTicket(); Check(ticket.Result is null);
        Check(ticket.Complete(new(false, "synthetic I/O failure", DateTimeOffset.UnixEpoch)));
        Check(!ticket.Complete(new(true, "must not overwrite", DateTimeOffset.UnixEpoch)));
        Check(ticket.Result is { Success: false });
    }),
    ("no game and no fault do not schedule an automatic report", () =>
    { var s = new AutomaticReportState(); s.Observe(true, false, 0, DateTimeOffset.UnixEpoch); Check(!s.ShouldStart(DateTimeOffset.UnixEpoch)); }),
    ("an active periodic report stays in flight until actual completion", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, true, 0, now);
        Check(s.ShouldStart(now)); var ticket = new ReportWriteTicket(); s.Track(ticket); s.Observe(true, true, 0, now.AddSeconds(1));
        Check(s.InFlight); Check(!s.ShouldStart(now.AddSeconds(100))); Check(s.LastResult is null);
    }),
    ("final request clears only after its worker succeeds", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, true, 0, now); s.Observe(true, false, 0, now);
        Check(s.PendingFinalSave); var t = new ReportWriteTicket(); s.Track(t); s.Observe(true, false, 0, now.AddSeconds(1)); Check(s.PendingFinalSave);
        t.Complete(new(true, "synthetic saved", now.AddSeconds(2))); s.Observe(true, false, 0, now.AddSeconds(2));
        Check(!s.PendingFinalSave); Check(!s.InFlight); Check(!s.ShouldStart(now.AddSeconds(100)));
    }),
    ("failed final write remains pending and retries only after fifteen seconds", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, true, 0, now); s.Observe(true, false, 0, now);
        var t = new ReportWriteTicket(); s.Track(t); t.Complete(new(false, "synthetic disk failure", now)); s.Observe(true, false, 0, now);
        Check(s.PendingFinalSave); for (var second = 0; second < 15; ++second) Check(!s.ShouldStart(now.AddSeconds(second)));
        Check(s.ShouldStart(now.AddSeconds(15)));
    }),
    ("periodic job completing after game end cannot clear the newer final request", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, true, 0, now); var periodic = new ReportWriteTicket(); s.Track(periodic);
        s.Observe(true, false, 0, now.AddSeconds(1)); Check(s.PendingFinalSave);
        periodic.Complete(new(true, "periodic snapshot", now.AddSeconds(2))); s.Observe(true, false, 0, now.AddSeconds(2));
        Check(s.PendingFinalSave); Check(s.ShouldStart(now.AddSeconds(2)));
    }),
    ("new fault arriving during a final job requires another saved report", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, false, 1, now); var t = new ReportWriteTicket(); s.Track(t);
        s.Observe(true, false, 2, now.AddSeconds(1)); t.Complete(new(true, "older final", now.AddSeconds(2))); s.Observe(true, false, 2, now.AddSeconds(2));
        Check(s.PendingFinalSave); Check(!s.ShouldStart(now.AddSeconds(2))); Check(s.ShouldStart(now.AddSeconds(17)));
    }),
    ("probe failure before any visible Addon still schedules a final fault report", () =>
    { var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, false, 1, now); Check(s.PendingFinalSave); Check(s.ShouldStart(now)); }),
    ("busy worker uses quarter second backoff instead of every frame", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, false, 1, now); s.DeferBusy(now);
        Check(!s.ShouldStart(now.AddMilliseconds(16))); Check(!s.ShouldStart(now.AddMilliseconds(249))); Check(s.ShouldStart(now.AddMilliseconds(250)));
    }),
    ("snapshot preparation failure waits fifteen seconds without losing final obligation", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, false, 1, now); s.DeferFailure(now);
        s.Observe(true, false, 2, now.AddMilliseconds(16)); Check(s.PendingFinalSave); Check(!s.ShouldStart(now.AddSeconds(14))); Check(s.ShouldStart(now.AddSeconds(15)));
    }),
    ("write failure fault revision cannot bypass failure backoff", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, false, 1, now); var t = new ReportWriteTicket(); s.Track(t);
        t.Complete(new(false, "failed write", now)); s.Observe(true, false, 2, now); Check(!s.ShouldStart(now)); Check(s.ShouldStart(now.AddSeconds(15)));
    }),
    ("disabling automatic diagnostics cancels unscheduled final saves", () =>
    { var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, false, 1, now); s.Observe(false, false, 1, now); Check(!s.PendingFinalSave); Check(!s.ShouldStart(now.AddDays(1))); }),
    ("already saved fault revision does not generate endless inactive reports", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, false, 1, now); var t = new ReportWriteTicket(); s.Track(t);
        t.Complete(new(true, "saved", now)); s.Observe(true, false, 1, now); s.Observe(true, false, 1, now.AddSeconds(20));
        Check(!s.PendingFinalSave); Check(!s.ShouldStart(now.AddSeconds(20))); s.Observe(true, false, 2, now.AddSeconds(20)); Check(s.ShouldStart(now.AddSeconds(20)));
    }),
    ("successful periodic reports keep the normal fifteen second interval", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, true, 0, now); var t = new ReportWriteTicket(); s.Track(t);
        t.Complete(new(true, "saved", now)); s.Observe(true, true, 0, now); Check(!s.ShouldStart(now.AddSeconds(14))); Check(s.ShouldStart(now.AddSeconds(15)));
    }),
    ("repeated per frame faults cannot turn successful final reports into a write storm", () =>
    {
        var now = DateTimeOffset.UnixEpoch; var s = new AutomaticReportState(); s.Observe(true, true, 0, now); s.Observe(true, false, 1, now);
        var t = new ReportWriteTicket(); s.Track(t); s.Observe(true, false, 2, now.AddMilliseconds(16));
        t.Complete(new(true, "final snapshot", now.AddMilliseconds(32))); s.Observe(true, false, 3, now.AddMilliseconds(32));
        for (var frame = 3; frame < 900; ++frame)
        { var time = now.AddMilliseconds(frame * 16); s.Observe(true, false, frame + 1, time); Check(!s.ShouldStart(time)); }
        Check(s.PendingFinalSave); Check(s.ShouldStart(now.AddSeconds(16)));
    }),
};
var failed = 0;
foreach (var (name, test) in tests)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { failed++; Console.Error.WriteLine($"FAIL {name}: {e.Message}"); }
}
Console.WriteLine($"Offline capture journal tests: {tests.Length - failed}/{tests.Length} passed. No game or input API was used.");
return failed == 0 ? 0 : 1;

static DebugRecord Record(string kind, int milliseconds = 0) => new(DateTimeOffset.UnixEpoch.AddMilliseconds(milliseconds), kind, "synthetic managed data");
static void Check(bool value) { if (!value) throw new InvalidOperationException("Assertion was false."); }
static void Equal<T>(T expected, T actual) where T : notnull
{ if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected {expected}; actual {actual}."); }
