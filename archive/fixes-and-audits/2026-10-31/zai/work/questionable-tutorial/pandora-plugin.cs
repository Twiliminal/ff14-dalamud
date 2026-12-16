using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using PandorasBox.Features;
using PandorasBox.FeaturesSetup;
using PandorasBox.IPC;
using PandorasBox.UI;
using PunishLib;

namespace PandorasBox;

public class PandorasBox : IDalamudPlugin, IDisposable
{
	private const string CommandName = "/pandora";

	internal WindowSystem Ws;

	internal MainWindow MainWindow;

	public List<FeatureProvider> FeatureProviders = new List<FeatureProvider>();

	private FeatureProvider provider;

	public string Name => "Pandora's Box";

	public static PandorasBox P { get; private set; }

	public static Configuration Config { get; private set; }

	public IEnumerable<BaseFeature> Features => from x in FeatureProviders.Where((FeatureProvider x) => !x.Disposed).SelectMany((FeatureProvider x) => x.Features)
		orderby x.Name
		select x;

	public PandorasBox(IDalamudPluginInterface pluginInterface, IFramework framework)
	{
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Expected Obj, but got Unknown
		PandorasBox pandorasBox = this;
		P = this;
		Ws = new WindowSystem((string)null);
		MainWindow = new MainWindow();
		provider = new FeatureProvider(Assembly.GetExecutingAssembly());
		framework.RunOnFrameworkThread((Action)(() =>
		{
			ECommonsMain.Init(pluginInterface, P, default(ECommons.Module));
			pandorasBox.Initialize();
		}));
	}

	private void Initialize()
	{
		//IL_0072: Unknown result type (might be due to invalid IL or missing references)
		//IL_007c: Expected Obj, but got Unknown
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_007c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Unknown result type (might be due to invalid IL or missing references)
		//IL_0093: Expected Obj, but got Unknown
		PunishLibMain.Init(Svc.PluginInterface, "Pandora's Box", new AboutPlugin
		{
			Sponsor = "https://ko-fi.com/taurenkey"
		});
		Ws.AddWindow((IWindow)(object)MainWindow);
		Config = (Svc.PluginInterface.GetPluginConfig() as Configuration) ?? new Configuration();
		Config.Initialize(Svc.PluginInterface);
		Svc.Commands.AddHandler("/pandora", new CommandInfo((HandlerDelegate)OnCommand)
		{
			HelpMessage = "Opens the Pandora menu.",
			ShowInHelp = true
		});
		Svc.PluginInterface.UiBuilder.Draw += Ws.Draw;
		Svc.PluginInterface.UiBuilder.OpenConfigUi += DrawConfigUI;
		PandoraIPC.Init();
		Events.Init();
		provider.LoadFeatures();
		FeatureProviders.Add(provider);
	}

	public void Dispose()
	{
		Svc.Commands.RemoveHandler("/pandora");
		foreach (BaseFeature item in Features.Where((BaseFeature x) => x?.Enabled ?? false))
		{
			item.Disable();
			item.Dispose();
		}
		provider.UnloadFeatures();
		Svc.PluginInterface.UiBuilder.Draw -= Ws.Draw;
		Svc.PluginInterface.UiBuilder.OpenConfigUi -= DrawConfigUI;
		Ws.RemoveAllWindows();
		ECommonsMain.Dispose();
		PunishLibMain.Dispose();
		FeatureProviders.Clear();
		PandoraIPC.Dispose();
		Events.Disable();
	}

	private void OnCommand(string command, string args)
	{
		((Window)MainWindow).IsOpen = !((Window)MainWindow).IsOpen;
	}

	public void DrawConfigUI()
	{
		((Window)MainWindow).IsOpen = !((Window)MainWindow).IsOpen;
	}
}
