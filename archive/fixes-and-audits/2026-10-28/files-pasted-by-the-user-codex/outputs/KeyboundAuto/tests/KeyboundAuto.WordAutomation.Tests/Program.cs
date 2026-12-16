using System.Text;
using KeyboundAuto.Core.Reading;
using KeyboundAuto.Core.WordAutomation;

// Every identity, canonical buffer and ACK is explicitly supplied by these mocks.
// This proves managed protocol behavior only; no live reader, native input or game offsets exist here.
var tests = new (string Name, Action Test)[]
{
    ("disabled by default with no operations", () => { var f = new Fixture(); f.Tick(); Equal(WordAutomationState.Idle, f.Machine.State); Equal(0, f.RuneDowns); Equal(0, f.CommitDowns); }),
    ("all five protocol semantics must be verified before any input", () =>
    {
        var validations = new[] { new WordDataValidation(false, true, true, true, true), new(true, false, true, true, true),
            new(true, true, false, true, true), new(true, true, true, false, true), new(true, true, true, true, false) };
        foreach (var validation in validations) { var f = new Fixture(); f.Reader.Current = f.Reader.Current with { Validation = validation }; f.Enable(); f.Tick(); Equal(0, f.RuneDowns); Equal(0, f.CommitDowns); Equal(WordAutomationState.Detecting, f.Machine.State); }
    }),
    ("start barrier rejects a cached observation", () => { var f = new Fixture(); f.Machine.Enable(); f.Tick(); f.Tick(1, false); Equal(WordAutomationState.Detecting, f.Machine.State); Equal(0, f.RuneDowns); f.Tick(1); Equal(WordAutomationState.Ready, f.Machine.State); }),
    ("adoption frame sends no Rune", () => { var f = new Fixture(); f.Enable(); Equal(WordAutomationState.Ready, f.Machine.State); Equal(0, f.RuneDowns); }),
    ("one Rune down then up needs exact new buffer before proceeding", () => { var f = new Fixture(); f.Enable(); f.Tick(); Equal(WordAutomationState.Typing, f.Machine.State); f.Tick(5); Equal(WordAutomationState.VerifyBuffer, f.Machine.State); Equal(1, f.RuneUps); f.Tick(20); Equal(1, f.RuneDowns); f.Buffer("围"); f.Tick(1); Equal(WordAutomationState.Ready, f.Machine.State); Equal(1L, f.Machine.ConfirmedRunes); }),
    ("interval prevents a premature second Rune", () => { var f = new Fixture(); f.Enable(); f.TypeRune(); f.Tick(5); Equal(1, f.RuneDowns); f.Tick(5); Equal(2, f.RuneDowns); }),
    ("Unicode supplementary Rune is one logical input", () => { var f = new Fixture("中😀"); f.Enable(); f.TypeWord(); Equal(2, f.RuneDowns); Equal(0x1F600, f.Backend.Events.Last(e => e.Kind == "RuneDown").Character!.Value.Value); }),
    ("buffer timeout never retries a Rune or submits", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Tick(5); f.Tick(101); Equal(WordAutomationState.Error, f.Machine.State); Equal(1, f.RuneDowns); Equal(0, f.CommitDowns); f.Tick(1000); Equal(1, f.RuneDowns); }),
    ("two extra characters cannot confirm one in-flight Rune", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Buffer("围剿"); f.Tick(5); Equal(WordAutomationState.Error, f.Machine.State); Equal(1, f.RuneUps); Equal(0, f.CommitDowns); }),
    ("wrong same-length Chinese buffer is rejected", () => { var f = new Fixture("可琳"); f.Buffer("可领"); f.Enable(); Equal(WordAutomationState.Error, f.Machine.State); Equal(0, f.RuneDowns); Equal(0, f.CommitDowns); }),
    ("canonical buffer must remain the exact target prefix", () => { var f = new Fixture("aA!"); f.Buffer("aa"); f.Enable(); Equal(WordAutomationState.Error, f.Machine.State); }),
    ("prepress canonical observation cannot acknowledge acceptance", () => { var f = new Fixture(); f.Enable(); f.Tick(); var pressed = f.Now; f.Buffer("围"); f.Reader.Current = f.Reader.Current with { ObservedAt = pressed }; f.Tick(5, false); f.Tick(1, false); Equal(WordAutomationState.Error, f.Machine.State); Equal(0L, f.Machine.ConfirmedRunes); }),
    ("late exact buffer still stops after the confirmation deadline", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Tick(5); f.Buffer("围"); f.Tick(100); Equal(WordAutomationState.Error, f.Machine.State); Equal(0, f.CommitDowns); }),
    ("unscheduled buffer edits require explicit resynchronization", () => { var f = new Fixture(); f.Enable(); f.Buffer("围"); f.Tick(); Equal(WordAutomationState.Error, f.Machine.State); Equal(0, f.RuneDowns); }),
    ("composition blocks input before typing", () => { var f = new Fixture(); f.Reader.Current = f.Reader.Current with { CompositionActive = true }; f.Enable(); Equal(WordAutomationState.Paused, f.Machine.State); Equal(0, f.RuneDowns); Equal(0, f.CommitDowns); }),
    ("composition beginning during Rune input releases and pauses", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Reader.Current = f.Reader.Current with { CompositionActive = true }; f.Tick(1); Equal(WordAutomationState.Paused, f.Machine.State); Equal(1, f.RuneUps); Equal(0, f.CommitDowns); }),
    ("focus loss releases Rune and does not auto resume", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Reader.Current = f.Reader.Current with { HasGameFocus = false }; f.Tick(1); Equal(WordAutomationState.Paused, f.Machine.State); Equal(1, f.RuneUps); f.Reader.Current = f.Reader.Current with { HasGameFocus = true }; f.Tick(100); Equal(1, f.RuneDowns); Equal(WordAutomationState.Paused, f.Machine.State); }),
    ("resume waits for fresh canonical progress and avoids repeating consumed Rune", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Machine.Pause(); f.Buffer("围"); f.Machine.Resume(); f.Tick(); f.Tick(1, false); Equal(WordAutomationState.Detecting, f.Machine.State); f.Tick(1); f.Tick(); Equal(2, f.RuneDowns); Equal(new Rune('剿'), f.Backend.Events.Last(e => e.Kind == "RuneDown").Character!.Value); }),
    ("stop releases input and stays disabled", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Machine.Stop(); Equal(WordAutomationState.Idle, f.Machine.State); Equal(1, f.RuneUps); f.Tick(500); Equal(1, f.RuneDowns); }),
    ("backend switch releases old input and requires explicit resume", () => { var f = new Fixture(); f.Enable(); f.Tick(); var next = new MockWordInputBackend("next"); f.Machine.ChangeBackend(next); Equal(1, f.RuneUps); Equal(WordAutomationState.Paused, f.Machine.State); f.Buffer("围"); f.Machine.Resume(); f.Tick(); f.Tick(1); f.Tick(); Equal(1, next.Events.Count(e => e.Kind == "RuneDown")); }),
    ("unverified canonical data cannot be replaced with display observations", () => { var f = new Fixture(); f.Reader.Current = f.Reader.Current with { Validation = WordDataValidation.Unverified, CanonicalBuffer = "围剿" }; f.Enable(); f.Tick(); Equal(0, f.CommitDowns); Equal(0, f.RuneDowns); }),
    ("identity change while typing cancels and stops", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.NewTarget("新词", 2); f.Tick(1); Equal(WordAutomationState.Error, f.Machine.State); Equal(1, f.RuneUps); Equal(1, f.RuneDowns); Equal(0, f.CommitDowns); }),
    ("identity change before commit cannot silently skip a word", () => { var f = new Fixture(); f.Enable(); f.TypeWord(); f.NewTarget("新词", 2); f.Tick(1); Equal(WordAutomationState.Error, f.Machine.State); Equal(0, f.CommitDowns); }),
    ("same identity cannot change target text", () => { var f = new Fixture(); f.Enable(); f.Reader.Current = f.Reader.Current with { TargetText = "新词" }; f.Tick(); Equal(WordAutomationState.Error, f.Machine.State); }),
    ("full matching canonical buffer commits with no extra Rune", () => { var f = new Fixture(); f.Buffer("围剿"); f.Enable(); f.Tick(); Equal(WordAutomationState.Committing, f.Machine.State); Equal(0, f.RuneDowns); Equal(1, f.CommitDowns); f.Tick(5); Equal(WordAutomationState.VerifyCommit, f.Machine.State); Equal(1, f.CommitUps); }),
    ("full word with composition active cannot commit", () => { var f = new Fixture(); f.Buffer("围剿"); f.Reader.Current = f.Reader.Current with { CompositionActive = true }; f.Enable(); Equal(WordAutomationState.Paused, f.Machine.State); Equal(0, f.CommitDowns); }),
    ("buffer clear is not a submission ACK", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); f.Buffer(""); f.Tick(1); Equal(WordAutomationState.VerifyCommit, f.Machine.State); Equal(0L, f.Machine.ConfirmedWords); Equal(1, f.CommitDowns); }),
    ("new target is not a submission ACK", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); f.NewTarget("新词", 2); f.Tick(1); Equal(WordAutomationState.VerifyCommit, f.Machine.State); Equal(0L, f.Machine.ConfirmedWords); Equal(1, f.CommitDowns); }),
    ("global completion alone cannot acknowledge an in-flight commit", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); f.Reader.Current = f.Reader.Current with { Phase = WordGamePhase.Completed }; f.Tick(1); Equal(WordAutomationState.VerifyCommit, f.Machine.State); Equal(0L, f.Machine.ConfirmedWords); }),
    ("matching identity and attempt success advances to WaitNext", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); f.Ack(); Equal(WordAutomationState.WaitNext, f.Machine.State); Equal(1L, f.Machine.ConfirmedWords); Check(f.Machine.PendingAttempt is null); }),
    ("wrong attempt ACK does not advance", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); f.Ack(attemptId: "unrelated"); Equal(WordAutomationState.VerifyCommit, f.Machine.State); Equal(0L, f.Machine.ConfirmedWords); }),
    ("wrong target identity ACK does not advance", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); f.Ack(identity: new("other-session", 1, 1)); Equal(WordAutomationState.VerifyCommit, f.Machine.State); Equal(0L, f.Machine.ConfirmedWords); }),
    ("stale matching ACK is rejected", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); var a = f.Machine.PendingAttempt!; f.Reader.Current = f.Reader.Current with { Acknowledgment = new(a.Identity, a.AttemptId, WordAcknowledgmentKind.Success, a.StartedAt) }; f.Tick(1); Equal(WordAutomationState.Error, f.Machine.State); Equal(0L, f.Machine.ConfirmedWords); }),
    ("future matching ACK is rejected", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); var a = f.Machine.PendingAttempt!; f.Reader.Current = f.Reader.Current with { Acknowledgment = new(a.Identity, a.AttemptId, WordAcknowledgmentKind.Success, f.Now.AddSeconds(1)) }; f.Tick(1); Equal(WordAutomationState.Error, f.Machine.State); }),
    ("explicit matching failure stops and never silently retries", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); f.Ack(WordAcknowledgmentKind.Failure); Equal(WordAutomationState.Error, f.Machine.State); Equal(0L, f.Machine.ConfirmedWords); f.Tick(100); Equal(1, f.CommitDowns); }),
    ("commit timeout preserves unresolved attempt and never retries", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); var a = f.Machine.PendingAttempt; f.Buffer(""); f.Tick(151); Equal(WordAutomationState.Error, f.Machine.State); Equal(a!, f.Machine.PendingAttempt!); f.Machine.Enable(); f.Tick(); f.Tick(1); Equal(WordAutomationState.Error, f.Machine.State); Equal(1, f.CommitDowns); }),
    ("stop and enable cannot replay an unresolved commit", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); var a = f.Machine.PendingAttempt; f.Machine.Stop(); f.Machine.Enable(); f.Tick(); f.Tick(1); Equal(WordAutomationState.VerifyCommit, f.Machine.State); Equal(a!, f.Machine.PendingAttempt!); Equal(1, f.CommitDowns); }),
    ("pause and resume preserve unresolved commit until its exact ACK", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); var a = f.Machine.PendingAttempt; f.Machine.Pause(); f.Machine.Resume(); f.Tick(); f.Tick(1); Equal(WordAutomationState.VerifyCommit, f.Machine.State); Equal(a!, f.Machine.PendingAttempt!); f.Ack(); Equal(WordAutomationState.WaitNext, f.Machine.State); Equal(1, f.CommitDowns); }),
    ("backend switch cannot replay an unresolved commit", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); var next = new MockWordInputBackend("next"); f.Machine.ChangeBackend(next); f.Machine.Resume(); f.Tick(); f.Tick(1); Equal(WordAutomationState.VerifyCommit, f.Machine.State); Equal(0, next.Events.Count(e => e.Kind == "CommitDown")); }),
    ("explicit ACK may confirm previous word after next identity already appears", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); var a = f.Machine.PendingAttempt!; f.NewTarget("新词", 2); f.Reader.Current = f.Reader.Current with { Acknowledgment = new(a.Identity, a.AttemptId, WordAcknowledgmentKind.Success, f.Now.AddMilliseconds(1)) }; f.Tick(1); Equal(WordAutomationState.WaitNext, f.Machine.State); f.Tick(1); Equal(WordAutomationState.Ready, f.Machine.State); Equal("新词", f.Machine.LastSnapshot!.TargetText); }),
    ("same submitted identity cannot resubmit even if buffer clears", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); f.Ack(); f.Buffer(""); f.Tick(20); f.Tick(20); Equal(WordAutomationState.WaitNext, f.Machine.State); Equal(1, f.CommitDowns); }),
    ("same text with different verified identities completes two loops", () => { var f = new Fixture("中"); f.Enable(); f.TypeWord(); f.StartCommit(); var first = f.Machine.PendingAttempt!.AttemptId; f.Ack(); f.NewTarget("中", 2); f.Tick(1); f.TypeWord(); f.StartCommit(); Check(first != f.Machine.PendingAttempt!.AttemptId); f.Ack(); Equal(2L, f.Machine.ConfirmedWords); Equal(2, f.CommitDowns); Equal(2, f.RuneDowns); }),
    ("matching ACK plus explicit completion ends the loop", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); f.Reader.Current = f.Reader.Current with { Phase = WordGamePhase.Completed }; f.Ack(); Equal(WordAutomationState.Completed, f.Machine.State); Check(!f.Machine.Enabled); Equal(1L, f.Machine.ConfirmedWords); }),
    ("loss of validation during Rune input releases and errors", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Reader.Current = f.Reader.Current with { Validation = WordDataValidation.Unverified }; f.Tick(1); Equal(WordAutomationState.Error, f.Machine.State); Equal(1, f.RuneUps); }),
    ("stale active snapshot errors with cleanup", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Tick(501, false); Equal(WordAutomationState.Error, f.Machine.State); Equal(1, f.RuneUps); }),
    ("clock regression cancels active input", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Tick(-1); Equal(WordAutomationState.Error, f.Machine.State); Equal(1, f.RuneUps); }),
    ("invalid timing options fail closed", () => { var f = new Fixture(); f.Machine.Options.KeyHold = TimeSpan.FromSeconds(2); f.Enable(); Equal(WordAutomationState.Error, f.Machine.State); Equal(0, f.RuneDowns); }),
    ("unavailable backend sends nothing", () => { var f = new Fixture(); f.Backend.IsAvailable = false; f.Enable(); Equal(WordAutomationState.Error, f.Machine.State); Equal(0, f.RuneDowns); Equal(0, f.CommitDowns); }),
    ("failed Rune down stops", () => { var f = new Fixture(); f.Enable(); f.Backend.FailNextRuneDown = true; f.Tick(); Equal(WordAutomationState.Error, f.Machine.State); Equal(0, f.RuneDowns); }),
    ("failed Rune up triggers owned cleanup", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Backend.FailNextRuneUp = true; f.Tick(5); Equal(WordAutomationState.Error, f.Machine.State); Equal(1, f.RuneUps); }),
    ("failed commit down stays unresolved to prevent retry", () => { var f = new Fixture(); f.Buffer("围剿"); f.Enable(); f.Backend.FailNextCommitDown = true; f.Tick(); Equal(WordAutomationState.Error, f.Machine.State); Check(f.Machine.PendingAttempt != null); f.Machine.Enable(); f.Tick(); f.Tick(1); Equal(WordAutomationState.VerifyCommit, f.Machine.State); Equal(0, f.CommitDowns); }),
    ("failed commit up releases through cancellation without retry", () => { var f = new Fixture(); f.Buffer("围剿"); f.Enable(); f.Tick(); f.Backend.FailNextCommitUp = true; f.Tick(5); Equal(WordAutomationState.Error, f.Machine.State); Equal(1, f.CommitUps); Check(f.Machine.PendingAttempt != null); Equal(1, f.CommitDowns); }),
    ("focus loss during commit releases it but retains unresolved attempt", () => { var f = new Fixture(); f.Buffer("围剿"); f.Enable(); f.Tick(); f.Reader.Current = f.Reader.Current with { HasGameFocus = false }; f.Tick(1); Equal(WordAutomationState.Paused, f.Machine.State); Equal(1, f.CommitUps); Check(f.Machine.PendingAttempt != null); }),
    ("cancellation failure is visible as Error", () => { var f = new Fixture(); f.Enable(); f.Tick(); f.Backend.ThrowOnCancel = true; f.Machine.Stop(); Equal(WordAutomationState.Error, f.Machine.State); Check(f.Machine.Status.Contains("release failed", StringComparison.Ordinal)); }),
    ("invalid identity sends nothing", () => { var f = new Fixture(); f.Reader.Current = f.Reader.Current with { Identity = default }; f.Enable(); Equal(WordAutomationState.Error, f.Machine.State); Equal(0, f.RuneDowns); }),
    ("control characters cannot enter the word transport", () => { var f = new Fixture("A\n"); f.Enable(); Equal(WordAutomationState.Error, f.Machine.State); Equal(0, f.RuneDowns); }),
    ("invalid canonical data during commit cannot be masked by a matching ACK", () => { var f = new Fixture(); f.ReadyToVerifyCommit(); f.Buffer("\uD800"); f.Ack(); Equal(WordAutomationState.Error, f.Machine.State); Equal(0L, f.Machine.ConfirmedWords); Check(f.Machine.PendingAttempt != null); }),
    ("legacy constructor defaults input-control focus to false", () =>
    {
        var f = new Fixture(); var s = f.Reader.Current;
        f.Reader.Current = new(s.Identity, s.TargetText, s.CanonicalBuffer, false, true, s.Validation, f.Now);
        Check(!f.Reader.Current.HasInputFocus); Check(f.Reader.Current.Validation.FocusState);
        f.Enable(); Equal(WordAutomationState.Paused, f.Machine.State); Equal(0, f.RuneDowns); Equal(0, f.CommitDowns);
    }),
    ("foreground game without input-control focus sends zero keys", () =>
    {
        var f = new Fixture(); f.Reader.Current = f.Reader.Current with { HasGameFocus = true, HasInputFocus = false };
        f.Enable(); f.Tick(10); Equal(WordAutomationState.Paused, f.Machine.State); Equal(0, f.RuneDowns); Equal(0, f.CommitDowns);
    }),
    ("input-control focus loss mid Rune releases and requires explicit resume", () =>
    {
        var f = new Fixture(); f.Enable(); f.Tick(); f.Reader.Current = f.Reader.Current with { HasInputFocus = false };
        f.Tick(1); Check(f.Reader.Current.HasGameFocus); Equal(WordAutomationState.Paused, f.Machine.State); Equal(1, f.RuneUps);
        f.Reader.Current = f.Reader.Current with { HasInputFocus = true }; f.Tick(20);
        Equal(WordAutomationState.Paused, f.Machine.State); Equal(1, f.RuneDowns); Equal(0, f.CommitDowns);
    }),
    ("full canonical buffer cannot submit after input-control focus loss", () =>
    {
        var f = new Fixture(); f.Buffer("围剿"); f.Enable(); Equal(WordAutomationState.Ready, f.Machine.State);
        f.Reader.Current = f.Reader.Current with { HasInputFocus = false }; f.Tick(1);
        Equal(WordAutomationState.Paused, f.Machine.State); Equal(0, f.RuneDowns); Equal(0, f.CommitDowns); Check(f.Machine.PendingAttempt is null);
    }),
    ("input-control focus loss during held commit releases and retains unresolved attempt", () =>
    {
        var f = new Fixture(); f.Buffer("围剿"); f.Enable(); f.Tick(); var attempt = f.Machine.PendingAttempt!;
        f.Reader.Current = f.Reader.Current with { HasInputFocus = false }; f.Tick(1);
        Equal(WordAutomationState.Paused, f.Machine.State); Equal(1, f.CommitUps); Equal(attempt, f.Machine.PendingAttempt!); Equal(1, f.CommitDowns);
    }),
};

var failed = 0;
foreach (var (name, test) in tests)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failed++; Console.Error.WriteLine($"FAIL {name}: {ex.Message}"); }
}
Console.WriteLine($"Offline word protocol tests: {tests.Length - failed}/{tests.Length} passed. All game semantics and ACKs are mock-only; no live automation is claimed.");
return failed == 0 ? 0 : 1;

static void Check(bool value) { if (!value) throw new InvalidOperationException("Assertion was false."); }
static void Equal<T>(T expected, T actual) where T : notnull
{ if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected {expected}; actual {actual}."); }

sealed class Fixture
{
    public DateTimeOffset Now { get; private set; } = DateTimeOffset.UnixEpoch.AddSeconds(10);
    public MockWordStateReader Reader { get; } = new();
    public MockWordInputBackend Backend { get; } = new();
    public WordAutomationStateMachine Machine { get; }
    public int RuneDowns => Backend.Events.Count(e => e.Kind == "RuneDown");
    public int RuneUps => Backend.Events.Count(e => e.Kind == "RuneUp");
    public int CommitDowns => Backend.Events.Count(e => e.Kind == "CommitDown");
    public int CommitUps => Backend.Events.Count(e => e.Kind == "CommitUp");
    public Fixture(string text = "围剿")
    {
        Reader.Current = Make(text, 1);
        Machine = new(Reader, Backend, new()
        {
            CharacterInterval = TimeSpan.FromMilliseconds(10), KeyHold = TimeSpan.FromMilliseconds(5),
            BufferTimeout = TimeSpan.FromMilliseconds(100), CommitTimeout = TimeSpan.FromMilliseconds(150),
            MaxSnapshotAge = TimeSpan.FromMilliseconds(500),
        });
    }
    private WordStateSnapshot Make(string text, long sequence) => new(new("mock-word-session", 7, sequence), text,
        "", false, true, new(true, true, true, true, true), Now, HasInputFocus: true);
    public void Enable() { Machine.Enable(); Tick(); Tick(1); }
    public void Tick(int milliseconds = 0, bool refresh = true)
    {
        Now += TimeSpan.FromMilliseconds(milliseconds);
        if (refresh) Reader.Current = Reader.Current with { ObservedAt = Now };
        Machine.Tick(Now);
    }
    public void Buffer(string text) => Reader.Current = Reader.Current with { CanonicalBuffer = text };
    public void NewTarget(string text, long sequence) => Reader.Current = Make(text, sequence);
    public void TypeRune()
    {
        var before = Reader.Current.CanonicalBuffer;
        var next = Reader.Current.TargetText.EnumerateRunes().ElementAt(before.EnumerateRunes().Count());
        Tick(10); Tick(5); Buffer(before + next); Tick(1);
    }
    public void TypeWord()
    {
        while (Reader.Current.CanonicalBuffer != Reader.Current.TargetText)
        {
            if (!Machine.Enabled) throw new InvalidOperationException($"Machine stopped: {Machine.Status}");
            TypeRune();
        }
    }
    public void StartCommit() { Tick(1); Tick(5); }
    public void ReadyToVerifyCommit() { Enable(); TypeWord(); StartCommit(); }
    public void Ack(WordAcknowledgmentKind kind = WordAcknowledgmentKind.Success, string? attemptId = null, TargetIdentity? identity = null)
    {
        var attempt = Machine.PendingAttempt ?? throw new InvalidOperationException("No pending mock attempt.");
        Reader.Current = Reader.Current with { Acknowledgment = new(identity ?? attempt.Identity, attemptId ?? attempt.AttemptId, kind, Now.AddMilliseconds(1)) };
        Tick(1);
    }
}
