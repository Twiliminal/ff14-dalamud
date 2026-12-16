using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.DutyState;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using ECommons.ImGuiMethods;
using ECommons.Logging;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;
using RotationSolver.ActionTimeline;
using RotationSolver.Basic;
using RotationSolver.Basic.Configuration;
using RotationSolver.Basic.Data;
using RotationSolver.Basic.Helpers;
using RotationSolver.Commands;
using RotationSolver.Data;
using RotationSolver.IPC;
using RotationSolver.UI;
using RotationSolver.UI.HighlightTeachingMode;
using RotationSolver.UI.HighlightTeachingMode.ElementSpecial;
using RotationSolver.Updaters;

namespace RotationSolver;

public sealed class RotationSolverPlugin : IAsyncDalamudPlugin, IAsyncDisposable
{
	[CompilerGenerated]
	private static class <>O
	{
		public static DutyStartedDelegate <0>__DutyState_DutyStarted;

		public static DutyWipedDelegate <1>__DutyState_DutyWiped;

		public static DutyCompletedDelegate <2>__DutyState_DutyCompleted;

		public static Action<uint> <3>__ClientState_TerritoryChanged;
	}

	private readonly WindowSystem windowSystem;

	private static RotationConfigWindow? _rotationConfigWindow;

	private static ControlWindow? _controlWindow;

	private static NextActionWindow? _nextActionWindow;

	private static InterceptedActionWindow? _interceptedActionWindow;

	private static CooldownWindow? _cooldownWindow;

	private static ActionTimelineWindow? _actionTimelineWindow;

	private static OverlayWindow? _overlayWindow;

	private static EasterEggWindow? _easterEggWindow;

	private static FirstStartTutorialWindow? _firstStartTutorialWindow;

	private static readonly List<IDisposable> _dis = new List<IDisposable>();

	internal static readonly List<DrawingHighlightHotbarBase> _drawingElements = new List<DrawingHighlightHotbarBase>();

	private static readonly Random _random = new Random();

	public static string Name => "Rotation Solver Reborn";

	public static DalamudLinkPayload OpenLinkPayload { get; private set; } = null;

	public static DalamudLinkPayload? HideWarningLinkPayload { get; private set; }

	internal static IPCProvider IPCProvider { get; private set; } = null;

	public RotationSolverPlugin(IDalamudPluginInterface pluginInterface)
	{
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a8: Expected Obj, but got Unknown
		ECommonsMain.Init(pluginInterface, this, Module.DalamudReflector, Module.ObjectFunctions);
		IconSet.Init();
		_dis.Add(new Service());
		ActionTracer.Init();
		IPCProvider = new IPCProvider();
		_rotationConfigWindow = new RotationConfigWindow();
		_controlWindow = new ControlWindow();
		_nextActionWindow = new NextActionWindow();
		_interceptedActionWindow = new InterceptedActionWindow();
		_cooldownWindow = new CooldownWindow();
		_actionTimelineWindow = new ActionTimelineWindow();
		_overlayWindow = new OverlayWindow();
		_easterEggWindow = new EasterEggWindow();
		_firstStartTutorialWindow = new FirstStartTutorialWindow();
		windowSystem = new WindowSystem(Name);
		windowSystem.AddWindow((IWindow)(object)_rotationConfigWindow);
		windowSystem.AddWindow((IWindow)(object)_controlWindow);
		windowSystem.AddWindow((IWindow)(object)_nextActionWindow);
		windowSystem.AddWindow((IWindow)(object)_interceptedActionWindow);
		windowSystem.AddWindow((IWindow)(object)_cooldownWindow);
		windowSystem.AddWindow((IWindow)(object)_actionTimelineWindow);
		windowSystem.AddWindow((IWindow)(object)_overlayWindow);
		windowSystem.AddWindow((IWindow)(object)_easterEggWindow);
		windowSystem.AddWindow((IWindow)(object)_firstStartTutorialWindow);
		Svc.PluginInterface.UiBuilder.OpenConfigUi += OnOpenConfigUi;
		Svc.PluginInterface.UiBuilder.OpenMainUi += OnOpenConfigUi;
		Svc.PluginInterface.UiBuilder.Draw += OnDraw;
	}

	public async Task LoadAsync(CancellationToken cancellationToken)
	{
		Task textureWarmupTask = Svc.Framework.Run((Action)(() =>
		{
			ThreadLoadImageHandler.TryGetIconTextureWrap(0, hq: true, out var _);
		}), cancellationToken);
		try
		{
			if (File.Exists(Svc.PluginInterface.ConfigFile.FullName))
			{
				Configs configs = Configs.Migrate(JsonConvert.DeserializeObject<Configs>(await File.ReadAllTextAsync(Svc.PluginInterface.ConfigFile.FullName, cancellationToken)) ?? new Configs());
				if (configs.Version != 12)
				{
					configs = new Configs();
				}
				Service.Config = configs;
			}
			else
			{
				Service.Config = new Configs();
			}
		}
		catch (Exception ex)
		{
			PluginLog.Warning("Failed to load config: " + ex.Message);
			Service.Config = new Configs();
		}
		await OtherConfiguration.InitAsync(cancellationToken);
		try
		{
			await textureWarmupTask;
		}
		catch (OperationCanceledException)
		{
			PluginLog.Warning("Texture warmup was canceled; continuing plugin load.");
		}
		await Svc.Framework.Run((Action)(() =>
		{
			//IL_0038: Unknown result type (might be due to invalid IL or missing references)
			//IL_003d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0043: Expected Obj, but got Unknown
			//IL_005d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0062: Unknown result type (might be due to invalid IL or missing references)
			//IL_0068: Expected Obj, but got Unknown
			//IL_0082: Unknown result type (might be due to invalid IL or missing references)
			//IL_0087: Unknown result type (might be due to invalid IL or missing references)
			//IL_008d: Expected Obj, but got Unknown
			MajorUpdater.Enable();
			AutoAttackUpdater.Enable();
			Watcher.Enable();
			ActionQueueManager.Enable();
			BMRPlanUpdater.Enable();
			ActionContextMenu.Init();
			HotbarHighlightManager.Init();
			IDutyState dutyState = Svc.DutyState;
			DutyStartedDelegate val = <>O.<0>__DutyState_DutyStarted;
			if (val == null)
			{
				DutyStartedDelegate val2 = DutyState_DutyStarted;
				<>O.<0>__DutyState_DutyStarted = val2;
				val = val2;
			}
			dutyState.DutyStarted += val;
			IDutyState dutyState2 = Svc.DutyState;
			DutyWipedDelegate val3 = <>O.<1>__DutyState_DutyWiped;
			if (val3 == null)
			{
				DutyWipedDelegate val4 = DutyState_DutyWiped;
				<>O.<1>__DutyState_DutyWiped = val4;
				val3 = val4;
			}
			dutyState2.DutyWiped += val3;
			IDutyState dutyState3 = Svc.DutyState;
			DutyCompletedDelegate val5 = <>O.<2>__DutyState_DutyCompleted;
			if (val5 == null)
			{
				DutyCompletedDelegate val6 = DutyState_DutyCompleted;
				<>O.<2>__DutyState_DutyCompleted = val6;
				val5 = val6;
			}
			dutyState3.DutyCompleted += val5;
			Svc.ClientState.TerritoryChanged += ClientState_TerritoryChanged;
			ClientState_TerritoryChanged(Svc.ClientState.TerritoryType);
			ChangeUITranslation();
			OpenLinkPayload = Svc.Chat.AddChatLinkHandler(0u, (Action<uint, SeString>)((uint guid, SeString seString) =>
			{
				if (guid == 0)
				{
					OpenConfigWindow();
				}
			}));
			HideWarningLinkPayload = Svc.Chat.AddChatLinkHandler(1u, (Action<uint, SeString>)((uint guid, SeString seString) =>
			{
				if (guid == 0)
				{
					Service.Config.HideWarning.Value = true;
					Svc.Chat.Print("Warning has been hidden.", (string)null, (ushort?)null);
				}
			}));
		}), CancellationToken.None);
	}

	private static void DutyState_DutyCompleted(IDutyStateEventArgs e)
	{
		TimeSpan timeSpan = TimeSpan.FromSeconds(_random.Next(4, 6));
		Svc.Framework.RunOnTick((Action)(() =>
		{
			Service.Config.DutyEnd.AddMacro();
			if ((bool)Service.Config.AutoOffWhenDutyCompleted)
			{
				RSCommands.CancelState();
			}
		}), timeSpan, 0, default(CancellationToken));
	}

	private static void ClientState_TerritoryChanged(uint id)
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		DataCenter.ResetAllRecords();
		if (id == 0)
		{
			PluginLog.Information("Invalid territory id: 0");
			return;
		}
		DataCenter.Territory = new TerritoryInfo(Service.GetSheet<TerritoryType>().GetRow(id));
		try
		{
			DataCenter.CurrentRotation?.OnTerritoryChanged();
		}
		catch (Exception ex)
		{
			PluginLog.Warning("Failed on Territory changed: " + ex.Message);
		}
	}

	private static void DutyState_DutyStarted(IDutyStateEventArgs e)
	{
		if (Player.Available && (TargetFilter.PlayerJobCategory(JobRole.Tank) || TargetFilter.PlayerJobCategory(JobRole.Healer)))
		{
			TerritoryInfo? territory = DataCenter.Territory;
			if (territory != null && territory.IsHighEndDuty)
			{
				BasicWarningHelper.AddSystemWarning(string.Format(UiString.HighEndWarning.GetDescription(), DataCenter.Territory.ContentFinderName));
			}
		}
	}

	private static void DutyState_DutyWiped(IDutyStateEventArgs e)
	{
		if (Player.Available)
		{
			DataCenter.ResetAllRecords();
		}
	}

	private void OnDraw()
	{
		if (!Svc.GameGui.GameUiHidden)
		{
			windowSystem.Draw();
		}
	}

	internal static void ChangeUITranslation()
	{
		((Window)_rotationConfigWindow).WindowName = UiString.ConfigWindowHeader.GetDescription() + (typeof(RotationConfigWindow).Assembly.GetName().Version?.ToString() ?? "?.?.?") + "###rsrConfigWindow";
		RSCommands.Disable();
		RSCommands.Enable();
	}

	private void OnOpenConfigUi()
	{
		OpenConfigWindow();
	}

	internal static void OpenConfigWindow()
	{
		RotationConfigWindow? rotationConfigWindow = _rotationConfigWindow;
		if (rotationConfigWindow != null)
		{
			((Window)rotationConfigWindow).Toggle();
		}
	}

	internal static void OpenTicTacToe()
	{
		EasterEggWindow? easterEggWindow = _easterEggWindow;
		if (easterEggWindow != null)
		{
			((Window)easterEggWindow).IsOpen = true;
		}
	}

	internal static void ShowConfigWindow(RotationConfigWindowTab? tab = null)
	{
		if (_rotationConfigWindow != null)
		{
			((Window)_rotationConfigWindow).IsOpen = true;
			if (tab.HasValue)
			{
				_rotationConfigWindow.SetActiveTab(tab.Value);
			}
		}
	}

	internal static void OpenFirstStartTutorial()
	{
		FirstStartTutorialWindow? firstStartTutorialWindow = _firstStartTutorialWindow;
		if (firstStartTutorialWindow == null || !((Window)firstStartTutorialWindow).IsOpen)
		{
			FirstStartTutorialWindow? firstStartTutorialWindow2 = _firstStartTutorialWindow;
			if (firstStartTutorialWindow2 != null)
			{
				((Window)firstStartTutorialWindow2).Toggle();
			}
		}
	}

	internal static void UpdateDisplayWindow()
	{
		bool flag = MajorUpdater.IsValid && DataCenter.CurrentRotation != null;
		flag &= !Service.Config.OnlyShowWithHostileOrInDuty || Svc.Condition[(ConditionFlag)34] || AnyHostileTargetWithinDistance(25f);
		((Window)_controlWindow).IsOpen = flag && (bool)Service.Config.ShowControlWindow;
		((Window)_cooldownWindow).IsOpen = flag && (bool)Service.Config.ShowCooldownWindow;
		((Window)_nextActionWindow).IsOpen = flag && (bool)Service.Config.ShowNextActionWindow;
		((Window)_interceptedActionWindow).IsOpen = flag && (bool)Service.Config.ShowInterceptedActionWindow;
		bool flag2 = flag && (bool)Service.Config.ShowActionTimelineWindow;
		if ((bool)Service.Config.ActionTimelineOnlyWhenActive)
		{
			flag2 &= DataCenter.IsActivated();
		}
		if ((bool)Service.Config.ActionTimelineOnlyInCombat)
		{
			flag2 &= DataCenter.InCombat;
		}
		((Window)_actionTimelineWindow).IsOpen = flag2;
		if (flag2)
		{
			ActionTimelineManager.Instance.UpdateCombatState();
		}
		((Window)_overlayWindow).IsOpen = flag && (bool)Service.Config.TeachingMode;
	}

	private static bool AnyHostileTargetWithinDistance(float distance)
	{
		foreach (IBattleChara allHostileTarget in DataCenter.AllHostileTargets)
		{
			if (allHostileTarget.DistanceToPlayer() < distance)
			{
				return true;
			}
		}
		return false;
	}

	public async ValueTask DisposeAsync()
	{
		ActionTracer.Shutdown();
		Service.Config.Save();
		await OtherConfiguration.Save();
		AutoAttackUpdater.Disable();
		RSCommands.Disable();
		Watcher.Disable();
		ActionQueueManager.Disable();
		BMRPlanUpdater.Disable();
		ActionContextMenu.Dispose();
		Svc.PluginInterface.UiBuilder.OpenConfigUi -= OnOpenConfigUi;
		Svc.PluginInterface.UiBuilder.OpenMainUi -= OnOpenConfigUi;
		Svc.PluginInterface.UiBuilder.Draw -= OnDraw;
		IDutyState dutyState = Svc.DutyState;
		DutyStartedDelegate val = <>O.<0>__DutyState_DutyStarted;
		if (val == null)
		{
			DutyStartedDelegate val2 = DutyState_DutyStarted;
			<>O.<0>__DutyState_DutyStarted = val2;
			val = val2;
		}
		dutyState.DutyStarted -= val;
		IDutyState dutyState2 = Svc.DutyState;
		DutyWipedDelegate val3 = <>O.<1>__DutyState_DutyWiped;
		if (val3 == null)
		{
			DutyWipedDelegate val4 = DutyState_DutyWiped;
			<>O.<1>__DutyState_DutyWiped = val4;
			val3 = val4;
		}
		dutyState2.DutyWiped -= val3;
		IDutyState dutyState3 = Svc.DutyState;
		DutyCompletedDelegate val5 = <>O.<2>__DutyState_DutyCompleted;
		if (val5 == null)
		{
			DutyCompletedDelegate val6 = DutyState_DutyCompleted;
			<>O.<2>__DutyState_DutyCompleted = val6;
			val5 = val6;
		}
		dutyState3.DutyCompleted -= val5;
		Svc.ClientState.TerritoryChanged -= ClientState_TerritoryChanged;
		Svc.Chat.RemoveChatLinkHandler();
		OpenLinkPayload = null;
		HideWarningLinkPayload = null;
		foreach (IDisposable di in _dis)
		{
			di.Dispose();
		}
		_dis.Clear();
		MajorUpdater.Dispose();
		HotbarDisabledColor.ResetOnUnload();
		HotbarHighlightManager.Dispose();
		ActionTimelineManager.DisposeInstance();
		FontManager.DisposeAll();
		BMRInfo_IPCSubscriber.Dispose();
		BMRTimeline_IPCSubscriber.Dispose();
		BMRPlan_IPCSubscriber.Dispose();
		Wrath_IPCSubscriber.Dispose();
		ECommonsMain.Dispose();
	}
}
