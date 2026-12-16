namespace NpcTalkAuto.Core;

public static class SettingsEditingGate
{
    public static bool ShouldBlock(bool windowOpen, bool ownInputActive, bool background, double observedAt, double now)
    {
        return windowOpen && ownInputActive && !background &&
            double.IsFinite(observedAt) && double.IsFinite(now) &&
            now >= observedAt && now - observedAt <= 0.5;
    }
}
