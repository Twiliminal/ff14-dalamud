namespace NpcTalkAuto.Core;

public readonly record struct TalkObservation(
    bool Enabled,
    bool LoggedIn,
    bool Visible,
    bool Ready,
    bool Cutscene35,
    bool Cutscene58,
    bool Cutscene78,
    bool Blocked,
    string Identity,
    bool Background = false,
    bool RetryUnchangedDialogue = false);

/// <summary>
/// Schedules one action per identity by default. Talk may opt into at most three
/// attempts; every attempt still requires a fresh observation from the caller.
/// </summary>
public sealed class AdvanceScheduler
{
    private const double MaximumFrameGapSeconds = 3;
    private string? currentIdentity;
    private double lastObservationAt;
    private double deadline;
    private double currentInterval;
    private bool consumed;
    private bool retryEnabled;
    private int attempts;
    private double retryDeadline;
    private const int MaximumDialogueAttempts = 3;

    public int AttemptNumber => attempts;
    public bool RetryLimitReached => retryEnabled && consumed && attempts >= MaximumDialogueAttempts;

    public bool ShouldAdvance(TalkObservation observation, double nowSeconds, double intervalSeconds)
    {
        if (!double.IsFinite(nowSeconds) ||
            !observation.Enabled || !observation.LoggedIn ||
            !observation.Visible || !observation.Ready ||
            observation.Cutscene35 || observation.Cutscene58 || observation.Cutscene78 ||
            observation.Blocked || string.IsNullOrEmpty(observation.Identity))
        {
            Reset();
            return false;
        }

        var interval = NormalizeInterval(intervalSeconds);
        retryEnabled = observation.RetryUnchangedDialogue;
        if (!string.Equals(currentIdentity, observation.Identity, System.StringComparison.Ordinal))
        {
            Begin(observation.Identity, nowSeconds, interval);
            return false;
        }

        var elapsedSinceObservation = nowSeconds - lastObservationAt;
        lastObservationAt = nowSeconds;

        // Foreground stalls restart the wait. Background throttling can exceed
        // three seconds every frame; each update still permits only one attempt.
        if (consumed)
        {
            if (!retryEnabled || attempts >= MaximumDialogueAttempts) return false;
            if (elapsedSinceObservation < 0 || (!observation.Background && elapsedSinceObservation > MaximumFrameGapSeconds) ||
                interval != currentInterval)
            {
                currentInterval = interval;
                retryDeadline = nowSeconds + System.Math.Max(interval, 0.5);
                return false;
            }
            if (nowSeconds < retryDeadline) return false;
            attempts++;
            retryDeadline = nowSeconds + System.Math.Max(interval, 0.5);
            return true;
        }

        if (elapsedSinceObservation < 0 || (!observation.Background && elapsedSinceObservation > MaximumFrameGapSeconds) ||
            interval != currentInterval)
        {
            Begin(observation.Identity, nowSeconds, interval);
            return false;
        }

        if (nowSeconds < deadline)
            return false;

        consumed = true;
        attempts = 1;
        retryDeadline = nowSeconds + System.Math.Max(interval, 0.5);
        return true;
    }

    public void Reset()
    {
        currentIdentity = null;
        lastObservationAt = 0;
        deadline = 0;
        currentInterval = 0;
        consumed = false;
        retryEnabled = false;
        attempts = 0;
        retryDeadline = 0;
    }

    public double RemainingSeconds(double nowSeconds)
    {
        if (currentIdentity is null || !double.IsFinite(nowSeconds) || consumed && (!retryEnabled || RetryLimitReached))
            return 0;

        return System.Math.Clamp((consumed ? retryDeadline : deadline) - nowSeconds, 0, 60);
    }

    private void Begin(string identity, double nowSeconds, double intervalSeconds)
    {
        currentIdentity = identity;
        lastObservationAt = nowSeconds;
        currentInterval = intervalSeconds;
        deadline = nowSeconds + intervalSeconds;
        consumed = false;
        attempts = 0;
        retryDeadline = 0;
    }

    private static double NormalizeInterval(double value)
    {
        if (double.IsNaN(value))
            return 1;

        return System.Math.Clamp(value, 0.1, 60);
    }
}
