using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Configuration;
using Dalamud.Configuration.Internal;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.ImGuiNotification.Internal;
using Dalamud.Logging.Internal;
using Dalamud.Plugin.Internal.Types.Manifest;

namespace Dalamud.Plugin.Internal.Types;

internal sealed class LocalDevPlugin : LocalPlugin
{
	private static readonly ModuleLog Log = ModuleLog.Create<LocalDevPlugin>();

	private readonly DevPluginLocationSettings locationSettings;

	private readonly DevPluginSettings devSettings;

	private FileSystemWatcher? fileWatcher;

	private CancellationTokenSource fileWatcherTokenSource = new CancellationTokenSource();

	private int reloadCounter;

	public bool StartOnBoot
	{
		get
		{
			if (devSettings.StartOnBoot)
			{
				return manifest.DalamudApiLevel == PluginManager.DalamudApiLevel;
			}
			return false;
		}
		set
		{
			devSettings.StartOnBoot = value;
		}
	}

	public bool AutomaticReload
	{
		get
		{
			return devSettings.AutomaticReloading;
		}
		set
		{
			devSettings.AutomaticReloading = value;
			if (devSettings.AutomaticReloading)
			{
				EnableReloading();
			}
			else
			{
				DisableReloading();
			}
		}
	}

	public bool NotifyForErrors
	{
		get
		{
			return devSettings.NotifyForErrors;
		}
		set
		{
			devSettings.NotifyForErrors = value;
		}
	}

	public Guid DevImposedWorkingPluginId => devSettings.WorkingPluginId;

	public override Guid EffectiveWorkingPluginId => DevImposedWorkingPluginId;

	public List<string> DismissedValidationProblems => devSettings.DismissedValidationProblems;

	public string? Nickname => locationSettings.Nickname;

	public LocalDevPlugin(FileInfo dllFile, LocalPluginManifest manifest, DevPluginLocationSettings locationSettings)
		: base(dllFile, manifest)
	{
		this.locationSettings = locationSettings;
		DalamudConfiguration dalamudConfiguration = Service<DalamudConfiguration>.Get();
		if (!dalamudConfiguration.DevPluginSettings.TryGetValue(dllFile.FullName, out devSettings))
		{
			dalamudConfiguration.DevPluginSettings[dllFile.FullName] = (devSettings = new DevPluginSettings());
			dalamudConfiguration.QueueSave();
		}
		if (devSettings.WorkingPluginId == Guid.Empty)
		{
			devSettings.WorkingPluginId = Guid.NewGuid();
			Log.Verbose("{InternalName} was assigned new devPlugin GUID {Guid}", InternalName, devSettings.WorkingPluginId);
			dalamudConfiguration.QueueSave();
		}
		base.manifest.WorkingPluginId = devSettings.WorkingPluginId;
		if (AutomaticReload)
		{
			EnableReloading();
		}
	}

	public override ValueTask DisposeAsync()
	{
		if (fileWatcher != null)
		{
			fileWatcher.Changed -= OnFileChanged;
			fileWatcherTokenSource.Cancel();
			fileWatcher.Dispose();
		}
		return base.DisposeAsync();
	}

	public void EnableReloading()
	{
		if (fileWatcher == null && DllFile.DirectoryName != null)
		{
			fileWatcherTokenSource = new CancellationTokenSource();
			fileWatcher = new FileSystemWatcher(DllFile.DirectoryName);
			fileWatcher.Changed += OnFileChanged;
			fileWatcher.Filter = DllFile.Name;
			fileWatcher.NotifyFilter = NotifyFilters.LastWrite;
			fileWatcher.EnableRaisingEvents = true;
		}
	}

	public void DisableReloading()
	{
		if (fileWatcher != null)
		{
			fileWatcherTokenSource.Cancel();
			fileWatcher.Changed -= OnFileChanged;
			fileWatcher.Dispose();
			fileWatcher = null;
		}
	}

	public void ReloadManifest()
	{
		FileInfo fileInfo = LocalPluginManifest.GetManifestFile(DllFile);
		if (fileInfo.Exists)
		{
			manifest = LocalPluginManifest.Load(fileInfo) ?? throw new Exception("Could not reload manifest.");
			manifest.WorkingPluginId = devSettings.WorkingPluginId;
		}
	}

	protected override void OnPreReload()
	{
		ReloadManifest();
	}

	private void OnFileChanged(object sender, FileSystemEventArgs args)
	{
		int current = Interlocked.Increment(ref reloadCounter);
		Task.Delay(500).ContinueWith((Func<Task, Task>)(async (Task _) =>
		{
			if (fileWatcherTokenSource.IsCancellationRequested)
			{
				Log.Debug("Skipping reload of " + Name + ", file watcher was cancelled.");
			}
			else if (current != reloadCounter)
			{
				Log.Debug("Skipping reload of " + Name + ", file has changed again.");
			}
			else
			{
				if (State == PluginState.Loaded || State == PluginState.LoadError || State == PluginState.UnloadError)
				{
					NotificationManager notificationManager = Service<NotificationManager>.Get();
					try
					{
						if (State == PluginState.UnloadError)
						{
							Log.Warning(Manifest.Author + ": TAKE CARE!!! You need to fix your unload error, and restart the game - your plugin might be in an inconsistent state.");
							Log.Warning("Reloading anyway, as this is a dev plugin, but you might encounter unexpected results.");
						}
						await ReloadAsync();
						notificationManager.AddNotification("The DevPlugin '" + Name + "' was reloaded successfully.", "Plugin reloaded!", NotificationType.Success);
						return;
					}
					catch (Exception exception)
					{
						Log.Error(exception, "DevPlugin reload failed.");
						notificationManager.AddNotification("The DevPlugin '" + Name + " could not be reloaded.", "Plugin reload failed!", NotificationType.Error);
						return;
					}
				}
				Log.Debug($"Skipping reload of {Name}, state ({State}) is not {PluginState.Loaded}, {PluginState.LoadError} or {PluginState.UnloadError}.");
			}
		}), fileWatcherTokenSource.Token);
	}
}
