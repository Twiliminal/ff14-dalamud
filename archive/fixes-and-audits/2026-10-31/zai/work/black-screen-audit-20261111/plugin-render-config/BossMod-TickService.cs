using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Autofac.Features.AttributeFilters;
using BossMod.AI;
using BossMod.Autorotation;
using BossMod.Dev;
using BossMod.Interfaces;
using DalaMock.Host.Mediator;
using DalaMock.Shared.Interfaces;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BossMod.Services;

internal sealed class TickService(ILogger<DisposableMediatorSubscriberBase> mLogger, MediatorService mediator, [KeyFilter(Keys.ConfigDirectory)] DirectoryInfo configDir, [KeyFilter(Keys.ReplayDirectory)] DirectoryInfo replayDir, IUiBuilder uiBuilder, ICondition condition, IPluginLog logger, IClientState clientState, IFileDialogManager fileDialogManager, IAmex amex, IMovementOverride movementOverride, IWorldStateGameSync wsSync, IHintExecutor hintExecutor, BossModuleManager bossmod, RotationDatabase rotationDB, RotationModuleManager rotation, ZoneModuleManager zonemod, ReplayManager replayManager, WorldState worldstateGlobal, AIHintsBuilder hintsBuilder, AIHints hintsGlobal, IEnumerable<MainDevWindow> devWindow, IEnumerable<MainDebugWindow> debugWindow) : DisposableMediatorSubscriberBase(mLogger, mediator), IHostedService
{
	private BossModuleMainWindow _wndBossmod;

	private BossModuleHintsWindow _wndBossmodHints;

	private ZoneModuleWindow _wndZone;

	private ReplayManagementWindow _wndReplay;

	private UIRotationWindow _wndRotation;

	private AIWindow _wndAI;

	private ConfigWindow _wndConfig;

	private ConfigChangelogWindow _wndChangelog;

	private TimeSpan _prevUpdateTime;

	private readonly DtrConfig _uiConfig = Service.Config.Get<DtrConfig>();

	public async Task StartAsync(CancellationToken cancellationToken)
	{
		MigratePlans(configDir.FullName);
		_wndConfig = new ConfigWindow(new ConfigUI(worldstateGlobal, replayDir, rotationDB));
		_wndBossmod = new BossModuleMainWindow(bossmod, zonemod, hintsGlobal);
		_wndBossmodHints = new BossModuleHintsWindow(bossmod, zonemod, hintsGlobal);
		_wndZone = new ZoneModuleWindow(zonemod, rotation);
		_wndReplay = new ReplayManagementWindow(worldstateGlobal, bossmod, replayDir, replayManager);
		_wndRotation = new UIRotationWindow(rotation, amex);
		_wndAI = new AIWindow(rotation, MediatorService);
		_wndChangelog = new ConfigChangelogWindow();
		if (Service.IsMock)
		{
			ReplayManagementConfig replayManagementConfig = Service.Config.Get<ReplayManagementConfig>();
			bool showUI = (((Window)_wndReplay).IsOpen = true);
			replayManagementConfig.ShowUI = showUI;
		}
		MainDevWindow? mainDevWindow = devWindow.FirstOrDefault();
		if (mainDevWindow != null)
		{
			((Window)mainDevWindow).IsOpen = true;
		}
		if (Service.Config.Get<DeveloperConfig>().DebugWindowOpen)
		{
			MainDebugWindow? mainDebugWindow = debugWindow.FirstOrDefault();
			if (mainDebugWindow != null)
			{
				((Window)mainDebugWindow).IsOpen = true;
			}
		}
		Version version = new Version(7, 5, 1, 13);
		if (Service.Config.PreviousAssemblyVersion < version && Service.Config.AssemblyVersion >= version)
		{
			Service.Log("Removing potentially broken bitmaps from " + hintsBuilder.Obstacles.UserRoot.FullName);
			hintsBuilder.Obstacles.ClearGenerated();
		}
		clientState.Logout += OnLogout;
		uiBuilder.Draw += Update;
		uiBuilder.DisableAutomaticUiHide = true;
		uiBuilder.OpenConfigUi += OpenUi;
		uiBuilder.OpenMainUi += OpenUi;
		condition.ConditionChange += OnConditionChanged;
		MediatorService.Subscribe(this, (OpenWindow o) =>
		{
			IWindow? val = Service.WindowSystem.Windows.FirstOrDefault((IWindow w) => ((object)w).GetType() == o.WindowType);
			if (val != null)
			{
				val.IsOpen = true;
			}
		});
		MediatorService.Subscribe(this, (ToggleWindow t) =>
		{
			IWindow? val = Service.WindowSystem.Windows.FirstOrDefault((IWindow w) => ((object)w).GetType() == t.WindowType);
			if (val != null)
			{
				val.IsOpen = !val.IsOpen;
			}
		});
	}

	public async Task StopAsync(CancellationToken cancellationToken)
	{
		clientState.Logout -= OnLogout;
		uiBuilder.Draw -= Update;
		uiBuilder.OpenConfigUi -= OpenUi;
		uiBuilder.OpenMainUi -= OpenUi;
		condition.ConditionChange -= OnConditionChanged;
	}

	private void Update()
	{
		DateTime now = DateTime.Now;
		bool moveImminent = movementOverride.IsMoveRequested() && (!amex.Config.PreventMovingWhileCasting || movementOverride.IsForceUnblocked());
		Service.Camera.Update();
		wsSync.Update(_prevUpdateTime);
		bossmod.Update();
		zonemod.ActiveModule?.Update();
		hintsBuilder.Update(hintsGlobal, 0, moveImminent);
		amex.QueueManualActions();
		rotation.Update(amex.AnimationLockDelayEstimate, movementOverride.IsMoving(), Service.Condition[(ConditionFlag)86]);
		amex.FinishActionGather();
		wsSync.UpdateReplayState(rotation, movementOverride, hintsGlobal);
		if (!_uiConfig.HideWithGameUi)
		{
			goto IL_0122;
		}
		if (!Service.GameGui.GameUiHidden)
		{
			ICondition val = Service.Condition;
			ConditionFlag[] array = new ConditionFlag[3];
			RuntimeHelpers.InitializeArray(array, __ldtoken(<PrivateImplementationDetails>.E58C5F1F7391D32CB0395FC6A6DA97D8FDFD02F22C9AE066E2E606930E11BE47));
			if (!val.Any(array))
			{
				goto IL_0122;
			}
		}
		goto IL_0137;
		IL_0122:
		Service.WindowSystem.Draw();
		fileDialogManager.Draw();
		goto IL_0137;
		IL_0137:
		hintExecutor.Execute();
		_prevUpdateTime = DateTime.Now - now;
	}

	private void OnConditionChanged(ConditionFlag flag, bool value)
	{
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		logger.Debug($"Condition change: {flag}={value}", Array.Empty<object>());
	}

	private void OnLogout(int type, int code)
	{
		bossmod.ForceUnload($"logout type={type}, code={code}");
	}

	private void OpenConfigUI(string tab = "")
	{
		MediatorService.Publish(new OpenSettingsWindow(tab));
	}

	private void OpenUi()
	{
		OpenConfigUI();
	}

	private static void MigratePlans(string pluginConfigDir)
	{
		string text = Path.Join(pluginConfigDir, "autorot");
		if (!Path.Exists(text))
		{
			Service.PluginLog.Verbose("[Migrator] No configs, nothing to do.", Array.Empty<object>());
			return;
		}
		string text2 = Path.Join(Plugin.GetStorageDir(), "autorot");
		if (File.Exists(Path.Join(text2, ".migrate-ok")))
		{
			Service.PluginLog.Verbose("[Migrator] Nothing to do.", Array.Empty<object>());
			return;
		}
		Utils.CopyRecursive(text, text2);
		File.Create(Path.Join(text2, ".migrate-ok"));
		Service.Log("[Migrator] Done.");
	}

	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);
		if (disposing)
		{
			_wndChangelog.Dispose();
			_wndAI.Dispose();
			_wndRotation.Dispose();
			_wndReplay.Dispose();
			_wndZone.Dispose();
			_wndBossmodHints.Dispose();
			_wndBossmod.Dispose();
			_wndConfig.Dispose();
		}
	}
}
