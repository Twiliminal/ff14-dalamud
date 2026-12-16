namespace KeyboundAuto.Automation;

/// <summary>Text/correlation scope for the CN Keybound Brawler duty flow.</summary>
internal static class AutoDutyPolicy
{
    public const string DutyName = "魔光键影";
    public const string RegistrationNpc = "报名登记员";
    private static readonly string[] ReverseIntents = ["取消", "放弃", "退出", "拒绝", "停止参加", "不参加", "不再参加"];

    public static bool IsDutyTitle(string? title) =>
        !string.IsNullOrEmpty(title) && title.Contains(DutyName, StringComparison.Ordinal);

    // Generic "participate" prompts are not sufficient. A prompt without the duty
    // title must have an explicit parent/host link to our own recent KTG request.
    public static bool IsParticipationPrompt(string? prompt, bool hasRecentRequest, bool hasMatchingParent) =>
        !string.IsNullOrEmpty(prompt) && prompt.Contains("参加", StringComparison.Ordinal)
        && !ReverseIntents.Any(word => prompt.Contains(word, StringComparison.Ordinal))
        && (IsDutyTitle(prompt) || (hasRecentRequest && hasMatchingParent));
}


/// <summary>One registration request per visible window, with a seven-second retry if it stays open.</summary>
internal sealed class AutoDutyApplicationSchedule
{
    private readonly record struct WindowKey(nint Address, ushort AddonId, string Label);
    private WindowKey? lastWindow;
    private DateTimeOffset? lastSentAt;
    public static TimeSpan RetryInterval => TimeSpan.FromSeconds(7);

    public bool CanSend(nint address, ushort addonId, string label, DateTimeOffset now)
    {
        var key = new WindowKey(address, addonId, label);
        if (lastWindow != key || lastSentAt is null) return true;
        return now >= lastSentAt.Value && now - lastSentAt.Value >= RetryInterval;
    }

    public void MarkSent(nint address, ushort addonId, string label, DateTimeOffset now)
    { lastWindow = new(address, addonId, label); lastSentAt = now; }

    public void Clear() { lastWindow = null; lastSentAt = null; }
}
