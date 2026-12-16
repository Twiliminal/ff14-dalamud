#nullable disable
using System;
using Dalamud.Configuration;
using Dalamud.Plugin;

namespace KeyboundAuto;

[Serializable]
public class Configuration : IPluginConfiguration
{
	public int Version { get; set; } = 1;

	public bool Enabled { get; set; }

	public int Interval { get; set; } = 800;

	public int IntervalFluctuation { get; set; } = 10;

	public bool AntiAfkEnabled { get; set; } = true;

	public int AntiAfkInterval { get; set; } = 45;

	public bool AutoDutyEnabled { get; set; }

	public int RegistrationConfirmVirtualKey { get; set; } = RegistrationConfirmKey.DefaultVirtualKey;

	public bool AutomaticDiagnostics { get; set; } = true;

	public string Region { get; set; } = "CN";

	// Read the names saved by the earlier KeyboundAuto releases. Setter-only aliases
	// are not written back; subsequent saves use the original KeyKing setting names.
	public int WordIntervalMs { set => Interval = value; }
	public int IntervalFluctuationPercent { set => IntervalFluctuation = value; }
	public int AntiAfkIntervalSeconds { set => AntiAfkInterval = value; }

	public void Initialize(IDalamudPluginInterface pluginInterface)
	{
	}

	public void Save()
	{
		Service.PluginInterface.SavePluginConfig(this);
	}
}
