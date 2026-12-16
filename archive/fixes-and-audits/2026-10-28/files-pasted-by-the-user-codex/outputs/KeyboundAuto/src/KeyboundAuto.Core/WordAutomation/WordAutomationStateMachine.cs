using System.Text;
using KeyboundAuto.Core.Reading;

namespace KeyboundAuto.Core.WordAutomation;

/// <summary>
/// Nonblocking word protocol. Every Rune requires a new exact canonical-buffer
/// observation; submission requires its own explicit identity-and-attempt ACK.
/// An unacknowledged submission survives cancellation/re-enable to prevent retries.
/// </summary>
public sealed class WordAutomationStateMachine
{
    private readonly IWordStateReader reader;
    private IWordInputBackend backend;
    private readonly HashSet<TargetIdentity> retired = [];
    private TargetIdentity? currentIdentity;
    private string target = "";
    private string confirmedBuffer = "";
    private string? expectedBuffer;
    private Rune? heldRune;
    private DateTimeOffset runeDownAt;
    private DateTimeOffset nextRuneAt;
    private WordSubmissionAttempt? pendingAttempt;
    private bool commitHeld;
    private DateTimeOffset? lastTick;
    private DateTimeOffset? lastObservation;
    private bool establishBarrier;
    private DateTimeOffset? freshAfter;

    public WordAutomationStateMachine(IWordStateReader reader, IWordInputBackend backend, WordAutomationOptions? options = null)
    {
        this.reader = reader;
        this.backend = backend;
        Options = options ?? new();
    }

    public WordAutomationOptions Options { get; }
    public bool Enabled { get; private set; }
    public WordAutomationState State { get; private set; } = WordAutomationState.Idle;
    public string Status { get; private set; } = "Word automation is disabled. No game protocol has been inferred.";
    public WordStateSnapshot? LastSnapshot { get; private set; }
    public WordSubmissionAttempt? PendingAttempt => pendingAttempt;
    public WordSubmissionAcknowledgment? LastAcknowledgment { get; private set; }
    public string BackendId => backend.Id;
    public long ConfirmedRunes { get; private set; }
    public long ConfirmedWords { get; private set; }

    public void Enable()
    {
        if (!CancelOwned(out var error)) { Fail(error!); return; }
        ResetReading();
        // Do not clear pendingAttempt: a previously queued commit cannot be retracted.
        Enabled = true;
        Set(WordAutomationState.Detecting, "Waiting for verified identity, canonical buffer and submission protocol after a fresh start barrier.");
    }

    public void Pause(string reason = "Paused by user.")
    {
        if (!Enabled || State is WordAutomationState.Error or WordAutomationState.Completed) return;
        if (!CancelOwned(out var error)) { Fail(error!); return; }
        Set(WordAutomationState.Paused, reason);
    }

    public void Resume()
    {
        if (!Enabled || State != WordAutomationState.Paused) return;
        ResetReading();
        Set(WordAutomationState.Detecting, "Resynchronizing after pause; unresolved submission attempts still require their matching ACK.");
    }

    public void Stop()
    {
        Enabled = false;
        if (!CancelOwned(out var error)) { Fail(error!); return; }
        ResetReading();
        Set(WordAutomationState.Idle, pendingAttempt == null ? "Stopped; owned keys released." : "Stopped; an unresolved submission remains recorded and will not be retried.");
    }

    public void ChangeBackend(IWordInputBackend replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        if (!CancelOwned(out var error)) { Fail(error!); return; }
        backend = replacement;
        ResetReading();
        Set(Enabled ? WordAutomationState.Paused : WordAutomationState.Idle,
            "Backend changed; explicit resume/start and fresh verified state are required.");
    }

    public void Tick(DateTimeOffset now)
    {
        if (!Enabled || State is WordAutomationState.Paused or WordAutomationState.Error or WordAutomationState.Completed) return;
        try { TickCore(now); }
        catch (Exception ex) { Fail($"Word protocol exception: {ex.GetType().Name}: {ex.Message}"); }
    }

    private void TickCore(DateTimeOffset now)
    {
        if (lastTick is { } previous && now < previous) { Fail("Clock moved backwards."); return; }
        lastTick = now;
        if (!Options.IsValid) { Fail("Invalid word automation timing options."); return; }
        var s = reader.Read();
        LastSnapshot = s;
        if (s == null || s.Validation == null || !s.Validation.AllVerified)
        {
            if (currentIdentity != null || expectedBuffer != null || pendingAttempt != null) Fail("Required game identity/buffer/composition/focus/submission validation was lost.");
            else Set(WordAutomationState.Detecting, "No verified canonical word protocol. Display candidates cannot enable input.");
            return;
        }
        if (s.ObservedAt > now || now - s.ObservedAt > Options.MaxSnapshotAge)
        { Fail("Word observation is stale or in the future."); return; }
        if (lastObservation is { } observation && s.ObservedAt < observation)
        { Fail("Observation time moved backwards."); return; }
        lastObservation = s.ObservedAt;
        if (!s.HasGameFocus) { Pause("Game focus lost; owned input released. Resume explicitly."); return; }
        if (!s.HasInputFocus) { Pause("The verified input control lost focus; owned input released. Resume explicitly."); return; }
        if (s.CompositionActive) { Pause("Composition is active; canonical character/commit input is suspended."); return; }
        if (establishBarrier)
        {
            establishBarrier = false;
            freshAfter = now;
            Set(WordAutomationState.Detecting, "Start/resume barrier established; waiting for a newer game observation.");
            return;
        }
        if (freshAfter is { } barrier)
        {
            if (s.ObservedAt <= barrier) { Set(WordAutomationState.Detecting, "Cached data predates the start/resume barrier."); return; }
            freshAfter = null;
        }
        if (!ValidBuffer(s.CanonicalBuffer)) { Fail("Verified canonical buffer has invalid encoding or control data."); return; }

        // Only this branch can confirm a submitted word. Buffer clearing, a new
        // identity, score changes and even global completion do not substitute for ACK.
        if (pendingAttempt != null) { VerifySubmission(s, now); return; }
        if (s.Phase == WordGamePhase.Completed)
        {
            if (!CancelOwned(out var error)) { Fail(error!); return; }
            Enabled = false; Set(WordAutomationState.Completed, "Verified game phase reports completion."); return;
        }
        if (s.Phase == WordGamePhase.Failed) { Fail("Verified game phase reports failure."); return; }
        if (s.Phase != WordGamePhase.Active)
        {
            if (currentIdentity != null || expectedBuffer != null) Fail("Active word phase disappeared.");
            else Set(WordAutomationState.Detecting, "Waiting for a verified active word phase.");
            return;
        }
        if (!s.Identity.IsValid || !TargetText.TryValidate(s.TargetText, out _, out _)
            || !ValidBuffer(s.CanonicalBuffer) || !s.TargetText.StartsWith(s.CanonicalBuffer, StringComparison.Ordinal))
        { Fail("Invalid identity, target or canonical prefix; refusing guessed corrections."); return; }
        if (!backend.IsAvailable) { Fail($"Word backend unavailable: {backend.Status}"); return; }

        if (State == WordAutomationState.WaitNext && currentIdentity == s.Identity)
        {
            if (s.TargetText != target) { Fail("Target text changed without a new verified identity."); return; }
            Set(WordAutomationState.WaitNext, "Submitted identity is acknowledged; waiting for a distinct verified target identity.");
            return;
        }
        if (currentIdentity != s.Identity)
        {
            if (currentIdentity != null && State != WordAutomationState.WaitNext)
            { Fail("Target identity changed before the current word was explicitly acknowledged."); return; }
            if (retired.Contains(s.Identity)) { Fail("A retired target identity reappeared."); return; }
            currentIdentity = s.Identity;
            target = s.TargetText;
            confirmedBuffer = s.CanonicalBuffer;
            Set(WordAutomationState.Ready, "Adopted verified target and canonical prefix; no input sent on adoption frame.");
            return;
        }
        if (s.TargetText != target) { Fail("Target text changed without a new verified identity."); return; }
        if (expectedBuffer != null) { VerifyRune(s, now); return; }
        if (s.CanonicalBuffer != confirmedBuffer)
        { Fail("Canonical buffer changed without an in-flight Rune; resynchronize explicitly."); return; }
        if (confirmedBuffer == target)
        {
            var attempt = new WordSubmissionAttempt(Guid.NewGuid().ToString("N"), s.Identity, target, now);
            pendingAttempt = attempt; // Retain even if transport reports a partial/failed send.
            if (!backend.TryCommitDown(attempt, out var error)) { Fail(error ?? "Commit down failed."); return; }
            commitHeld = true;
            Set(WordAutomationState.Committing, "Full canonical word matches and composition is inactive; one commit is pressed.");
            return;
        }
        if (now < nextRuneAt) { Set(WordAutomationState.Ready, "Waiting for the configured character interval."); return; }
        var rune = target.EnumerateRunes().ElementAt(confirmedBuffer.EnumerateRunes().Count());
        expectedBuffer = confirmedBuffer + rune;
        runeDownAt = now;
        if (!backend.TryRuneDown(rune, out var runeError)) { Fail(runeError ?? "Rune down failed."); return; }
        heldRune = rune;
        Set(WordAutomationState.Typing, "One Rune pressed; a newer exact canonical-prefix observation is required before another.");
    }

    private void VerifyRune(WordStateSnapshot s, DateTimeOffset now)
    {
        if (s.CanonicalBuffer != confirmedBuffer && s.CanonicalBuffer != expectedBuffer)
        { Fail("Canonical buffer differs from both the confirmed and one-Rune expected prefix."); return; }
        if (heldRune is { } rune)
        {
            if (now - runeDownAt < Options.KeyHold) { Set(WordAutomationState.Typing, "Waiting for the nonblocking Rune release frame."); return; }
            if (!backend.TryRuneUp(rune, out var error)) { Fail(error ?? "Rune up failed."); return; }
            heldRune = null;
            Set(WordAutomationState.VerifyBuffer, "Rune released; waiting for exact canonical-buffer feedback.");
            return;
        }
        if (now - runeDownAt >= Options.BufferTimeout)
        { Fail("Canonical-buffer confirmation timed out; the Rune will not be retried."); return; }
        if (s.CanonicalBuffer == expectedBuffer)
        {
            if (s.ObservedAt <= runeDownAt) { Fail("Canonical-prefix observation predates the Rune down event."); return; }
            confirmedBuffer = expectedBuffer!;
            expectedBuffer = null;
            ConfirmedRunes++;
            nextRuneAt = now + Options.CharacterInterval;
            Set(WordAutomationState.Ready, "A new canonical buffer exactly confirmed one Rune.");
            return;
        }
        Set(WordAutomationState.VerifyBuffer, "No exact new canonical-prefix confirmation yet.");
    }

    private void VerifySubmission(WordStateSnapshot s, DateTimeOffset now)
    {
        var attempt = pendingAttempt!;
        if (commitHeld)
        {
            if (now - attempt.StartedAt < Options.KeyHold) { Set(WordAutomationState.Committing, "Waiting for the nonblocking commit release frame."); return; }
            if (!backend.TryCommitUp(attempt, out var error)) { Fail(error ?? "Commit up failed."); return; }
            commitHeld = false;
            Set(WordAutomationState.VerifyCommit, "Commit released; waiting for explicit matching game acknowledgment.");
            return;
        }
        var ack = s.Acknowledgment;
        if (ack != null && ack.Identity == attempt.Identity && ack.AttemptId == attempt.AttemptId)
        {
            if (ack.ObservedAt <= attempt.StartedAt || ack.ObservedAt > s.ObservedAt || ack.ObservedAt > now
                || ack.ObservedAt - attempt.StartedAt > Options.CommitTimeout)
            { Fail("Matching submission ACK has an invalid or out-of-deadline timestamp."); return; }
            if (ack.Kind is not WordAcknowledgmentKind.Success and not WordAcknowledgmentKind.Failure)
            { Fail("Unknown submission acknowledgment kind."); return; }
            LastAcknowledgment = ack;
            pendingAttempt = null;
            if (ack.Kind == WordAcknowledgmentKind.Failure) { Fail($"Game explicitly rejected the matching submission: {ack.Detail}"); return; }
            retired.Add(attempt.Identity);
            if (retired.Count > 4096) { Fail("Word identity history bound reached."); return; }
            currentIdentity = attempt.Identity;
            target = attempt.TargetText;
            confirmedBuffer = target;
            ConfirmedWords++;
            if (s.Phase == WordGamePhase.Completed)
            { Enabled = false; Set(WordAutomationState.Completed, "Matching submission ACK and verified game completion received."); }
            else Set(WordAutomationState.WaitNext, "Matching game ACK confirmed this submission; waiting for a new identity.");
            return;
        }
        if (now - attempt.StartedAt >= Options.CommitTimeout)
        { Fail("No explicit matching submission ACK before timeout. Commit is unresolved and will not be retried."); return; }
        Set(WordAutomationState.VerifyCommit, "Only an explicit matching identity/attempt ACK can advance. Empty buffer or a different target is not success.");
    }

    private bool CancelOwned(out string? error)
    {
        error = null;
        try { backend.Cancel(); return true; }
        catch (Exception ex) { error = $"Owned input release failed: {ex.GetType().Name}: {ex.Message}"; return false; }
        finally { heldRune = null; expectedBuffer = null; commitHeld = false; nextRuneAt = default; }
    }

    private void ResetReading()
    {
        currentIdentity = null;
        target = "";
        confirmedBuffer = "";
        lastTick = null;
        lastObservation = null;
        freshAfter = null;
        establishBarrier = true;
    }

    private void Fail(string reason)
    {
        if (!CancelOwned(out var cleanup) && cleanup != null && !reason.Contains(cleanup, StringComparison.Ordinal)) reason += $" Cleanup: {cleanup}";
        Enabled = false;
        Set(WordAutomationState.Error, reason);
    }

    private static bool ValidBuffer(string? buffer) => buffer != null && (buffer.Length == 0 || TargetText.TryValidate(buffer, out _, out _));
    private void Set(WordAutomationState state, string reason) { State = state; Status = reason; }
}
