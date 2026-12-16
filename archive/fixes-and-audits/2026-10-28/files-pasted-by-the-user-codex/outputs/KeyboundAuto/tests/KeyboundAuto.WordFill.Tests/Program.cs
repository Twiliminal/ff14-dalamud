using System.Collections.Immutable;
using KeyboundAuto.Automation;

var tests = new (string Name, Action Test)[]
{
    ("disabled by default sends no actions", () =>
    {
        var h = new Harness(); h.Tick(10000);
        Assert(h.Fake.Calls.Count == 0 && h.Controller.State == WordFillStage.Stopped);
    }),
    ("whole word protocol observes 800 150 100 300 timings and exact Unicode buffer", () =>
    {
        var h = new Harness("可琳，A😀!"); h.Start();
        h.Tick(800); Assert(h.Fake.Calls.Count == 0);
        h.Tick(801); Assert(h.Fake.Calls.SequenceEqual(["open"]));
        h.Tick(950); Assert(h.Fake.Calls.Count == 1);
        h.Tick(951); Assert(h.Fake.Calls.SequenceEqual(["open", "fill:可琳，A😀!"]));
        h.Tick(1050); Assert(h.Fake.Calls.Count == 2);
        h.Tick(1051); Assert(h.Fake.Calls.Last() == "submit:可琳，A😀!" && h.Controller.SubmissionAttempts == 1);
        Assert(h.Controller.Status.Contains("未判定"));
        h.Tick(1350); Assert(h.Controller.State == WordFillStage.Cooldown);
        h.Tick(1351); Assert(h.Controller.State == WordFillStage.Waiting);
        h.Tick(1600); Assert(h.Fake.Calls.Count == 3);
        h.Tick(1601); Assert(h.Fake.Calls.Last() == "open" && h.Fake.Calls.Count == 4);
    }),
    ("new activation sample required", () =>
    {
        var h = new Harness(); h.Controller.Enable(T(0)); h.Fake.Cancels = 0;
        h.Tick(100, observedAt:0); h.Tick(801, observedAt:0);
        Assert(h.Fake.Calls.Count == 0);
    }),
    ("pause and resume discard a partly opened word and restart interval", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Controller.Pause();
        h.Tick(951); Assert(h.Fake.Calls.Count == 1 && h.Fake.Cancels == 1);
        h.Controller.Resume(T(1000)); h.Fake.Word = "新词";
        h.Tick(1000); h.Tick(1001); h.Tick(1800); Assert(h.Fake.Calls.Count == 1);
        h.Tick(1801); h.Tick(1951); Assert(h.Fake.Calls.Last() == "fill:新词");
    }),
    ("stop during buffer wait prevents submit even after reenabling", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Tick(951); h.Controller.Stop(); h.Tick(1051);
        Assert(h.Fake.Calls.Count == 2 && !h.Controller.Enabled && h.Controller.CurrentWord is null);
        h.Controller.Enable(T(1100)); h.Tick(1101); h.Tick(1901);
        Assert(h.Fake.Calls.Last() == "open" && !h.Fake.Calls.Any(c => c.StartsWith("submit:")));
    }),
    ("active game focus loss cancels old word and automatically restarts with fresh barrier and interval", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Fake.GameFocus = false; h.Tick(802);
        Assert(h.Controller.IsFocusPaused && h.Controller.PauseReason==WordFillPauseReason.GameFocus
            && h.Fake.Cancels == 1 && h.Controller.CurrentWord is null);
        h.Tick(900); Assert(h.Controller.LastSnapshot?.ObservedAt==T(900) && h.Fake.Cancels==1 && h.Fake.Calls.Count==1);
        h.Fake.Word="恢复后的新词"; h.Fake.GameFocus = true; h.Tick(1000);
        Assert(h.Controller.State==WordFillStage.Waiting && !h.Controller.IsFocusPaused && h.Fake.Calls.Count==1);
        h.Tick(1001,observedAt:1000); Assert(h.Controller.NextActionAt is null);
        h.Tick(1002); h.Tick(1801); Assert(h.Fake.Calls.Count==1);
        h.Tick(1802); h.Tick(1952); h.Tick(2052);
        Assert(h.Fake.Calls.SequenceEqual(["open","open","fill:恢复后的新词","submit:恢复后的新词"]));
    }),
    ("manual pause overrides system focus recovery and never resumes itself", () =>
    {
        var h=new Harness();h.Start();h.Tick(801);h.Fake.GameFocus=false;h.Tick(802);h.Controller.Pause();
        h.Fake.GameFocus=true;h.Tick(1000);h.Tick(3000);
        Assert(h.Controller.State==WordFillStage.Paused && h.Controller.PauseReason==WordFillPauseReason.User
            && !h.Controller.IsFocusPaused && h.Controller.LastSnapshot?.ObservedAt==T(802) && h.Fake.Calls.Count==1);
    }),
    ("input control focus is required at fill", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Fake.InputFocus = false; h.Tick(951);
        Assert(h.Controller.State == WordFillStage.Paused && h.Controller.PauseReason==WordFillPauseReason.InputFocus && h.Fake.Calls.Count == 1);
        h.Fake.InputFocus=true;h.Fake.GameFocus=false;h.Tick(1000);h.Fake.GameFocus=true;h.Tick(2000);
        Assert(h.Controller.State==WordFillStage.Paused && !h.Controller.IsFocusPaused && h.Fake.Calls.Count==1);
    }),
    ("input control focus loss after fill cancels before submit delay", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Tick(951); h.Fake.InputFocus = false; h.Tick(952);
        Assert(h.Controller.State == WordFillStage.Paused && h.Fake.Cancels == 1 && h.Fake.Calls.Count == 2);
    }),
    ("replacement of same slot text cancels the old word", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Fake.Word = "替换"; h.Tick(900); h.Tick(951);
        Assert(h.Controller.State == WordFillStage.Waiting && h.Fake.Calls.Count == 1 && h.Fake.Cancels == 1);
        h.Tick(1751); h.Tick(1901); Assert(h.Fake.Calls.Last() == "fill:替换");
    }),
    ("same text in a new slot generation cancels pending old slot", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Fake.Slot = "generation2/root/2/20"; h.Tick(900);
        Assert(h.Controller.State == WordFillStage.Waiting && h.Fake.Calls.Count == 1 && h.Fake.Cancels == 1);
    }),
    ("raw mismatch prevents submit", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Tick(951); h.Fake.Raw = "错误"; h.Tick(1051);
        Assert(h.Controller.State == WordFillStage.Error && h.Controller.SubmissionAttempts == 0 && h.Fake.Calls.Count == 2);
    }),
    ("evaluated mismatch prevents submit", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Tick(951); h.Fake.Evaluated = "错误"; h.Tick(1051);
        Assert(h.Controller.State == WordFillStage.Error && h.Fake.Calls.Count == 2);
    }),
    ("unresolved edit or unreadable buffer prevents fill and submit", () =>
    {
        foreach (var unresolved in new[] {false, true})
        {
            var h = new Harness(); h.Start(); h.Tick(801);
            h.Fake.Readable = unresolved; h.Fake.Composition = unresolved; h.Tick(951);
            Assert(h.Controller.State == WordFillStage.Paused && h.Fake.Calls.Count == 1);
        }
        var filled = new Harness(); filled.Start(); filled.Tick(801); filled.Tick(951); filled.Fake.Composition = true;
        filled.Tick(1051); Assert(filled.Controller.State == WordFillStage.Error && filled.Fake.Calls.Count == 2);
    }),
    ("pre-fill snapshot cannot confirm a write", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Tick(951); h.Tick(1051, observedAt:951);
        Assert(h.Controller.State == WordFillStage.Error && h.Fake.Calls.Count == 2);
    }),
    ("stale and future timestamps pause before input", () =>
    {
        var stale = new Harness(); stale.Start(); stale.Tick(801, observedAt:1);
        var future = new Harness(); future.Start(); future.Tick(801, observedAt:802);
        foreach(var h in new[]{stale,future})
        {
            h.Fake.GameFocus=false;h.Tick(900);h.Fake.GameFocus=true;h.Tick(1000);
            Assert(h.Controller.State == WordFillStage.Paused && h.Controller.PauseReason==WordFillPauseReason.DataUnavailable
                && !h.Controller.IsFocusPaused && h.Fake.Calls.Count == 0);
        }
    }),
    ("temporary invalid capture before opening waits and restarts a full interval", () =>
    {
        var initial = new Harness(); initial.Fake.Valid=false; initial.Start(); initial.Tick(500);
        Assert(initial.Controller.Enabled && initial.Controller.State==WordFillStage.Waiting && initial.Fake.Calls.Count==0);
        initial.Fake.Valid=true; initial.Tick(501); initial.Tick(1300); Assert(initial.Fake.Calls.Count==0);
        initial.Tick(1301); Assert(initial.Fake.Calls.SequenceEqual(["open"]));

        var interrupted = new Harness(); interrupted.Start(); interrupted.Fake.Valid=false; interrupted.Tick(700);
        interrupted.Fake.Valid=true; interrupted.Tick(701); interrupted.Tick(801); Assert(interrupted.Fake.Calls.Count==0);
        interrupted.Tick(1501); Assert(interrupted.Fake.Calls.SequenceEqual(["open"]));
    }),
    ("invalid capture after open or fill still cancels and pauses the pending action", () =>
    {
        foreach(var afterFill in new[]{false,true})
        {
            var h=new Harness(); h.Start(); h.Tick(801); if(afterFill) h.Tick(951);
            var count=h.Fake.Calls.Count; h.Fake.Valid=false; h.Tick(afterFill?952:802);
            Assert(h.Controller.State==WordFillStage.Paused && h.Fake.Cancels==1 && h.Fake.Calls.Count==count);
            h.Fake.Valid=true; h.Fake.GameFocus=false;h.Tick(1500);h.Fake.GameFocus=true;h.Tick(2000);
            Assert(h.Controller.PauseReason==WordFillPauseReason.DataUnavailable && !h.Controller.IsFocusPaused && h.Fake.Calls.Count==count);
        }
    }),
    ("inactive game discards queue then waits a full interval", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Fake.Active = false; h.Tick(900);
        h.Fake.Active = true; h.Tick(901); h.Tick(1700); Assert(h.Fake.Calls.Count == 1);
        h.Tick(1701); Assert(h.Fake.Calls.Last() == "open" && h.Fake.Calls.Count == 2);
    }),
    ("enabled outside the minigame keeps waiting even when there are no target data", () =>
    {
        var h = new Harness(); h.Fake.Active=false; h.Fake.Valid=false; h.Start(); h.Tick(10000);
        Assert(h.Controller.Enabled && h.Controller.State==WordFillStage.Waiting && h.Fake.Calls.Count==0);
        h.Fake.Active=true; h.Fake.Valid=true; h.Tick(10001); h.Tick(10801);
        Assert(h.Fake.Calls.SequenceEqual(["open"]));
    }),
    ("queue transition without KTG and foreground focus waits then types after entering", () =>
    {
        var h=new Harness();h.Fake.Active=false;h.Fake.GameFocus=false;h.Fake.Valid=false;h.Start();h.Tick(6000);
        Assert(h.Controller.Enabled && h.Controller.State==WordFillStage.Waiting
            && h.Controller.PauseReason==WordFillPauseReason.None && h.Controller.LastSnapshot?.ObservedAt==T(6000));
        h.Fake.Active=true;h.Fake.GameFocus=true;h.Fake.Valid=true;h.Tick(10001);h.Tick(10800);Assert(h.Fake.Calls.Count==0);
        h.Tick(10801);h.Tick(10951);h.Tick(11051);Assert(h.Controller.SubmissionAttempts==1);
    }),
    ("data failure during system focus pause requires explicit recovery", () =>
    {
        var h=new Harness();h.Start();h.Tick(801);h.Fake.GameFocus=false;h.Tick(802);
        h.Fake.GameFocus=true;h.Fake.Valid=false;h.Tick(1000);
        Assert(h.Controller.PauseReason==WordFillPauseReason.DataUnavailable && !h.Controller.IsFocusPaused);
        h.Fake.Valid=true;h.Tick(3000);Assert(h.Controller.State==WordFillStage.Paused && h.Fake.Calls.Count==1);
    }),
    ("live capture may be timestamped after Tick enters without being treated as future", () =>
    {
        var fake=new FakeActions {Time=T(2)};
        var clockCalls=0;
        var controller=new WordFillController(fake,clock:()=>T(++clockCalls),random:()=>0.5);
        controller.Enable(T(0)); controller.Tick();
        Assert(controller.State==WordFillStage.Waiting && controller.Enabled && clockCalls==2);
    }),
    ("failed open fill or submit enters error and never retries itself", () =>
    {
        foreach(var failure in new[]{"open", "fill", "submit"})
        {
            var h = new Harness(); h.Start(); h.Fake.Failure = failure;
            h.Tick(801); h.Tick(951); h.Tick(1051); var count = h.Fake.Calls.Count; h.Tick(10000);
            Assert(h.Controller.State == WordFillStage.Error && h.Fake.Calls.Count == count && h.Controller.SubmissionAttempts == 0);
        }
    }),
    ("cancel exceptions are visible errors", () =>
    {
        var h = new Harness(); h.Start(); h.Fake.ThrowCancel = true; h.Controller.Stop();
        Assert(h.Controller.State == WordFillStage.Error && h.Controller.Status.Contains("取消输入失败") && !h.Controller.Enabled);
    }),
    ("configured interval fluctuation and clamps preserve expected timing", () =>
    {
        var h = new Harness(random:()=>1); h.Controller.Configure(1824,26); h.Start();
        h.Tick(2299); Assert(h.Fake.Calls.Count == 0); h.Tick(2300); Assert(h.Fake.Calls.Count == 1);
        h.Controller.Configure(-1,101); Assert(h.Controller.IntervalMilliseconds==200 && h.Controller.FluctuationPercent==100);
    }),
    ("missing or invalid candidates never open input", () =>
    {
        foreach(var word in new[]{"", " ", "bad\0text", "\ud800", new string('界',180)})
        {
            var h = new Harness(word); h.Start(); h.Tick(10000); Assert(h.Fake.Calls.Count == 0);
        }
    }),
    ("clear buffer after a submitted word is not counted as a second success", () =>
    {
        var h = new Harness(); h.Start(); h.Tick(801); h.Tick(951); h.Tick(1051);
        h.Fake.Raw=""; h.Fake.Evaluated=""; h.Tick(1351); h.Tick(1400);
        Assert(h.Controller.SubmissionAttempts==1 && h.Fake.Calls.Count==3 && !h.Controller.Status.Contains("成功"));
    }),
};
var failures = 0;
foreach(var (name,test) in tests)
{
    try { test(); Console.WriteLine("PASS " + name); }
    catch(Exception ex) { failures++; Console.Error.WriteLine("FAIL " + name + ": " + ex.Message); }
}
Console.WriteLine($"{tests.Length-failures}/{tests.Length} passed (offline actions only; no game input)");
return failures == 0 ? 0 : 1;

static DateTimeOffset T(int ms) => DateTimeOffset.UnixEpoch.AddMilliseconds(ms);
static void Assert(bool condition) { if(!condition) throw new Exception("Assertion failed"); }

sealed class Harness
{
    public readonly FakeActions Fake;
    public readonly WordFillController Controller;
    public Harness(string word="围剿",Func<double>? random=null)
    { Fake = new FakeActions {Word=word}; Controller=new WordFillController(Fake,random:random??(()=>0.5)); }
    public void Start() {Controller.Enable(DateTimeOffset.UnixEpoch); Fake.Cancels=0; Tick(1);}
    public void Tick(int ms,int? observedAt=null)
    { Fake.Time=DateTimeOffset.UnixEpoch.AddMilliseconds(observedAt??ms);Controller.Tick(DateTimeOffset.UnixEpoch.AddMilliseconds(ms)); }
}

sealed class FakeActions : IKeyboundGameActions
{
    public readonly List<string> Calls=[];
    public string Word="围剿",Slot="generation1/root/2/20",Raw="",Evaluated="",Failure="";
    public bool Active=true,GameFocus=true,InputFocus=true,Valid=true,Readable=true,Composition,ThrowCancel;
    public DateTimeOffset Time;
    public int Cancels;
    public KeyboundGameState ReadState()=>new(Time,Active,GameFocus,InputFocus,Valid,
        ImmutableArray.Create(new WordFillCandidate(Word,Slot)),Readable,Raw,Evaluated,Composition);
    public bool TryOpenInput(out string error) {Calls.Add("open");error=Failure;return Failure!="open";}
    public bool TryFillWord(string text,out string error)
    {Calls.Add("fill:"+text);Raw=text;Evaluated=text;error=Failure;return Failure!="fill";}
    public bool TrySubmit(string expectedText,out string error)
    {Calls.Add("submit:"+expectedText);error=Failure;return Failure!="submit";}
    public void Cancel() {Cancels++;if(ThrowCancel)throw new InvalidOperationException();}
}
