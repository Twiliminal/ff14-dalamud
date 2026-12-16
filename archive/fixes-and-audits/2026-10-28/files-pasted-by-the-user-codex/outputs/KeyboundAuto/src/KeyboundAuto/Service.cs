#nullable disable
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace KeyboundAuto;

internal class Service
{
	[PluginService]
	public static IDalamudPluginInterface PluginInterface { get; private set; }

	[PluginService]
	public static IChatGui ChatGui { get; private set; }

	[PluginService]
	public static IPluginLog PluginLog { get; private set; }

	[PluginService]
	public static IFramework Framework { get; private set; }

	[PluginService]
	public static IGameGui GameGui { get; private set; }

	[PluginService]
	public static IObjectTable ObjectTable { get; private set; }

	[PluginService]
	public static ITargetManager TargetManager { get; private set; }

	[PluginService]
	public static ICommandManager CommandManager { get; private set; }

	[PluginService]
	public static IPartyList PartyList { get; private set; }

	[PluginService]
	public static IClientState ClientState { get; private set; }

	[PluginService]
	public static IAddonLifecycle AddonLifecycle { get; private set; }

	[PluginService]
	public static IKeyState KeyState { get; private set; }

	public static Configuration Configuration { get; set; }
}
