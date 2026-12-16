namespace Dalamud.Plugin
{
    public interface IDalamudPluginInterface { }
}

namespace QuestionableCreditsGuard
{
    // HostEntry's native-dependent construction is outside these lifecycle/policy tests.
    // Actual production GuardPolicy.cs and HostEntry.cs are compiled into this test binary.
    internal static class Services { public static TestLog? Log { get; set; } }
    internal sealed class TestLog { public void Warning(Exception _, string message) { } }
    internal sealed class Guard : IDisposable
    {
        public static Exception? ConstructorFailure { get; set; }
        public Guard(Dalamud.Plugin.IDalamudPluginInterface _) { if (ConstructorFailure is {} error) throw error; }
        public void Dispose() { }
    }
}
