namespace NpcTalkAuto.Core;

public readonly record struct ChoiceObservation(
    bool InCutscene,
    bool NpcEnabled,
    bool CutsceneEnabled,
    bool LoggedIn,
    bool Ready,
    bool Blocked,
    string AddonName,
    string Identity,
    bool Background = false);

/// <summary>
/// Schedules one first-option selection per fresh, whitelisted menu identity.
/// The caller supplies fresh visibility, readiness and first-item checks, and
/// performs those checks again immediately before dispatching the callback.
/// </summary>
public sealed class ChoiceScheduler
{
    private readonly AdvanceScheduler timer = new();

    public bool ShouldSelect(ChoiceObservation observation, double nowSeconds, double intervalSeconds)
    {
        var supported = observation.AddonName is "SelectString" or "SelectIconString" ||
            observation.InCutscene && observation.AddonName == "CutSceneSelectString";
        var enabled = observation.InCutscene ? observation.CutsceneEnabled : observation.NpcEnabled;
        if (!supported || !enabled || string.IsNullOrEmpty(observation.Identity))
        {
            Reset();
            return false;
        }

        // Crossing between ordinary dialogue and a cutscene cannot inherit an
        // overdue timer, even if the native menu pointer and labels are reused.
        var identity = (observation.InCutscene ? "cutscene:" : "npc:") +
            observation.AddonName + ":" + observation.Identity;
        return timer.ShouldAdvance(new TalkObservation(
            true, observation.LoggedIn, observation.Ready, observation.Ready,
            false, false, false, observation.Blocked, identity, observation.Background), nowSeconds, intervalSeconds);
    }

    public void Reset() => timer.Reset();
    public double RemainingSeconds(double nowSeconds) => timer.RemainingSeconds(nowSeconds);
}
