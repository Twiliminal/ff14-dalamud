using System.Text;

namespace KeyboundAuto.Core.Reading;

/// <summary>Identity must come from observed game state, never a hash of the target text.</summary>
public readonly record struct TargetIdentity(string SessionId, long AddonGeneration, long Sequence, int Slot = 0)
{
    public bool IsValid => !string.IsNullOrWhiteSpace(SessionId) && AddonGeneration >= 0 && Sequence >= 0 && Slot >= 0;
}

public enum MiniGamePhase
{
    Unknown, Inactive, Preparing, Active, TargetComplete, Completed, Failed,
}

/// <summary>Detached managed data only. Character counts are Unicode scalar (Rune) counts.</summary>
public sealed record TargetSnapshot(
    TargetIdentity Identity,
    string Text,
    int EnteredCharacters,
    MiniGamePhase Phase,
    bool IsTrusted,
    DateTimeOffset ObservedAt,
    bool IsComplete = false,
    string Detail = "",
    int ActiveTargetCount = 1)
{
    public int CharacterCount => Text.EnumerateRunes().Count();
    public string Remaining => EnteredCharacters >= 0 && EnteredCharacters <= CharacterCount
        ? string.Concat(Text.EnumerateRunes().Skip(EnteredCharacters).Select(r => r.ToString()))
        : string.Empty;

    public static TargetSnapshot Unavailable(DateTimeOffset now, string reason) =>
        new(default, string.Empty, 0, MiniGamePhase.Unknown, false, now, Detail: reason, ActiveTargetCount: 0);
}

public interface ITargetReader
{
    TargetSnapshot Read();
}

/// <summary>Deterministic reader used by the offline harness; does not access a game.</summary>
public sealed class MockTargetReader : ITargetReader
{
    public TargetSnapshot Current { get; set; } = TargetSnapshot.Unavailable(DateTimeOffset.UnixEpoch, "Mock has no observation.");
    public TargetSnapshot Read() => Current;
}
