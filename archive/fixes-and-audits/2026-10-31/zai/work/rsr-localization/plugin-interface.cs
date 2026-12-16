using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
using Dalamud.Configuration;
using Dalamud.Game.Text;
using Dalamud.Game.Text.Sanitizer;
using Dalamud.Interface;
using Dalamud.Plugin.Internal.Types.Manifest;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.VersionInfo;

namespace Dalamud.Plugin;

public interface IDalamudPluginInterface : IServiceProvider
{
	public delegate void LanguageChangedDelegate(string langCode);

	public delegate void ActivePluginsChangedDelegate(IActivePluginsChangedEventArgs args);

	PluginLoadReason Reason { get; }

	bool IsAutoUpdateComplete { get; }

	string SourceRepository { get; }

	string InternalName { get; }

	Guid WorkingPluginId { get; }

	IPluginManifest Manifest { get; }

	bool IsDev { get; }

	bool IsTesting { get; }

	bool IsInProfile { get; }

	DateTime LoadTime { get; }

	DateTime LoadTimeUTC { get; }

	TimeSpan LoadTimeDelta { get; }

	DirectoryInfo DalamudAssetDirectory { get; }

	Assembly Assembly { get; }

	FileInfo AssemblyLocation { get; }

	DirectoryInfo ConfigDirectory { get; }

	FileInfo ConfigFile { get; }

	IUiBuilder UiBuilder { get; }

	bool IsDevMenuOpen { get; }

	bool IsDebugging { get; }

	bool AllowSeasonalEvents { get; }

	string UiLanguage { get; }

	ISanitizer Sanitizer { get; }

	XivChatType GeneralChatType { get; }

	IEnumerable<IExposedPlugin> InstalledPlugins { get; }

	event LanguageChangedDelegate LanguageChanged;

	event ActivePluginsChangedDelegate ActivePluginsChanged;

	bool OpenPluginInstallerTo(PluginInstallerOpenKind openTo = PluginInstallerOpenKind.AllPlugins, string? searchText = null);

	bool OpenDalamudSettingsTo(SettingsOpenKind openTo = SettingsOpenKind.General, string? searchText = null);

	bool OpenDeveloperMenu();

	IExposedPlugin? GetPlugin(Assembly assembly);

	IExposedPlugin? GetPlugin(AssemblyLoadContext context);

	IDalamudVersionInfo GetDalamudVersion();

	T GetOrCreateData<T>(string tag, Func<T> dataGenerator) where T : class;

	void RelinquishData(string tag);

	bool TryGetData<T>(string tag, [NotNullWhen(true)] out T? data) where T : class;

	T? GetData<T>(string tag) where T : class;

	ICallGateProvider<TRet> GetIpcProvider<TRet>(string name);

	ICallGateProvider<T1, TRet> GetIpcProvider<T1, TRet>(string name);

	ICallGateProvider<T1, T2, TRet> GetIpcProvider<T1, T2, TRet>(string name);

	ICallGateProvider<T1, T2, T3, TRet> GetIpcProvider<T1, T2, T3, TRet>(string name);

	ICallGateProvider<T1, T2, T3, T4, TRet> GetIpcProvider<T1, T2, T3, T4, TRet>(string name);

	ICallGateProvider<T1, T2, T3, T4, T5, TRet> GetIpcProvider<T1, T2, T3, T4, T5, TRet>(string name);

	ICallGateProvider<T1, T2, T3, T4, T5, T6, TRet> GetIpcProvider<T1, T2, T3, T4, T5, T6, TRet>(string name);

	ICallGateProvider<T1, T2, T3, T4, T5, T6, T7, TRet> GetIpcProvider<T1, T2, T3, T4, T5, T6, T7, TRet>(string name);

	ICallGateProvider<T1, T2, T3, T4, T5, T6, T7, T8, TRet> GetIpcProvider<T1, T2, T3, T4, T5, T6, T7, T8, TRet>(string name);

	ICallGateSubscriber<TRet> GetIpcSubscriber<TRet>(string name);

	ICallGateSubscriber<T1, TRet> GetIpcSubscriber<T1, TRet>(string name);

	ICallGateSubscriber<T1, T2, TRet> GetIpcSubscriber<T1, T2, TRet>(string name);

	ICallGateSubscriber<T1, T2, T3, TRet> GetIpcSubscriber<T1, T2, T3, TRet>(string name);

	ICallGateSubscriber<T1, T2, T3, T4, TRet> GetIpcSubscriber<T1, T2, T3, T4, TRet>(string name);

	ICallGateSubscriber<T1, T2, T3, T4, T5, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, TRet>(string name);

	ICallGateSubscriber<T1, T2, T3, T4, T5, T6, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, T6, TRet>(string name);

	ICallGateSubscriber<T1, T2, T3, T4, T5, T6, T7, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, T6, T7, TRet>(string name);

	ICallGateSubscriber<T1, T2, T3, T4, T5, T6, T7, T8, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, T6, T7, T8, TRet>(string name);

	void SavePluginConfig(IPluginConfiguration? currentConfig);

	IPluginConfiguration? GetPluginConfig();

	string GetPluginConfigDirectory();

	string GetPluginLocDirectory();

	T? Create<T>(params object[] scopedObjects) where T : class;

	Task<T> CreateAsync<T>(params object[] scopedObjects) where T : class;

	bool Inject(object instance, params object[] scopedObjects);

	Task InjectAsync(object instance, params object[] scopedObjects);

	Task<PluginUpdate?> CheckForUpdateAsync();
}
