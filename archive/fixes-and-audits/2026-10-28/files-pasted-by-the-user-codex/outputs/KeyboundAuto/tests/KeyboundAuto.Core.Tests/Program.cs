using System.Text;
using KeyboundAuto.Core.Automation;
using KeyboundAuto.Core.Input;
using KeyboundAuto.Core.Reading;

// Dependency-free, deterministic offline regression harness. Exit code 1 means failure.
// These tests prove managed control flow, not FFXIV memory layouts or native input compatibility.
var tests = new (string Name, Action Test)[]
{
    ("default disabled sends nothing", () => { var f = new Fixture(); f.Tick(); Equal(AutomationState.IDLE, f.Machine.State); Equal(0, f.Downs); }),
    ("enable adopts without typing on the same frame", () => { var f = new Fixture(); f.Enable(); Equal(AutomationState.READY, f.Machine.State); Equal(0, f.Downs); }),
    ("untrusted initial data stays detecting", () => { var f = new Fixture(); f.Reader.Current = TargetSnapshot.Unavailable(f.Now, "No mapping"); f.Enable(); Equal(AutomationState.DETECTING, f.Machine.State); Equal(0, f.Downs); }),
    ("strict UTF-8 preserves case digits punctuation and spaces", () => { const string value = "aA 19!?,.😀中"; Check(TargetText.TryParseUtf8(Encoding.UTF8.GetBytes(value), out var parsed, out _)); Equal(value, parsed); }),
    ("invalid UTF-8 rejected", () => { Check(!TargetText.TryParseUtf8(new byte[] { 0xC3, 0x28 }, out _, out _)); }),
    ("invalid UTF-16 rejected", () => { Check(!TargetText.TryValidate("A\uD800", out _, out _)); }),
    ("raw game string payload rejected", () => { Check(!TargetText.TryValidate("a\u0002\u0013b", out _, out _)); }),
    ("control and replacement characters rejected", () => { Check(!TargetText.TryValidate("a\nb", out _, out _)); Check(!TargetText.TryValidate("a\uFFFDb", out _, out _)); }),
    ("empty and overlong target rejected", () => { Check(!TargetText.TryValidate("", out _, out _)); Check(!TargetText.TryValidate(new string('a', 4097), out _, out _)); }),
    ("literal punctuation is not stripped as markup", () => { Check(TargetText.TryValidate("<A>& B", out var parsed, out _)); Equal("<A>& B", parsed); }),
    ("remaining text uses Unicode scalars", () => { var s = Fixture.Make("A😀中?", 2, DateTimeOffset.UnixEpoch); Equal(4, s.CharacterCount); Equal("中?", s.Remaining); }),
    ("one down then one up then verified progress", () => { var f = new Fixture(); f.Enable(); f.Tick(); Equal(AutomationState.TYPING, f.Machine.State); Equal(1, f.Downs); f.Tick(10); Equal(1, f.Ups); Equal(AutomationState.VERIFYING, f.Machine.State); f.Progress(1); f.Tick(1); Equal(AutomationState.READY, f.Machine.State); Equal(1L, f.Machine.Input.ConfirmedCharacters); }),
    ("no second character until feedback", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Tick(10); f.Tick(20); f.Tick(20); Equal(1, f.Downs); Equal(AutomationState.VERIFYING, f.Machine.State); }),
    ("feedback timeout stops without resending", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Tick(10); f.Tick(100); Equal(AutomationState.ERROR, f.Machine.State); Equal(1, f.Downs); f.Tick(100); Equal(1, f.Downs); }),
    ("interval delays next press", () => { var f = new Fixture(); f.Enable(); f.TypeConfirmed(); f.Tick(50); Equal(1, f.Downs); f.Tick(40); Equal(2, f.Downs); }),
    ("full state machine target cycle and game completion", () => { var f = new Fixture("A!😀"); f.Enable(); for (var i = 1; i <= 3; i++) { f.TypeConfirmed(); Equal(i, f.Downs); if (i < 3) f.Tick(90); } Equal(AutomationState.WAITING_NEXT, f.Machine.State); f.Reader.Current = f.Reader.Current with { Phase = MiniGamePhase.Completed }; f.Tick(); Equal(AutomationState.COMPLETED, f.Machine.State); Check(!f.Machine.Enabled); }),
    ("same text with new sequence is a new target", () => { var f = new Fixture("A"); f.Enable(); f.TypeConfirmed(); f.NewTarget("A", 2); f.Tick(); Equal(AutomationState.READY, f.Machine.State); f.Tick(); Equal(2, f.Downs); }),
    ("same text and identity cannot restart a completed target", () => { var f = new Fixture("A"); f.Enable(); f.TypeConfirmed(); f.Tick(100); f.Tick(100); Equal(1, f.Downs); Equal(AutomationState.WAITING_NEXT, f.Machine.State); }),
    ("same identity with changed text is rejected", () => { var f = new Fixture(); f.Enable(); f.Reader.Current = f.Reader.Current with { Text = "XYZ" }; f.Tick(); Equal(AutomationState.ERROR, f.Machine.State); Equal(0, f.Downs); }),
    ("retired target identity is rejected", () => { var f = new Fixture(); f.Enable(); var old = f.Reader.Current; f.NewTarget("new", 2); f.Tick(); f.Reader.Current = old; f.Tick(); Equal(AutomationState.ERROR, f.Machine.State); Equal(0, f.Downs); }),
    ("unconfirmed target switch stops and releases without a new press", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.NewTarget("Z", 2); f.Tick(); Equal(1, f.Ups); Equal(1, f.Downs); Equal(AutomationState.ERROR, f.Machine.State); f.Tick(10); Equal(1, f.Downs); }),
    ("different target slot establishes a distinct identity", () => { var f = new Fixture(); f.Enable(); f.Reader.Current = f.Reader.Current with { Identity = f.Reader.Current.Identity with { Slot = 1 } }; f.Tick(); Equal(AutomationState.READY, f.Machine.State); Equal(0, f.Downs); }),
    ("ambiguous simultaneous targets rejected", () => { var f = new Fixture(); f.Reader.Current = f.Reader.Current with { ActiveTargetCount = 2 }; f.Enable(); Equal(AutomationState.ERROR, f.Machine.State); Equal(0, f.Downs); }),
    ("missing identity rejected", () => { var f = new Fixture(); f.Reader.Current = f.Reader.Current with { Identity = default }; f.Enable(); Equal(AutomationState.ERROR, f.Machine.State); Equal(0, f.Downs); }),
    ("progress cannot jump over a character", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Progress(2); f.Tick(10); Equal(AutomationState.ERROR, f.Machine.State); Equal(1, f.Ups); Equal(1, f.Downs); }),
    ("progress cannot regress while input pending", () => { var f = new Fixture(); f.Progress(1); f.Enable(); f.Tick(); f.Progress(0); f.Tick(10); Equal(AutomationState.ERROR, f.Machine.State); }),
    ("unscheduled manual progress requires explicit resync", () => { var f = new Fixture(); f.Enable(); f.Progress(1); f.Tick(); Equal(AutomationState.ERROR, f.Machine.State); Equal(0, f.Downs); }),
    ("existing valid manual prefix is adopted", () => { var f = new Fixture("A😀Z"); f.Progress(1); f.Enable(); f.Tick(); Equal(new Rune(0x1F600), f.Backend.Events.Last(x => x.Operation == "Down").Character!.Value); }),
    ("focus loss releases and pauses", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Tick(1, focus: false); Equal(AutomationState.PAUSED, f.Machine.State); Equal(1, f.Ups); f.Tick(200, focus: true); Equal(1, f.Downs); Equal(AutomationState.PAUSED, f.Machine.State); }),
    ("pause cancels pending key", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Machine.Pause(); Equal(AutomationState.PAUSED, f.Machine.State); Equal(1, f.Ups); f.Tick(100); Equal(1, f.Downs); }),
    ("resume observes consumed cancelled character", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Machine.Pause(); f.Progress(1); f.Machine.Resume(); f.Tick(); f.Tick(1); f.Tick(); Equal(new Rune('b'), f.Backend.Events.Last(x => x.Operation == "Down").Character!.Value); Equal(2, f.Downs); }),
    ("stop releases and disables", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Machine.Stop(); Equal(AutomationState.IDLE, f.Machine.State); Check(!f.Machine.Enabled); Equal(1, f.Ups); f.Tick(500); Equal(1, f.Downs); }),
    ("backend switch cancels old input and pauses", () => { var f = new Fixture(); f.Enable(); f.Tick(); var next = new MockInputBackend("Other"); f.Machine.ChangeBackend(next); Equal(1, f.Ups); Equal(AutomationState.PAUSED, f.Machine.State); Equal("Other", f.Machine.BackendId); f.Progress(1); f.Machine.Resume(); f.Tick(); f.Tick(1); f.Tick(); Equal(1, next.Events.Count(x => x.Operation == "Down")); }),
    ("unavailable backend cannot input", () => { var f = new Fixture(); f.Backend.IsAvailable = false; f.Enable(); Equal(AutomationState.ERROR, f.Machine.State); Equal(0, f.Downs); }),
    ("backend disappearing releases pending key", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Backend.IsAvailable = false; f.Tick(10); Equal(AutomationState.ERROR, f.Machine.State); Equal(1, f.Ups); }),
    ("failed key down stops", () => { var f = new Fixture(); f.Enable(); f.Backend.FailNextDown = true; f.Tick(); Equal(AutomationState.ERROR, f.Machine.State); Equal(0, f.Downs); }),
    ("failed key up invokes cancellation and stops", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Backend.FailNextUp = true; f.Tick(10); Equal(AutomationState.ERROR, f.Machine.State); Equal(1, f.Ups); }),
    ("stale data rejected", () => { var f = new Fixture(); f.Machine.Enable(); f.Tick(600, refresh: false); Equal(AutomationState.ERROR, f.Machine.State); Equal(0, f.Downs); }),
    ("future timestamps rejected", () => { var f = new Fixture(); f.Reader.Current = f.Reader.Current with { ObservedAt = f.Now.AddSeconds(2) }; f.Machine.Enable(); f.Tick(refresh: false); Equal(AutomationState.ERROR, f.Machine.State); }),
    ("loss of trusted data stops active input", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Reader.Current = TargetSnapshot.Unavailable(f.Now, "Addon finalized"); f.Tick(); Equal(AutomationState.ERROR, f.Machine.State); Equal(1, f.Ups); }),
    ("game incorrect input state stops", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Reader.Current = f.Reader.Current with { Phase = MiniGamePhase.Failed }; f.Tick(); Equal(AutomationState.ERROR, f.Machine.State); Equal(1, f.Ups); }),
    ("active phase loss is an error", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Reader.Current = f.Reader.Current with { Phase = MiniGamePhase.Preparing }; f.Tick(); Equal(AutomationState.ERROR, f.Machine.State); Equal(1, f.Ups); }),
    ("pre-game phase waits without input", () => { var f = new Fixture(); f.Reader.Current = f.Reader.Current with { Phase = MiniGamePhase.Inactive }; f.Enable(); Equal(AutomationState.DETECTING, f.Machine.State); Equal(0, f.Downs); }),
    ("inconsistent completion flag rejected", () => { var f = new Fixture(); f.Reader.Current = f.Reader.Current with { IsComplete = true }; f.Enable(); Equal(AutomationState.ERROR, f.Machine.State); Equal(0, f.Downs); }),
    ("out-of-range progress rejected", () => { var f = new Fixture(); f.Progress(99); f.Enable(); Equal(AutomationState.ERROR, f.Machine.State); }),
    ("clock regression stops and releases", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Tick(-1); Equal(AutomationState.ERROR, f.Machine.State); Equal(1, f.Ups); }),
    ("invalid timing configuration stops", () => { var f = new Fixture(); f.Machine.Options.CharacterInterval = TimeSpan.FromMilliseconds(-1); f.Enable(); Equal(AutomationState.ERROR, f.Machine.State); Equal(0, f.Downs); }),
    ("error requires explicit enable", () => { var f = new Fixture(); f.Enable(); f.Progress(99); f.Tick(); Equal(AutomationState.ERROR, f.Machine.State); f.Progress(0); f.Machine.Resume(); f.Tick(); Equal(AutomationState.ERROR, f.Machine.State); f.Machine.Enable(); f.Tick(); f.Tick(1); Equal(AutomationState.READY, f.Machine.State); }),
    ("reader exception becomes error with key cleanup", () => { var r = new ThrowingReader(); var b = new MockInputBackend(); var m = new AutomationStateMachine(r, b); m.Enable(); m.Tick(DateTimeOffset.UnixEpoch, true); Equal(AutomationState.ERROR, m.State); Equal(0, b.Events.Count(x => x.Operation == "Down")); }),
    ("cancellation failure prevents backend change", () => { var r = new MockTargetReader(); var b = new ThrowingCancelBackend(); var m = new AutomationStateMachine(r, b); m.ChangeBackend(new MockInputBackend("Next")); Equal(AutomationState.ERROR, m.State); Equal("ThrowingCancel", m.BackendId); }),
    ("public input controller rejects untrusted direct calls", () => { var b = new MockInputBackend(); var c = new InputController(b); var s = Fixture.Make("a", 0, DateTimeOffset.UnixEpoch) with { IsTrusted = false }; Equal(InputStep.Error, c.Start(s, DateTimeOffset.UnixEpoch)); Equal(0, b.Events.Count(x => x.Operation == "Down")); }),
    ("enable waits for a capture after its first tick", () => { var f = new Fixture(); f.Machine.Enable(); f.Tick(); Equal(AutomationState.DETECTING, f.Machine.State); f.Tick(1, refresh: false); Equal(AutomationState.DETECTING, f.Machine.State); Equal(0, f.Downs); f.Tick(1); Equal(AutomationState.READY, f.Machine.State); }),
    ("stop and enable cannot reuse a precancellation capture", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Machine.Stop(); f.Machine.Enable(); f.Tick(); f.Tick(1, refresh: false); Equal(AutomationState.DETECTING, f.Machine.State); Equal(1, f.Downs); f.Progress(1); f.Tick(1); Equal(AutomationState.READY, f.Machine.State); f.Tick(); Equal(new Rune('b'), f.Backend.Events.Last(x => x.Operation == "Down").Character!.Value); }),
    ("resume waits for a postcancellation capture", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Machine.Pause(); f.Machine.Resume(); f.Tick(); f.Tick(1, refresh: false); Equal(AutomationState.DETECTING, f.Machine.State); Equal(1, f.Downs); f.Progress(1); f.Tick(1); f.Tick(); Equal(new Rune('b'), f.Backend.Events.Last(x => x.Operation == "Down").Character!.Value); }),
    ("prepress observation cannot acknowledge an input", () => { var b = new MockInputBackend(); var c = new InputController(b); var epoch = DateTimeOffset.UnixEpoch; var before = Fixture.Make("a", 0, epoch); Equal(InputStep.Pressed, c.Start(before, epoch.AddMilliseconds(10))); var oldAck = before with { EnteredCharacters = 1, ObservedAt = epoch.AddMilliseconds(5) }; Equal(InputStep.Error, c.Tick(oldAck, epoch.AddMilliseconds(20), new())); Equal(1, b.Events.Count(x => x.Operation == "Up")); }),
    ("observation timestamp regression is rejected", () => { var f = new Fixture(); f.Enable(); f.Tick(10); f.Reader.Current = f.Reader.Current with { ObservedAt = f.Now.AddMilliseconds(-5) }; f.Tick(1, refresh: false); Equal(AutomationState.ERROR, f.Machine.State); Equal(1, f.Ups); }),
};

var failures = 0;
foreach (var (name, test) in tests)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failures++; Console.Error.WriteLine($"FAIL {name}: {ex.Message}"); }
}
Console.WriteLine($"Offline managed tests: {tests.Length - failures}/{tests.Length} passed. Real client, memory mapping and native input remain outside this harness.");
return failures == 0 ? 0 : 1;

static void Check(bool value) { if (!value) throw new InvalidOperationException("Assertion was false."); }
static void Equal<T>(T expected, T actual) where T : notnull
{ if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected {expected}; actual {actual}."); }

sealed class Fixture
{
    public DateTimeOffset Now { get; private set; } = DateTimeOffset.UnixEpoch;
    public MockTargetReader Reader { get; } = new();
    public MockInputBackend Backend { get; } = new();
    public AutomationStateMachine Machine { get; }
    public int Downs => Backend.Events.Count(x => x.Operation == "Down");
    public int Ups => Backend.Events.Count(x => x.Operation == "Up");

    public Fixture(string text = "abc")
    {
        Reader.Current = Make(text, 0, Now);
        Machine = new(Reader, Backend, new AutomationOptions
        {
            CharacterInterval = TimeSpan.FromMilliseconds(90), KeyHold = TimeSpan.FromMilliseconds(10),
            FeedbackTimeout = TimeSpan.FromMilliseconds(100), MaxSnapshotAge = TimeSpan.FromMilliseconds(500),
        });
    }

    public static TargetSnapshot Make(string text, int progress, DateTimeOffset now, long sequence = 1) =>
        new(new("mock-session", 1, sequence), text, progress, MiniGamePhase.Active, true, now);

    public void Enable() { Machine.Enable(); Tick(); Tick(1); }
    public void Progress(int count) => Reader.Current = Reader.Current with { EnteredCharacters = count };
    public void NewTarget(string text, long sequence) => Reader.Current = Make(text, 0, Now, sequence);
    public void Tick(int milliseconds = 0, bool focus = true, bool refresh = true)
    {
        Now += TimeSpan.FromMilliseconds(milliseconds);
        if (refresh) Reader.Current = Reader.Current with { ObservedAt = Now };
        Machine.Tick(Now, focus);
    }
    public void TypeConfirmed()
    {
        // A preceding interval tick may already have pressed the next character.
        if (!Machine.Input.HasPending) Tick();
        Tick(10);
        Progress(Reader.Current.EnteredCharacters + 1);
        Tick(1);
    }
}

sealed class ThrowingReader : ITargetReader
{
    public TargetSnapshot Read() => throw new InvalidOperationException("simulated reader failure");
}

sealed class ThrowingCancelBackend : IInputBackend
{
    public string Id => "ThrowingCancel";
    public string Status => "Offline fault injection";
    public bool IsAvailable => true;
    public bool TryKeyDown(Rune character, out string? error) { error = null; return true; }
    public bool TryKeyUp(Rune character, out string? error) { error = null; return true; }
    public void Cancel() => throw new InvalidOperationException("simulated cleanup failure");
}
