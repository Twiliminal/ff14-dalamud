namespace NpcTalkAuto.Core;

public readonly record struct DialogueObservation(
    bool InCutscene,
    bool NpcEnabled,
    bool CutsceneEnabled,
    bool LoggedIn,
    bool Visible,
    bool Ready,
    bool Blocked,
    string Identity,
    bool Background = false);

public sealed class DialogueAdvanceScheduler
{
    private readonly AdvanceScheduler timer = new();

    public bool ShouldAdvance(DialogueObservation observation, double nowSeconds, double intervalSeconds)
    {
        if (string.IsNullOrEmpty(observation.Identity))
        {
            Reset();
            return false;
        }
        var enabled = observation.InCutscene ? observation.CutsceneEnabled : observation.NpcEnabled;
        return timer.ShouldAdvance(new TalkObservation(enabled, observation.LoggedIn,
            observation.Visible, observation.Ready, false, false, false, observation.Blocked,
            (observation.InCutscene ? "cutscene:" : "npc:") + observation.Identity, observation.Background, true), nowSeconds, intervalSeconds);
    }

    public void Reset() => timer.Reset();
    public double RemainingSeconds(double nowSeconds) => timer.RemainingSeconds(nowSeconds);
    public int AttemptNumber => timer.AttemptNumber;
    public bool RetryLimitReached => timer.RetryLimitReached;
}
