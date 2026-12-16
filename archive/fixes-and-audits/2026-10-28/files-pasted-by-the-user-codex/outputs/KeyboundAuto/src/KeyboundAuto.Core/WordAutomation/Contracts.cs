using System.Text;
using KeyboundAuto.Core.Reading;

namespace KeyboundAuto.Core.WordAutomation;

public enum WordGamePhase { Unknown, Inactive, Active, Completed, Failed }
public enum WordAcknowledgmentKind { Success, Failure }
public enum WordAutomationState { Idle, Detecting, Ready, Typing, VerifyBuffer, Committing, VerifyCommit, WaitNext, Paused, Completed, Error }

/// <summary>Every claim requires real, independently established game semantics; display observations do not supply these claims.</summary>
public sealed record WordDataValidation(bool StableIdentity, bool CanonicalBuffer, bool CompositionState,
    bool FocusState, bool SubmissionFeedback)
{
    public bool AllVerified => StableIdentity && CanonicalBuffer && CompositionState && FocusState && SubmissionFeedback;
    public static WordDataValidation Unverified { get; } = new(false, false, false, false, false);
}

/// <summary>A local correlation token. A reader must not fabricate a game acknowledgment by attaching this token to a clear/score change.</summary>
public sealed record WordSubmissionAttempt(string AttemptId, TargetIdentity Identity, string TargetText, DateTimeOffset StartedAt);
public sealed record WordSubmissionAcknowledgment(TargetIdentity Identity, string AttemptId,
    WordAcknowledgmentKind Kind, DateTimeOffset ObservedAt, string Detail = "");

/// <summary>
/// CanonicalBuffer is the verified game input buffer, not rendered IME/display text.
/// HasInputFocus is the current verified input-control focus, independently of the
/// game window being foreground. Older constructor calls conservatively default it off.
/// </summary>
public sealed record WordStateSnapshot(TargetIdentity Identity, string TargetText, string CanonicalBuffer,
    bool CompositionActive, bool HasGameFocus, WordDataValidation Validation, DateTimeOffset ObservedAt,
    WordGamePhase Phase = WordGamePhase.Active, WordSubmissionAcknowledgment? Acknowledgment = null, string Detail = "",
    bool HasInputFocus = false)
{
    public static WordStateSnapshot Unavailable(DateTimeOffset now, string reason) =>
        new(default, "", "", false, false, WordDataValidation.Unverified, now, WordGamePhase.Unknown, Detail: reason);
}

public interface IWordStateReader { WordStateSnapshot Read(); }

/// <summary>Immediate-return operations only. Cancel releases owned keys and must report cleanup failure by throwing.</summary>
public interface IWordInputBackend
{
    string Id { get; }
    string Status { get; }
    bool IsAvailable { get; }
    bool TryRuneDown(Rune character, out string? error);
    bool TryRuneUp(Rune character, out string? error);
    bool TryCommitDown(WordSubmissionAttempt attempt, out string? error);
    bool TryCommitUp(WordSubmissionAttempt attempt, out string? error);
    void Cancel();
}

public sealed class WordAutomationOptions
{
    public TimeSpan CharacterInterval { get; set; } = TimeSpan.FromMilliseconds(90);
    public TimeSpan KeyHold { get; set; } = TimeSpan.FromMilliseconds(16);
    public TimeSpan BufferTimeout { get; set; } = TimeSpan.FromMilliseconds(1500);
    public TimeSpan CommitTimeout { get; set; } = TimeSpan.FromSeconds(3);
    public TimeSpan MaxSnapshotAge { get; set; } = TimeSpan.FromMilliseconds(500);
    internal bool IsValid => CharacterInterval >= TimeSpan.Zero && CharacterInterval <= TimeSpan.FromSeconds(10)
        && KeyHold >= TimeSpan.Zero && KeyHold <= TimeSpan.FromSeconds(1)
        && BufferTimeout > KeyHold && BufferTimeout <= TimeSpan.FromSeconds(30)
        && CommitTimeout > KeyHold && CommitTimeout <= TimeSpan.FromSeconds(30)
        && MaxSnapshotAge > TimeSpan.Zero && MaxSnapshotAge <= TimeSpan.FromSeconds(5);
}
