using Dalamud.IoC;
using Dalamud.Plugin.Services;

namespace QuestionableCreditsGuard;

internal sealed class Services
{
    [PluginService] public static IAddonLifecycle Lifecycle { get; private set; } = null!;
    [PluginService] public static ISigScanner Scanner { get; private set; } = null!;
    [PluginService] public static IPluginLog Log { get; private set; } = null!;
}
