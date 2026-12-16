using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
using Dalamud.Configuration;
using Dalamud.Configuration.Internal;
using Dalamud.Data;
using Dalamud.Game.Gui;
using Dalamud.Game.Text;
using Dalamud.Game.Text.Sanitizer;
using Dalamud.Interface;
using Dalamud.Interface.Internal;
using Dalamud.IoC.Internal;
using Dalamud.Plugin.Internal;
using Dalamud.Plugin.Internal.AutoUpdate;
using Dalamud.Plugin.Internal.Types;
using Dalamud.Plugin.Internal.Types.Manifest;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Internal;
using Dalamud.Plugin.VersionInfo;
using Dalamud.Utility;
using Serilog;

namespace Dalamud.Plugin;

internal sealed class DalamudPluginInterface : IDalamudPluginInterface, IServiceProvider, IDisposable
{
	private readonly LocalPlugin plugin;

	private readonly PluginConfigurations configs;

	private readonly UiBuilder uiBuilder;

	public PluginLoadReason Reason { get; }

	public bool IsAutoUpdateComplete => Service<AutoUpdateManager>.GetNullable()?.IsAutoUpdateComplete ?? false;

	public string SourceRepository { get; }

	public string InternalName => plugin.InternalName;

	public Guid WorkingPluginId => plugin.Manifest.WorkingPluginId;

	public IPluginManifest Manifest { get; }

	public bool IsDev => plugin.IsDev;

	public bool IsTesting { get; }

	public bool IsInProfile => !plugin.IsInDefaultProfile;

	public DateTime LoadTime { get; }

	public DateTime LoadTimeUTC { get; }

	public TimeSpan LoadTimeDelta => DateTime.Now - LoadTime;

	public DirectoryInfo DalamudAssetDirectory => Service<Dalamud>.Get().AssetDirectory;

	public Assembly Assembly => plugin.Assembly;

	public FileInfo AssemblyLocation => plugin.DllFile;

	public DirectoryInfo ConfigDirectory => new DirectoryInfo(GetPluginConfigDirectory());

	public FileInfo ConfigFile => configs.GetConfigFile(plugin.InternalName);

	public IUiBuilder UiBuilder { get; private set; }

	public bool IsDevMenuOpen => Service<DalamudInterface>.GetNullable()?.IsDevMenuOpen ?? false;

	public bool IsDebugging => Debugger.IsAttached;

	public bool AllowSeasonalEvents => Service<DalamudConfiguration>.Get().AllowSeasonalEvents;

	public string UiLanguage { get; private set; }

	public ISanitizer Sanitizer { get; }

	public XivChatType GeneralChatType { get; private set; }

	public IEnumerable<IExposedPlugin> InstalledPlugins => Service<PluginManager>.Get().InstalledPlugins.Select((LocalPlugin p) => new ExposedPlugin(p));

	internal UiBuilder LocalUiBuilder => uiBuilder;

	public event IDalamudPluginInterface.LanguageChangedDelegate? LanguageChanged;

	public event IDalamudPluginInterface.ActivePluginsChangedDelegate? ActivePluginsChanged;

	internal DalamudPluginInterface(LocalPlugin plugin, PluginLoadReason reason)
	{
		this.plugin = plugin;
		DalamudConfiguration dalamudConfiguration = Service<DalamudConfiguration>.Get();
		DataManager dataManager = Service<DataManager>.Get();
		Localization localization = Service<Localization>.Get();
		UiBuilder = (uiBuilder = new UiBuilder(plugin, plugin.Name));
		configs = Service<PluginManager>.Get().PluginConfigs;
		Reason = reason;
		SourceRepository = (IsDev ? "DEVPLUGIN" : plugin.Manifest.InstalledFromUrl);
		IsTesting = plugin.IsTesting;
		LoadTime = DateTime.Now;
		LoadTimeUTC = DateTime.UtcNow;
		GeneralChatType = dalamudConfiguration.GeneralChatType;
		Sanitizer = new Sanitizer(dataManager.Language);
		if (dalamudConfiguration.LanguageOverride != null)
		{
			UiLanguage = dalamudConfiguration.LanguageOverride;
		}
		else
		{
			CultureInfo currentUiLang = CultureInfo.CurrentUICulture;
			if (Localization.ApplicableLangCodes.Any((string langCode) => currentUiLang.TwoLetterISOLanguageName == langCode))
			{
				UiLanguage = currentUiLang.TwoLetterISOLanguageName;
			}
			else
			{
				UiLanguage = "en";
			}
		}
		localization.LocalizationChanged += OnLocalizationChanged;
		dalamudConfiguration.DalamudConfigurationSaved += OnDalamudConfigurationSaved;
		PluginManifest pluginManifest = ((PluginManifest)plugin.Manifest).Copy();
		pluginManifest.TestingAssemblyVersion = pluginManifest.AssemblyVersion;
		pluginManifest.TestingDalamudApiLevel = pluginManifest.DalamudApiLevel;
		pluginManifest.IsTestingExclusive = false;
		Manifest = pluginManifest;
	}

	public bool OpenPluginInstallerTo(PluginInstallerOpenKind openTo = PluginInstallerOpenKind.AllPlugins, string? searchText = null)
	{
		DalamudInterface nullable = Service<DalamudInterface>.GetNullable();
		if (nullable == null)
		{
			return false;
		}
		nullable.OpenPluginInstallerTo(openTo);
		nullable.SetPluginInstallerSearchText(searchText ?? string.Empty);
		return true;
	}

	public bool OpenDalamudSettingsTo(SettingsOpenKind openTo = SettingsOpenKind.General, string? searchText = null)
	{
		DalamudInterface nullable = Service<DalamudInterface>.GetNullable();
		if (nullable == null)
		{
			return false;
		}
		nullable.OpenSettingsTo(openTo);
		nullable.SetSettingsSearchText(searchText ?? string.Empty);
		return true;
	}

	public bool OpenDeveloperMenu()
	{
		DalamudInterface nullable = Service<DalamudInterface>.GetNullable();
		if (nullable == null)
		{
			return false;
		}
		nullable.OpenDevMenu();
		return true;
	}

	public IExposedPlugin? GetPlugin(Assembly assembly)
	{
		AssemblyLoadContext loadContext = AssemblyLoadContext.GetLoadContext(assembly);
		if (loadContext == null)
		{
			return null;
		}
		return GetPlugin(loadContext);
	}

	public IExposedPlugin? GetPlugin(AssemblyLoadContext context)
	{
		LocalPlugin localPlugin = Service<PluginManager>.Get().InstalledPlugins.FirstOrDefault((LocalPlugin p) => p.LoadsIn(context));
		if (localPlugin == null)
		{
			return null;
		}
		return new ExposedPlugin(localPlugin);
	}

	public IDalamudVersionInfo GetDalamudVersion()
	{
		return new DalamudVersionInfo(Versioning.GetAssemblyVersionParsed(), Versioning.GetActiveTrack(), Versioning.GetGitHash(), Versioning.GetGitHashClientStructs(), Versioning.GetScmVersion());
	}

	public T GetOrCreateData<T>(string tag, Func<T> dataGenerator) where T : class
	{
		return Service<DataShare>.Get().GetOrCreateData(tag, new DataCachePluginId(plugin.InternalName, plugin.EffectiveWorkingPluginId), dataGenerator);
	}

	public void RelinquishData(string tag)
	{
		Service<DataShare>.Get().RelinquishData(tag, new DataCachePluginId(plugin.InternalName, plugin.EffectiveWorkingPluginId));
	}

	public bool TryGetData<T>(string tag, [NotNullWhen(true)] out T? data) where T : class
	{
		return Service<DataShare>.Get().TryGetData<T>(tag, new DataCachePluginId(plugin.InternalName, plugin.EffectiveWorkingPluginId), out data);
	}

	public T? GetData<T>(string tag) where T : class
	{
		return Service<DataShare>.Get().GetData<T>(tag, new DataCachePluginId(plugin.InternalName, plugin.EffectiveWorkingPluginId));
	}

	public ICallGateProvider<TRet> GetIpcProvider<TRet>(string name)
	{
		return new CallGatePubSub<TRet>(name, plugin);
	}

	public ICallGateProvider<T1, TRet> GetIpcProvider<T1, TRet>(string name)
	{
		return new CallGatePubSub<T1, TRet>(name, plugin);
	}

	public ICallGateProvider<T1, T2, TRet> GetIpcProvider<T1, T2, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, TRet>(name, plugin);
	}

	public ICallGateProvider<T1, T2, T3, TRet> GetIpcProvider<T1, T2, T3, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, TRet>(name, plugin);
	}

	public ICallGateProvider<T1, T2, T3, T4, TRet> GetIpcProvider<T1, T2, T3, T4, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, T4, TRet>(name, plugin);
	}

	public ICallGateProvider<T1, T2, T3, T4, T5, TRet> GetIpcProvider<T1, T2, T3, T4, T5, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, T4, T5, TRet>(name, plugin);
	}

	public ICallGateProvider<T1, T2, T3, T4, T5, T6, TRet> GetIpcProvider<T1, T2, T3, T4, T5, T6, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, T4, T5, T6, TRet>(name, plugin);
	}

	public ICallGateProvider<T1, T2, T3, T4, T5, T6, T7, TRet> GetIpcProvider<T1, T2, T3, T4, T5, T6, T7, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, T4, T5, T6, T7, TRet>(name, plugin);
	}

	public ICallGateProvider<T1, T2, T3, T4, T5, T6, T7, T8, TRet> GetIpcProvider<T1, T2, T3, T4, T5, T6, T7, T8, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, T4, T5, T6, T7, T8, TRet>(name, plugin);
	}

	public ICallGateSubscriber<TRet> GetIpcSubscriber<TRet>(string name)
	{
		return new CallGatePubSub<TRet>(name, plugin);
	}

	public ICallGateSubscriber<T1, TRet> GetIpcSubscriber<T1, TRet>(string name)
	{
		return new CallGatePubSub<T1, TRet>(name, plugin);
	}

	public ICallGateSubscriber<T1, T2, TRet> GetIpcSubscriber<T1, T2, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, TRet>(name, plugin);
	}

	public ICallGateSubscriber<T1, T2, T3, TRet> GetIpcSubscriber<T1, T2, T3, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, TRet>(name, plugin);
	}

	public ICallGateSubscriber<T1, T2, T3, T4, TRet> GetIpcSubscriber<T1, T2, T3, T4, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, T4, TRet>(name, plugin);
	}

	public ICallGateSubscriber<T1, T2, T3, T4, T5, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, T4, T5, TRet>(name, plugin);
	}

	public ICallGateSubscriber<T1, T2, T3, T4, T5, T6, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, T6, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, T4, T5, T6, TRet>(name, plugin);
	}

	public ICallGateSubscriber<T1, T2, T3, T4, T5, T6, T7, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, T6, T7, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, T4, T5, T6, T7, TRet>(name, plugin);
	}

	public ICallGateSubscriber<T1, T2, T3, T4, T5, T6, T7, T8, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, T6, T7, T8, TRet>(string name)
	{
		return new CallGatePubSub<T1, T2, T3, T4, T5, T6, T7, T8, TRet>(name, plugin);
	}

	public void SavePluginConfig(IPluginConfiguration? currentConfig)
	{
		if (currentConfig != null)
		{
			configs.Save(currentConfig, plugin.InternalName, plugin.EffectiveWorkingPluginId);
		}
	}

	public IPluginConfiguration? GetPluginConfig()
	{
		Type[] types = System.Reflection.Assembly.GetCallingAssembly().GetTypes();
		foreach (Type type in types)
		{
			if (type.IsAssignableTo(typeof(IPluginConfiguration)))
			{
				MethodInfo method = configs.GetType().GetMethod("LoadForType");
				MethodInfo methodInfo = method.MakeGenericMethod(type);
				return (IPluginConfiguration)methodInfo.Invoke(configs, new object[1] { plugin.InternalName });
			}
		}
		return configs.Load(plugin.InternalName, plugin.EffectiveWorkingPluginId);
	}

	public string GetPluginConfigDirectory()
	{
		return configs.GetDirectory(plugin.InternalName);
	}

	public string GetPluginLocDirectory()
	{
		return configs.GetDirectory(Path.Combine(plugin.InternalName, "loc"));
	}

	public object? GetService(Type serviceType)
	{
		return plugin.ServiceScope.GetService(serviceType);
	}

	public T? Create<T>(params object[] scopedObjects) where T : class
	{
		Task<T> task = CreateAsync<T>(scopedObjects);
		task.Wait();
		AggregateException exception = task.Exception;
		if (exception != null)
		{
			Log.Error(exception, "{who}: Exception during {where}: {what}", plugin.Name, "Create", typeof(T).FullName ?? typeof(T).Name);
		}
		if (!task.IsCompletedSuccessfully)
		{
			return null;
		}
		return task.Result;
	}

	public async Task<T> CreateAsync<T>(params object[] scopedObjects) where T : class
	{
		return (T)(await plugin.ServiceScope.CreateAsync(typeof(T), ObjectInstanceVisibility.ExposedToPlugins, GetPublicIocScopes(scopedObjects)));
	}

	public bool Inject(object instance, params object[] scopedObjects)
	{
		Task task = InjectAsync(instance, scopedObjects);
		task.Wait();
		AggregateException exception = task.Exception;
		if (exception != null)
		{
			Log.Error(exception, "{who}: Exception during {where}: {what}", plugin.Name, "Inject", instance.GetType().FullName ?? instance.GetType().Name);
		}
		return task.IsCompletedSuccessfully;
	}

	public Task InjectAsync(object instance, params object[] scopedObjects)
	{
		return plugin.ServiceScope.InjectPropertiesAsync(instance, GetPublicIocScopes(scopedObjects));
	}

	public async Task<PluginUpdate?> CheckForUpdateAsync()
	{
		PluginManager pm = Service<PluginManager>.Get();
		await pm.WaitForReposAsync();
		AvailablePluginUpdate availablePluginUpdate = pm.UpdatablePlugins.FirstOrDefault((AvailablePluginUpdate x) => x.UpdateManifest.SourceRepo.PluginMasterUrl == SourceRepository && x.UpdateManifest.InternalName == plugin.InternalName);
		return (availablePluginUpdate == null) ? null : new PluginUpdate(availablePluginUpdate.EffectiveVersion, availablePluginUpdate.UseTesting, availablePluginUpdate.UpdateManifest.Changelog);
	}

	public void Dispose()
	{
		Service<ChatGui>.Get().RemoveChatLinkHandler(plugin.InternalName);
		Service<Localization>.Get().LocalizationChanged -= OnLocalizationChanged;
		Service<DalamudConfiguration>.Get().DalamudConfigurationSaved -= OnDalamudConfigurationSaved;
		uiBuilder.DisposeInternal();
	}

	internal void NotifyActivePluginsChanged(IActivePluginsChangedEventArgs args)
	{
		foreach (IDalamudPluginInterface.ActivePluginsChangedDelegate item in Delegate.EnumerateInvocationList(ActivePluginsChanged))
		{
			try
			{
				item(args);
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Exception during raise of {handler}", item.Method);
			}
		}
	}

	private void OnLocalizationChanged(string langCode)
	{
		UiLanguage = langCode;
		foreach (IDalamudPluginInterface.LanguageChangedDelegate item in Delegate.EnumerateInvocationList(LanguageChanged))
		{
			try
			{
				item(langCode);
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Exception during raise of {handler}", item.Method);
			}
		}
	}

	private void OnDalamudConfigurationSaved(DalamudConfiguration dalamudConfiguration)
	{
		GeneralChatType = dalamudConfiguration.GeneralChatType;
	}

	private object[] GetPublicIocScopes(IEnumerable<object> scopedObjects)
	{
		return scopedObjects.Append(this).ToArray();
	}
}
