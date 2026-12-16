using KeyboundAuto.Core.Reading;
using KeyboundAuto.Core.WordAutomation;

namespace KeyboundAuto.Input;

/// <summary>Scope of previously verified native-submit acceptance; not a game result itself.</summary>
public readonly record struct CommitSessionContext(string PluginSessionId, string GameSessionId,
    string RuntimeFingerprint, string KeyboardLayout, string WineVersion, string ImeState)
{
    public bool IsValid => !string.IsNullOrWhiteSpace(PluginSessionId)
        && !string.IsNullOrWhiteSpace(GameSessionId) && !string.IsNullOrWhiteSpace(RuntimeFingerprint)
        && !string.IsNullOrWhiteSpace(KeyboardLayout) && !string.IsNullOrWhiteSpace(ImeState);
}

/// <summary>
/// Future client integration must return a session only after a native commit attempt was
/// causally matched with an explicit trusted game submission ACK in that same session.
/// A successful SendInput return, a cleared text node or a score delta is insufficient.
/// No production implementation granting this evidence is supplied by this project.
/// </summary>
public interface ICommitAcceptanceEvidenceSource
{
    string Status { get; }
    bool TryGetAcknowledgedSession(out CommitSessionContext session);
}

/// <summary>
/// Experimental Windows/Wine VK_RETURN transport. It is not wired into the live plugin.
/// Default readiness is false and native success never grants game-acceptance evidence.
/// Composition state, full buffer verification and per-attempt game ACK belong to the
/// word protocol coordinator, which must release on a later Framework tick.
/// Down, up and cancellation calls must be serialized on the coordinator's Framework thread.
/// </summary>
public sealed class CommitInputBackend
{
    public const int MaximumSessionAttempts = 1024;
    private readonly IWin32ControlApi native;
    private readonly ICommitAcceptanceEvidenceSource evidence;
    private readonly CommitSessionContext session;
    private readonly HashSet<string> attemptedIds = new(StringComparer.Ordinal);
    private WordSubmissionAttempt? heldAttempt;
    private bool failed;
    private string status = "Commit disabled: no session-matched actual game acceptance evidence source is connected.";

    public CommitInputBackend(CommitSessionContext session, IWin32ControlApi? native = null,
        ICommitAcceptanceEvidenceSource? evidence = null)
    {
        this.session = session;
        this.native = native ?? new Win32InputApi();
        this.evidence = evidence ?? MissingEvidence.Instance;
    }

    public string Id => "VK_RETURN commit (experimental Windows/Wine; unwired)";
    public string Status => status;
    public bool IsAvailable => CheckEvidence(out _);
    public bool IsHoldingReturn => heldAttempt is not null;
    public CommitSessionContext Session => session;

    public bool TryCommitDown(WordSubmissionAttempt attempt, out string? error)
    {
        if (!CheckEvidence(out error)) return Refuse(error!, out error);
        return TrySendDown(attempt, calibration: false, out error);
    }

    /// <summary>
    /// A single experimental native Return transport attempt, before native acceptance is
    /// established. This requires a fully validated canonical word snapshot, never a UI
    /// display observation or a caller-supplied enable flag. It does not create evidence or
    /// make IsAvailable true. A future calibration coordinator must schedule the release
    /// and match an actual client ACK independently. This entry is not connected to the UI.
    /// </summary>
    public bool TryCalibrationCommitDown(WordSubmissionAttempt attempt, WordStateSnapshot snapshot,
        DateTimeOffset now, out string? error)
    {
        if (attempt is null || snapshot is null || snapshot.Validation is null || !snapshot.Validation.AllVerified
            || snapshot.Phase != WordGamePhase.Active || !snapshot.Identity.IsValid
            || snapshot.Identity != attempt.Identity || snapshot.Identity.SessionId != session.GameSessionId
            || !TargetText.TryValidate(snapshot.TargetText, out _, out _)
            || !string.Equals(snapshot.TargetText, attempt.TargetText, StringComparison.Ordinal)
            || !string.Equals(snapshot.CanonicalBuffer, snapshot.TargetText, StringComparison.Ordinal)
            || snapshot.CompositionActive || !snapshot.HasGameFocus || !snapshot.HasInputFocus)
            return Refuse("Calibration requires a fully validated active same-session target, exact canonical full-word buffer, inactive composition and verified input/game focus.", out error);
        var maxAge = TimeSpan.FromMilliseconds(500);
        if (snapshot.ObservedAt > now || now - snapshot.ObservedAt > maxAge
            || attempt.StartedAt > now || now - attempt.StartedAt > maxAge)
            return Refuse("Calibration snapshot and attempt must both be fresh within 500 ms and cannot be from the future.", out error);
        return TrySendDown(attempt, calibration: true, out error);
    }

    private bool TrySendDown(WordSubmissionAttempt attempt, bool calibration, out string? error)
    {
        if (!CheckHostAndSession(out error)) return Refuse(error!, out error);
        if (heldAttempt is not null) return Refuse("This backend already owns a Return down event.", out error);
        if (attempt is null || string.IsNullOrWhiteSpace(attempt.AttemptId) || attempt.AttemptId.Length > 128 || !attempt.Identity.IsValid
            || attempt.Identity.SessionId != session.GameSessionId
            || !TargetText.TryValidate(attempt.TargetText, out _, out _))
            return Refuse("Submission attempt identity, session or target text is invalid.", out error);
        if (attemptedIds.Contains(attempt.AttemptId))
            return Refuse("This submission attempt already sent or may have sent Return. No down retry is allowed.", out error);
        if (attemptedIds.Count >= MaximumSessionAttempts)
            return Refuse("Session attempt history reached its bound; no further Return down events are permitted.", out error);
        try
        {
            if (!CheckNativeContext(out error)) return Refuse(error!, out error);
            if (!native.IsGameFocused(out var reason)) return Refuse(reason, out error);
            if (native.HasPressedModifiers()) return Refuse("Release physical modifier keys before submitting.", out error);
            if (native.IsReturnPressed()) return Refuse("Physical Return is already pressed; the backend will not acquire or release it.", out error);
            if (!native.IsGameFocused(out reason)) return Refuse(reason, out error);
            // The OS input queue has no atomic 'send only if foreground HWND is unchanged' option.
            // Latch before entering native code: an exception cannot prove zero insertion.
            attemptedIds.Add(attempt.AttemptId);
            heldAttempt = attempt;
            var count = native.SendControl(Win32InputApi.ReturnVirtualKey, false, out var nativeError);
            if (count != 1)
            {
                if (count == 0) heldAttempt = null;
                failed = true;
                status = $"Return down accepted {count}/1 native events; Win32 error {nativeError}. No down retry.";
                if (heldAttempt is not null) ReleaseOwned(out _);
                error = status;
                return false;
            }
            status = $"{(calibration ? "Experimental calibration" : "Return")} down sent for attempt {attempt.AttemptId}; game acceptance has not been inferred.";
            return true;
        }
        catch (Exception ex)
        {
            failed = true;
            status = $"Commit native down failed: {ex.GetType().Name}: {ex.Message}";
            if (heldAttempt is not null) ReleaseOwned(out _);
            error = status;
            return false;
        }
    }

    public bool TryCommitUp(WordSubmissionAttempt attempt, out string? error)
    {
        if (heldAttempt is null || attempt is null || heldAttempt != attempt)
            return Refuse("Return release does not match this backend's owned submission attempt.", out error);
        return ReleaseOwned(out error);
    }

    public void Cancel()
    {
        if (!ReleaseOwned(out var error)) throw new InvalidOperationException(error ?? "Unable to release owned Return.");
    }

    private bool CheckEvidence(out string? error)
    {
        if (!CheckHostAndSession(out error)) return false;
        try
        {
            if (!evidence.TryGetAcknowledgedSession(out var acknowledged) || acknowledged != session || !acknowledged.IsValid)
            { error = $"No session-matched actual client commit acceptance evidence: {evidence.Status}"; return false; }
            if (!CheckNativeContext(out error)) return false;
        }
        catch (Exception ex)
        { error = $"Commit evidence source failed: {ex.GetType().Name}: {ex.Message}"; return false; }
        return true;
    }

    private bool CheckHostAndSession(out string? error)
    {
        error = null;
        if (failed) { error = status; return false; }
        if (!session.IsValid || !native.IsSupported)
        { error = "A valid session and a Windows x64 host (including Wine) are required."; return false; }
        return true;
    }

    private bool CheckNativeContext(out string? error)
    {
        var diagnostics = native.Diagnose();
        if (!diagnostics.NativeApiAvailable || diagnostics.KeyboardLayout != session.KeyboardLayout
            || diagnostics.WineVersion != session.WineVersion || diagnostics.ImeState != session.ImeState
            || diagnostics.ImeState is "Open" or "Unavailable")
        {
            error = "Native runtime, keyboard layout or IME context differs from session acceptance evidence.";
            return false;
        }
        error = null;
        return true;
    }

    private bool ReleaseOwned(out string? error)
    {
        error = null;
        if (heldAttempt is null) return true;
        try
        {
            // Cleanup sends only our owned Return up, even after focus loss. No Escape,
            // text, modifier release or new Return down is issued by cancellation.
            var count = native.SendControl(Win32InputApi.ReturnVirtualKey, true, out var nativeError);
            if (count != 1)
            {
                failed = true;
                error = status = $"Return release accepted {count}/1 native events; Win32 error {nativeError}.";
                return false;
            }
            heldAttempt = null;
            return true;
        }
        catch (Exception ex)
        {
            failed = true;
            error = status = $"Commit native release failed: {ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }

    private bool Refuse(string reason, out string? error)
    {
        error = status = reason;
        return false;
    }

    private sealed class MissingEvidence : ICommitAcceptanceEvidenceSource
    {
        public static MissingEvidence Instance { get; } = new();
        public string Status => "No real submission ACK adapter is implemented.";
        public bool TryGetAcknowledgedSession(out CommitSessionContext session) { session = default; return false; }
    }
}
