using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CheapLoc;
using Dalamud.Game;
using Dalamud.Game.Command;
using Dalamud.Game.Gui;
using Dalamud.Plugin.Internal.Types;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using Serilog;

namespace Dalamud.Plugin.Internal.Profiles;

[ServiceManager.EarlyLoadedService]
internal class PluginManagementCommandHandler : IInternalDisposableService, IServiceType
{
	private enum PluginCommandOperation
	{
		Enable,
		EnableEphemeral,
		Disable,
		DisableEphemeral,
		Toggle,
		ToggleEphemeral
	}

	private abstract record Target;

	private record PluginTarget(Guid WorkingPluginId) : Target;

	private record ProfileTarget(string ProfileName) : Target;

	public const string CommandEnableProfile = "/xlenablecollection";

	public const string CommandDisableProfile = "/xldisablecollection";

	public const string CommandToggleProfile = "/xltogglecollection";

	public const string CommandEnablePlugin = "/xlenableplugin";

	public const string CommandDisablePlugin = "/xldisableplugin";

	public const string CommandTogglePlugin = "/xltoggleplugin";

	public const string CommandEnablePluginTemp = "/xlenableplugintemp";

	public const string CommandDisablePluginTemp = "/xldisableplugintemp";

	public const string CommandTogglePluginTemp = "/xltoggleplugintemp";

	private static readonly string LegacyCommandEnable = "/xlenablecollection".Replace("collection", "profile");

	private static readonly string LegacyCommandDisable = "/xldisablecollection".Replace("collection", "profile");

	private static readonly string LegacyCommandToggle = "/xltogglecollection".Replace("collection", "profile");

	private readonly CommandManager cmd;

	private readonly ProfileManager profileManager;

	private readonly PluginManager pluginManager;

	private readonly ChatGui chat;

	private readonly Framework framework;

	private List<(Target Target, PluginCommandOperation Operation)> commandQueue = new List<(Target, PluginCommandOperation)>();

	[ServiceManager.ServiceConstructor]
	public PluginManagementCommandHandler(CommandManager cmd, ProfileManager profileManager, PluginManager pluginManager, ChatGui chat, Framework framework)
	{
		this.cmd = cmd;
		this.profileManager = profileManager;
		this.pluginManager = pluginManager;
		this.chat = chat;
		this.framework = framework;
		this.cmd.AddHandler("/xlenablecollection", new CommandInfo(OnEnableProfile)
		{
			HelpMessage = Loc.Localize("ProfileCommandsEnableHint", "Enable a collection. Usage: /xlenablecollection \"Collection Name\""),
			ShowInHelp = true
		});
		this.cmd.AddHandler("/xldisablecollection", new CommandInfo(OnDisableProfile)
		{
			HelpMessage = Loc.Localize("ProfileCommandsDisableHint", "Disable a collection. Usage: /xldisablecollection \"Collection Name\""),
			ShowInHelp = true
		});
		this.cmd.AddHandler("/xltogglecollection", new CommandInfo(OnToggleProfile)
		{
			HelpMessage = Loc.Localize("ProfileCommandsToggleHint", "Toggle a collection. Usage: /xltogglecollection \"Collection Name\""),
			ShowInHelp = true
		});
		this.cmd.AddHandler(LegacyCommandEnable, new CommandInfo(OnEnableProfile)
		{
			ShowInHelp = false
		});
		this.cmd.AddHandler(LegacyCommandDisable, new CommandInfo(OnDisableProfile)
		{
			ShowInHelp = false
		});
		this.cmd.AddHandler(LegacyCommandToggle, new CommandInfo(OnToggleProfile)
		{
			ShowInHelp = false
		});
		this.cmd.AddHandler("/xlenableplugin", new CommandInfo((string _, string args) =>
		{
			OnEnablePlugin(args, ephemeral: false);
		})
		{
			HelpMessage = Loc.Localize("PluginCommandsEnableHint", "Enable a plugin. Usage: /xlenableplugin \"Plugin Name\""),
			ShowInHelp = true
		});
		this.cmd.AddHandler("/xldisableplugin", new CommandInfo((string _, string args) =>
		{
			OnDisablePlugin(args, ephemeral: false);
		})
		{
			HelpMessage = Loc.Localize("PluginCommandsDisableHint", "Disable a plugin. Usage: /xldisableplugin \"Plugin Name\""),
			ShowInHelp = true
		});
		this.cmd.AddHandler("/xltoggleplugin", new CommandInfo((string _, string args) =>
		{
			OnTogglePlugin(args, ephemeral: false);
		})
		{
			HelpMessage = Loc.Localize("PluginCommandsToggleHint", "Toggle a plugin. Usage: /xltoggleplugin \"Plugin Name\""),
			ShowInHelp = true
		});
		this.cmd.AddHandler("/xlenableplugintemp", new CommandInfo((string _, string args) =>
		{
			OnEnablePlugin(args, ephemeral: true);
		})
		{
			HelpMessage = Loc.Localize("PluginCommandsEnableTempHint", "Enable a plugin temporarily. Will reset once the game is restarted or the plugin's state is changed in the installer. Usage: /xlenableplugintemp \"Plugin Name\""),
			ShowInHelp = true
		});
		this.cmd.AddHandler("/xldisableplugintemp", new CommandInfo((string _, string args) =>
		{
			OnDisablePlugin(args, ephemeral: true);
		})
		{
			HelpMessage = Loc.Localize("PluginCommandsDisableTempHint", "Disable a plugin. Will reset once the game is restarted or the plugin's state is changed in the installer. Usage: /xldisableplugintemp \"Plugin Name\""),
			ShowInHelp = true
		});
		this.cmd.AddHandler("/xltoggleplugintemp", new CommandInfo((string _, string args) =>
		{
			OnTogglePlugin(args, ephemeral: true);
		})
		{
			HelpMessage = Loc.Localize("PluginCommandsToggleTempHint", "Toggle a plugin. Will reset once the game is restarted or the plugin's state is changed in the installer. Usage: /xltoggleplugintemp \"Plugin Name\""),
			ShowInHelp = true
		});
		this.framework.Update += FrameworkOnUpdate;
	}

	void IInternalDisposableService.DisposeService()
	{
		cmd.RemoveHandler("/xltoggleplugintemp");
		cmd.RemoveHandler("/xldisableplugintemp");
		cmd.RemoveHandler("/xlenableplugintemp");
		cmd.RemoveHandler("/xltoggleplugin");
		cmd.RemoveHandler("/xldisableplugin");
		cmd.RemoveHandler("/xlenableplugin");
		cmd.RemoveHandler("/xlenablecollection");
		cmd.RemoveHandler("/xldisablecollection");
		cmd.RemoveHandler("/xltogglecollection");
		cmd.RemoveHandler(LegacyCommandEnable);
		cmd.RemoveHandler(LegacyCommandDisable);
		cmd.RemoveHandler(LegacyCommandToggle);
		framework.Update += FrameworkOnUpdate;
	}

	private void HandleProfileOperation(string profileName, PluginCommandOperation operation)
	{
		Profile profile = profileManager.Profiles.FirstOrDefault((Profile x) => x.Name == profileName);
		if (profile == null || profile.IsDefaultProfile)
		{
			return;
		}
		switch (operation)
		{
		case PluginCommandOperation.Enable:
			if (!profile.IsEnabled)
			{
				Task.Run(() => profile.SetStateAsync(enabled: true, apply: false)).GetAwaiter().GetResult();
			}
			break;
		case PluginCommandOperation.Disable:
			if (profile.IsEnabled)
			{
				Task.Run(() => profile.SetStateAsync(enabled: false, apply: false)).GetAwaiter().GetResult();
			}
			break;
		case PluginCommandOperation.Toggle:
			Task.Run(() => profile.SetStateAsync(!profile.IsEnabled, apply: false)).GetAwaiter().GetResult();
			break;
		default:
			throw new ArgumentOutOfRangeException("operation", operation, null);
		}
		chat.Print(profile.IsEnabled ? StringExtensions.Format(Loc.Localize("ProfileCommandsEnabling", "Enabling collection \"{0}\"..."), profile.Name) : StringExtensions.Format(Loc.Localize("ProfileCommandsDisabling", "Disabling collection \"{0}\"..."), profile.Name));
		Task.Run(() => profileManager.ApplyAllWantStatesAsync("Command")).ContinueWith((Task t) =>
		{
			if (!t.IsCompletedSuccessfully && t.Exception != null)
			{
				Log.Error(t.Exception, "Could not apply profiles through commands");
				chat.PrintError(Loc.Localize("ProfileCommandsApplyFailed", "Failed to apply your collections. Please check the console for errors."));
			}
			else
			{
				chat.Print(Loc.Localize("ProfileCommandsApplySuccess", "Collections applied."));
			}
		});
	}

	private bool HandlePluginOperation(Guid workingPluginId, PluginCommandOperation operation)
	{
		LocalPlugin plugin = pluginManager.InstalledPlugins.FirstOrDefault((LocalPlugin x) => x.EffectiveWorkingPluginId == workingPluginId);
		if (plugin == null)
		{
			return true;
		}
		switch (plugin.State)
		{
		case PluginState.UnloadError:
		case PluginState.LoadError:
			chat.Print(StringExtensions.Format(Loc.Localize("PluginCommandsFailed", "Plugin \"{0}\" has previously failed to load/unload, not continuing."), plugin.Name));
			return true;
		case PluginState.Loaded:
			if (operation == PluginCommandOperation.Enable)
			{
				chat.Print(StringExtensions.Format(Loc.Localize("PluginCommandsAlreadyEnabled", "Plugin \"{0}\" is already enabled."), plugin.Name));
				return true;
			}
			break;
		case PluginState.Unloaded:
			if (operation == PluginCommandOperation.Disable)
			{
				chat.Print(StringExtensions.Format(Loc.Localize("PluginCommandsAlreadyDisabled", "Plugin \"{0}\" is already disabled."), plugin.Name));
				return true;
			}
			break;
		case PluginState.Unloading:
		case PluginState.Loading:
			return false;
		}
		operation = operation switch
		{
			PluginCommandOperation.Toggle => (plugin.State == PluginState.Loaded) ? PluginCommandOperation.Disable : PluginCommandOperation.Enable, 
			PluginCommandOperation.ToggleEphemeral => (plugin.State != PluginState.Loaded) ? PluginCommandOperation.EnableEphemeral : PluginCommandOperation.DisableEphemeral, 
			_ => operation, 
		};
		Profile[] array = profileManager.Profiles.Where((Profile x) => x.WantsPlugin(plugin.EffectiveWorkingPluginId).HasValue).ToArray();
		int num = array.Length;
		if (num <= 1)
		{
			if (num == 0)
			{
				Log.Error("Plugin \"{InternalName}\" ({Guid}) is not in any collection, cannot be toggled", plugin.InternalName, plugin.EffectiveWorkingPluginId);
				return true;
			}
			Profile applicableProfile = array.First();
			switch (operation)
			{
			case PluginCommandOperation.Enable:
			case PluginCommandOperation.EnableEphemeral:
				chat.Print(StringExtensions.Format(Loc.Localize("PluginCommandsEnabling", "Enabling plugin \"{0}\"..."), plugin.Name));
				Task.Run(async () =>
				{
					if (operation != PluginCommandOperation.EnableEphemeral)
					{
						await applicableProfile.AddOrUpdateAsync(plugin.EffectiveWorkingPluginId, plugin.Manifest.InternalName, state: true, apply: false);
					}
					else
					{
						applicableProfile.SetEphemeralOverride(plugin.EffectiveWorkingPluginId, state: true);
					}
					await plugin.LoadAsync(PluginLoadReason.Installer);
				}).ContinueWith((Task t) =>
				{
					Continuation(t, StringExtensions.Format(Loc.Localize("PluginCommandsEnableSuccess", "Plugin \"{0}\" enabled."), plugin.Name), StringExtensions.Format(Loc.Localize("PluginCommandsEnableFailed", "Failed to enable plugin \"{0}\". Please check the console for errors."), plugin.Name));
				}).ConfigureAwait(continueOnCapturedContext: false);
				break;
			case PluginCommandOperation.Disable:
			case PluginCommandOperation.DisableEphemeral:
				chat.Print(StringExtensions.Format(Loc.Localize("PluginCommandsDisabling", "Disabling plugin \"{0}\"..."), plugin.Name));
				Task.Run(async () =>
				{
					await plugin.UnloadAsync();
					if (operation == PluginCommandOperation.DisableEphemeral)
					{
						applicableProfile.SetEphemeralOverride(plugin.EffectiveWorkingPluginId, state: false);
					}
					else
					{
						await applicableProfile.AddOrUpdateAsync(plugin.EffectiveWorkingPluginId, plugin.Manifest.InternalName, state: false, apply: false);
					}
				}).ContinueWith((Task t) =>
				{
					Continuation(t, StringExtensions.Format(Loc.Localize("PluginCommandsDisableSuccess", "Plugin \"{0}\" disabled."), plugin.Name), StringExtensions.Format(Loc.Localize("PluginCommandsDisableFailed", "Failed to disable plugin \"{0}\". Please check the console for errors."), plugin.Name));
				}).ConfigureAwait(continueOnCapturedContext: false);
				break;
			default:
				throw new ArgumentOutOfRangeException("operation", operation, null);
			}
			return true;
		}
		Log.Error("Plugin \"{InternalName}\" ({Guid}) is in multiple collections, cannot be toggled", plugin.InternalName, plugin.EffectiveWorkingPluginId);
		return true;
		void Continuation(Task t, string onSuccess, string onError)
		{
			if (!t.IsCompletedSuccessfully && t.Exception != null)
			{
				Log.Error(t.Exception, "Plugin command operation failed for plugin {PluginName}", plugin.Name);
				chat.PrintError(onError);
			}
			else
			{
				chat.Print(onSuccess);
			}
		}
	}

	private void FrameworkOnUpdate(IFramework framework1)
	{
		if (profileManager.IsBusy || commandQueue.Count <= 0)
		{
			return;
		}
		(Target, PluginCommandOperation) tuple = commandQueue[0];
		bool flag = true;
		var (target, _) = tuple;
		if (!(target is PluginTarget pluginTarget))
		{
			if (target is ProfileTarget profileTarget)
			{
				HandleProfileOperation(profileTarget.ProfileName, tuple.Item2);
			}
		}
		else
		{
			flag = HandlePluginOperation(pluginTarget.WorkingPluginId, tuple.Item2);
		}
		if (flag)
		{
			commandQueue.RemoveAt(0);
		}
	}

	private void OnEnableProfile(string command, string arguments)
	{
		string text = ValidateProfileName(arguments);
		if (text != null)
		{
			ProfileTarget target = new ProfileTarget(text);
			commandQueue = commandQueue.Where(((Target Target, PluginCommandOperation Operation) x) => x.Target != target).ToList();
			commandQueue.Add((target, PluginCommandOperation.Enable));
		}
	}

	private void OnDisableProfile(string command, string arguments)
	{
		string text = ValidateProfileName(arguments);
		if (text != null)
		{
			ProfileTarget target = new ProfileTarget(text);
			commandQueue = commandQueue.Where(((Target Target, PluginCommandOperation Operation) x) => x.Target != target).ToList();
			commandQueue.Add((target, PluginCommandOperation.Disable));
		}
	}

	private void OnToggleProfile(string command, string arguments)
	{
		string text = ValidateProfileName(arguments);
		if (text != null)
		{
			ProfileTarget item = new ProfileTarget(text);
			commandQueue.Add((item, PluginCommandOperation.Toggle));
		}
	}

	private void OnEnablePlugin(string arguments, bool ephemeral)
	{
		LocalPlugin localPlugin = ValidatePluginName(arguments);
		if (localPlugin != null)
		{
			PluginTarget target = new PluginTarget(localPlugin.EffectiveWorkingPluginId);
			commandQueue.RemoveAll(((Target Target, PluginCommandOperation Operation) x) => x.Target == target);
			commandQueue.Add((target, ephemeral ? PluginCommandOperation.EnableEphemeral : PluginCommandOperation.Enable));
		}
	}

	private void OnDisablePlugin(string arguments, bool ephemeral)
	{
		LocalPlugin localPlugin = ValidatePluginName(arguments);
		if (localPlugin != null)
		{
			PluginTarget target = new PluginTarget(localPlugin.EffectiveWorkingPluginId);
			commandQueue.RemoveAll(((Target Target, PluginCommandOperation Operation) x) => x.Target == target);
			commandQueue.Add((target, ephemeral ? PluginCommandOperation.DisableEphemeral : PluginCommandOperation.Disable));
		}
	}

	private void OnTogglePlugin(string arguments, bool ephemeral)
	{
		LocalPlugin localPlugin = ValidatePluginName(arguments);
		if (localPlugin != null)
		{
			PluginTarget target = new PluginTarget(localPlugin.EffectiveWorkingPluginId);
			commandQueue.RemoveAll(((Target Target, PluginCommandOperation Operation) x) => x.Target == target);
			commandQueue.Add((target, ephemeral ? PluginCommandOperation.ToggleEphemeral : PluginCommandOperation.Toggle));
		}
	}

	private string? ValidateProfileName(string arguments)
	{
		string name = arguments.Replace("\"", string.Empty);
		if (profileManager.Profiles.All((Profile x) => x.Name != name))
		{
			chat.PrintError(StringExtensions.Format(Loc.Localize("ProfileCommandsNotFound", "Collection \"{0}\" not found."), name));
			return null;
		}
		return name;
	}

	private LocalPlugin? ValidatePluginName(string arguments)
	{
		string name = arguments.Replace("\"", string.Empty);
		LocalPlugin targetPlugin = pluginManager.InstalledPlugins.FirstOrDefault((LocalPlugin x) => x.InternalName == name || x.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
		if (targetPlugin == null)
		{
			chat.PrintError(StringExtensions.Format(Loc.Localize("PluginCommandsNotFound", "Plugin \"{0}\" not found."), name));
			return null;
		}
		if (profileManager.Profiles.Count((Profile x) => x.WantsPlugin(targetPlugin.EffectiveWorkingPluginId).HasValue) != 1)
		{
			chat.PrintError(StringExtensions.Format(Loc.Localize("PluginCommandsNotInDefaultProfile", "Plugin \"{0}\" is multiple collections and cannot be toggled individually. Manage the collections instead."), targetPlugin.Name));
			return null;
		}
		return targetPlugin;
	}
}
