using System.Diagnostics;
using Dalamud.Plugin;

namespace QuestionableCreditsGuard;

public static class HostEntry
{
    public static IDisposable? Attach(IDalamudPluginInterface pluginInterface)
    {
        try { return new Guard(pluginInterface); }
        catch (Exception exception)
        {
            try
            {
                if (Services.Log is { } log)
                    log.Warning(exception, "Questionable credits guard unavailable; original Questionable behavior continues");
                else Trace.TraceWarning("Questionable credits guard unavailable: {0}", exception);
            }
            catch { }
            return null;
        }
    }

    public static async ValueTask DetachAfter(ValueTask originalDispose, IDisposable? guard)
    {
        try { await originalDispose.ConfigureAwait(false); }
        finally
        {
            try { guard?.Dispose(); }
            catch (Exception exception)
            {
                // Preserve the original disposal's success, failure or cancellation.
                // The normal Guard also reports its own unregister failure through Dalamud.
                try { Trace.TraceError("Could not detach Questionable credits guard: {0}", exception); }
                catch { }
            }
        }
    }
}
