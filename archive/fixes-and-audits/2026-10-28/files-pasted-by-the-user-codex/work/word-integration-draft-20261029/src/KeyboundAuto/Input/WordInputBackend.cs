using System.Text;
using KeyboundAuto.Core.Reading;
using KeyboundAuto.Core.WordAutomation;

namespace KeyboundAuto.Input;

/// <summary>
/// Framework-thread text/commit composition. A trusted canonical reader permits one
/// context-bound Rune trial without manual per-character calibration. Each further
/// operation still requires exact fresh game feedback. IsAvailable means permission
/// for a bounded operation in the current verified context, not proven Wine acceptance.
/// UI code may read cached status, but must queue Update/Observe/down/up/cancel calls.
/// </summary>
public sealed class WordInputBackend : IWordInputBackend
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan RuneTimeout = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan CommitTimeout = TimeSpan.FromSeconds(3);
    private readonly IWordStateReader reader;
    private readonly CommitSessionContext session;
    private readonly IWin32InputApi textNative;
    private readonly IWin32ControlApi controlNative;
    private readonly IWordImeContextSource ime;
    private readonly Func<DateTimeOffset> clock;
    private readonly SessionEvidence evidence;
    private readonly CommitInputBackend commit;
    private readonly List<ushort> heldUnits = [];
    private Rune? heldRune;
    private RuneAttempt? pendingRune;
    private WordSubmissionAttempt? pendingCommit;
    private WordSubmissionAcknowledgment? pendingAck;
    private WordStateSnapshot? last;
    private DateTimeOffset? lastObserved;
    private DateTimeOffset? lastNow;
    private bool failed;
    private bool available;
    private string status = "Waiting for verified canonical word state; native acceptance has not been demonstrated.";

    public WordInputBackend(IWordStateReader reader, CommitSessionContext session, IWin32InputApi textNative,
        IWin32ControlApi controlNative, IWordImeContextSource? ime = null, Func<DateTimeOffset>? clock = null)
    {
        this.reader = reader; this.session = session; this.textNative = textNative; this.controlNative = controlNative;
        this.ime = ime ?? new WordImeContextSource(controlNative); this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        evidence = new(session); commit = new(session, controlNative, evidence);
    }

    public string Id => "Canonical-feedback word input / Unicode + VK_RETURN";
    public string Status => status;
    public bool IsAvailable => available && !failed;
    public bool HasUnresolvedRune => pendingRune is not null;
    public WordSubmissionAttempt? PendingCommit => pendingCommit;
    public bool HasAcknowledgedCommit => evidence.Confirmed;
    public long ConfirmedRunes { get; private set; }
    public long ConfirmedWords { get; private set; }

    /// <summary>Call each Framework tick, including while paused, so pending feedback can be resolved.</summary>
    public void Update()
    {
        try { Observe(reader.Read(), clock()); }
        catch (Exception ex) { Fault($"Word reader update failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    /// <summary>Consumes managed observations; never sends a new down. Fault cleanup can release owned keys.</summary>
    public void Observe(WordStateSnapshot snapshot, DateTimeOffset now)
    {
        available = false;
        if (failed) return;
        if (lastNow is { } previousNow && now < previousNow) { Fault("Word backend clock moved backwards."); return; }
        lastNow = now;
        last = snapshot;
        if (!ValidObservation(snapshot, now))
        {
            if (pendingRune != null || pendingCommit != null) Fault("Trusted word observation was lost while input was unresolved.");
            else status = "No fresh fully verified canonical word observation; no input is permitted.";
            return;
        }
        if (lastObserved is { } previous && snapshot.ObservedAt < previous)
        { Fault("Canonical word observation moved backwards."); return; }
        lastObserved = snapshot.ObservedAt;
        if (pendingCommit != null) ObserveCommit(snapshot, now);
        if (failed) return;
        if (pendingRune != null) ObserveRune(snapshot, now);
        if (failed) return;
        if (!ValidSendingState(snapshot))
        {
            status = "Input is suspended: active phase, exact prefix, game/input focus and inactive composition are required.";
            if (heldUnits.Count > 0 || commit.IsHoldingReturn) Cancel();
            return;
        }
        if (!NativeGuards(now, out var reason))
        {
            status = reason!;
            if (heldUnits.Count > 0 || commit.IsHoldingReturn) Cancel();
            return;
        }
        available = pendingCommit == null && (pendingRune == null || !pendingRune.Cancelled);
        if (pendingRune == null && pendingCommit == null)
            status = evidence.Confirmed ? "Context verified; a matching game commit ACK has been observed in this session."
                : "Context verified for one controlled operation; game/native commit acceptance is still unconfirmed.";
    }

    public bool TryRuneDown(Rune character, out string? error)
    {
        Update();
        if (!IsAvailable || last == null) return Refuse(status, out error);
        if (pendingRune != null || pendingCommit != null || heldUnits.Count > 0 || commit.IsHoldingReturn)
            return Refuse("An earlier input is still held or awaiting exact feedback; no next Rune can be sent.", out error);
        var expected = last.TargetText.EnumerateRunes().Skip(last.CanonicalBuffer.EnumerateRunes().Count()).FirstOrDefault();
        if (last.CanonicalBuffer == last.TargetText || character != expected || Rune.IsControl(character))
            return Refuse("Requested Rune is not the next exact canonical target character.", out error);
        var now = clock();
        if (!NativeGuards(now, out error)) return Refuse(error!, out error);
        try
        {
            pendingRune = new(last.Identity, last.TargetText, last.CanonicalBuffer,
                last.CanonicalBuffer + character, character, now);
            var units = character.ToString().Select(c => (ushort)c).ToArray();
            heldUnits.AddRange(units); heldRune = character;
            if (!textNative.IsGameFocused(out var reason))
            { heldUnits.Clear(); heldRune = null; pendingRune = null; return Refuse(reason, out error); }
            var count = textNative.SendUnicode(units, false, out var nativeError);
            if (count != units.Length)
            {
                if (count < units.Length) { heldUnits.Clear(); heldUnits.AddRange(units.Take((int)count)); }
                if (heldUnits.Count == 0) heldRune = null;
                Fault($"Unicode down accepted {count}/{units.Length} events; Win32 error {nativeError}. No retry.");
                error = status; return false;
            }
            status = $"One Rune U+{character.Value:X} sent as a trial; waiting for exact new canonical feedback.";
            error = null; return true;
        }
        catch (Exception ex) { Fault($"Unicode down failed: {ex.GetType().Name}: {ex.Message}"); error = status; return false; }
    }

    public bool TryRuneUp(Rune character, out string? error)
    {
        if (heldRune != character) return Refuse("Rune release does not match this backend's owned input.", out error);
        if (!ReleaseRune(out error)) { Fault(error!); return false; }
        FinishRune(); return true;
    }

    public bool TryCommitDown(WordSubmissionAttempt attempt, out string? error)
    {
        Update();
        if (!IsAvailable || last == null || pendingRune != null || pendingCommit != null || heldUnits.Count > 0)
            return Refuse("Verified full-word state is unavailable or earlier feedback is unresolved.", out error);
        var now = clock();
        if (attempt == null || attempt.Identity != last.Identity || attempt.TargetText != last.TargetText
            || last.CanonicalBuffer != last.TargetText || attempt.StartedAt > now || now - attempt.StartedAt > MaxAge)
            return Refuse("Submission does not match the fresh exact canonical full word.", out error);
        if (!NativeGuards(now, out error)) return Refuse(error!, out error);
        pendingCommit = attempt;
        var sent = evidence.Confirmed ? commit.TryCommitDown(attempt, out error)
            : commit.TryCalibrationCommitDown(attempt, last, now, out error);
        if (!sent) { Fault(error ?? "Commit transport failed; attempt retained without retry."); return false; }
        available = false;
        status = "One Return transport attempt sent; only an explicit matching game ACK can confirm it.";
        return true;
    }

    public bool TryCommitUp(WordSubmissionAttempt attempt, out string? error)
    {
        if (pendingCommit != attempt) return Refuse("Commit release does not match the pending attempt.", out error);
        if (!commit.TryCommitUp(attempt, out error)) { Fault(error ?? "Commit release failed."); return false; }
        FinishCommit(); return true;
    }

    public void Cancel()
    {
        available = false;
        if (pendingRune != null) pendingRune.Cancelled = true;
        var errors = new List<string>();
        if (!ReleaseRune(out var error) && error != null) errors.Add(error);
        try { commit.Cancel(); } catch (Exception ex) { errors.Add(ex.Message); }
        FinishRune(); FinishCommit();
        if (errors.Count > 0) { failed = true; status = string.Join(" ", errors); throw new InvalidOperationException(status); }
        status = pendingRune != null || pendingCommit != null
            ? "Owned keys released; unresolved feedback remains latched and cannot be resent."
            : "Owned keys released; a new verified context is required before input.";
    }

    private void ObserveRune(WordStateSnapshot snapshot, DateTimeOffset now)
    {
        var pending = pendingRune!;
        if (snapshot.Identity != pending.Identity || snapshot.TargetText != pending.Target)
        { Fault("Target changed before the pending Rune was confirmed."); return; }
        if (now - pending.StartedAt >= RuneTimeout) { Fault("Canonical Rune feedback timed out; no retry."); return; }
        if (snapshot.CanonicalBuffer == pending.Expected)
        {
            if (snapshot.ObservedAt <= pending.StartedAt) { Fault("Canonical Rune feedback predates the send."); return; }
            pending.Confirmed = true; FinishRune();
        }
        else if (snapshot.CanonicalBuffer != pending.Before) Fault("Canonical buffer changed by an unexpected amount; no correction or retry.");
    }

    private void ObserveCommit(WordStateSnapshot snapshot, DateTimeOffset now)
    {
        var attempt = pendingCommit!;
        var ack = snapshot.Acknowledgment;
        if (ack != null && ack.Identity == attempt.Identity && ack.AttemptId == attempt.AttemptId)
        {
            if (ack.ObservedAt <= attempt.StartedAt || ack.ObservedAt > snapshot.ObservedAt || ack.ObservedAt > now
                || ack.ObservedAt - attempt.StartedAt > CommitTimeout)
            { Fault("Matching game ACK has an invalid timestamp."); return; }
            if (ack.Kind != WordAcknowledgmentKind.Success) { Fault("Game did not explicitly accept the matching word submission."); return; }
            pendingAck = ack; evidence.Confirmed = true; FinishCommit();
        }
        else if (now - attempt.StartedAt >= CommitTimeout) Fault("No explicit matching game ACK arrived; submission remains unresolved without retry.");
    }

    private void FinishRune()
    {
        if (pendingRune is not { Confirmed: true } || heldUnits.Count != 0) return;
        ++ConfirmedRunes; pendingRune = null;
    }
    private void FinishCommit()
    {
        if (pendingCommit == null || pendingAck == null || commit.IsHoldingReturn) return;
        ++ConfirmedWords; pendingCommit = null; pendingAck = null;
    }

    private bool ValidObservation(WordStateSnapshot? snapshot, DateTimeOffset now) => snapshot != null
        && snapshot.Validation?.AllVerified == true && session.IsValid && snapshot.Identity.IsValid
        && snapshot.Identity.SessionId == session.GameSessionId && snapshot.ObservedAt <= now && now - snapshot.ObservedAt <= MaxAge
        && snapshot.CanonicalBuffer != null && (snapshot.CanonicalBuffer.Length == 0 || TargetText.TryValidate(snapshot.CanonicalBuffer, out _, out _));

    private static bool ValidSendingState(WordStateSnapshot snapshot) => snapshot.Phase == WordGamePhase.Active
        && snapshot.HasGameFocus && snapshot.HasInputFocus && !snapshot.CompositionActive
        && TargetText.TryValidate(snapshot.TargetText, out _, out _) && snapshot.TargetText.StartsWith(snapshot.CanonicalBuffer, StringComparison.Ordinal);

    private bool NativeGuards(DateTimeOffset now, out string? error)
    {
        error = null;
        try
        {
            if (!textNative.IsSupported || !controlNative.IsSupported) { error = "Word input requires a supported Windows x64 host."; return false; }
            var d = textNative.Diagnose();
            if (!d.NativeApiAvailable || d.KeyboardLayout != session.KeyboardLayout || d.WineVersion != session.WineVersion
                || d.ImeState != session.ImeState || d.ImeState is "Open" or "Unavailable")
            { error = "Native keyboard/runtime/IME context does not match this word session."; return false; }
            var composition = ime.Read(now);
            if (composition.Composition != WordImeCompositionState.Inactive || composition.ObservedAt > now
                || now - composition.ObservedAt > MaxAge || composition.IsImeOpen != false)
            { error = "Native IME composition is active or unknown; input is not permitted."; return false; }
            if (!textNative.IsGameFocused(out error)) return false;
            if (!controlNative.IsGameFocused(out error)) return false;
            if (textNative.HasPressedModifiers() || controlNative.HasPressedModifiers())
            { error = "Physical modifiers are pressed; input is not permitted."; return false; }
            return true;
        }
        catch (Exception ex) { error = $"Native word context query failed: {ex.GetType().Name}: {ex.Message}"; return false; }
    }

    private bool ReleaseRune(out string? error)
    {
        error = null;
        if (heldUnits.Count == 0) { heldRune = null; return true; }
        try
        {
            var units = heldUnits.ToArray(); var count = textNative.SendUnicode(units, true, out var nativeError);
            if (count != units.Length)
            {
                if (count < units.Length && count > 0) heldUnits.RemoveRange(0, (int)count);
                error = $"Rune release accepted {count}/{units.Length} events; Win32 error {nativeError}."; return false;
            }
            heldUnits.Clear(); heldRune = null; return true;
        }
        catch (Exception ex) { error = $"Rune release failed: {ex.GetType().Name}: {ex.Message}"; return false; }
    }

    private bool Refuse(string reason, out string? error) { error = status = reason; return false; }
    private void Fault(string reason)
    {
        failed = true; available = false;
        try { Cancel(); } catch (Exception ex) { reason += $" Cleanup: {ex.Message}"; }
        status = reason;
    }

    private sealed class RuneAttempt(TargetIdentity identity, string target, string before, string expected, Rune character, DateTimeOffset startedAt)
    {
        public TargetIdentity Identity { get; } = identity;
        public string Target { get; } = target;
        public string Before { get; } = before;
        public string Expected { get; } = expected;
        public Rune Character { get; } = character;
        public DateTimeOffset StartedAt { get; } = startedAt;
        public bool Confirmed;
        public bool Cancelled;
    }
    private sealed class SessionEvidence(CommitSessionContext session) : ICommitAcceptanceEvidenceSource
    {
        public bool Confirmed;
        public string Status => Confirmed ? "A real matching game ACK was consumed from the trusted reader."
            : "No matching game ACK has been consumed; native return values never grant this evidence.";
        public bool TryGetAcknowledgedSession(out CommitSessionContext acknowledged) { acknowledged = session; return Confirmed; }
    }
}
