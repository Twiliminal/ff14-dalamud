namespace KeyboundAuto.Core.Automation;

public sealed class AutomationOptions
{
    public TimeSpan CharacterInterval { get; set; } = TimeSpan.FromMilliseconds(90);
    public TimeSpan KeyHold { get; set; } = TimeSpan.FromMilliseconds(16);
    public TimeSpan FeedbackTimeout { get; set; } = TimeSpan.FromMilliseconds(1500);
    public TimeSpan MaxSnapshotAge { get; set; } = TimeSpan.FromMilliseconds(500);

    internal bool IsValid => CharacterInterval >= TimeSpan.Zero
        && CharacterInterval <= TimeSpan.FromSeconds(10)
        && KeyHold >= TimeSpan.Zero && KeyHold <= TimeSpan.FromSeconds(1)
        && FeedbackTimeout > KeyHold && FeedbackTimeout <= TimeSpan.FromSeconds(30)
        && MaxSnapshotAge > TimeSpan.Zero && MaxSnapshotAge <= TimeSpan.FromSeconds(5);
}

public enum AutomationState
{
    IDLE, DETECTING, READY, TYPING, VERIFYING, WAITING_NEXT, PAUSED, COMPLETED, ERROR,
}
