using System.Reflection;

// Common is shared by MobFarmer and Automator. Only a handoff initiated by
// the farmer owns a CE session. Manual event sessions retain their full rules.
public static class CampPatrol
{
    public static object Filler;
    public static bool FarmRunning;
    // Only the early island-session hook may change this flag.
    public static bool IslandHeld;
    static bool ce, seen;
    static long calm, nextCheck, lastCe;
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static object Field(object o, string name) =>
        o?.GetType().GetField("<" + name + ">P", Flags)?.GetValue(o);
    static object Get(object o, string name) => o?.GetType().GetProperty(name, Flags)?.GetValue(o);
    static object Call(object o, string name) => o?.GetType().GetMethod(name, Flags)?.Invoke(o, null);

    public static bool CeOnly() => ce;
    public static bool AllowFiller(bool enabled) => enabled && !ce;
    public static void Reset()
    {
        ce = seen = false;
        calm = nextCheck = 0;
    }

    // This probe is relatively expensive. Don't request it every draw/update.
    static bool Ready() => Call(Field(Filler, "startableActivities"), "HasStartableCriticalEncounter") is true;

    public static bool TryCe(object farmer, long now)
    {
        if (ce || now < nextCheck || now - lastCe < 5000) return false;
        nextCheck = now + 900;
        var auto = Field(Filler, "automator");
        if (Get(auto,"IsActive") is not false ||
            Get(Field(Filler,"automatorConfig"),"ShouldDoCriticalEncounters") is not true ||
            !Ready()) return false;
        // Set before Toggle so the first event update cannot opt into pots.
        ce = true;
        seen = false;
        calm = 0;
        lastCe = now;
        try { Call(auto, "Toggle"); }
        finally
        {
            if (Get(auto,"IsIllegalMode") is not true || Get(farmer,"Running") is not false) Reset();
        }
        return ce;
    }

    public static void ReturnAfterCe(object farmer, long now, bool safe, bool gold)
    {
        if (!ce) return;
        var auto = Field(Filler, "automator");
        if (Get(auto,"IsIllegalMode") is not true || Get(farmer,"Running") is not false)
        {
            Reset();
            return;
        }
        string state = Get(auto,"CurrentState")?.ToString();
        if (state == "InCriticalEncounter") seen = true;
        if (!safe || state is not (null or "Idle" or "ChoosingActivity" or "Entry" or "Returning"))
        {
            calm = 0;
            return;
        }
        if (now < nextCheck) return;
        nextCheck = now + 500;
        if (!gold && Ready()) { calm = 0; return; }
        if (calm == 0) calm = now;
        if (now - calm < (seen ? 2000 : 7500)) return;
        Call(auto,"Toggle");
        Reset();
        lastCe = now;
        if (Get(auto,"IsIllegalMode") is false && Get(farmer,"Running") is false) Call(farmer,"Toggle");
    }
}
