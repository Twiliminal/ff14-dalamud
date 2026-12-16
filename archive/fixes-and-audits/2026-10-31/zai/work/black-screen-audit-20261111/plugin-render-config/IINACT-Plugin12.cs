using System;
using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using Advanced_Combat_Tracker;
using Dalamud.Game;
using Dalamud.Game.Command;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FetchDependencies;
using IINACT.Network;
using IINACT.TextToSpeech;
using IINACT.Windows;
using Machina.FFXIV;
using Machina.FFXIV.Headers.Opcodes;
using RainbowMage.OverlayPlugin;
using RainbowMage.OverlayPlugin.EventSources;
using RainbowMage.OverlayPlugin.Handlers.Ipc;
using RainbowMage.OverlayPlugin.WebSocket;

namespace IINACT;

public sealed class Plugin : IDalamudPlugin, IDisposable
{
	private const string MainWindowCommandName = "/iinact";

	private const string EndEncCommandName = "/endenc";

	public readonly WindowSystem WindowSystem = new WindowSystem("IINACT");

	public string Name => "IINACT";

	public Version Version { get; }

	internal IDalamudPluginInterface PluginInterface { get; }

	internal ICommandManager CommandManager { get; }

	internal IClientState ClientState { get; }

	internal IDataManager DataManager { get; }

	internal IChatGui ChatGui { get; }

	internal IFramework Framework { get; }

	internal ICondition Condition { get; }

	internal IGameInteropProvider GameInteropProvider { get; }

	internal ISigScanner SigScanner { get; }

	internal INotificationManager NotificationManager { get; }

	public static IPluginLog Log { get; private set; }

	internal Configuration Configuration { get; }

	internal TextToSpeechProvider TextToSpeechProvider { get; }

	private MainWindow MainWindow { get; }

	internal FileDialogManager FileDialogManager { get; }

	private ZoneDownHookManager ZoneDownHookManager { get; }

	private IpcProviders IpcProviders { get; }

	private FfxivActPluginWrapper FfxivActPluginWrapper { get; }

	private PluginMain OverlayPlugin { get; set; }

	private ServerController? WebSocketServer { get; set; }

	internal string OverlayPluginStatus => OverlayPlugin.Status;

	private PluginLogTraceListener PluginLogTraceListener { get; }

	private HttpClient HttpClient { get; }

	internal EdgeTTSWindow? EdgeTTSWindow { get; private set; }

	public Plugin(IDalamudPluginInterface pluginInterface, ICommandManager commandManager, IClientState clientState, IDataManager dataManager, IChatGui chatGui, IFramework framework, ICondition condition, IPluginLog pluginLog, IGameInteropProvider gameInteropProvider, ISigScanner sigScanner, INotificationManager notificationManager)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Expected Obj, but got Unknown
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ac: Expected Obj, but got Unknown
		//IL_00d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_01eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0212: Unknown result type (might be due to invalid IL or missing references)
		//IL_027a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0284: Expected Obj, but got Unknown
		//IL_027f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0284: Unknown result type (might be due to invalid IL or missing references)
		//IL_0294: Expected Obj, but got Unknown
		//IL_02a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b1: Expected Obj, but got Unknown
		//IL_02ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_02c1: Expected Obj, but got Unknown
		PluginInterface = pluginInterface;
		CommandManager = commandManager;
		DataManager = dataManager;
		ClientState = clientState;
		ChatGui = chatGui;
		Framework = framework;
		Condition = condition;
		GameInteropProvider = gameInteropProvider;
		SigScanner = sigScanner;
		NotificationManager = notificationManager;
		Log = pluginLog;
		ApplyMachinaRegion(DataManager.Language);
		Task<ZoneDownHookManager> task = Task.Run(() => new ZoneDownHookManager(NotificationManager, GameInteropProvider));
		Version = Assembly.GetExecutingAssembly().GetName().Version;
		FileDialogManager = new FileDialogManager();
		HttpClient = new HttpClient();
		new global::FetchDependencies.FetchDependencies(Version, PluginInterface.AssemblyLocation.Directory.FullName, ((object)DataManager.Language/*cast due to constrained. prefix*/).ToString() == "ChineseSimplified", HttpClient).GetFfxivPlugin();
		PluginLogTraceListener = new PluginLogTraceListener();
		Trace.Listeners.Add(PluginLogTraceListener);
		ActGlobals.Init();
		ActGlobals.oFormActMain = new FormActMain(Log);
		Configuration = (PluginInterface.GetPluginConfig() as Configuration) ?? new Configuration();
		Configuration.Initialize(PluginInterface);
		TextToSpeechProvider = new TextToSpeechProvider(Configuration, Log, PluginInterface.ConfigFile.FullName);
		TextToSpeechProvider.SetUseEdgeTTS(Configuration.UseEdgeTTS);
		EdgeTTSWindow = new EdgeTTSWindow(TextToSpeechProvider.GetEdgeTTSManager(), this);
		WindowSystem.AddWindow((IWindow)(object)EdgeTTSWindow);
		ActGlobals.oFormActMain.LogFilePath = Configuration.LogFilePath;
		FfxivActPluginWrapper = new FfxivActPluginWrapper(Configuration, DataManager.Language, ChatGui, Framework, Condition);
		ApplyMachinaRegion(DataManager.Language);
		Task.Run(() =>
		{
			NetworkLogCleanup.Cleanup(Configuration);
		});
		OverlayPlugin = InitOverlayPlugin();
		IpcProviders = new IpcProviders(PluginInterface);
		MainWindow = new MainWindow(this);
		WindowSystem.AddWindow((IWindow)(object)MainWindow);
		CommandManager.AddHandler("/iinact", new CommandInfo((HandlerDelegate)OnCommand)
		{
			HelpMessage = "Displays the IINACT main window"
		});
		CommandManager.AddHandler("/endenc", new CommandInfo((HandlerDelegate)OnCommand)
		{
			HelpMessage = "Ends the current encounter IINACT is parsing"
		});
		PluginInterface.UiBuilder.Draw += DrawUI;
		PluginInterface.UiBuilder.OpenConfigUi += DrawConfigUI;
		if (clientState.IsPvP)
		{
			EnterPvP();
		}
		else
		{
			LeavePvP();
		}
		ClientState.EnterPvP += EnterPvP;
		ClientState.LeavePvP += LeavePvP;
		ZoneDownHookManager = task.Result;
	}

	public void Dispose()
	{
		ClientState.EnterPvP -= EnterPvP;
		ClientState.LeavePvP -= LeavePvP;
		IpcProviders.Dispose();
		ZoneDownHookManager.Dispose();
		FfxivActPluginWrapper.Dispose();
		OverlayPlugin.DeInitPlugin();
		Trace.Listeners.Remove(PluginLogTraceListener);
		WindowSystem.RemoveAllWindows();
		MainWindow.Dispose();
		CommandManager.RemoveHandler("/iinact");
		CommandManager.RemoveHandler("/endenc");
		ActGlobals.Dispose();
	}

	private PluginMain InitOverlayPlugin()
	{
		TinyIoCContainer container = new TinyIoCContainer();
		Logger logger = new Logger(Log);
		container.Register(logger);
		container.Register((ILogger)logger);
		container.Register(HttpClient);
		container.Register<FileDialogManager>(FileDialogManager);
		container.Register<IDalamudPluginInterface>(PluginInterface);
		PluginMain overlayPlugin = new PluginMain(PluginInterface.AssemblyLocation.Directory.FullName, logger, container);
		container.Register(overlayPlugin);
		ActGlobals.oFormActMain.OverlayPluginContainer = container;
		Task.Run(() =>
		{
			overlayPlugin.InitPlugin(PluginInterface.ConfigDirectory.FullName);
			Registry registry = container.Resolve<Registry>();
			MainWindow.OverlayPresets = registry.OverlayTemplates;
			WebSocketServer = container.Resolve<ServerController>();
			MainWindow.Server = WebSocketServer;
			IpcProviders.Server = WebSocketServer;
			IpcProviders.OverlayIpcHandler = container.Resolve<IpcHandlerController>();
			MainWindow.OverlayPluginConfig = container.Resolve<IPluginConfig>();
			MainWindow.OverlayPluginEventConfig = container.Resolve<BuiltinEventConfig>();
		});
		return overlayPlugin;
	}

	private void OnCommand(string command, string args)
	{
		if (command == "/endenc")
		{
			ActGlobals.oFormActMain.EndCombat(export: false);
			return;
		}
		switch (args)
		{
		case "ws start":
		case "start":
			WebSocketServer?.Start();
			break;
		case "stop":
		case "ws stop":
			WebSocketServer?.Stop();
			break;
		case "log start":
			Configuration.WriteLogFile = true;
			Configuration.Save();
			break;
		case "log stop":
			Configuration.WriteLogFile = false;
			Configuration.Save();
			break;
		case "log pvp start":
			Configuration.DisablePvp = false;
			Configuration.Save();
			break;
		case "log pvp stop":
			Configuration.DisablePvp = true;
			Configuration.Save();
			break;
		default:
			((Window)MainWindow).IsOpen = true;
			break;
		}
	}

	private void DrawUI()
	{
		WindowSystem.Draw();
		FileDialogManager.Draw();
	}

	public void DrawConfigUI()
	{
		((Window)MainWindow).IsOpen = true;
	}

	internal void SetChatMessageLoggingEnabled(bool enabled)
	{
		FfxivActPluginWrapper.SetChatMessageLoggingEnabled(enabled);
	}

	private void EnterPvP()
	{
		Configuration configuration = Configuration;
		if (configuration != null && configuration.DisablePvp && !configuration.DisableWritingPvpLogFile)
		{
			Configuration.DisableWritingPvpLogFile = true;
		}
	}

	private void LeavePvP()
	{
		Configuration.DisableWritingPvpLogFile = false;
	}

	internal void OpenEdgeTTSWindow()
	{
		EdgeTTSWindow?.Show();
	}

	private static void ApplyMachinaRegion(ClientLanguage language)
	{
		string text = ((object)language/*cast due to constrained. prefix*/).ToString();
		GameRegion gameRegion = ((text == "ChineseSimplified") ? GameRegion.Chinese : ((!(text == "ChineseTraditional")) ? GameRegion.Global : GameRegion.TraditionalChinese));
		GameRegion region = gameRegion;
		OpcodeManager.Instance.SetRegion(region);
	}
}
