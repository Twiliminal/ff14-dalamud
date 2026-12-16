using Dalamud.Plugin;

namespace NpcTalkAuto;

/// <summary>Entry point for the local TextAdvance extension. No second Dalamud registration is needed.</summary>
public static class HostEntry
{
    public static void Detach(IDisposable? extension)
    {
        try { extension?.Dispose(); }
        catch (Exception ex) { Services.Log.Error(ex, "Could not completely detach NPC dialogue extension"); }
    }

    public static IDisposable? Attach(IDalamudPluginInterface pluginInterface)
    {
        if (pluginInterface.InstalledPlugins.Any(p => p.InternalName == "NpcTalkAuto" && p.IsLoaded))
            return null;
        try { return new Plugin(pluginInterface); }
        catch (Exception ex)
        {
            // Keep the host available even if the optional extension cannot initialize.
            pluginInterface.Create<Services>();
            Services.Log.Error(ex, "NPC dialogue extension did not initialize; TextAdvance continues without it");
            return null;
        }
    }
}
