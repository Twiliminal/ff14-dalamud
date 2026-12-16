using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ECommons.DalamudServices;
using PandorasBox.FeaturesSetup;

namespace PandorasBox.Features;

public class FeatureProvider : IDisposable
{
	public bool Disposed { get; protected set; }

	public List<BaseFeature> Features { get; } = new List<BaseFeature>();

	public Assembly Assembly { get; init; }

	public FeatureProvider(Assembly assembly)
	{
		Assembly = assembly;
	}

	public virtual void LoadFeatures()
	{
		foreach (Type item in from x in Assembly.GetTypes()
			where x.IsSubclassOf(typeof(Feature)) && !x.IsAbstract
			select x)
		{
			try
			{
				Feature feature = (Feature)Activator.CreateInstance(item);
				feature.InterfaceSetup(PandorasBox.P, Svc.PluginInterface, PandorasBox.Config, this);
				feature.Setup();
				if (((feature.Ready && PandorasBox.Config.EnabledFeatures.Contains(item.Name)) || feature.FeatureType == FeatureType.Commands) && !feature.FeatureDisabled)
				{
					feature.Enable();
				}
				Features.Add(feature);
			}
			catch (Exception ex)
			{
				Svc.Log.Error(ex, "Feature not loaded: " + item.Name, Array.Empty<object>());
			}
		}
	}

	public void UnloadFeatures()
	{
		foreach (BaseFeature feature in Features)
		{
			if (feature.Enabled || feature.FeatureType == FeatureType.Commands)
			{
				try
				{
					feature.Disable();
				}
				catch (Exception ex)
				{
					Svc.Log.Error(ex, "Cannot disable " + feature.Name, Array.Empty<object>());
				}
			}
		}
		Features.Clear();
	}

	public void Dispose()
	{
		GC.SuppressFinalize(this);
		UnloadFeatures();
		Disposed = true;
	}
}
