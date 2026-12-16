using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Common;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons.DalamudServices;
using ECommons.EzSharedDataManager;
using ECommons.Logging;
using ECommons.Schedulers;
using Newtonsoft.Json;

namespace ECommons.Reflection;

public static class DalamudReflector
{
	private delegate ref int GetRefValue(int vkCode);

	[CompilerGenerated]
	private static class <>O
	{
		public static OnUpdateDelegate <0>__MonitorPlugins;
	}

	private static GetRefValue getRefValue;

	private static Dictionary<string, CachedPluginEntry> pluginCache;

	private static List<Action> onPluginsChangedActions;

	private static bool IsMonitoring = false;

	private static (string InternalName, Version Version, bool IsLoaded)[] PrevInstalledPluginState = Array.Empty<(string, Version, bool)>();

	internal static void Init()
	{
		onPluginsChangedActions = new List<Action>();
		pluginCache = new Dictionary<string, CachedPluginEntry>();
		GenericHelpers.Safe(() =>
		{
			getRefValue = (GetRefValue)Delegate.CreateDelegate(typeof(GetRefValue), Svc.KeyState, ((object)Svc.KeyState).GetType().GetMethod("GetRefValue", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[1] { typeof(int) }, null));
		});
	}

	internal static void Dispose()
	{
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Expected Obj, but got Unknown
		if (pluginCache != null)
		{
			pluginCache = null;
			onPluginsChangedActions = null;
		}
		IFramework framework = Svc.Framework;
		OnUpdateDelegate val = <>O.<0>__MonitorPlugins;
		if (val == null)
		{
			OnUpdateDelegate val2 = MonitorPlugins;
			<>O.<0>__MonitorPlugins = val2;
			val = val2;
		}
		framework.Update -= val;
	}

	public static void RegisterOnInstalledPluginsChangedEvents(params Action[] actions)
	{
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Expected Obj, but got Unknown
		if (!IsMonitoring)
		{
			IsMonitoring = true;
			PluginLog.Information("[ECommons] [DalamudReflector] RegisterOnInstalledPluginsChangedEvents was requested for the first time. Starting to monitor plugins for changes...");
			IFramework framework = Svc.Framework;
			OnUpdateDelegate val = <>O.<0>__MonitorPlugins;
			if (val == null)
			{
				OnUpdateDelegate val2 = MonitorPlugins;
				<>O.<0>__MonitorPlugins = val2;
				val = val2;
			}
			framework.Update += val;
		}
		foreach (Action item in actions)
		{
			onPluginsChangedActions.Add(item);
		}
	}

	public static bool GetDtrEntryState(string name)
	{
		try
		{
			return !GetService("Dalamud.Configuration.Internal.DalamudConfiguration").GetFoP<List<string>>("DtrIgnore").Contains(name);
		}
		catch (Exception e)
		{
			e.Log();
		}
		return false;
	}

	public static void SetDtrEntryState(string name, bool enable)
	{
		try
		{
			object service = GetService("Dalamud.Configuration.Internal.DalamudConfiguration");
			List<string> foP = service.GetFoP<List<string>>("DtrIgnore");
			bool flag = !foP.Contains(name);
			if (enable && !flag)
			{
				foP.Remove(name);
				service.Call("QueueSave", Array.Empty<object>());
			}
			else if (!enable & flag)
			{
				foP.Add(name);
				service.Call("QueueSave", Array.Empty<object>());
			}
		}
		catch (Exception e)
		{
			e.Log();
		}
	}

	public static void SetKeyState(VirtualKey key, int state)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Expected I4, but got Unknown
		getRefValue((int)key) = state;
	}

	public static object GetPluginManager()
	{
		return ((object)Svc.PluginInterface).GetType().Assembly.GetType("Dalamud.Service`1", throwOnError: true).MakeGenericType(((object)Svc.PluginInterface).GetType().Assembly.GetType("Dalamud.Plugin.Internal.PluginManager", throwOnError: true)).GetMethod("Get")
			.Invoke(null, BindingFlags.Default, null, Array.Empty<object>(), null);
	}

	public static async Task<List<object>?> GetPluginMaster(string masterURL)
	{
		List<object> result;
		try
		{
			object service = GetService("Dalamud.Networking.Http.HappyHttpClient");
			object pluginRepository = Activator.CreateInstance(((object)Svc.PluginInterface).GetType().Assembly.GetType("Dalamud.Plugin.Internal.Types.PluginRepository"), service, masterURL, true);
			await pluginRepository.Call<Task>("ReloadAsync", Array.Empty<object>());
			IEnumerable obj = pluginRepository.GetType().GetProperty("PluginMaster").GetValue(pluginRepository) as IEnumerable;
			result = ((obj != null) ? obj.Cast<object>().ToList() : null);
		}
		catch (Exception ex)
		{
			PluginLog.Error("[ECommons] [DalamudReflector] Failed to get plugin master:\n" + ex.Message + "\n" + ex.StackTrace);
			return null;
		}
		return result;
	}

	public static object GetService(string serviceFullName)
	{
		return ((object)Svc.PluginInterface).GetType().Assembly.GetType("Dalamud.Service`1", throwOnError: true).MakeGenericType(((object)Svc.PluginInterface).GetType().Assembly.GetType(serviceFullName, throwOnError: true)).GetMethod("Get")
			.Invoke(null, BindingFlags.Default, null, Array.Empty<object>(), null);
	}

	private static void MonitorPlugins(object _)
	{
		if (!Svc.PluginInterface.InstalledPlugins.ExposedPluginsEqual(PrevInstalledPluginState))
		{
			PrevInstalledPluginState = Svc.PluginInterface.InstalledPlugins.Select((IExposedPlugin x) => (InternalName: x.InternalName, Version: x.Version, IsLoaded: x.IsLoaded)).ToArray();
			OnInstalledPluginsChanged();
		}
	}

	private static bool ExposedPluginsEqual(this IEnumerable<IExposedPlugin> plugins, IEnumerable<(string InternalName, Version Version, bool IsLoaded)> other)
	{
		if (plugins.Count() != other.Count())
		{
			return false;
		}
		IEnumerator<IExposedPlugin> enumerator = plugins.GetEnumerator();
		IEnumerator<(string, Version, bool)> enumerator2 = other.GetEnumerator();
		do
		{
			bool flag = enumerator.MoveNext();
			bool flag2 = enumerator2.MoveNext();
			if (flag != flag2)
			{
				return false;
			}
			if (!flag)
			{
				return true;
			}
			if (enumerator.Current.IsLoaded != enumerator2.Current.Item3)
			{
				return false;
			}
			if (enumerator.Current.Version != enumerator2.Current.Item2)
			{
				return false;
			}
		}
		while (!(enumerator.Current.InternalName != enumerator2.Current.Item1));
		return false;
	}

	public static bool TryGetLocalPlugin(out object localPlugin, out AssemblyLoadContext context, out Type type)
	{
		return TryGetLocalPlugin(ECommonsMain.Instance, out localPlugin, out context, out type);
	}

	public static bool TryGetLocalPlugin(object instance, out object localPlugin, out AssemblyLoadContext context, out Type type)
	{
		try
		{
			if (ECommonsMain.Instance == null)
			{
				throw new Exception("PluginInterface is null. Did you initalise ECommons?");
			}
			object pluginManager = GetPluginManager();
			foreach (object item in (IList)pluginManager.GetType().GetProperty("InstalledPlugins").GetValue(pluginManager))
			{
				type = ((item.GetType().Name == "LocalDevPlugin") ? item.GetType().BaseType : item.GetType());
				if (type.GetField("instance", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(item) == ECommonsMain.Instance)
				{
					localPlugin = item;
					object? value = type.GetField("loader", BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(item);
					context = ((value != null) ? value.GetFoP<AssemblyLoadContext>("context") : null);
					return true;
				}
			}
			type = null;
			context = null;
			localPlugin = null;
			return false;
		}
		catch (Exception e)
		{
			e.Log();
		}
		type = null;
		context = null;
		localPlugin = null;
		return false;
	}

	public static bool TryGetDalamudPlugin(string internalName, out object instance, bool suppressErrors = false, bool ignoreCache = false)
	{
		AssemblyLoadContext context;
		return TryGetDalamudPlugin(internalName, out instance, out context, suppressErrors, ignoreCache);
	}

	public static bool TryGetDalamudPlugin(string internalName, out object instance, out AssemblyLoadContext context, bool suppressErrors = false, bool ignoreCache = false)
	{
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected Obj, but got Unknown
		if (!ignoreCache)
		{
			if (pluginCache == null)
			{
				throw new Exception("PluginCache is null. Have you initialised the DalamudReflector module on ECommons initialisation?");
			}
			if (!IsMonitoring)
			{
				IsMonitoring = true;
				PluginLog.Information("[ECommons] [DalamudReflector] Plugin cache was requested for the first time. Starting to monitor plugins for changes...");
				IFramework framework = Svc.Framework;
				OnUpdateDelegate val = <>O.<0>__MonitorPlugins;
				if (val == null)
				{
					OnUpdateDelegate val2 = MonitorPlugins;
					<>O.<0>__MonitorPlugins = val2;
					val = val2;
				}
				framework.Update += val;
			}
		}
		if (!ignoreCache)
		{
			Dictionary<string, CachedPluginEntry> dictionary = pluginCache;
			if (dictionary != null && dictionary.TryGetValue(internalName, out var value) && value.Plugin != null)
			{
				instance = value.Plugin;
				context = value.Context;
				return true;
			}
		}
		try
		{
			object pluginManager = GetPluginManager();
			foreach (object item in (IList)pluginManager.GetType().GetProperty("InstalledPlugins").GetValue(pluginManager))
			{
				if (!((string)item.GetType().GetProperty("InternalName").GetValue(item) == internalName))
				{
					continue;
				}
				object value2 = ((item.GetType().Name == "LocalDevPlugin") ? item.GetType().BaseType : item.GetType()).GetField("instance", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(item);
				if (value2 == null)
				{
					InternalLog.Warning("Found requested plugin " + internalName + " but it was null");
					continue;
				}
				instance = value2;
				object foP = item.GetFoP("loader");
				context = ((foP != null) ? foP.GetFoP<AssemblyLoadContext>("context") : null);
				Dictionary<string, CachedPluginEntry> dictionary2 = pluginCache;
				if (dictionary2 != null)
				{
					dictionary2[internalName] = new CachedPluginEntry(value2, context);
				}
				return true;
			}
			instance = null;
			context = null;
			return false;
		}
		catch (Exception ex)
		{
			if (!suppressErrors)
			{
				PluginLog.Error("Can't find " + internalName + " plugin: " + ex.Message);
				PluginLog.Error(ex.StackTrace);
			}
			instance = null;
			context = null;
			return false;
		}
	}

	public static bool TryGetDalamudStartInfo(out DalamudStartInfo dalamudStartInfo, IDalamudPluginInterface pluginInterface = null)
	{
		try
		{
			if (pluginInterface == null)
			{
				pluginInterface = Svc.PluginInterface;
			}
			object obj = ((object)pluginInterface).GetType().Assembly.GetType("Dalamud.Service`1", throwOnError: true).MakeGenericType(((object)pluginInterface).GetType().Assembly.GetType("Dalamud.Dalamud", throwOnError: true)).GetMethod("Get")
				.Invoke(null, BindingFlags.Default, null, Array.Empty<object>(), null);
			dalamudStartInfo = obj.GetFoP<DalamudStartInfo>("StartInfo");
			return true;
		}
		catch (Exception ex)
		{
			PluginLog.Error(ex.Message + "\n" + ex.StackTrace);
			dalamudStartInfo = null;
			return false;
		}
	}

	public static string GetPluginName()
	{
		IDalamudPluginInterface pluginInterface = Svc.PluginInterface;
		return ((pluginInterface != null) ? pluginInterface.InternalName : null) ?? "Not initialized";
	}

	internal static void OnInstalledPluginsChanged()
	{
		PluginLog.Verbose("Installed plugins changed event fired");
		new TickScheduler(() =>
		{
			pluginCache.Clear();
			foreach (Action onPluginsChangedAction in onPluginsChangedActions)
			{
				onPluginsChangedAction();
			}
		}, 0L);
	}

	public static bool IsOnStaging()
	{
		if (TryGetDalamudStartInfo(out var dalamudStartInfo, Svc.PluginInterface))
		{
			if (File.Exists(dalamudStartInfo.ConfigurationPath))
			{
				dynamic val = JsonConvert.DeserializeObject<object>(File.ReadAllText(dalamudStartInfo.ConfigurationPath));
				string text = val.DalamudBetaKind;
				if (text != null && !string.IsNullOrEmpty(text) && text != "release")
				{
					return true;
				}
				return false;
			}
			return false;
		}
		return false;
	}

	public static bool HasRepo(string repoURL)
	{
		IEnumerable enumerable = (IEnumerable)GetService("Dalamud.Configuration.Internal.DalamudConfiguration").GetFoP("ThirdRepoList");
		if (enumerable != null)
		{
			foreach (object item in enumerable)
			{
				if (IsSameRepoUrl((string)item.GetFoP("Url"), repoURL))
				{
					return true;
				}
			}
		}
		return false;
	}

	public static void AddRepo(string repoURL, bool enabled)
	{
		object service = GetService("Dalamud.Configuration.Internal.DalamudConfiguration");
		IEnumerable enumerable = (IEnumerable)service.GetFoP("ThirdRepoList");
		if (enumerable != null)
		{
			foreach (object item in enumerable)
			{
				if (IsSameRepoUrl((string)item.GetFoP("Url"), repoURL))
				{
					return;
				}
			}
		}
		object obj = Activator.CreateInstance(((object)Svc.PluginInterface).GetType().Assembly.GetType("Dalamud.Configuration.ThirdPartyRepoSettings"));
		obj.SetFoP("Url", repoURL);
		obj.SetFoP("IsEnabled", enabled);
		service.GetFoP<IList>("ThirdRepoList").Add(obj);
	}

	private static bool IsSameRepoUrl(string? a, string? b)
	{
		return string.Equals(a?.Trim().TrimEnd('/'), b?.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
	}

	public static async Task<bool> AddPlugin(string masterURL, string pluginInternalName)
	{
		List<object> list = await GetPluginMaster(masterURL);
		if (list == null || list.Count == 0)
		{
			return false;
		}
		object obj = list.FirstOrDefault((object x) => (string)x.GetFoP("InternalName") == pluginInternalName);
		if (obj == null)
		{
			PluginLog.Error("[ECommons] [DalamudReflector] Failed to add plugin:\nFailed to find plugin in master:\nMaster URL: " + masterURL + "\nPlugin Internal Name: " + pluginInternalName);
			return false;
		}
		object obj2 = null;
		string text = "";
		try
		{
			obj2 = GetPluginManager();
		}
		catch (Exception ex)
		{
			text = ex.Message;
		}
		if (obj2 == null || text != "")
		{
			PluginLog.Error("[ECommons] [DalamudReflector] Failed to add plugin:\nFailed to get plugin manager:\n" + text);
			return false;
		}
		try
		{
			if (!HasRepo(masterURL))
			{
				AddRepo(masterURL, enabled: true);
			}
			ReloadPluginMasters();
			Task installCall = obj2.Call<Task>("InstallPluginAsync", new object[3]
			{
				obj,
				false,
				(object)(PluginLoadReason)2
			});
			await installCall;
			if ((bool)installCall.GetFoP("Result").GetFoP("IsLoaded"))
			{
				return true;
			}
		}
		catch (Exception ex2)
		{
			PluginLog.Error("[ECommons] [DalamudReflector] Failed to add plugin:\nFailed to finish installing plugin:\n" + ex2.Message + "\n" + ex2.StackTrace);
			return false;
		}
		PluginLog.Error("[ECommons] [DalamudReflector] Failed to add plugin:\nUnkown failure:\n" + JsonConvert.SerializeObject((object)new { masterURL }));
		return false;
	}

	public static void RemoveCurrentPlugin()
	{
		object pm = null;
		string text = "";
		try
		{
			pm = GetPluginManager();
		}
		catch (Exception ex)
		{
			text = ex.Message;
		}
		if (pm == null || text != "")
		{
			PluginLog.Error("[ECommons] [DalamudReflector] Failed to remove plugin:\nFailed to get plugin manager:\n" + text);
			return;
		}
		TryGetLocalPlugin(out var localPlugin, out var _, out var _);
		object disposalMode = Enum.Parse(((object)Svc.PluginInterface).GetType().Assembly.GetType("Dalamud.Plugin.Internal.Types.PluginLoaderDisposalMode"), "WaitBeforeDispose");
		Svc.Framework.RunOnTick((Action)UnloadAndRemove, default(TimeSpan), 0, default(CancellationToken));
		async void UnloadAndRemove()
		{
			await localPlugin.Call<Task>("UnloadAsync", new object[1] { disposalMode });
			pm.Call("RemovePlugin", new object[1] { localPlugin });
		}
	}

	public static void ReloadPluginMasters()
	{
		object service = GetService("Dalamud.Plugin.Internal.PluginManager");
		(service?.GetType().GetMethod("SetPluginReposFromConfigAsync", BindingFlags.Instance | BindingFlags.Public))?.Invoke(service, new object[1] { true });
	}

	public static void SaveDalamudConfig()
	{
		object service = GetService("Dalamud.Configuration.Internal.DalamudConfiguration");
		(service?.GetType().GetMethod("QueueSave", BindingFlags.Instance | BindingFlags.Public))?.Invoke(service, null);
	}

	public static void DeleteSharedData(string name)
	{
		GetService("Dalamud.Plugin.Ipc.Internal.DataShare").GetFoP<IDictionary>("caches").Remove(name);
		EzSharedData.Cache.Remove(name);
	}

	public static void SetImGuiAssertsState(bool? enableAsserts = false, bool? enableVerboseAssertLogging = false, bool? enableAssertsAtStartup = false)
	{
		try
		{
			object service = GetService("Dalamud.Configuration.Internal.DalamudConfiguration");
			if (enableAssertsAtStartup.HasValue && service.GetFoP<bool>("ImGuiAssertsEnabledAtStartup") != enableAssertsAtStartup.Value)
			{
				service.SetFoP("ImGuiAssertsEnabledAtStartup", enableAssertsAtStartup.Value);
				PluginLog.Information($"Set ImGuiAssertsEnabledAtStartup={enableAssertsAtStartup}");
				service.Call("QueueSave", Array.Empty<object>());
			}
			object service2 = GetService("Dalamud.Interface.Internal.InterfaceManager");
			if (enableAsserts.HasValue && service2.GetFoP<bool>("ShowAsserts") != enableAsserts.Value)
			{
				PluginLog.Information($"Set ShowAsserts={enableAsserts}");
				service2.SetFoP("ShowAsserts", enableAsserts.Value);
			}
			if (enableVerboseAssertLogging.HasValue && service2.GetFoP<bool>("EnableVerboseAssertLogging") != enableVerboseAssertLogging.Value)
			{
				PluginLog.Information($"Set EnableVerboseAssertLogging={enableVerboseAssertLogging}");
				service2.SetFoP("EnableVerboseAssertLogging", enableVerboseAssertLogging.Value);
			}
		}
		catch (Exception e)
		{
			e.Log();
		}
	}
}
