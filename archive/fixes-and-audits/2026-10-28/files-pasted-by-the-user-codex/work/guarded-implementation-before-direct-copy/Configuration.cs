using Dalamud.Configuration;

namespace KeyboundAuto;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 2;
    public int CharacterIntervalMs { get; set; } = 100;
    public int WordIntervalMs { get; set; } = 800;
    public int IntervalFluctuationPercent { get; set; } = 10;
    public bool AntiAfkEnabled { get; set; }
    public int AntiAfkIntervalSeconds { get; set; } = 45;
    public bool AutoDutyEnabled { get; set; }
    public bool KeyKingTimingImported { get; set; }
    public string Region { get; set; } = "CN";
    public bool AutomaticDiagnostics { get; set; } = true;
    // Typing is never persisted: each plugin load needs a new explicit start.
}
