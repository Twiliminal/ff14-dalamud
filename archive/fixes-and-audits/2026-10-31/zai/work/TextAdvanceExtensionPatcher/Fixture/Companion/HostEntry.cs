using Dalamud.Plugin;

namespace NpcTalkAuto;

public static class HostEntry
{
    public static int AttachCount { get; private set; }
    public static int DetachCount { get; private set; }
    public static int ActiveCount { get; private set; }

    public static IDisposable Attach(IDalamudPluginInterface pluginInterface)
    {
        AttachCount++;
        ActiveCount++;
        pluginInterface.Record("attach");
        return new Attachment(pluginInterface);
    }

    public static void Detach(IDisposable? instance) => instance?.Dispose();

    private sealed class Attachment(IDalamudPluginInterface pluginInterface) : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (disposed) throw new InvalidOperationException("Duplicate detach of one attachment");
            disposed = true;
            DetachCount++;
            ActiveCount--;
            pluginInterface.Record("detach");
        }
    }
}
