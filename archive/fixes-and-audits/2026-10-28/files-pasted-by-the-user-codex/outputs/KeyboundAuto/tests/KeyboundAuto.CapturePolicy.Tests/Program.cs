using KeyboundAuto.Detection;

var tests = new (string Name, Action Test)[]
{
    ("Critical names are exact and case sensitive", () =>
    {
        Assert(new[] {"KTGInput","KTGEWord","KTGResult"}.All(EventCapturePolicy.IsCritical));
        Assert(new[] {"KTGInputExtra","ktginput","KTGHudLog","KTGHudGaugeHp","_KTGResult"}.All(s => !EventCapturePolicy.IsCritical(s)));
    }),
    ("10000 HUD attempts cannot spend any critical attempt or time budget", () =>
    {
        var p = new EventCapturePolicy(); p.BeginFrame();
        for (var i=0;i<10000;i++)
        {
            var addon = i%2==0 ? "KTGHudLog" : "KTGHudGaugeHp";
            if (p.ShouldCapture(addon,T())) p.CompleteCapture(addon,12);
        }
        var before=p.Summary; Assert(before.BackgroundAccepted==1 && before.FrameCriticalAttempts==0 && before.FrameCriticalMilliseconds==0);
        for(var i=0;i<8;i++) Assert(p.ShouldCapture(i%2==0 ? "KTGInput" : "KTGEWord",T()));
        Assert(!p.ShouldCapture("KTGResult",T())); Assert(p.Summary.CriticalAccepted==8);
    }),
    ("Critical attempt cap is shared by the three critical addons", () =>
    {
        var p=new EventCapturePolicy();p.BeginFrame();
        for(var i=0;i<8;i++) Assert(p.ShouldCapture(new[]{"KTGInput","KTGEWord","KTGResult"}[i%3],T()));
        Assert(!p.ShouldCapture("KTGInput",T()) && p.Summary.CriticalBudgetRejected==1);
    }),
    ("Critical elapsed budget blocks further critical attempts", () =>
    {
        var p=new EventCapturePolicy();p.BeginFrame(); Assert(p.ShouldCapture("KTGInput",T()));p.CompleteCapture("KTGInput",2);
        Assert(!p.ShouldCapture("KTGEWord",T()) && p.Summary.FrameCriticalAttempts==1);
        Assert(p.ShouldCapture("KTGHudLog",T()));
    }),
    ("Background count cap permits only one addon attempt per frame", () =>
    {
        var p=new EventCapturePolicy();p.BeginFrame(); Assert(p.ShouldCapture("KTGHudLog",T()));
        Assert(!p.ShouldCapture("KTGHudGaugeHp",T())); Assert(p.Summary.BackgroundBudgetRejected==1);
    }),
    ("Background elapsed time is isolated from critical elapsed time", () =>
    {
        var p=new EventCapturePolicy();p.BeginFrame();p.CompleteCapture("KTGHudLog",0.5);
        Assert(!p.ShouldCapture("KTGHudGaugeHp",T()));Assert(p.ShouldCapture("KTGInput",T()));
        Assert(p.Summary.FrameBackgroundMilliseconds==0.5 && p.Summary.FrameCriticalMilliseconds==0);
    }),
    ("Per-addon background throttling survives frame reset", () =>
    {
        var p=new EventCapturePolicy();p.BeginFrame();Assert(p.ShouldCapture("KTGHudLog",T()));p.BeginFrame();
        Assert(!p.ShouldCapture("KTGHudLog",T(999))); Assert(p.ShouldCapture("KTGHudGaugeHp",T(999)));
        p.BeginFrame();Assert(p.ShouldCapture("KTGHudLog",T(1000))); Assert(p.Summary.BackgroundThrottled==1);
    }),
    ("BeginFrame clears frame counters while cumulative counters remain", () =>
    {
        var p=new EventCapturePolicy();p.BeginFrame();Assert(p.ShouldCapture("KTGInput",T()));p.CompleteCapture("KTGInput",3);
        Assert(p.Summary.FrameCriticalMilliseconds==3);p.BeginFrame();
        Assert(p.Summary.FrameCriticalMilliseconds==0 && p.Summary.FrameCriticalAttempts==0 && p.Summary.CriticalAccepted==1 && p.Summary.Frames==2);
        Assert(p.ShouldCapture("KTGEWord",T()));
    }),
    ("Actual duration overruns remain visible in the summary", () =>
    {
        var p=new EventCapturePolicy();p.CompleteCapture("KTGEWord",17.25);
        Assert(p.Summary.FrameCriticalMilliseconds==17.25 && !p.ShouldCapture("KTGInput",T()));
    }),
    ("Invalid critical durations fail closed without blocking background", () =>
    {
        foreach(var invalid in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity,-1})
        {
            var p=new EventCapturePolicy();p.BeginFrame();p.CompleteCapture("KTGInput",invalid);
            Assert(p.Summary.InvalidDurations==1 && !p.ShouldCapture("KTGEWord",T()) && p.ShouldCapture("KTGHudLog",T()));
        }
    }),
    ("Invalid background durations fail closed without blocking critical", () =>
    {
        var p=new EventCapturePolicy();p.BeginFrame();p.CompleteCapture("KTGHudLog",double.NaN);
        Assert(!p.ShouldCapture("KTGHudGaugeHp",T()) && p.ShouldCapture("KTGInput",T()));
    }),
    ("Zero elapsed time is valid and does not add time", () =>
    {
        var p=new EventCapturePolicy();p.CompleteCapture("KTGInput",0);
        Assert(p.ShouldCapture("KTGEWord",T()) && p.Summary.InvalidDurations==0 && p.Summary.FrameCriticalMilliseconds==0);
    }),
    ("Critical one-value submission candidates are never merged", () =>
    {
        var p=new EventCapturePolicy();for(var i=0;i<100;i++) Assert(p.ShouldRetain("KTGInput","PostRefresh",1,"Int:7","Int:7",T(i)));
        Assert(p.Summary.Retained==100 && p.Summary.SuppressedDuplicates==0 && p.Summary.RetentionCacheCount==0);
    }),
    ("Critical zero and two-value refresh events are never merged", () =>
    {
        var p=new EventCapturePolicy();foreach(var count in new[]{0,2})for(var i=0;i<10;i++)Assert(p.ShouldRetain("KTGEWord","PostRefresh",count,"raw","raw",T()));
        Assert(p.Summary.SuppressedDuplicates==0);
    }),
    ("Critical receive-event metadata is never merged even with many values", () =>
    {
        var p=new EventCapturePolicy();for(var i=0;i<10;i++)Assert(p.ShouldRetain("KTGEWord","PostReceiveEvent",5,"raw","raw",T()));
        Assert(p.Summary.SuppressedDuplicates==0 && p.Summary.RetentionCacheCount==0);
    }),
    ("Critical setup events are never merged", () =>
    {
        var p=new EventCapturePolicy();Assert(p.ShouldRetain("KTGResult","PostSetup",9,"raw","raw",T()));
        Assert(p.ShouldRetain("KTGResult","PostSetup",9,"raw","raw",T(1)));
    }),
    ("Critical rendering-like refreshes merge exact repeated content", () =>
    {
        var p=new EventCapturePolicy();Assert(p.ShouldRetain("KTGInput","PostRefresh",3,"Int:3","A",T()));
        Assert(!p.ShouldRetain("KTGInput","PostRefresh",3,"Int:3","A",T(1)));Assert(p.Summary.SuppressedDuplicates==1);
    }),
    ("Different signatures are immediately retained", () =>
    {
        var p=new EventCapturePolicy();Assert(p.ShouldRetain("KTGInput","PostRefresh",4,"Int:3","A",T()));
        Assert(p.ShouldRetain("KTGInput","PostRefresh",4,"Int:3","B",T(1)));
        Assert(!p.ShouldRetain("KTGInput","PostRefresh",4,"Int:3","B",T(2)));
    }),
    ("Raw discriminator prevents alternating commands from evading deduplication", () =>
    {
        var p=new EventCapturePolicy();Assert(p.ShouldRetain("KTGInput","PostRefresh",4,"Int:3","render",T()));
        Assert(p.ShouldRetain("KTGInput","PostRefresh",5,"Int:6","status",T(1)));
        for(var i=2;i<100;i++)Assert(!p.ShouldRetain("KTGInput","PostRefresh",i%2==0?4:5,i%2==0?"Int:3":"Int:6",i%2==0?"render":"status",T(i)));
        Assert(p.Summary.RetentionCacheCount==2 && p.Summary.Retained==2);
    }),
    ("Background event types are eligible for exact-content deduplication", () =>
    {
        var p=new EventCapturePolicy();foreach(var ev in new[]{"PostRefresh","PostReceiveEvent","PostSetup","Other"})
        {Assert(p.ShouldRetain("KTGHudLog",ev,1,"Int:7","same",T()));Assert(!p.ShouldRetain("KTGHudLog",ev,1,"Int:7","same",T(1)));}
    }),
    ("Addon and event names remain separate retention keys", () =>
    {
        var p=new EventCapturePolicy();Assert(p.ShouldRetain("HudA","Refresh",4,"x","A",T()));
        Assert(p.ShouldRetain("HudB","Refresh",4,"x","A",T()));Assert(p.ShouldRetain("HudA","Receive",4,"x","A",T()));
        Assert(p.Summary.RetentionCacheCount==3);
    }),
    ("Heartbeat is measured from retained time, not repeated last-seen time", () =>
    {
        var p=new EventCapturePolicy();Assert(p.ShouldRetain("HudA","Refresh",4,"x","A",T()));
        for(var i=100;i<1000;i+=100)Assert(!p.ShouldRetain("HudA","Refresh",4,"x","A",T(i)));
        Assert(p.ShouldRetain("HudA","Refresh",4,"x","A",T(1000)));Assert(!p.ShouldRetain("HudA","Refresh",4,"x","A",T(1001)));
        Assert(p.ShouldRetain("HudA","Refresh",4,"x","A",T(2000)));
    }),
    ("Retention detects backwards clock relative to the last duplicate observation", () =>
    {
        var p=new EventCapturePolicy();Assert(p.ShouldRetain("HudA","Refresh",4,"x","A",T()));
        Assert(!p.ShouldRetain("HudA","Refresh",4,"x","A",T(500)));Assert(p.ShouldRetain("HudA","Refresh",4,"x","A",T(400)));
        Assert(p.Summary.ClockRegressions==1);
    }),
    ("Backwards background clock is visible and does not silently throttle", () =>
    {
        var p=new EventCapturePolicy();p.BeginFrame();Assert(p.ShouldCapture("HudA",T(500)));p.BeginFrame();
        Assert(p.ShouldCapture("HudA",T(400)));Assert(p.Summary.ClockRegressions==1 && p.Summary.BackgroundThrottled==0);
    }),
    ("Retention cache evicts its least-recently observed key and stays bounded", () =>
    {
        var p=new EventCapturePolicy();for(var i=0;i<128;i++)Assert(p.ShouldRetain($"Hud{i}","Refresh",4,"x","A",T()));
        Assert(!p.ShouldRetain("Hud0","Refresh",4,"x","A",T(1)));
        Assert(p.ShouldRetain("NewHud","Refresh",4,"x","A",T(2)));
        Assert(p.Summary.RetentionCacheCount==128 && p.Summary.RetentionCacheEvictions==1);
        Assert(!p.ShouldRetain("Hud0","Refresh",4,"x","A",T(3)));
        Assert(p.ShouldRetain("Hud1","Refresh",4,"x","A",T(3)));
    }),
    ("Background attempt cache stays bounded with eviction counters", () =>
    {
        var p=new EventCapturePolicy();for(var i=0;i<1000;i++){p.BeginFrame();Assert(p.ShouldCapture($"Hud{i}",T(i*1000)));}
        Assert(p.Summary.BackgroundCacheCount==128 && p.Summary.BackgroundCacheEvictions==872);
    }),
    ("Evicted background names cannot evade the one-second throttle", () =>
    {
        var p=new EventCapturePolicy();for(var i=0;i<=128;i++){p.BeginFrame();Assert(p.ShouldCapture($"Hud{i}",T(i)));}
        Assert(p.Summary.BackgroundCacheEvictions==1);p.BeginFrame();
        Assert(!p.ShouldCapture("Hud0",T(129)));Assert(!p.ShouldCapture("UnknownHud",T(129)));
        Assert(p.ShouldCapture("KTGInput",T(129)));p.BeginFrame();Assert(p.ShouldCapture("Hud0",T(1000)));
    }),
    ("Backwards clocks do not silently drop an unknown evicted background name", () =>
    {
        var p=new EventCapturePolicy();for(var i=0;i<=128;i++){p.BeginFrame();Assert(p.ShouldCapture($"Hud{i}",T(i)));}
        p.BeginFrame();Assert(p.ShouldCapture("Hud0",T(-1)));Assert(p.Summary.ClockRegressions==1);
    }),
    ("Summary is a detached read-only value", () =>
    {
        var p=new EventCapturePolicy();var before=p.Summary;p.BeginFrame();Assert(p.ShouldCapture("KTGInput",T()));
        Assert(before.Frames==0 && before.CriticalAccepted==0 && p.Summary.CriticalAccepted==1);
        var changed=before with { CriticalAccepted=999 };Assert(changed.CriticalAccepted==999 && p.Summary.CriticalAccepted==1);
    }),
};
var failed=0;
foreach(var (name,test) in tests)
{
    try{test();Console.WriteLine($"PASS {name}");}
    catch(Exception e){failed++;Console.Error.WriteLine($"FAIL {name}: {e.Message}");}
}
Console.WriteLine($"Capture policy tests: {tests.Length-failed}/{tests.Length} passed. Managed policy only; no native/game access.");
return failed==0?0:1;
static void Assert(bool condition){if(!condition)throw new InvalidOperationException("Assertion failed.");}
static DateTimeOffset T(int milliseconds=0)=>DateTimeOffset.UnixEpoch.AddDays(1).AddMilliseconds(milliseconds);
