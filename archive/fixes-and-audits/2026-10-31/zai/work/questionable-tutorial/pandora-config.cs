using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Dalamud.Plugin;

namespace PandorasBox;

[Serializable]
public class Configuration : IPluginConfiguration
{
	public List<string> EnabledFeatures = new List<string>();

	public bool DisabledTheme;

	[NonSerialized]
	private IDalamudPluginInterface? pluginInterface;

	public int Version { get; set; }

	public void Initialize(IDalamudPluginInterface pluginInterface)
	{
		this.pluginInterface = pluginInterface;
	}

	public void Save()
	{
		pluginInterface.SavePluginConfig((IPluginConfiguration)(object)this);
	}
}
