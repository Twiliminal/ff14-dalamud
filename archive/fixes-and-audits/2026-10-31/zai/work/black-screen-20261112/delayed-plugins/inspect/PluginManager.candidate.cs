using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using CheapLoc;
using Dalamud.Configuration;
using Dalamud.Configuration.Internal;
using Dalamud.Game;
using Dalamud.Game.ClientState;
using Dalamud.Game.Gui;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface;
using Dalamud.Interface.Internal;
using Dalamud.IoC;
using Dalamud.Logging.Internal;
using Dalamud.Networking.Http;
using Dalamud.Plugin.Internal.Exceptions;
using Dalamud.Plugin.Internal.Profiles;
using Dalamud.Plugin.Internal.Types;
using Dalamud.Plugin.Internal.Types.Manifest;
using Dalamud.Plugin.Ipc.Internal;
using Dalamud.Plugin.Services;
using Dalamud.Support;
using Dalamud.Utility;
using Dalamud.Utility.Timing;
using Newtonsoft.Json;

namespace Dalamud.Plugin.Internal;

[ServiceManager.BlockingEarlyLoadedService("Accommodation of plugins that blocks the game startup.")]
internal class PluginManager : IInternalDisposableService, IServiceType
{
	public record PluginUpdateProgress(int PluginsProcessed, int TotalPlugins, IPluginManifest CurrentPluginManifest);

	public class StartupLoadTracker
	{
		private readonly Dictionary<string, string> internalToPublic = new Dictionary<string, string>();

		private readonly ConcurrentBag<string> allInternalNames = new ConcurrentBag<string>();

		private readonly ConcurrentBag<string> finishedInternalNames = new ConcurrentBag<string>();

		public float Progress => (float)finishedInternalNames.Count / (float)allInternalNames.Count;

		public IReadOnlySet<string> GetPendingInternalNames()
		{
			HashSet<string> hashSet = new HashSet<string>(allInternalNames);
			hashSet.ExceptWith(finishedInternalNames);
			return hashSet;
		}

		public void Add(string internalName, string publicName)
		{
			internalToPublic[internalName] = publicName;
			allInternalNames.Add(internalName);
		}

		public void Finish(string internalName)
		{
			finishedInternalNames.Add(internalName);
		}

		public string? GetPublicName(string internalName)
		{
			if (!internalToPublic.TryGetValue(internalName, out string value))
			{
				return null;
			}
			return value;
		}
	}

	private static class Locs
	{
		public static string DalamudPluginUpdateSuccessful(string name, Version version)
		{
			return StringExtensions.Format(Loc.Localize("DalamudPluginUpdateSuccessful", "    》 {0} updated to v{1}."), name, version);
		}

		public static string DalamudPluginUpdateFailed(string name, Version version, string why)
		{
			return StringExtensions.Format(Loc.Localize("DalamudPluginUpdateFailed", "    》 {0} update to v{1} failed ({2})."), name, version, why);
		}
	}

	public const int PluginWaitBeforeFreeDefault = 1000;

	private const string BrokenMarkerFileName = ".broken";

	private static readonly ModuleLog Log;

	private readonly Lock pluginListLock = new Lock();

	private readonly DirectoryInfo pluginDirectory;

	private readonly BannedPlugin[]? bannedPlugins;

	private readonly List<LocalPlugin> installedPluginsList = new List<LocalPlugin>();

	private readonly List<RemotePluginManifest> availablePluginsList = new List<RemotePluginManifest>();

	private readonly List<AvailablePluginUpdate> updatablePluginsList = new List<AvailablePluginUpdate>();

	private readonly Task<DalamudLinkPayload> openInstallerWindowPluginChangelogsLink;

	[ServiceManager.ServiceDependency]
	private readonly DalamudConfiguration configuration = Service<DalamudConfiguration>.Get();

	[ServiceManager.ServiceDependency]
	private readonly Dalamud dalamud = Service<Dalamud>.Get();

	[ServiceManager.ServiceDependency]
	private readonly ProfileManager profileManager = Service<ProfileManager>.Get();

	[ServiceManager.ServiceDependency]
	private readonly HappyHttpClient happyHttpClient = Service<HappyHttpClient>.Get();

	private Task? repoRefreshTask;

	private DeferredPluginBoot deferredPluginBoot;

	public static int DalamudApiLevel { get; private set; }

	public int LoadedPluginCount
	{
		get
		{
			int num = 0;
			using (pluginListLock.EnterScope())
			{
				foreach (LocalPlugin installedPlugins in installedPluginsList)
				{
					if (installedPlugins.State == PluginState.Loaded)
					{
						num++;
					}
				}
				return num;
			}
		}
	}

	public IEnumerable<LocalPlugin> InstalledPlugins
	{
		get
		{
			using (pluginListLock.EnterScope())
			{
				return installedPluginsList.ToList();
			}
		}
	}

	public IEnumerable<RemotePluginManifest> AvailablePlugins
	{
		get
		{
			using (pluginListLock.EnterScope())
			{
				return availablePluginsList.ToList();
			}
		}
	}

	public IEnumerable<AvailablePluginUpdate> UpdatablePlugins
	{
		get
		{
			using (pluginListLock.EnterScope())
			{
				return updatablePluginsList.ToList();
			}
		}
	}

	public PluginRepository MainRepo { get; }

	public List<PluginRepository> Repos { get; private set; } = new List<PluginRepository>();

	public bool PluginsReady { get; private set; }

	public bool ReposReady => repoRefreshTask?.IsCompleted ?? false;

	public bool SafeMode { get; set; }

	public PluginConfigurations PluginConfigs { get; }

	public bool LoadBannedPlugins { get; set; }

	public StartupLoadTracker? StartupLoadTracking { get; private set; }

	public event Action? OnInstalledPluginsChanged;

	public event Action? OnAvailablePluginsChanged;

	static PluginManager()
	{
		Log = ModuleLog.Create<PluginManager>();
		DalamudApiLevel = typeof(PluginManager).Assembly.GetName().Version.Major;
	}

	[ServiceManager.ServiceConstructor]
	private PluginManager(ServiceManager.RegisterStartupBlockerDelegate registerStartupBlocker, ServiceManager.RegisterUnloadAfterDelegate registerUnloadAfter)
	{
		pluginDirectory = new DirectoryInfo(dalamud.StartInfo.PluginDirectory);
		if (!pluginDirectory.Exists)
		{
			pluginDirectory.Create();
		}
		SafeMode = EnvironmentConfiguration.DalamudNoPlugins || configuration.PluginSafeMode || dalamud.StartInfo.NoLoadPlugins;
		try
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			string path = Path.Combine(folderPath, "XIVLauncher", ".dalamud_safemode");
			if (File.Exists(path))
			{
				SafeMode = true;
				File.Delete(path);
			}
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Couldn't check safe mode file");
		}
		if (SafeMode)
		{
			configuration.PluginSafeMode = false;
			configuration.QueueSave();
		}
		PluginConfigs = new PluginConfigurations(Path.Combine(Path.GetDirectoryName(dalamud.StartInfo.ConfigurationPath) ?? string.Empty, "pluginConfigs"));
		string text = File.ReadAllText(Path.Combine(dalamud.StartInfo.AssetDirectory, "UIRes", "bannedplugin.json"));
		bannedPlugins = JsonConvert.DeserializeObject<BannedPlugin[]>(text) ?? throw new InvalidDataException("Couldn't deserialize banned plugins manifest.");
		openInstallerWindowPluginChangelogsLink = Service<ChatGui>.GetAsync().ContinueWith((Task<ChatGui> chatGuiTask) => chatGuiTask.Result.AddChatLinkHandler((uint _, SeString _) =>
		{
			Service<DalamudInterface>.GetNullable()?.OpenPluginInstallerTo(PluginInstallerOpenKind.Changelogs);
		}));
		DalamudConfiguration dalamudConfiguration = configuration;
		if (dalamudConfiguration.PluginTestingOptIns == null)
		{
			List<PluginTestingOptIn> list = (dalamudConfiguration.PluginTestingOptIns = new List<PluginTestingOptIn>());
		}
		MainRepo = PluginRepository.CreateMainRepo(happyHttpClient);
		registerStartupBlocker(Task.Run((Action)LoadAndStartLoadSyncPlugins), "Waiting for plugins that asked to be loaded before the game.");
		registerUnloadAfter(ResolvePossiblePluginDependencyServices(), "See the attached comment for the called function.");
	}

	public static bool IsManifestVisible(RemotePluginManifest manifest)
	{
		return !manifest.IsHide;
	}

	public Lock.Scope GetSyncScope()
	{
		return pluginListLock.EnterScope();
	}

	public void PrintUpdatedPlugins(List<PluginUpdateStatus>? updateMetadata, string header)
	{
		Service<ChatGui>.GetAsync().ContinueWith((Task<ChatGui> chatGuiTask) =>
		{
			if (chatGuiTask.IsCompletedSuccessfully)
			{
				ChatGui result = chatGuiTask.Result;
				if (updateMetadata != null && updateMetadata.Count > 0)
				{
					result.Print(new XivChatEntry
					{
						Message = new SeString(new List<Payload>
						{
							new TextPayload(header),
							new TextPayload("  ["),
							new UIForegroundPayload(500),
							openInstallerWindowPluginChangelogsLink.Result,
							new TextPayload(Loc.Localize("DalamudInstallerPluginChangelogHelp", "Open plugin changelogs")),
							RawPayload.LinkTerminator,
							new UIForegroundPayload(0),
							new TextPayload("]")
						}),
						Type = configuration.GeneralChatType
					});
					foreach (PluginUpdateStatus updateMetadatum in updateMetadata)
					{
						if (updateMetadatum.Status == PluginUpdateStatus.StatusKind.Success)
						{
							result.Print(Locs.DalamudPluginUpdateSuccessful(updateMetadatum.AffectedPlugin.Name, updateMetadatum.AffectedPlugin.Version));
						}
						else
						{
							result.Print(new XivChatEntry
							{
								Message = Locs.DalamudPluginUpdateFailed(updateMetadatum.AffectedPlugin.Name, updateMetadatum.AffectedPlugin.Version, PluginUpdateStatus.LocalizeUpdateStatusKind(updateMetadatum.Status)),
								Type = XivChatType.Urgent
							});
						}
					}
				}
			}
		});
	}

	public bool HasTestingOptIn(IPluginManifest manifest)
	{
		return configuration.PluginTestingOptIns.Any((PluginTestingOptIn x) => x.InternalName == manifest.InternalName);
	}

	public bool CanUseTesting(RemotePluginManifest manifest)
	{
		if (!configuration.DoPluginTest)
		{
			return false;
		}
		if (!manifest.TestingDalamudApiLevel.HasValue)
		{
			return false;
		}
		if (!manifest.IsTestingExclusive)
		{
			return manifest.IsAvailableForTesting;
		}
		return true;
	}

	public bool UseTesting(RemotePluginManifest manifest)
	{
		if (CanUseTesting(manifest))
		{
			return HasTestingOptIn(manifest);
		}
		return false;
	}

	void IInternalDisposableService.DisposeService()
	{
		deferredPluginBoot?.Stop();
		UnloadAllPlugins().Wait();
	}

	public async Task UnloadAllPlugins()
	{
		LocalPlugin[] disposablePlugins = installedPluginsList.Where((LocalPlugin plugin) =>
		{
			PluginState state = plugin.State;
			return (uint)(state - 3) <= 1u;
		}).ToArray();
		if (disposablePlugins.Length == 0)
		{
			return;
		}
		Log.Information("==== UNLOADING ALL PLUGINS ====");
		foreach (LocalPlugin item in disposablePlugins.Where((LocalPlugin plugin) => !plugin.Manifest.CanUnloadAsync))
		{
			await item.UnloadAsync(PluginLoaderDisposalMode.None).SuppressException();
		}
		await Task.WhenAll(from plugin in disposablePlugins
			where plugin.Manifest.CanUnloadAsync
			select plugin.UnloadAsync(PluginLoaderDisposalMode.None)).SuppressException();
		await Task.Delay(configuration.PluginWaitBeforeFree ?? 1000);
		await Task.WhenAll(disposablePlugins.Select((LocalPlugin plugin) => plugin.DisposeAsync().AsTask())).SuppressException();
	}

	public async Task SetPluginReposFromConfigAsync(bool notify)
	{
		List<PluginRepository> list = new List<PluginRepository> { MainRepo };
		list.AddRange(from repo in configuration.ThirdRepoList.Where((ThirdPartyRepoSettings repo) => repo.IsEnabled && !repo.Url.IsNullOrEmpty()).DistinctBy((ThirdPartyRepoSettings x) => x.Url)
			select new PluginRepository(happyHttpClient, repo.Url, repo.IsEnabled));
		Repos = list;
		await ReloadAllReposAsync();
	}

	public async Task ReloadAllReposAsync()
	{
		Task task = repoRefreshTask;
		if ((task == null || task.IsCompleted) ? true : false)
		{
			repoRefreshTask = ReloadAllReposInternalAsync();
		}
		await repoRefreshTask;
	}

	public Task WaitForReposAsync()
	{
		return repoRefreshTask ?? throw new Exception("Repo refresh task was never set.");
	}

	public async Task LoadAllPlugins()
	{
		List<PluginDef> list = new List<PluginDef>();
		List<PluginDef> list2 = new List<PluginDef>();
		if (!pluginDirectory.Exists)
		{
			pluginDirectory.Create();
		}
		DirectoryInfo[] directories = pluginDirectory.GetDirectories();
		foreach (DirectoryInfo directoryInfo in directories)
		{
			List<PluginDef> list3 = new List<PluginDef>();
			DirectoryInfo[] directories2 = directoryInfo.GetDirectories();
			foreach (DirectoryInfo directoryInfo2 in directories2)
			{
				try
				{
					FileInfo fileInfo = new FileInfo(Path.Combine(directoryInfo2.FullName, directoryInfo.Name + ".dll"));
					if (!fileInfo.Exists)
					{
						Log.Error("No DLL found for plugin at {Path}", directoryInfo2.FullName);
						continue;
					}
					FileInfo manifestFile = LocalPluginManifest.GetManifestFile(fileInfo);
					if (!manifestFile.Exists)
					{
						Log.Error("No manifest for plugin at {Path}", fileInfo.FullName);
						continue;
					}
					LocalPluginManifest localPluginManifest = LocalPluginManifest.Load(manifestFile);
					if (localPluginManifest == null)
					{
						Log.Error("Manifest for plugin at {Path} was null", fileInfo.FullName);
					}
					else
					{
						list3.Add(new PluginDef(fileInfo, localPluginManifest, null));
					}
				}
				catch (Exception exception)
				{
					Log.Error(exception, "Could not load manifest for installed at {Directory}", directoryInfo2.FullName);
				}
			}
			configuration.QueueSave();
			if (list3.Count == 0)
			{
				Log.Verbose("No versions found for plugin: {Name}", directoryInfo.Name);
				continue;
			}
			try
			{
				list.Add(list3.MaxBy((PluginDef x) => x.Manifest.AssemblyVersion));
			}
			catch (Exception exception2)
			{
				Log.Error(exception2, "Couldn't choose best version for plugin: {Name}", directoryInfo.Name);
			}
		}
		list.Sort(PluginDef.Sorter);
		if (configuration.DevMode == true)
		{
			foreach (DevPluginLocationSettings devPluginLoadLocation in configuration.DevPluginLoadLocations)
			{
				if (!devPluginLoadLocation.IsEnabled)
				{
					continue;
				}
				FileInfo fileInfo2 = new FileInfo(devPluginLoadLocation.Path);
				if (!fileInfo2.Exists)
				{
					Log.Error("Dev plugin path {Path} does not exist", devPluginLoadLocation.Path);
					continue;
				}
				try
				{
					FileInfo manifestFile2 = LocalPluginManifest.GetManifestFile(fileInfo2);
					if (!manifestFile2.Exists)
					{
						Log.Error("DLL at {DllPath} has no manifest, this is no longer valid", fileInfo2.FullName);
						continue;
					}
					LocalPluginManifest localPluginManifest2 = LocalPluginManifest.Load(manifestFile2);
					if (localPluginManifest2 == null)
					{
						Log.Error("Could not deserialize manifest for DLL at {DllPath}", fileInfo2.FullName);
					}
					else if (localPluginManifest2 != null && localPluginManifest2.InternalName.IsNullOrEmpty())
					{
						Log.Error("InternalName for dll at {Path} was null", manifestFile2.FullName);
					}
					else
					{
						list2.Add(new PluginDef(fileInfo2, localPluginManifest2, devPluginLoadLocation));
					}
				}
				catch (Exception exception3)
				{
					Log.Error(exception3, "Could not load manifest for dev at {Directory}", fileInfo2.FullName);
				}
			}
			list2.Sort(PluginDef.Sorter);
			list.InsertRange(0, list2);
		}
		StartupLoadTracking = new StartupLoadTracker();
		foreach (PluginDef item in list.Where((PluginDef x) => x.Manifest.LoadSync))
		{
			StartupLoadTracking.Add(item.Manifest.InternalName, item.Manifest.Name);
		}
		List<PluginDef> syncPlugins = list.Where((PluginDef def) => def.Manifest?.LoadSync ?? false).ToList();
		List<PluginDef> asyncPlugins = list.Where((PluginDef def) =>
		{
			LocalPluginManifest manifest = def.Manifest;
			return (object)manifest == null || !manifest.LoadSync;
		}).ToList();
		List<Task> loadTasks = new List<Task>();
		CancellationTokenSource tokenSource = new CancellationTokenSource(TimeSpan.FromMinutes(5L));
		await LoadPluginsSync("AnytimeSync", syncPlugins.Where((PluginDef def) =>
		{
			LocalPluginManifest manifest = def.Manifest;
			return (object)manifest != null && manifest.LoadRequiredState == 2;
		}), tokenSource.Token);
		loadTasks.Add(LoadPluginsAsync("AnytimeAsync", asyncPlugins.Where((PluginDef def) =>
		{
			LocalPluginManifest manifest = def.Manifest;
			return (object)manifest != null && manifest.LoadRequiredState == 2;
		}), tokenSource.Token));
		Task.Run(async () =>
		{
			Log.Verbose("Starting async boot load");
			Framework framework = await Service<Framework>.GetAsync().ConfigureAwait(continueOnCapturedContext: false);
			Func<Task> func = () => LoadPluginsSync("FrameworkTickSync", syncPlugins.Where((PluginDef def) =>
			{
				LocalPluginManifest manifest = def.Manifest;
				return (object)manifest != null && manifest.LoadRequiredState == 1;
			}), tokenSource.Token);
			CancellationToken token = tokenSource.Token;
			await framework.RunOnTick(func, default, 0, token).ConfigureAwait(continueOnCapturedContext: false);
			Log.Verbose("Loaded FrameworkTickSync plugins (LoadRequiredState == 1)");
			loadTasks.Add(LoadPluginsAsync("FrameworkTickAsync", asyncPlugins.Where((PluginDef def) =>
			{
				LocalPluginManifest manifest = def.Manifest;
				return (object)manifest != null && manifest.LoadRequiredState == 1;
			}), tokenSource.Token));
			Log.Verbose("Kicked off FrameworkTickAsync plugins (LoadRequiredState == 1)");
			await Service<InterfaceManager.InterfaceManagerWithScene>.GetAsync().ConfigureAwait(continueOnCapturedContext: false);
			Log.Verbose(" InterfaceManager is ready, starting to load DrawAvailableSync plugins");
			Func<Task> func2 = () => LoadPluginsSync("DrawAvailableSync", syncPlugins.Where((PluginDef def) =>
			{
				int? num = def.Manifest?.LoadRequiredState;
				return (!num.HasValue || num.GetValueOrDefault() == 0) ? true : false;
			}), tokenSource.Token);
			token = tokenSource.Token;
			await framework.RunOnTick(func2, default, 0, token);
			Log.Verbose("Loaded DrawAvailableSync plugins (LoadRequiredState == 0 or null)");
			loadTasks.Add(LoadPluginsSync("DrawAvailableAsync", asyncPlugins.Where((PluginDef def) =>
			{
				int? num = def.Manifest?.LoadRequiredState;
				return (!num.HasValue || num.GetValueOrDefault() == 0) ? true : false;
			}), tokenSource.Token));
			Log.Verbose("Kicked off DrawAvailableAsync plugins (LoadRequiredState == 0 or null)");
			try
			{
				Log.Verbose("Now waiting for {NumTasks} async load tasks", loadTasks.Count);
				await Task.WhenAll(loadTasks).ConfigureAwait(continueOnCapturedContext: false);
				Log.Information("Loaded plugins on boot");
			}
			catch (Exception exception4)
			{
				Log.Error(exception4, "Failed to load at least one plugin");
			}
			TargetSigScanner targetSigScanner = await Service<TargetSigScanner>.GetAsync().ConfigureAwait(continueOnCapturedContext: false);
			PluginsReady = true;
			NotifyInstalledPluginsChanged();
			targetSigScanner.Save();
			try
			{
				ParanoiaValidatePluginsAndProfiles();
			}
			catch (Exception exception5)
			{
				Log.Error(exception5, "Plugin and profile validation failed!");
			}
			StartupLoadTracking = null;
		}, tokenSource.Token).ContinueWith((Task t) =>
		{
			if (t.IsFaulted)
			{
				Log.Error(t.Exception, "Failed to load FrameworkTickAsync/DrawAvailableAsync plugins");
			}
			else if (t.IsCanceled)
			{
				Log.Error("Loading FrameworkTickAsync/DrawAvailableAsync plugins was canceled");
			}
			else
			{
				Log.Verbose("Finished async boot load");
			}
		});
		async Task LoadPluginOnBoot(string logPrefix, PluginDef pluginDef, CancellationToken token)
		{
			token.ThrowIfCancellationRequested();
			using (Timings.Start(pluginDef.DllFile.Name + ": " + logPrefix + "Boot", "LoadAllPlugins", "/_/Dalamud/Plugin/Internal/PluginManager.cs", 587))
			{
				try
				{
					await LoadPluginAsync(pluginDef.DllFile, pluginDef.Manifest, PluginLoadReason.Boot, pluginDef.DevPluginLocation, isBoot: true);
				}
				catch (InvalidPluginException)
				{
				}
				catch (Exception exception4)
				{
					Log.Error(exception4, "{0}: During boot plugin load, an unexpected error occurred", logPrefix);
				}
			}
		}
		async Task LoadPluginsAsync(string logPrefix, IEnumerable<PluginDef> pluginDefsList, CancellationToken token)
		{
			Log.Information("============= LoadPluginsAsync(" + logPrefix + ") START =============");
			await Task.WhenAll(pluginDefsList.Select((PluginDef pluginDef) => Task.Run(Timings.AttachTimingHandle(() => LoadPluginOnBoot(logPrefix, pluginDef, token)), token)).ToArray()).ConfigureAwait(continueOnCapturedContext: false);
			Log.Information("============= LoadPluginsAsync(" + logPrefix + ") END =============");
		}
		async Task LoadPluginsSync(string logPrefix, IEnumerable<PluginDef> pluginDefsList, CancellationToken token)
		{
			Log.Information("============= LoadPluginsSync(" + logPrefix + ") START =============");
			foreach (PluginDef pluginDefs in pluginDefsList)
			{
				await LoadPluginOnBoot(logPrefix, pluginDefs, token).ConfigureAwait(continueOnCapturedContext: false);
			}
			Log.Information("============= LoadPluginsSync(" + logPrefix + ") END =============");
		}
	}

	public async Task ScanDevPluginsAsync()
	{
		bool listChanged = false;
		foreach (DevPluginLocationSettings devPluginLoadLocation in configuration.DevPluginLoadLocations)
		{
			if (!devPluginLoadLocation.IsEnabled)
			{
				continue;
			}
			FileInfo fileInfo = new FileInfo(devPluginLoadLocation.Path);
			if (!fileInfo.Exists)
			{
				Log.Error("Dev plugin path {Path} does not exist", devPluginLoadLocation.Path);
				continue;
			}
			Log.Verbose("Scanned dev plugin at {Path}", devPluginLoadLocation.Path);
			using (pluginListLock.EnterScope())
			{
				if (installedPluginsList.Any((LocalPlugin lp) => lp.DllFile.FullName == fileInfo.FullName))
				{
					continue;
				}
			}
			FileInfo manifestFile = LocalPluginManifest.GetManifestFile(fileInfo);
			if (!manifestFile.Exists)
			{
				Log.Error("DLL at {DllPath} has no manifest, this is no longer valid", fileInfo.FullName);
				continue;
			}
			LocalPluginManifest localPluginManifest = LocalPluginManifest.Load(manifestFile);
			if (localPluginManifest == null)
			{
				Log.Error("Could not deserialize manifest for DLL at {DllPath}", fileInfo.FullName);
				continue;
			}
			try
			{
				await LoadPluginAsync(fileInfo, localPluginManifest, PluginLoadReason.Installer, devPluginLoadLocation, isBoot: false, doNotLoad: true);
				listChanged = true;
			}
			catch (InvalidPluginException)
			{
			}
			catch (Exception exception)
			{
				Log.Error(exception, "During devPlugin scan, an unexpected error occurred");
			}
		}
		if (listChanged)
		{
			NotifyInstalledPluginsChanged();
		}
	}

	public async Task<LocalPlugin> InstallPluginAsync(RemotePluginManifest repoManifest, bool useTesting, PluginLoadReason reason)
	{
		return await InstallPluginInternalAsync(repoManifest, useTesting, reason, await DownloadPluginAsync(repoManifest, useTesting));
	}

	public void RemovePlugin(LocalPlugin plugin)
	{
		if (plugin.State != PluginState.Unloaded && plugin.HasEverStartedLoad)
		{
			throw new InvalidPluginOperationException("Unable to remove " + plugin.Name + ", not unloaded and had loaded before");
		}
		using (pluginListLock.EnterScope())
		{
			installedPluginsList.Remove(plugin);
		}
		NotifyInstalledPluginsChanged();
		NotifyAvailablePluginsChanged();
	}

	public void CleanupPlugins()
	{
		DirectoryInfo[] directories = pluginDirectory.GetDirectories();
		foreach (DirectoryInfo directoryInfo in directories)
		{
			try
			{
				if (File.Exists(Path.Combine(directoryInfo.FullName, ".broken")))
				{
					Log.Warning("Cleaning up broken plugin {Name}", directoryInfo.Name);
					directoryInfo.Delete(recursive: true);
					continue;
				}
				DirectoryInfo[] directories2 = directoryInfo.GetDirectories();
				directories2 = directories2.OrderByDescending((DirectoryInfo dir) =>
				{
					if (!Version.TryParse(dir.Name, out Version result))
					{
						Log.Debug("Not a version, cleaning up " + dir.FullName);
						dir.Delete(recursive: true);
					}
					return result;
				}).ToArray();
				if (directories2.Length == 0)
				{
					Log.Information("No versions: cleaning up " + directoryInfo.FullName);
					directoryInfo.Delete(recursive: true);
					continue;
				}
				for (int num = 0; num < directories2.Length; num++)
				{
					DirectoryInfo directoryInfo2 = directories2[num];
					try
					{
						if (num != 0)
						{
							Log.Information("Old version: cleaning up " + directoryInfo2.FullName);
							directoryInfo2.Delete(recursive: true);
							continue;
						}
						FileInfo fileInfo = new FileInfo(Path.Combine(directoryInfo2.FullName, directoryInfo.Name + ".dll"));
						if (!fileInfo.Exists)
						{
							Log.Information("Missing dll: cleaning up " + directoryInfo2.FullName);
							directoryInfo2.Delete(recursive: true);
							continue;
						}
						FileInfo manifestFile = LocalPluginManifest.GetManifestFile(fileInfo);
						if (!manifestFile.Exists)
						{
							Log.Information("Missing manifest: cleaning up " + directoryInfo2.FullName);
							directoryInfo2.Delete(recursive: true);
							continue;
						}
						if (manifestFile.Length == 0L)
						{
							Log.Information("Manifest empty: cleaning up " + directoryInfo2.FullName);
							directoryInfo2.Delete(recursive: true);
							continue;
						}
						LocalPluginManifest localPluginManifest = LocalPluginManifest.Load(manifestFile);
						if (localPluginManifest.ScheduledForDeletion)
						{
							Log.Information("Scheduled deletion: cleaning up " + directoryInfo2.FullName);
							directoryInfo2.Delete(recursive: true);
						}
					}
					catch (Exception exception)
					{
						Log.Error(exception, "Could not clean up " + directoryInfo2.FullName);
					}
				}
			}
			catch (Exception exception2)
			{
				Log.Error(exception2, "Could not clean up " + directoryInfo.FullName);
			}
		}
	}

	public async Task<IEnumerable<PluginUpdateStatus>> UpdatePluginsAsync(ICollection<AvailablePluginUpdate> toUpdate, bool dryRun, bool autoUpdate = false, IProgress<PluginUpdateProgress>? progress = null)
	{
		Log.Information("Starting plugin update");
		List<Task<PluginUpdateStatus>> list = new List<Task<PluginUpdateStatus>>();
		int totalPlugins = toUpdate.Count;
		int processedPlugins = 0;
		foreach (AvailablePluginUpdate item in toUpdate)
		{
			if (!item.InstalledPlugin.IsDev && !item.InstalledPlugin.Manifest.ScheduledForDeletion)
			{
				list.Add(UpdateSinglePluginWithProgressAsync(item));
			}
		}
		PluginUpdateStatus[] array = await Task.WhenAll(list);
		NotifyInstalledPluginsChanged();
		NotifyPluginsForStateChange(autoUpdate ? PluginListInvalidationKind.AutoUpdate : PluginListInvalidationKind.Update, array.Select((PluginUpdateStatus x) => x.AffectedPlugin));
		Log.Information("Plugin update OK. {UpdateCount} plugins updated", array.Length);
		return array;
		async Task<PluginUpdateStatus> UpdateSinglePluginWithProgressAsync(AvailablePluginUpdate plugin)
		{
			PluginUpdateStatus result = await UpdateSinglePluginAsync(plugin, notify: false, dryRun);
			if (progress != null)
			{
				int pluginsProcessed = Interlocked.Increment(ref processedPlugins);
				progress.Report(new PluginUpdateProgress(pluginsProcessed, totalPlugins, plugin.InstalledPlugin.Manifest));
			}
			return result;
		}
	}

	public async Task<PluginUpdateStatus> UpdateSinglePluginAsync(AvailablePluginUpdate metadata, bool notify, bool dryRun)
	{
		LocalPlugin plugin = metadata.InstalledPlugin;
		Guid workingPluginId = metadata.InstalledPlugin.EffectiveWorkingPluginId;
		if (workingPluginId == Guid.Empty)
		{
			throw new Exception("Existing plugin had no WorkingPluginId");
		}
		Version version = (metadata.UseTesting ? metadata.UpdateManifest.TestingAssemblyVersion : metadata.UpdateManifest.AssemblyVersion);
		PluginUpdateStatus updateStatus = new PluginUpdateStatus
		{
			AffectedPlugin = new ActivePluginsChangedEventArgs.AffectedPlugin(plugin, version),
			Status = PluginUpdateStatus.StatusKind.Success,
			HasChangelog = !metadata.UpdateManifest.Changelog.IsNullOrWhitespace()
		};
		lock (installedPluginsList)
		{
			if (installedPluginsList.FirstOrDefault((LocalPlugin x) => x.EffectiveWorkingPluginId == workingPluginId)?.EffectiveVersion == metadata.EffectiveVersion)
			{
				Log.Information("Plugin {Name} is already up to date", plugin.Manifest.Name);
				updateStatus.Status = PluginUpdateStatus.StatusKind.AlreadyUpToDate;
				return updateStatus;
			}
		}
		if (!dryRun)
		{
			Stream updateStream;
			try
			{
				updateStream = await DownloadPluginAsync(metadata.UpdateManifest, metadata.UseTesting);
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Error during download (update)");
				updateStatus.Status = PluginUpdateStatus.StatusKind.FailedDownload;
				return updateStatus;
			}
			PluginState state = plugin.State;
			if (((uint)(state - 3) <= 1u || state == PluginState.DependencyResolutionFailed) ? true : false)
			{
				try
				{
					await plugin.UnloadAsync();
				}
				catch (Exception exception2)
				{
					Log.Error(exception2, "Error during unload (update)");
					updateStatus.Status = PluginUpdateStatus.StatusKind.FailedUnload;
					return updateStatus;
				}
			}
			if (plugin.IsDev)
			{
				throw new Exception("We should never update a dev plugin");
			}
			try
			{
				await InstallPluginInternalAsync(metadata.UpdateManifest, metadata.UseTesting, PluginLoadReason.Update, updateStream, plugin);
			}
			catch (Exception exception3)
			{
				Log.Error(exception3, "Error during install (update)");
				updateStatus.Status = PluginUpdateStatus.StatusKind.FailedLoad;
				return updateStatus;
			}
		}
		if (notify && updateStatus.Status == PluginUpdateStatus.StatusKind.Success)
		{
			NotifyInstalledPluginsChanged();
		}
		return updateStatus;
	}

	public async Task DeleteConfigurationAsync(LocalPlugin plugin)
	{
		PluginState state = plugin.State;
		if ((state == PluginState.Unloading || state == PluginState.Loading) ? true : false)
		{
			throw new Exception("Cannot delete configuration for a loading/unloading plugin");
		}
		bool isReloading = plugin.IsLoaded;
		if (isReloading)
		{
			await plugin.UnloadAsync();
		}
		long waitUntil = Environment.TickCount64 + 1000;
		while (Environment.TickCount64 < waitUntil)
		{
			try
			{
				PluginConfigs.Delete(plugin.Manifest.InternalName);
			}
			catch (IOException)
			{
				await Task.Delay(100);
				continue;
			}
			break;
		}
		if (isReloading)
		{
			await plugin.LoadAsync(PluginLoadReason.Installer);
		}
	}

	public bool IsManifestEligible(RemotePluginManifest manifest)
	{
		if (manifest.IsTestingExclusive && !configuration.DoPluginTest)
		{
			return false;
		}
		if (manifest.ApplicableVersion < dalamud.StartInfo.GameVersion)
		{
			return false;
		}
		int num = ((CanUseTesting(manifest) && manifest.TestingDalamudApiLevel.HasValue && manifest.TestingDalamudApiLevel.Value > manifest.DalamudApiLevel) ? manifest.TestingDalamudApiLevel.Value : manifest.DalamudApiLevel);
		if (num < DalamudApiLevel - 1)
		{
			return false;
		}
		if (IsManifestBanned(manifest))
		{
			return false;
		}
		return true;
	}

	public bool IsManifestBanned(IPluginManifest manifest)
	{
		if (bannedPlugins == null)
		{
			throw new Exception("Banned plugins not loaded");
		}
		if (LoadBannedPlugins)
		{
			return false;
		}
		Version versionToCheck = manifest.AssemblyVersion;
		if (manifest is RemotePluginManifest remotePluginManifest && UseTesting(remotePluginManifest) && remotePluginManifest.TestingAssemblyVersion > manifest.AssemblyVersion)
		{
			versionToCheck = remotePluginManifest.TestingAssemblyVersion;
		}
		return bannedPlugins.Any((BannedPlugin ban) => (ban.Name == manifest.InternalName || ban.Name == Hash.GetStringSha256Hash(manifest.InternalName)) && (ban.AssemblyVersion == null || ban.AssemblyVersion >= versionToCheck));
	}

	public string GetBanReason(PluginManifest manifest)
	{
		return bannedPlugins.LastOrDefault((BannedPlugin ban) => ban.Name == manifest.InternalName).Reason;
	}

	public LocalPlugin? FindCallingPlugin(StackTrace trace)
	{
		StackFrame[] frames = trace.GetFrames();
		foreach (StackFrame stackFrame in frames)
		{
			Type type = stackFrame.GetMethod()?.DeclaringType;
			if (type == null)
			{
				continue;
			}
			using (pluginListLock.EnterScope())
			{
				foreach (LocalPlugin installedPlugins in installedPluginsList)
				{
					if (installedPlugins.Assembly != null && installedPlugins.Assembly.GetName().FullName == type.Assembly.GetName().FullName)
					{
						return installedPlugins;
					}
				}
			}
		}
		return null;
	}

	public void NotifyPluginsForStateChange(PluginListInvalidationKind kind, IEnumerable<IActivePluginsChangedEventArgs.IAffectedPlugin> affectedPlugins)
	{
		using (pluginListLock.EnterScope())
		{
			foreach (LocalPlugin installedPlugins in installedPluginsList)
			{
				if (installedPlugins.IsLoaded && installedPlugins.DalamudInterface != null)
				{
					installedPlugins.DalamudInterface.NotifyActivePluginsChanged(new ActivePluginsChangedEventArgs(kind, affectedPlugins));
				}
			}
		}
	}

	private static IEnumerable<Type> ResolvePossiblePluginDependencyServices()
	{
		yield return typeof(DataShare);
		yield return typeof(InterfaceManager);
		foreach (Type serviceType in ServiceManager.GetConcreteServiceTypes())
		{
			if (serviceType == typeof(PluginManager))
			{
				continue;
			}
			if (serviceType.GetServiceKind() == ServiceManager.ServiceKind.ScopedService)
			{
				Type asService = ServiceHelpers.GetAsService(serviceType);
				IReadOnlyCollection<Type> dependencies = ServiceHelpers.GetDependencies(asService, includeUnloadDependencies: false);
				ServiceManager.Log.Verbose("Found dependencies of scoped plugin service {Type} ({Cnt})", serviceType.FullName, dependencies.Count);
				foreach (Type item in dependencies)
				{
					if (item == typeof(PluginManager))
					{
						throw new Exception("Scoped plugin services cannot depend on PluginManager.");
					}
					ServiceManager.Log.Verbose("PluginManager MUST depend on {Type} via {BaseType}", item.FullName, serviceType.FullName);
					yield return item;
				}
			}
			else
			{
				PluginInterfaceAttribute customAttribute = serviceType.GetCustomAttribute<PluginInterfaceAttribute>(inherit: true);
				if (customAttribute != null)
				{
					ServiceManager.Log.Verbose("PluginManager MUST depend on {Type}", serviceType.FullName);
					yield return serviceType;
				}
			}
		}
	}

	private void ParanoiaValidatePluginsAndProfiles()
	{
		List<Guid> list = new List<Guid>();
		foreach (LocalPlugin installedPlugin in InstalledPlugins)
		{
			if (installedPlugin.EffectiveWorkingPluginId == Guid.Empty)
			{
				throw new Exception(((installedPlugin is LocalDevPlugin) ? "DevPlugin" : "Plugin") + " '" + installedPlugin.Manifest.InternalName + "' has an empty WorkingPluginId.");
			}
			if (list.Contains(installedPlugin.EffectiveWorkingPluginId))
			{
				throw new Exception($"{((installedPlugin is LocalDevPlugin) ? "DevPlugin" : "Plugin")} '{installedPlugin.Manifest.InternalName}' has a duplicate WorkingPluginId '{installedPlugin.EffectiveWorkingPluginId}'");
			}
			list.Add(installedPlugin.EffectiveWorkingPluginId);
		}
		profileManager.ParanoiaValidateProfiles();
	}

	private async Task<Stream> DownloadPluginAsync(RemotePluginManifest repoManifest, bool useTesting)
	{
		string requestUri = (useTesting ? repoManifest.DownloadLinkTesting : repoManifest.DownloadLinkInstall);
		HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, requestUri)
		{
			Headers = 
			{
				Accept = 
				{
					new MediaTypeWithQualityHeaderValue("application/zip")
				}
			}
		};
		HttpResponseMessage httpResponseMessage = await happyHttpClient.SharedHttpClient.SendAsync(request);
		httpResponseMessage.EnsureSuccessStatusCode();
		return await httpResponseMessage.Content.ReadAsStreamAsync();
	}

	private async Task<LocalPlugin> InstallPluginInternalAsync(RemotePluginManifest repoManifest, bool useTesting, PluginLoadReason reason, Stream zipStream, LocalPlugin? pluginToReplace = null)
	{
		Version version = (useTesting ? repoManifest.TestingAssemblyVersion : repoManifest.AssemblyVersion);
		Log.Debug($"Installing plugin {repoManifest.Name} (testing={useTesting}, version={version}, reason={reason})");
		if (reason == PluginLoadReason.Installer)
		{
			try
			{
				Guid[] array = (from x in profileManager.DefaultProfile.Plugins
					where InstalledPlugins.All((LocalPlugin y) => y.EffectiveWorkingPluginId != x.WorkingPluginId)
					select x.WorkingPluginId).ToArray();
				if (array.Length != 0)
				{
					Log.Verbose("Removing {Cnt} orphaned entries from default profile", array.Length);
					Guid[] array2 = array;
					foreach (Guid workingPluginId in array2)
					{
						await profileManager.DefaultProfile.RemoveAsync(workingPluginId, apply: false, checkDefault: false);
					}
				}
			}
			catch (ProfileOperationException exception)
			{
				Log.Error(exception, "Error during default profile cleanup");
			}
		}
		else if (pluginToReplace == null)
		{
			throw new ArgumentNullException("pluginToReplace", "Must be replacing a plugin when updating");
		}
		if (useTesting && configuration.PluginTestingOptIns.All((PluginTestingOptIn x) => x.InternalName != repoManifest.InternalName))
		{
			configuration.PluginTestingOptIns.Add(new PluginTestingOptIn(repoManifest.InternalName));
			configuration.QueueSave();
		}
		DirectoryInfo pluginVersionsDir = new DirectoryInfo(Path.Combine(pluginDirectory.FullName, repoManifest.InternalName));
		DirectoryInfo tempOutputDir = new DirectoryInfo(FilesystemUtil.GetTempFileName());
		DirectoryInfo outputDir = new DirectoryInfo(Path.Combine(pluginVersionsDir.FullName, version?.ToString() ?? string.Empty));
		FilesystemUtil.DeleteAndRecreateDirectory(tempOutputDir);
		FilesystemUtil.DeleteAndRecreateDirectory(outputDir);
		Log.Debug("Extracting plugin to {TempOutputDir}", tempOutputDir);
		try
		{
			using ZipArchive archive = new ZipArchive(zipStream);
			foreach (ZipArchiveEntry entry in archive.Entries)
			{
				FileInfo fileInfo = new FileInfo(Path.GetFullPath(Path.Combine(tempOutputDir.FullName, entry.FullName)));
				if (!fileInfo.FullName.StartsWith(tempOutputDir.FullName, StringComparison.OrdinalIgnoreCase))
				{
					throw new IOException("Trying to extract file outside of destination directory. See this link for more info: https://snyk.io/research/zip-slip-vulnerability");
				}
				if (fileInfo.Directory == null)
				{
					throw new IOException("Output directory invalid.");
				}
				if (entry.Name.IsNullOrEmpty())
				{
					Log.Verbose("ZipFile name is null or empty, treating as a directory: {Path}", fileInfo.Directory.FullName);
					Directory.CreateDirectory(fileInfo.Directory.FullName);
				}
				else
				{
					Directory.CreateDirectory(fileInfo.Directory.FullName);
					entry.ExtractToFile(fileInfo.FullName, overwrite: true);
				}
			}
			FileInfo pluginFile = LocalPluginManifest.GetPluginFile(tempOutputDir, repoManifest);
			FileInfo manifestFile = LocalPluginManifest.GetManifestFile(pluginFile);
			LocalPluginManifest localPluginManifest = LocalPluginManifest.Load(manifestFile) ?? throw new Exception("Plugin had no valid manifest");
			if (localPluginManifest.InternalName != repoManifest.InternalName)
			{
				throw new Exception("Distributed internal name does not match repo internal name, distributed: " + localPluginManifest.InternalName + " repo: " + repoManifest.InternalName);
			}
			if (localPluginManifest.AssemblyVersion != version)
			{
				throw new Exception($"Distributed plugin version does not match repo version, distributed: {localPluginManifest.AssemblyVersion} repo: {version}");
			}
			if (localPluginManifest.WorkingPluginId != Guid.Empty)
			{
				throw new Exception("Plugin shall not specify a WorkingPluginId");
			}
			Guid? guid;
			if (pluginToReplace != null)
			{
				guid = pluginToReplace.EffectiveWorkingPluginId;
				Log.Verbose("WorkingPluginId: Replace {Name} as {WorkingPluginId}", pluginToReplace.InternalName, guid);
			}
			else
			{
				guid = Guid.NewGuid();
				Log.Verbose("WorkingPluginId: New {Name} as {WorkingPluginId}", localPluginManifest.InternalName, guid);
			}
			localPluginManifest.WorkingPluginId = guid ?? throw new Exception("Failed to pick a new WorkingPluginId");
			if (useTesting)
			{
				localPluginManifest.Testing = true;
			}
			localPluginManifest.InstalledFromUrl = (repoManifest.SourceRepo.IsThirdParty ? repoManifest.SourceRepo.PluginMasterUrl : "OFFICIAL");
			localPluginManifest.Dip17Channel = repoManifest.Dip17Channel;
			localPluginManifest.Save(manifestFile, "installation");
			Log.Debug("Copying plugin from {TempOutputDir} to {OutputDir}", tempOutputDir, outputDir);
			FilesystemUtil.CopyFilesRecursively(tempOutputDir, outputDir);
			FileInfo pluginFile2 = LocalPluginManifest.GetPluginFile(outputDir, repoManifest);
			FileInfo manifestFile2 = LocalPluginManifest.GetManifestFile(pluginFile2);
			LocalPluginManifest manifest = LocalPluginManifest.Load(manifestFile2) ?? throw new Exception("Plugin had no valid manifest after copy");
			Log.Information("Staged plugin {InternalName} (testing={UseTesting})", localPluginManifest.Name, useTesting);
			return await LoadPluginAsync(pluginFile2, manifest, reason, null, isBoot: false, doNotLoad: false, pluginToReplace);
		}
		catch
		{
			try
			{
				outputDir.Delete(recursive: true);
			}
			catch
			{
				File.WriteAllText(Path.Combine(pluginVersionsDir.FullName, ".broken"), string.Empty);
			}
			throw;
		}
		finally
		{
			tempOutputDir.Delete(recursive: true);
		}
	}

	private async Task<LocalPlugin> LoadPluginAsync(FileInfo dllFile, LocalPluginManifest manifest, PluginLoadReason reason, DevPluginLocationSettings? devPluginLocation = null, bool isBoot = false, bool doNotLoad = false, LocalPlugin? pluginToReplace = null)
	{
		bool loadPlugin = !doNotLoad;
		if (manifest != null && (manifest.InternalName == null || manifest.Name == null))
		{
			Log.Error("{FileName}: Your manifest has no internal name or name set! Can't load this.", dllFile.FullName);
			throw new Exception("No internal name");
		}
		LocalPlugin plugin;
		using (pluginListLock.EnterScope())
		{
			if (installedPluginsList.Any((LocalPlugin lp) => lp.DllFile.FullName == dllFile.FullName))
			{
				throw new InvalidOperationException("Plugin at the provided path is already loaded");
			}
			if (devPluginLocation != null)
			{
				Log.Information("Loading dev plugin {Name}", manifest.InternalName);
				plugin = new LocalDevPlugin(dllFile, manifest, devPluginLocation);
			}
			else
			{
				Log.Information("Loading plugin {Name}", manifest.InternalName);
				plugin = new LocalPlugin(dllFile, manifest);
			}
			if (pluginToReplace != null)
			{
				if (pluginToReplace.IsLoaded)
				{
					throw new InvalidOperationException("Plugin must be unloaded before it can be replaced");
				}
				if (!installedPluginsList.Remove(pluginToReplace))
				{
					throw new InvalidOperationException("Failed to remove plugin that is being replaced");
				}
				Log.Verbose("Removed plugin {Name} v{Version} from loaded plugins list", pluginToReplace.InternalName, pluginToReplace.EffectiveVersion);
			}
			installedPluginsList.Add(plugin);
			NotifyInstalledPluginsChanged();
			Log.Verbose("Added plugin {Name} v{Version} to loaded plugins list", manifest.InternalName, manifest.AssemblyVersion);
		}
		await (pluginToReplace?.DisposeAsync() ?? ValueTask.CompletedTask);
		Log.Verbose("Starting to load plugin {Name} at {FileLocation}", manifest.InternalName, dllFile.FullName);
		if (plugin.EffectiveWorkingPluginId == Guid.Empty)
		{
			throw new Exception("Plugin should have a WorkingPluginId at this point");
		}
		profileManager.MigrateProfilesToGuidsForPlugin(plugin.Manifest.InternalName, plugin.EffectiveWorkingPluginId);
		bool wantedByAnyProfile = false;
		if (devPluginLocation != null)
		{
			LocalDevPlugin devPlugin = (LocalDevPlugin)plugin;
			loadPlugin &= !isBoot;
			bool? flag = profileManager.DefaultProfile.WantsPlugin(plugin.EffectiveWorkingPluginId);
			if (!flag.HasValue)
			{
				Log.Verbose("DevPlugin {Name} not wanted in default plugin", plugin.Manifest.InternalName);
				wantedByAnyProfile = await profileManager.GetWantStateAsync(plugin.EffectiveWorkingPluginId, plugin.Manifest.InternalName, defaultState: false, addIfNotDeclared: false);
				if (wantedByAnyProfile)
				{
					loadPlugin = true;
				}
			}
			else if (flag == false && devPlugin.StartOnBoot)
			{
				Log.Verbose("DevPlugin {Name} disabled and StartOnBoot => disable", plugin.Manifest.InternalName);
				await profileManager.DefaultProfile.AddOrUpdateAsync(plugin.EffectiveWorkingPluginId, plugin.Manifest.InternalName, state: false, apply: false);
				loadPlugin = false;
			}
			else if (flag == true && devPlugin.StartOnBoot)
			{
				Log.Verbose("DevPlugin {Name} enabled and StartOnBoot => enable", plugin.Manifest.InternalName);
				await profileManager.DefaultProfile.AddOrUpdateAsync(plugin.EffectiveWorkingPluginId, plugin.Manifest.InternalName, state: true, apply: false);
				loadPlugin = !doNotLoad;
			}
			else if (flag == true && !devPlugin.StartOnBoot)
			{
				Log.Verbose("DevPlugin {Name} enabled and !StartOnBoot => disable", plugin.Manifest.InternalName);
				await profileManager.DefaultProfile.AddOrUpdateAsync(plugin.EffectiveWorkingPluginId, plugin.Manifest.InternalName, state: false, apply: false);
				loadPlugin = false;
			}
			else if (flag == false && !devPlugin.StartOnBoot)
			{
				Log.Verbose("DevPlugin {Name} disabled and !StartOnBoot => disable", plugin.Manifest.InternalName);
				await profileManager.DefaultProfile.AddOrUpdateAsync(plugin.EffectiveWorkingPluginId, plugin.Manifest.InternalName, state: false, apply: false);
				loadPlugin = false;
			}
			if (devPlugin.IsOutdated)
			{
				loadPlugin = false;
				Log.Warning("DevPlugin {Name} is outdated, not loading automatically - update DalamudPackager or SDK!", plugin.Manifest.InternalName);
			}
			plugin = devPlugin;
		}
		bool defaultState = ((object)manifest == null || !manifest.Disabled) & loadPlugin;
		bool flag2 = wantedByAnyProfile;
		if (!flag2)
		{
			flag2 = await profileManager.GetWantStateAsync(plugin.EffectiveWorkingPluginId, plugin.Manifest.InternalName, defaultState);
		}
		wantedByAnyProfile = flag2;
		Log.Information("{Name} defaultState: {State} wantedByAnyProfile: {WantedByAny} loadPlugin: {LoadPlugin}", plugin.Manifest.InternalName, defaultState, wantedByAnyProfile, loadPlugin);
		if (loadPlugin)
		{
			try
			{
				if (wantedByAnyProfile && !plugin.IsOrphaned)
				{
					await plugin.LoadAsync(reason);
				}
				else
				{
					Log.Verbose("{Name} not loaded, wantToLoad:{WantedByAnyProfile} orphaned:{IsOrphaned}", manifest.InternalName, wantedByAnyProfile, plugin.IsOrphaned);
				}
			}
			catch (InvalidPluginException)
			{
				throw;
			}
			catch (BannedPluginException)
			{
				Log.Information("{InternalName}: Plugin was banned, adding anyways", plugin.Manifest.InternalName);
			}
			catch (Exception exception)
			{
				if (plugin.IsDev)
				{
					Log.Information(exception, "{InternalName}: Dev plugin failed to load", plugin.Manifest.InternalName);
				}
				else if (plugin.IsOutdated)
				{
					Log.Information(exception, "{InternalName}: Plugin was outdated", plugin.Manifest.InternalName);
				}
				else if (plugin.IsOrphaned)
				{
					Log.Information(exception, "{InternalName}: Plugin was orphaned", plugin.Manifest.InternalName);
				}
				else if (isBoot)
				{
					Log.Information(exception, "{InternalName}: Regular plugin failed to load", plugin.Manifest.InternalName);
				}
				else
				{
					if (plugin.CheckPolicy())
					{
						throw;
					}
					Log.Information(exception, "{InternalName}: Plugin not loaded due to policy", plugin.Manifest.InternalName);
				}
			}
		}
		if (manifest.LoadSync)
		{
			StartupLoadTracking?.Finish(manifest.InternalName);
		}
		return plugin;
	}

	private void DetectAvailablePluginUpdates()
	{
		Log.Debug("Starting plugin update check...");
		using (pluginListLock.EnterScope())
		{
			updatablePluginsList.Clear();
			foreach (LocalPlugin plugin in installedPluginsList)
			{
				Version installedVersion = plugin.Manifest.AssemblyVersion;
				List<(bool, bool, Version, RemotePluginManifest)> list = (from tpl in (from remoteManifest in AvailablePlugins
						where plugin.Manifest.InternalName == remoteManifest.InternalName
						where plugin.Manifest.InstalledFromUrl == remoteManifest.SourceRepo.PluginMasterUrl || !remoteManifest.SourceRepo.IsThirdParty
						where remoteManifest.MinimumDalamudVersion == null || Versioning.GetAssemblyVersionParsed() >= remoteManifest.MinimumDalamudVersion
						where !remoteManifest.IsTestingExclusive || UseTesting(remoteManifest)
						select remoteManifest).Where((RemotePluginManifest remoteManifest) =>
					{
						int num = ((UseTesting(remoteManifest) && remoteManifest.TestingDalamudApiLevel.HasValue) ? remoteManifest.TestingDalamudApiLevel.Value : remoteManifest.DalamudApiLevel);
						return num == DalamudApiLevel;
					}).Select((RemotePluginManifest remoteManifest) =>
					{
						bool flag = UseTesting(remoteManifest);
						Version version = (flag ? remoteManifest.TestingAssemblyVersion : remoteManifest.AssemblyVersion);
						bool item = version > installedVersion;
						return (isUpdate: item, useTesting: flag, candidateVersion: version, remoteManifest: remoteManifest);
					})
					where tpl.isUpdate
					select tpl).ToList();
				if (list.Count > 0)
				{
					(bool, bool, Version, RemotePluginManifest) tuple = list.Aggregate(((bool isUpdate, bool useTesting, Version candidateVersion, RemotePluginManifest remoteManifest) t1, (bool isUpdate, bool useTesting, Version candidateVersion, RemotePluginManifest remoteManifest) t2) => (!(t1.candidateVersion > t2.candidateVersion)) ? t2 : t1);
					updatablePluginsList.Add(new AvailablePluginUpdate(plugin, tuple.Item4, tuple.Item2));
				}
			}
			Log.Debug("Update check found {updateCount} available updates.", updatablePluginsList.Count);
		}
	}

	private async Task ReloadAllReposInternalAsync(bool notify = true)
	{
		Log.Information("Now reloading all repos...");
		try
		{
			await Repos.First().ReloadAsync();
			await Task.WhenAll(from repo in Repos.Skip(1)
				select repo.ReloadAsync());
			Log.Information("Repos reloaded, now refiltering...");
			RefilterAvailablePlugins(notify);
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Could not reload plugin repositories");
		}
	}

	private void RefilterAvailablePlugins(bool notify = true)
	{
		using (pluginListLock.EnterScope())
		{
			availablePluginsList.Clear();
			availablePluginsList.AddRange(Repos.SelectMany((PluginRepository repo) => repo.PluginMaster).Where(IsManifestEligible).Where(IsManifestVisible));
			if (notify)
			{
				NotifyAvailablePluginsChanged();
			}
		}
	}

	private void NotifyAvailablePluginsChanged()
	{
		DetectAvailablePluginUpdates();
		OnAvailablePluginsChanged?.InvokeSafely();
	}

	private void NotifyInstalledPluginsChanged()
	{
		DetectAvailablePluginUpdates();
		OnInstalledPluginsChanged?.InvokeSafely();
	}

	private void LoadAndStartLoadSyncPlugins()
	{
		try
		{
			using (Timings.Start("PM Load Plugin Repos", "LoadAndStartLoadSyncPlugins", "/_/Dalamud/Plugin/Internal/PluginManager.cs", 1861))
			{
				SetPluginReposFromConfigAsync(notify: false);
				OnInstalledPluginsChanged += () =>
				{
					Task.Run((Action)Troubleshooting.LogTroubleshooting);
				};
				Log.Information("Repos loaded!");
			}
			using (Timings.Start("PM Cleanup Plugins", "LoadAndStartLoadSyncPlugins", "/_/Dalamud/Plugin/Internal/PluginManager.cs", 1869))
			{
				CleanupPlugins();
				Log.Information("Plugin cleanup OK!");
			}
			using (Timings.Start("PM Load Sync Plugins", "LoadAndStartLoadSyncPlugins", "/_/Dalamud/Plugin/Internal/PluginManager.cs", 1875))
			{
				Task task = Task.Run((Func<Task?>)ScheduleDeferredPluginBoot).ContinueWith((Task t) =>
				{
					if (t.IsFaulted)
					{
						Log.Error(t.Exception, "Error in LoadAllPlugins()");
					}
					Task.Run((Action)Troubleshooting.LogTroubleshooting);
				});
				if (configuration.IsResumeGameAfterPluginLoad & SafeMode)
				{
					Log.Verbose("Waiting for all plugins to load before resuming game");
					task.Wait();
				}
				Log.Information("Boot load started");
			}
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Plugin load failed");
		}
	}

	private bool IsCharacterReadyForDeferredPluginBoot()
	{
		return Service<ClientState>.GetNullable(ExceptionPropagationMode.PropagateAll)?.IsReadyForDeferredPluginBoot() ?? false;
	}

	private IFramework GetDeferredBootFramework()
	{
		return Service<Framework>.Get();
	}

	private Task LoadPluginsAfterCharacterEntry()
	{
		Log.Information("Character ready; loading enabled plugins.");
		return LoadAllPlugins();
	}

	private Task ScheduleDeferredPluginBoot()
	{
		if (SafeMode)
		{
			return LoadAllPlugins();
		}
		Log.Information("Enabled plugins will load after character entry.");
		deferredPluginBoot = new DeferredPluginBoot(Service<Framework>.GetAsync(), GetDeferredBootFramework, IsCharacterReadyForDeferredPluginBoot, LoadPluginsAfterCharacterEntry);
		return deferredPluginBoot.Run();
	}
}
