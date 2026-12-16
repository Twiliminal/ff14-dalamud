using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ComplexTweaks.Attributes;
using ComplexTweaks.Configuration;
using ComplexTweaks.Services;
using ComplexTweaks.TweakSystem;
using ComplexTweaks.UI;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.Configuration;
using ECommons.SimpleGui;
using ECommons.Singletons;
using clib;
using clib.Services;

namespace ComplexTweaks;

public class Plugin : IDalamudPlugin, IDisposable
{
	[CompilerGenerated]
	private static class <>O
	{
		public static NotifyCollectionChangedEventHandler <0>__OnChange;

		public static ActivePluginsChangedDelegate <1>__OnPluginsChanged;
	}

	private const string Command = "/cbt";

	public static readonly HashSet<Tweak> Tweaks = new HashSet<Tweak>();

	public readonly bool IsLocalCs;

	public static string Name => "CBT";

	public static Plugin P { get; private set; } = null;

	public static Config C { get; private set; } = null;

	public string VersionString => Svc.Interface.Manifest.AssemblyVersion.ToString(2);

	public Plugin(IDalamudPluginInterface pluginInterface, IDataManager data, ISigScanner sigs)
	{
		//IL_010c: Unknown result type (might be due to invalid IL or missing references)
		//IL_012b: Expected Obj, but got Unknown
		//IL_01c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ca: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d0: Expected Obj, but got Unknown
		P = this;
		ECommonsMain.Init(pluginInterface, P, ECommons.Module.DalamudReflector, ECommons.Module.ObjectFunctions);
		CLibMain.Init(pluginInterface, P, CLibModule.Automation);
		EzConfig.DefaultSerializationFactory = new YamlFactory();
		C = EzConfig.Init<Config>();
		IMigration[] array = new IMigration[2]
		{
			new V3(),
			new V4()
		};
		foreach (IMigration migration in array)
		{
			if (C.Version < migration.Version)
			{
				Svc.Log.Info($"Migrating from config version {C.Version} to {migration.Version}", Array.Empty<object>());
				Config config = C;
				migration.Migrate(ref config);
				C = config;
				C.Version = migration.Version;
			}
		}
		EzCmd.Add("/cbt", OnCommand, "Opens the " + Name + " menu");
		EzConfigGui.Init(new HaselWindow(), null, Name + " v" + P.VersionString);
		EzConfigGui.WindowSystem.AddWindow((IWindow)(object)new DebugWindow());
		SingletonServiceManager.Initialize(typeof(Service));
		Svc.Framework.RunOnFrameworkThread((Action)InitializeTweaks);
		C.EnabledTweaks.CollectionChanged += OnChange;
		IDalamudPluginInterface val = Svc.Interface;
		ActivePluginsChangedDelegate val2 = <>O.<1>__OnPluginsChanged;
		if (val2 == null)
		{
			ActivePluginsChangedDelegate val3 = OnPluginsChanged;
			<>O.<1>__OnPluginsChanged = val3;
			val2 = val3;
		}
		val.ActivePluginsChanged += val2;
	}

	public static void OnChange(object? sender, NotifyCollectionChangedEventArgs e)
	{
		foreach (Tweak tweak in Tweaks)
		{
			if (C.EnabledTweaks.Contains(tweak.InternalName) && !tweak.Enabled)
			{
				GenericHelpers.TryExecute(tweak.EnableInternal);
			}
			else if ((!C.EnabledTweaks.Contains(tweak.InternalName) && tweak.Enabled) || (tweak.Enabled && tweak.IsDebug && !C.ShowDebug))
			{
				tweak.DisableInternal();
			}
			EzConfig.Save();
		}
	}

	private static void OnPluginsChanged(IActivePluginsChangedEventArgs args)
	{
		foreach (Tweak tweak in Tweaks)
		{
			if (C.EnabledTweaks.Contains(tweak.InternalName) && !tweak.Enabled && !tweak.Outdated && !tweak.Disabled && tweak.CanBeEnabled())
			{
				GenericHelpers.TryExecute(tweak.EnableInternal);
			}
			if (tweak.Enabled && !tweak.CanBeEnabled())
			{
				GenericHelpers.TryExecute(() =>
				{
					tweak.DisableInternal();
				});
			}
			if (tweak.Enabled && tweak.CanBeEnabled())
			{
				GenericHelpers.TryExecute(tweak.RefreshCommands);
			}
		}
	}

	public void Dispose()
	{
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00aa: Expected Obj, but got Unknown
		foreach (Tweak tweak in Tweaks)
		{
			Svc.Log.Debug("Disposing " + tweak.InternalName, Array.Empty<object>());
			GenericHelpers.TryExecute(tweak.DisposeInternal);
		}
		C.EnabledTweaks.CollectionChanged -= OnChange;
		IDalamudPluginInterface val = Svc.Interface;
		ActivePluginsChangedDelegate val2 = <>O.<1>__OnPluginsChanged;
		if (val2 == null)
		{
			ActivePluginsChangedDelegate val3 = OnPluginsChanged;
			<>O.<1>__OnPluginsChanged = val3;
			val2 = val3;
		}
		val.ActivePluginsChanged -= val2;
		CLibMain.Dispose();
		ECommonsMain.Dispose();
	}

	private void OnCommand(string command, string args)
	{
		if (args.Length == 0)
		{
			Window? window = EzConfigGui.Window;
			if (window != null)
			{
				window.Toggle();
			}
			return;
		}
		string[] array = args.Split(' ');
		string obj = array[0];
		string[] @params = array.Skip(1).ToArray();
		string text = obj;
		if (text == null)
		{
			return;
		}
		if (!text.StartsWith('d') || text.EqualsIgnoreCase("disable"))
		{
			switch (text)
			{
			case "enable":
			{
				Tweak tweak = Tweaks.FirstOrDefault((Tweak t) => t.InternalName == @params[0]);
				if (tweak != null && !C.EnabledTweaks.Contains(tweak.InternalName) && (!tweak.IsDebug || C.ShowDebug))
				{
					C.EnabledTweaks.Add(tweak.InternalName);
				}
				break;
			}
			case "disable":
				C.EnabledTweaks.Remove(@params[0]);
				break;
			case "toggle":
				if (C.EnabledTweaks.Contains(@params[0]))
				{
					C.EnabledTweaks.Remove(@params[0]);
				}
				else
				{
					C.EnabledTweaks.Add(@params[0]);
				}
				break;
			case "stop":
				Svc.Automation.Stop();
				Service.TaskManager.Abort();
				{
					foreach (ARTweak item in Tweaks.OfType<ARTweak>())
					{
						item.AutoRetainer.FinishCharacterPostProcess();
					}
					break;
				}
			}
		}
		else
		{
			((Window)EzConfigGui.GetWindow<DebugWindow>()).Toggle();
		}
	}

	private void InitializeTweaks()
	{
		foreach (Type item in from type in GetType().Assembly.GetTypes()
			where type.GetCustomAttribute<TweakAttribute>() != null
			select type)
		{
			Svc.Log.Verbose("Initializing " + item.Name, Array.Empty<object>());
			try
			{
				Tweaks.Add((Tweak)Activator.CreateInstance(item));
			}
			catch (Exception ex)
			{
				Svc.Log.Error("Failed to initialize " + item.Name, new object[1] { ex });
				ex.Log();
			}
		}
		foreach (Tweak tweak in Tweaks)
		{
			if (C.EnabledTweaks.Contains(tweak.InternalName))
			{
				if (C.EnabledTweaks.Contains(tweak.InternalName) && tweak.IsDebug && !C.ShowDebug)
				{
					C.EnabledTweaks.Remove(tweak.InternalName);
				}
				GenericHelpers.TryExecute(tweak.EnableInternal);
			}
		}
	}
}
