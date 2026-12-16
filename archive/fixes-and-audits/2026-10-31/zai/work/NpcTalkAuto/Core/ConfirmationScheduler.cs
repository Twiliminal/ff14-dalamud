namespace NpcTalkAuto.Core;

public static class ConfirmationPolicy
{
    public const string SupportedPrompt = "要等同伴们回来吗？";

    public static bool IsSupportedPrompt(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return false;
        // Exact fallbacks also cover a popup that was open before plugin reload.
        var normalized = string.Concat(prompt.Where(c => !char.IsWhiteSpace(c))).TrimEnd('？', '?');
        return normalized is "要等同伴们回来吗" or "要等待莱楠吗";
    }
}

public readonly record struct ConfirmationObservation(
    bool Enabled,
    bool LoggedIn,
    bool Visible,
    bool Ready,
    bool YesEnabled,
    bool Blocked,
    string Prompt,
    string Identity,
    bool HasQuestDecision = false,
    bool Background = false);

public sealed class ConfirmationScheduler
{
    private readonly AdvanceScheduler timer = new();

    public bool ShouldConfirm(ConfirmationObservation observation, double nowSeconds, double intervalSeconds)
    {
        if (string.IsNullOrEmpty(observation.Identity) || string.IsNullOrWhiteSpace(observation.Prompt) || !observation.YesEnabled ||
            !(observation.HasQuestDecision || ConfirmationPolicy.IsSupportedPrompt(observation.Prompt)))
        {
            Reset();
            return false;
        }
        return timer.ShouldAdvance(new TalkObservation(
            observation.Enabled, observation.LoggedIn, observation.Visible, observation.Ready,
            false, false, false, observation.Blocked,
            observation.Identity + "\u001f" + observation.Prompt, observation.Background), nowSeconds, intervalSeconds);
    }

    public void Reset() => timer.Reset();
    public double RemainingSeconds(double nowSeconds) => timer.RemainingSeconds(nowSeconds);
}
