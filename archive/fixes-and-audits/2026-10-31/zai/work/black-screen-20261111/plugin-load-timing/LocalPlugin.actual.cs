using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Common;
using Dalamud.Configuration.Internal;
using Dalamud.Game;
using Dalamud.Interface.Internal;
using Dalamud.IoC.Internal;
using Dalamud.Logging.Internal;
using Dalamud.Plugin.Internal.Exceptions;
using Dalamud.Plugin.Internal.Loader;
using Dalamud.Plugin.Internal.Profiles;
using Dalamud.Plugin.Internal.Types.Manifest;
using Dalamud.Utility;
using Lumina;
using Lumina.Excel.Sheets;

namespace Dalamud.Plugin.Internal.Types;

internal class LocalPlugin : IAsyncDisposable
{
	protected LocalPluginManifest manifest;

	private static readonly ModuleLog Log = ModuleLog.Create<LocalPlugin>();

	private readonly FileInfo manifestFile;

	private readonly FileInfo disabledFile;

	private readonly FileInfo testingFile;

	private readonly SemaphoreSlim pluginLoadStateLock = new SemaphoreSlim(1);

	private bool disposed;

	private PluginLoader? loader;

	private Type? pluginType;

	private object? instance;

	private IServiceScope? serviceScope;

	private DalamudPluginInterface? dalamudInterface;

	public DalamudPluginInterface? DalamudInterface => dalamudInterface;

	public FileInfo DllFile { get; }

	public ILocalPluginManifest Manifest => manifest;

	public PluginState State { get; protected set; }

	public Assembly? Assembly { get; private set; }

	public string Name => manifest.Name;

	public string InternalName => manifest.InternalName;

	public string BanReason { get; }

	public bool HasEverStartedLoad { get; private set; }

	public bool IsLoaded => State == PluginState.Loaded;

	public bool IsInDefaultProfile => Service<ProfileManager>.Get().IsInDefaultProfile(EffectiveWorkingPluginId);

	public bool IsWantedByAnyProfile => Service<ProfileManager>.Get().GetWantStateAsync(EffectiveWorkingPluginId, Manifest.InternalName, defaultState: false, addIfNotDeclared: false).GetAwaiter()
		.GetResult();

	public bool IsOutdated => manifest.DalamudApiLevel < PluginManager.DalamudApiLevel;

	public bool IsTesting => manifest.Testing;

	public bool IsOrphaned
	{
		get
		{
			if (!IsDev)
			{
				return GetSourceRepository() == null;
			}
			return false;
		}
	}

	public bool IsDecommissioned
	{
		get
		{
			if (!IsDev)
			{
				PluginRepository? sourceRepository = GetSourceRepository();
				if (sourceRepository != null && sourceRepository.State == PluginRepositoryState.Success)
				{
					return GetSourceRepository()?.PluginMaster?.FirstOrDefault((RemotePluginManifest x) => x.InternalName == manifest.InternalName) == null;
				}
			}
			return false;
		}
	}

	public bool IsBanned { get; }

	public bool IsDev => this is LocalDevPlugin;

	public bool IsThirdParty => manifest.IsThirdParty;

	public bool ApplicableForAutomaticLoads
	{
		get
		{
			bool flag = !IsBanned && !IsDecommissioned && !IsOrphaned && !IsOutdated;
			bool flag2 = flag;
			if (flag2)
			{
				bool flag3 = !IsDev;
				bool flag4 = flag3;
				if (flag4)
				{
					PluginState state = State;
					bool flag5 = ((state == PluginState.UnloadError || state == PluginState.LoadError) ? true : false);
					flag4 = flag5;
				}
				flag2 = !flag4;
			}
			if (flag2)
			{
				return CheckPolicy();
			}
			return false;
		}
	}

	public Version EffectiveVersion => manifest.AssemblyVersion;

	public virtual Guid EffectiveWorkingPluginId => manifest.WorkingPluginId;

	public IServiceScope? ServiceScope => serviceScope;

	public LocalPlugin(FileInfo dllFile, LocalPluginManifest manifest)
	{
		if (dllFile.Name == "FFXIVClientStructs.Generators.dll")
		{
			Log.Error("Not a plugin: " + dllFile.FullName);
			throw new InvalidPluginException(dllFile);
		}
		DllFile = dllFile;
		manifestFile = LocalPluginManifest.GetManifestFile(DllFile);
		this.manifest = manifest;
		State = PluginState.Unloaded;
		bool flag = false;
		disabledFile = LocalPluginManifest.GetDisabledFile(DllFile);
		if (disabledFile.Exists)
		{
			this.manifest.Disabled = true;
			disabledFile.Delete();
			flag = true;
		}
		testingFile = LocalPluginManifest.GetTestingFile(DllFile);
		if (testingFile.Exists)
		{
			this.manifest.Testing = true;
			testingFile.Delete();
			flag = true;
		}
		if (this.manifest.WorkingPluginId == Guid.Empty && !IsDev)
		{
			this.manifest.WorkingPluginId = Guid.NewGuid();
			flag = true;
		}
		PluginManager pluginManager = Service<PluginManager>.Get();
		IsBanned = pluginManager.IsManifestBanned(this.manifest) && !IsDev;
		BanReason = pluginManager.GetBanReason(this.manifest);
		if (flag)
		{
			SaveManifest("legacy");
		}
	}

	public virtual async ValueTask DisposeAsync()
	{
		disposed = true;
		await ClearAndDisposeAllResources(PluginLoaderDisposalMode.ImmediateDispose);
	}

	public async Task LoadAsync(PluginLoadReason reason, bool reloading = false, CancellationToken cancellationToken = default(CancellationToken))
	{
		ObjectDisposedException.ThrowIf(disposed, "LocalPlugin");
		if (cancellationToken == CancellationToken.None)
		{
			CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
			cancellationToken = cancellationTokenSource.Token;
			cancellationTokenSource.CancelAfter(TimeSpan.FromSeconds(60L));
		}
		ServiceContainer ioc = await Service<ServiceContainer>.GetAsync();
		PluginManager pluginManager = await Service<PluginManager>.GetAsync();
		Dalamud dalamud = await Service<Dalamud>.GetAsync();
		if (manifest.LoadRequiredState == 0)
		{
			await Service<InterfaceManager.InterfaceManagerWithScene>.GetAsync();
		}
		await pluginLoadStateLock.WaitAsync(cancellationToken);
		try
		{
			if (reloading)
			{
				OnPreReload();
			}
			if (manifest.ScheduledForDeletion)
			{
				manifest.ScheduledForDeletion = false;
				SaveManifest("Scheduled for deletion, but loading");
			}
			switch (State)
			{
			case PluginState.Loaded:
				throw new InvalidPluginOperationException("Unable to load " + Name + ", already loaded");
			case PluginState.LoadError:
				if (instance != null)
				{
					throw new InternalPluginStateException("Plugin load faulted but instance was not cleared");
				}
				break;
			case PluginState.UnloadError:
				if (!IsDev)
				{
					throw new InvalidPluginOperationException("Unable to load " + Name + ", unload previously faulted, restart Dalamud");
				}
				break;
			case PluginState.Unloaded:
				if (instance != null)
				{
					throw new InternalPluginStateException("Plugin should have been unloaded but instance is not cleared");
				}
				break;
			default:
				throw new ArgumentOutOfRangeException(State.ToString());
			}
			if (pluginManager.IsManifestBanned(manifest) && !IsDev)
			{
				throw new BannedPluginException("Unable to load " + Name + " as it was banned");
			}
			if (manifest.ApplicableVersion < dalamud.StartInfo.GameVersion)
			{
				throw new PluginPreconditionFailedException($"Unable to load {Name}, game is newer than applicable version {manifest.ApplicableVersion}");
			}
			if (!IsDev && manifest.DalamudApiLevel < PluginManager.DalamudApiLevel)
			{
				throw new PluginPreconditionFailedException($"Unable to load {Name}, incompatible API level {manifest.DalamudApiLevel}");
			}
			if (!IsWantedByAnyProfile)
			{
				Log.Warning("{Name} is loading, but isn't wanted by any profile", Name);
			}
			if (IsOrphaned)
			{
				throw new PluginPreconditionFailedException("Plugin " + Name + " had no associated repo");
			}
			if (!CheckPolicy())
			{
				throw new PluginPreconditionFailedException("Unable to load " + Name + " as a load policy forbids it");
			}
			if (Manifest.MinimumDalamudVersion != null && Manifest.MinimumDalamudVersion > Versioning.GetAssemblyVersionParsed())
			{
				throw new PluginPreconditionFailedException($"Unable to load {Name}, Dalamud version is lower than minimum required version {Manifest.MinimumDalamudVersion}");
			}
			State = PluginState.Loading;
			Log.Information("Loading " + DllFile.Name);
			EnsureLoader();
			if (DllFile.DirectoryName != null && File.Exists(Path.Combine(DllFile.DirectoryName, "Dalamud.dll")))
			{
				Log.Error("==== IMPORTANT MESSAGE TO {0}, THE DEVELOPER OF {1} ====", manifest.Author, manifest.InternalName);
				Log.Error("YOU ARE INCLUDING DALAMUD DEPENDENCIES IN YOUR BUILDS!!!");
				Log.Error("You may not be able to load your plugin. \"<Private>False</Private>\" needs to be set in your csproj.");
				Log.Error("If you are using ILMerge, do not merge anything other than your direct dependencies.");
				Log.Error("Do not merge FFXIVClientStructs.Generators.dll.");
				Log.Error("Please refer to https://github.com/goatcorp/Dalamud/discussions/603 for more information.");
			}
			HasEverStartedLoad = true;
			if (loader == null)
			{
				loader = PluginLoader.CreateFromAssemblyFile(DllFile.FullName, SetupLoaderConfig);
			}
			if (reloading || IsDev)
			{
				if (IsDev)
				{
					Assembly = null;
					pluginType = null;
				}
				loader.Reload();
				RefreshAssemblyInformation();
			}
			Log.Verbose("{Name} ({Guid}): Have type", InternalName, EffectiveWorkingPluginId);
			string name = Assembly.GetName().Name;
			foreach (LocalPlugin installedPlugin in pluginManager.InstalledPlugins)
			{
				if (installedPlugin != this && installedPlugin.instance != null)
				{
					string name2 = installedPlugin.instance.GetType().Assembly.GetName().Name;
					if (name2 == name && name2 != null)
					{
						Log.Warning("Loading {Name}, but another plugin with the same assembly name was already loaded (thisGuid={ThisGuid}, otherGuid={OtherGuid})", InternalName, EffectiveWorkingPluginId, installedPlugin.EffectiveWorkingPluginId);
					}
				}
			}
			dalamudInterface = new DalamudPluginInterface(this, reason);
			serviceScope = ioc.GetScope();
			serviceScope.RegisterPrivateScopes(this);
			Log.Information("Creating plugin instance for {PluginName} (async={IsAsync})", InternalName, pluginType.IsAssignableTo(typeof(IAsyncDalamudPlugin)));
			instance = await CreatePluginInstance(manifest, serviceScope, pluginType, dalamudInterface, cancellationToken);
			State = PluginState.Loaded;
			Log.Information("Finished loading {PluginName}", InternalName);
			PluginManager pluginManager2 = Service<PluginManager>.Get();
			pluginManager2.NotifyPluginsForStateChange(PluginListInvalidationKind.Loaded, new <>z__ReadOnlySingleElementList<IActivePluginsChangedEventArgs.IAffectedPlugin>(new ActivePluginsChangedEventArgs.AffectedPlugin(this, null)));
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			if (!(ex2 is InvalidPluginOperationException))
			{
				State = PluginState.LoadError;
				await ClearAndDisposeAllResources(PluginLoaderDisposalMode.ImmediateDispose);
			}
			if (ex2 is PluginPreconditionFailedException)
			{
				Log.Warning(ex2.Message);
			}
			else
			{
				Log.Error(ex2, "Error while loading {PluginName}", InternalName);
			}
			if (!(ex is Exception source))
			{
				throw ex;
			}
			ExceptionDispatchInfo.Capture(source).Throw();
		}
		finally
		{
			pluginLoadStateLock.Release();
		}
	}

	public async Task UnloadAsync(PluginLoaderDisposalMode disposalMode = PluginLoaderDisposalMode.WaitBeforeDispose)
	{
		ObjectDisposedException.ThrowIf(disposed, "LocalPlugin");
		await pluginLoadStateLock.WaitAsync();
		try
		{
			switch (State)
			{
			case PluginState.Unloaded:
				throw new InvalidPluginOperationException("Unable to unload " + Name + ", already unloaded");
			case PluginState.UnloadError:
			case PluginState.DependencyResolutionFailed:
				if (!IsDev)
				{
					throw new InvalidPluginOperationException("Unable to unload " + Name + ", unload previously faulted, restart Dalamud");
				}
				break;
			default:
				throw new ArgumentOutOfRangeException(State.ToString());
			case PluginState.Loaded:
			case PluginState.LoadError:
				break;
			}
			State = PluginState.Unloading;
			Log.Information("Unloading {PluginName}", InternalName);
			AggregateException ex = await ClearAndDisposeAllResources(disposalMode);
			if (ex != null)
			{
				State = PluginState.UnloadError;
				throw ex;
			}
			State = PluginState.Unloaded;
			Log.Information("Finished unloading {PluginName}", InternalName);
			PluginManager pluginManager = Service<PluginManager>.Get();
			pluginManager.NotifyPluginsForStateChange(PluginListInvalidationKind.Unloaded, new <>z__ReadOnlySingleElementList<IActivePluginsChangedEventArgs.IAffectedPlugin>(new ActivePluginsChangedEventArgs.AffectedPlugin(this, null)));
		}
		catch (Exception ex2)
		{
			if (!(ex2 is InvalidPluginOperationException))
			{
				State = PluginState.UnloadError;
			}
			Log.Error(ex2, "Error while unloading {PluginName}", InternalName);
			throw;
		}
		finally
		{
			pluginLoadStateLock.Release();
		}
	}

	public async Task ReloadAsync()
	{
		ObjectDisposedException.ThrowIf(disposed, "LocalPlugin");
		if (State == PluginState.Loaded)
		{
			await UnloadAsync(PluginLoaderDisposalMode.None);
		}
		await LoadAsync(PluginLoadReason.Reload, reloading: true);
	}

	public bool CheckPolicy()
	{
		ObjectDisposedException.ThrowIf(disposed, "LocalPlugin");
		DalamudStartInfo startInfo = Service<Dalamud>.Get().StartInfo;
		PluginManager pluginManager = Service<PluginManager>.Get();
		if (startInfo.NoLoadThirdPartyPlugins && manifest.IsThirdParty)
		{
			return false;
		}
		if (pluginManager.SafeMode)
		{
			return false;
		}
		return true;
	}

	public void ScheduleDeletion(bool status = true)
	{
		ObjectDisposedException.ThrowIf(disposed, "LocalPlugin");
		manifest.ScheduledForDeletion = status;
		SaveManifest("scheduling for deletion");
	}

	public PluginRepository? GetSourceRepository()
	{
		ObjectDisposedException.ThrowIf(disposed, "LocalPlugin");
		if (IsDev)
		{
			return null;
		}
		List<PluginRepository> repos = Service<PluginManager>.Get().Repos;
		return repos.FirstOrDefault((PluginRepository x) => (!x.IsThirdParty && !manifest.IsThirdParty) || x.PluginMasterUrl == manifest.InstalledFromUrl);
	}

	public bool LoadsIn(AssemblyLoadContext context)
	{
		ObjectDisposedException.ThrowIf(disposed, "LocalPlugin");
		return loader?.LoadContext == context;
	}

	protected void SaveManifest(string reason)
	{
		manifest.Save(manifestFile, reason);
	}

	protected virtual void OnPreReload()
	{
	}

	private static Type? FindPluginImpl(Assembly assembly)
	{
		return assembly.GetTypes().FirstOrDefault((Type type) => type.IsAssignableTo(typeof(IDalamudPlugin)) || type.IsAssignableTo(typeof(IAsyncDalamudPlugin)));
	}

	private static async Task<object> CreatePluginInstance(LocalPluginManifest manifest, IServiceScope scope, Type type, DalamudPluginInterface dalamudInterface, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (type.IsAssignableTo(typeof(IDalamudPlugin)))
		{
			Framework framework = await Service<Framework>.GetAsync();
			bool loadSync = manifest.LoadSync;
			bool flag = loadSync;
			if (flag)
			{
				int loadRequiredState = manifest.LoadRequiredState;
				bool flag2 = (uint)loadRequiredState <= 1u;
				flag = flag2;
			}
			Task<IDalamudPlugin> task = (flag ? framework.RunOnFrameworkThread(Create) : Create());
			return await task.ConfigureAwait(continueOnCapturedContext: false);
		}
		if (type.IsAssignableTo(typeof(IAsyncDalamudPlugin)))
		{
			IAsyncDalamudPlugin plugin = (IAsyncDalamudPlugin)(await scope.CreateAsync(type, ObjectInstanceVisibility.ExposedToPlugins, dalamudInterface).ConfigureAwait(continueOnCapturedContext: false));
			await plugin.LoadAsync(cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
			return plugin;
		}
		throw new Exception($"Unknown plugin type: {type}");
		async Task<IDalamudPlugin> Create()
		{
			return (IDalamudPlugin)(await scope.CreateAsync(type, ObjectInstanceVisibility.ExposedToPlugins, dalamudInterface));
		}
	}

	private static void SetupLoaderConfig(LoaderConfig config)
	{
		config.IsUnloadable = true;
		config.LoadInMemory = true;
		config.PreferSharedTypes = false;
		config.SharedAssemblies.Add((typeof(EntryPoint).Assembly.GetName(), false));
		config.SharedAssemblies.Add((typeof(DalamudStartInfo).Assembly.GetName(), false));
		config.SharedAssemblies.Add((typeof(GameData).Assembly.GetName(), true));
		config.SharedAssemblies.Add((typeof(Addon).Assembly.GetName(), true));
	}

	private void EnsureLoader()
	{
		if (loader == null)
		{
			DllFile.Refresh();
			if (!DllFile.Exists)
			{
				throw new Exception("Plugin DLL file at '" + DllFile.FullName + "' did not exist, cannot load.");
			}
			try
			{
				loader = PluginLoader.CreateFromAssemblyFile(DllFile.FullName, SetupLoaderConfig);
			}
			catch (InvalidOperationException exception)
			{
				Log.Error(exception, "Loader.CreateFromAssemblyFile() failed");
				State = PluginState.DependencyResolutionFailed;
				throw;
			}
			RefreshAssemblyInformation();
		}
	}

	private void RefreshAssemblyInformation()
	{
		if (loader == null)
		{
			throw new InvalidOperationException("No loader available");
		}
		try
		{
			Assembly = loader.LoadDefaultAssembly();
		}
		catch (Exception exception)
		{
			ResetLoader();
			Log.Error(exception, "Not a plugin: " + DllFile.FullName);
			throw new InvalidPluginException(DllFile);
		}
		if (Assembly == null)
		{
			ResetLoader();
			Log.Error("Plugin assembly is null: {DllFileFullName}", DllFile.FullName);
			throw new InvalidPluginException(DllFile);
		}
		try
		{
			pluginType = FindPluginImpl(Assembly);
		}
		catch (ReflectionTypeLoadException exception2)
		{
			ResetLoader();
			Log.Error(exception2, "Could not load one or more types when searching for IDalamudPlugin: {DllFileFullName}", DllFile.FullName);
			throw;
		}
		if (pluginType == null)
		{
			ResetLoader();
			Log.Error("Nothing inherits from IDalamudPlugin or IAsyncDalamudPlugin: {DllFileFullName}", DllFile.FullName);
			throw new InvalidPluginException(DllFile);
		}
	}

	private void ResetLoader()
	{
		Assembly = null;
		pluginType = null;
		loader?.Dispose();
		loader = null;
	}

	private async Task<AggregateException?> ClearAndDisposeAllResources(PluginLoaderDisposalMode disposalMode)
	{
		List<Exception> exceptions = null;
		Log.Verbose("{name}({id}): {fn}(disposalMode={disposalMode}) async={isAsync}", InternalName, EffectiveWorkingPluginId, "ClearAndDisposeAllResources", disposalMode, pluginType == typeof(IAsyncDalamudPlugin));
		if (!(await AttemptCleanup<object, LocalPluginManifest>("instance", Interlocked.Exchange(ref instance, null), manifest, async (object inst, LocalPluginManifest manifest) =>
		{
			Framework nullable = Service<Framework>.GetNullable();
			if (!(inst is IDalamudPlugin dalamudPlugin))
			{
				if (inst is IAsyncDalamudPlugin asyncDalamudPlugin)
				{
					await asyncDalamudPlugin.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			else if (manifest.CanUnloadAsync || nullable == null)
			{
				dalamudPlugin.Dispose();
			}
			else
			{
				IDalamudPlugin dalamudPlugin2 = dalamudPlugin;
				await nullable.RunOnFrameworkThread((System.Action)dalamudPlugin2.Dispose).ConfigureAwait(continueOnCapturedContext: false);
			}
		})))
		{
			disposalMode = PluginLoaderDisposalMode.ImmediateDispose;
		}
		pluginType = null;
		Assembly = null;
		await AttemptCleanup<IServiceScope, int>("serviceScope", Interlocked.Exchange(ref serviceScope, null), 0, (IServiceScope x, int _) => x.DisposeAsync());
		await AttemptCleanup<DalamudPluginInterface, int>("dalamudInterface", Interlocked.Exchange(ref dalamudInterface, null), 0, (DalamudPluginInterface x, int _) =>
		{
			x.Dispose();
			return ValueTask.CompletedTask;
		});
		if (disposalMode != PluginLoaderDisposalMode.None)
		{
			await AttemptCleanup<PluginLoader, int>("loader", Interlocked.Exchange(ref loader, null), (disposalMode == PluginLoaderDisposalMode.WaitBeforeDispose) ? (Service<DalamudConfiguration>.Get().PluginWaitBeforeFree ?? 1000) : 0, async (PluginLoader ldr, int waitBeforeDispose) =>
			{
				await Task.Delay(waitBeforeDispose);
				ldr.Dispose();
			});
		}
		return (exceptions != null) ? ((AggregateException)ExceptionDispatchInfo.SetCurrentStackTrace(new AggregateException(exceptions))) : null;
		async ValueTask<bool> AttemptCleanup<T, TContext>(string name, T? what, TContext context, Func<T, TContext, ValueTask> cb) where T : class
		{
			if (what == null)
			{
				return false;
			}
			try
			{
				await cb(what, context);
				Log.Verbose("{name}({id}): {what} disposed", InternalName, EffectiveWorkingPluginId, name);
			}
			catch (Exception ex)
			{
				if (exceptions == null)
				{
					exceptions = new List<Exception>();
				}
				exceptions.Add(ex);
				Log.Error(ex, "{name}({id}): Failed to dispose {what}", InternalName, EffectiveWorkingPluginId, name);
			}
			return true;
		}
	}
}
