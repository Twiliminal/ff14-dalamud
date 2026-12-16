using System;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using BossMod.AI;
using BossMod.Autorotation;
using Dalamud.Bindings.ImGui;
using Dalamud.Common;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using Lumina.Excel.Sheets;

namespace BossMod;

public sealed class Plugin : IDalamudPlugin, IDisposable
{
	private readonly RotationDatabase _rotationDB;

	private readonly WorldState _ws;

	private readonly AIHints _hints;

	private readonly BossModuleManager _bossmod;

	private readonly ZoneModuleManager _zonemod;

	private readonly AIHintsBuilder _hintsBuilder;

	private readonly MovementOverride _movementOverride;

	private readonly ActionManagerEx _amex;

	private readonly WorldStateGameSync _wsSync;

	private readonly RotationModuleManager _rotation;

	private readonly AIManager _ai;

	private readonly IPCProvider _ipc;

	private readonly DTRProvider _dtr;

	private readonly SlashCommandProvider _slashCmd;

	private readonly MultiboxManager _mbox;

	private TimeSpan _prevUpdateTime;

	private DateTime _throttleJump;

	private DateTime _throttleInteract;

	private DateTime _throttleFateSync;

	private DateTime _throttleLeaveDuty;

	private readonly PackLoader _packs;

	private readonly ConfigUI _configUI;

	private readonly BossModuleMainWindow _wndBossmod;

	private readonly BossModuleHintsWindow _wndBossmodHints;

	private readonly ZoneModuleWindow _wndZone;

	private readonly ReplayManagementWindow _wndReplay;

	private readonly UIRotationWindow _wndRotation;

	private readonly AIWindow _wndAI;

	private readonly MainDebugWindow _wndDebug;

	public string Name => "Boss Mod";

	public unsafe Plugin(IDalamudPluginInterface dalamud, ICommandManager commandManager, ISigScanner sigScanner, IDataManager dataManager)
	{
		//IL_015f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0169: Expected Obj, but got Unknown
		//IL_0175: Unknown result type (might be due to invalid IL or missing references)
		//IL_017f: Expected Obj, but got Unknown
		Plugin plugin = this;
		if (!dalamud.ConfigDirectory.Exists)
		{
			dalamud.ConfigDirectory.Create();
		}
		object obj = ((object)dalamud).GetType().Assembly.GetType("Dalamud.Service`1", throwOnError: true).MakeGenericType(((object)dalamud).GetType().Assembly.GetType("Dalamud.Dalamud", throwOnError: true)).GetMethod("Get")
			.Invoke(null, BindingFlags.Default, null, Array.Empty<object>(), null);
		object? obj2 = obj?.GetType().GetProperty("StartInfo", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(obj);
		object? obj3 = ((obj2 is DalamudStartInfo) ? obj2 : null);
		string gameVersion = ((obj3 == null) ? null : ((object)((DalamudStartInfo)obj3).GameVersion)?.ToString()) ?? "unknown";
		dalamud.Create<Service>(Array.Empty<object>());
		Service.IsDev = dalamud.IsDev;
		Service.LogHandlerDebug = (string msg) =>
		{
			Service.Logger.Debug(msg, Array.Empty<object>());
		};
		Service.LogHandlerVerbose = (string msg) =>
		{
			Service.Logger.Verbose(msg, Array.Empty<object>());
		};
		Service.LuminaGameData = dataManager.GameData;
		Service.WindowSystem = new WindowSystem("vbm");
		Service.Condition.ConditionChange += OnConditionChanged;
		MultiboxUnlock.Exec();
		Camera.Instance = new Camera();
		Service.Config.Initialize();
		Service.Config.LoadFromFile(dalamud.ConfigFile);
		Service.Config.Modified.Subscribe(() =>
		{
			Task.Run(() =>
			{
				Service.Config.SaveToFile(dalamud.ConfigFile);
			});
		});
		ActionDefinitions.Instance.UnlockCheck = QuestUnlocked;
		_packs = new PackLoader();
		ulong performanceCounterFrequency = (ulong)((Framework)Framework.Instance()).PerformanceCounterFrequency;
		_rotationDB = new RotationDatabase(new DirectoryInfo(dalamud.ConfigDirectory.FullName + "/autorot"), new FileInfo(dalamud.AssemblyLocation.DirectoryName + "/DefaultRotationPresets.json"));
		_ws = new WorldState(performanceCounterFrequency, gameVersion);
		_hints = new AIHints();
		_bossmod = new BossModuleManager(_ws);
		_zonemod = new ZoneModuleManager(_ws);
		_hintsBuilder = new AIHintsBuilder(_ws, _bossmod, _zonemod);
		_movementOverride = new MovementOverride(dalamud);
		_amex = new ActionManagerEx(_ws, _hints, _movementOverride);
		_wsSync = new WorldStateGameSync(_ws, _amex);
		_rotation = new RotationModuleManager(_rotationDB, _bossmod, _hints);
		_ai = new AIManager(_rotation, _amex, _movementOverride);
		_ipc = new IPCProvider(_rotation, _hintsBuilder.Obstacles);
		_dtr = new DTRProvider(_rotation, _ai);
		_slashCmd = new SlashCommandProvider(commandManager, "/vbm");
		_mbox = new MultiboxManager(_rotation, _ws);
		DirectoryInfo directoryInfo = new DirectoryInfo(dalamud.ConfigDirectory.FullName + "/replays");
		_configUI = new ConfigUI(Service.Config, _ws, directoryInfo, _rotationDB);
		_wndBossmod = new BossModuleMainWindow(_bossmod, _zonemod);
		_wndBossmodHints = new BossModuleHintsWindow(_bossmod, _zonemod);
		_wndZone = new ZoneModuleWindow(_zonemod);
		_wndReplay = new ReplayManagementWindow(_ws, _bossmod, _rotationDB, directoryInfo);
		_wndRotation = new UIRotationWindow(_rotation, _amex, () =>
		{
			plugin.OpenConfigUI("Autorotation Presets");
		});
		_wndAI = new AIWindow(_ai);
		MainDebugWindow mainDebugWindow = new MainDebugWindow(_ws, _rotation, _zonemod, _amex, _movementOverride, _hintsBuilder, dalamud);
		((Window)mainDebugWindow).IsOpen = Service.IsDev;
		_wndDebug = mainDebugWindow;
		dalamud.UiBuilder.DisableAutomaticUiHide = true;
		dalamud.UiBuilder.Draw += DrawUI;
		dalamud.UiBuilder.OpenMainUi += () =>
		{
			plugin.OpenConfigUI();
		};
		dalamud.UiBuilder.OpenConfigUi += () =>
		{
			plugin.OpenConfigUI();
		};
		RegisterSlashCommands();
		new ConfigChangelogWindow();
	}

	public void Dispose()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected Obj, but got Unknown
		Service.Condition.ConditionChange -= OnConditionChanged;
		_wndDebug.Dispose();
		_wndAI.Dispose();
		_wndRotation.Dispose();
		_wndReplay.Dispose();
		_wndZone.Dispose();
		_wndBossmodHints.Dispose();
		_wndBossmod.Dispose();
		_configUI.Dispose();
		_packs.Dispose();
		_mbox.Dispose();
		_slashCmd.Dispose();
		_dtr.Dispose();
		_ipc.Dispose();
		_ai.Dispose();
		_rotation.Dispose();
		_wsSync.Dispose();
		_amex.Dispose();
		_movementOverride.Dispose();
		_hintsBuilder.Dispose();
		_zonemod.Dispose();
		_bossmod.Dispose();
		ActionDefinitions.Instance.Dispose();
	}

	private void RegisterSlashCommands()
	{
		_slashCmd.SetSimpleHandler("显示设置界面", () =>
		{
			OpenConfigUI();
		});
		_slashCmd.AddSubcommand("r").SetSimpleHandler("显示/隐藏回放管理窗口", () =>
		{
			_wndReplay.SetVisible(!((Window)_wndReplay).IsOpen);
		});
		RegisterAutorotationSlashCommands(_slashCmd.AddSubcommand("ar"));
		RegisterAISlashCommands(_slashCmd.AddSubcommand("ai"));
		_slashCmd.AddSubcommand("cfg").SetComplexHandler("<config-type> <field> [<value>]", "查询或修改配置设置", (ReadOnlySpan<char> args) =>
		{
			foreach (string item in Service.Config.ConsoleCommand(args))
			{
				Service.ChatGui.Print(item, (string)null, (ushort?)null);
			}
			return true;
		});
		_slashCmd.AddSubcommand("d").SetSimpleHandler("显示调试界面", _wndDebug.OpenAndBringToFront);
		_slashCmd.AddSubcommand("gc").SetSimpleHandler("执行C#垃圾回收器", () =>
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
		});
		_slashCmd.Register();
		_slashCmd.RegisterAlias("/vbmai", "ai");
	}

	private void RegisterAutorotationSlashCommands(SlashCommandHandler cmd)
	{
		cmd.SetSimpleHandler("切换自动循环界面", () =>
		{
			_wndRotation.SetVisible(!((Window)_wndRotation).IsOpen);
		});
		cmd.AddSubcommand("clear").SetSimpleHandler("清除当前预设；除非计划激活，否则自动循环将不执行任何操作", () =>
		{
			Service.Log("Console: clearing autorotation preset(s) '" + _rotation.PresetNames + "'");
			_rotation.Clear();
		});
		cmd.AddSubcommand("disable").SetSimpleHandler("强制禁用自动循环；即使计划激活，也不会自动执行任何操作", () =>
		{
			Service.Log("Console: force-disabling from presets '" + _rotation.PresetNames + "'");
			_rotation.SetForceDisabled();
		});
		cmd.AddSubcommand("set").SetComplexHandler("<preset>", "开始执行指定预设，并停用其他预设", (ReadOnlySpan<char> preset) =>
		{
			SetOrToggleByName(preset, toggle: false, exclusive: true);
			return true;
		});
		SlashCommandHandler slashCommandHandler = cmd.AddSubcommand("toggle");
		slashCommandHandler.SetSimpleHandler("如果尚未禁用则强制禁用自动循环；否则清除覆盖设置", () =>
		{
			SetOrToggle(RotationModuleManager.ForceDisable, toggle: true, exclusive: true);
		});
		slashCommandHandler.SetComplexHandler("<preset>", " 开始执行指定预设（除非其已激活，否则清除）", (ReadOnlySpan<char> preset) =>
		{
			SetOrToggleByName(preset, toggle: true, exclusive: true);
			return true;
		});
		cmd.AddSubcommand("activate").SetComplexHandler("<preset>", " 将指定预设添加到激活列表 ", (ReadOnlySpan<char> preset) =>
		{
			SetOrToggleByName(preset, toggle: false, exclusive: false);
			return true;
		});
		cmd.AddSubcommand("deactivate").SetComplexHandler("<preset>", " 从激活列表中移除指定预设 ", (ReadOnlySpan<char> preset) =>
		{
			ClearByName(preset);
			return true;
		});
		cmd.AddSubcommand("togglemulti").SetComplexHandler("<preset>", " 如果指定预设在激活列表中，则禁用它；否则启用它 ", (ReadOnlySpan<char> preset) =>
		{
			SetOrToggleByName(preset, toggle: true, exclusive: false);
			return true;
		});
		void ClearByName(ReadOnlySpan<char> presetName)
		{
			Preset preset = _rotation.Database.Presets.FindPresetByName(presetName);
			if (preset != null)
			{
				Service.Log("Console: unset deactivates preset '" + preset.Name + "'");
				_rotation.Deactivate(preset);
			}
			else
			{
				Service.ChatGui.PrintError($"Failed to find preset '{presetName}'", (string)null, (ushort?)null);
			}
		}
		void SetOrToggle(Preset preset, bool toggle, bool exclusive)
		{
			if (toggle)
			{
				string value = (_rotation.Presets.Contains(preset) ? "disables" : "enables");
				Service.Log($"Console: toggle {value} preset '{preset.Name}'");
				_rotation.Toggle(preset, exclusive);
			}
			else
			{
				Service.Log("Console: set activates preset '" + preset.Name + "'");
				_rotation.Activate(preset, exclusive);
			}
		}
		void SetOrToggleByName(ReadOnlySpan<char> presetName, bool toggle, bool exclusive)
		{
			Preset preset = _rotation.Database.Presets.FindPresetByName(presetName);
			if (preset != null)
			{
				SetOrToggle(preset, toggle, exclusive);
			}
			else
			{
				Service.ChatGui.PrintError($"Failed to find preset '{presetName}'", (string)null, (ushort?)null);
			}
		}
	}

	private void RegisterAISlashCommands(SlashCommandHandler cmd)
	{
		cmd.SetSimpleHandler("切换AI界面", () =>
		{
			_wndAI.SetVisible(!((Window)_wndAI).IsOpen);
		});
		cmd.AddSubcommand("on").SetSimpleHandler("启用AI模式", () =>
		{
			_ai.Enabled = true;
		});
		cmd.AddSubcommand("off").SetSimpleHandler("禁用AI模式", () =>
		{
			_ai.Enabled = false;
		});
		cmd.AddSubcommand("toggle").SetSimpleHandler("切换AI模式", () =>
		{
			AIManager ai = _ai;
			ai.Enabled = !ai.Enabled;
		});
		cmd.AddSubcommand("follow").SetComplexHandler("<name>/slot<N>", "启用 AI 模式并跟随具有指定名称或位于在指定位置的队伍成员", (ReadOnlySpan<char> masterString) =>
		{
			int num;
			if (!masterString.StartsWith("slot", StringComparison.OrdinalIgnoreCase))
			{
				num = _ws.Party.FindSlot(masterString);
			}
			else
			{
				num = int.Parse(masterString.Slice(4, masterString.Length - 4)) - 1;
			}
			int num2 = num;
			if (_ws.Party[num2] != null)
			{
				_ai.SwitchToFollow(num2);
				_ai.Enabled = true;
			}
			else
			{
				Service.ChatGui.PrintError($"[AI] [Follow] Error: can't find {masterString} in our party", (string)null, (ushort?)null);
			}
			return true;
		});
		cmd.SetComplexHandler("", "", (ReadOnlySpan<char> args) =>
		{
			Span<Range> destination = stackalloc Range[2];
			switch (args.Split(destination, ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
			{
			case 1:
			{
				if (bool.TryParse(Service.Config.ConsoleCommand($"AIConfig {args}")[0], out var result))
				{
					return Service.Config.ConsoleCommand($"AIConfig {args} {!result}").Count == 0;
				}
				return false;
			}
			case 2:
			{
				Range range = destination[1];
				ReadOnlySpan<char> readOnlySpan = args[range.Start..range.End];
				if (MemoryExtensions.Equals(readOnlySpan, "on", StringComparison.InvariantCultureIgnoreCase))
				{
					readOnlySpan = "true";
				}
				else if (MemoryExtensions.Equals(readOnlySpan, "off", StringComparison.InvariantCultureIgnoreCase))
				{
					readOnlySpan = "false";
				}
				ConfigRoot config = Service.Config;
				DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(10, 2);
				defaultInterpolatedStringHandler.AppendLiteral("AIConfig ");
				range = destination[0];
				defaultInterpolatedStringHandler.AppendFormatted(args[range.Start..range.End]);
				defaultInterpolatedStringHandler.AppendLiteral(" ");
				defaultInterpolatedStringHandler.AppendFormatted(readOnlySpan);
				return config.ConsoleCommand(defaultInterpolatedStringHandler.ToStringAndClear()).Count == 0;
			}
			default:
				return false;
			}
		});
	}

	private void VbmaiHandler(string _, string __)
	{
		Service.ChatGui.PrintError("/vbmai: Legacy AI mode is deprecated. Please use /vbm cfg AIConfig (args...) instead. This command will be removed in a future update.", (string)null, (ushort?)null);
	}

	private void OpenConfigUI(string showTab = "")
	{
		_configUI.ShowTab(showTab);
		new UISimpleWindow("Boss Mod Settings", _configUI.Draw, detached: true, new Vector2(300f, 300f), (ImGuiWindowFlags)0);
	}

	private void DrawUI()
	{
		DateTime now = DateTime.Now;
		bool moveImminent = _movementOverride.IsMoveRequested() && (!_amex.Config.PreventMovingWhileCasting || _movementOverride.IsForceUnblocked());
		_dtr.Update();
		Camera.Instance?.Update();
		_wsSync.Update(_prevUpdateTime);
		_bossmod.Update();
		_zonemod.ActiveModule?.Update();
		_hintsBuilder.Update(_hints, 0, moveImminent);
		_amex.QueueManualActions();
		_rotation.Update(_amex.AnimationLockDelayEstimate, _movementOverride.IsMoving(), Service.Condition[(ConditionFlag)86]);
		_ai.Update();
		_amex.FinishActionGather();
		if (!Service.GameGui.GameUiHidden && !Service.Condition[(ConditionFlag)35] && !Service.Condition[(ConditionFlag)78] && !Service.Condition[(ConditionFlag)58])
		{
			WindowSystem? windowSystem = Service.WindowSystem;
			if (windowSystem != null)
			{
				windowSystem.Draw();
			}
		}
		ExecuteHints();
		Camera.Instance?.DrawWorldPrimitives();
		_prevUpdateTime = DateTime.Now - now;
	}

	private unsafe bool QuestUnlocked(uint link)
	{
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		GameMain* ptr = GameMain.Instance();
		if (link != 0)
		{
			Nullable val = Service.LuminaRow<TerritoryType>(((GameMain)ptr).CurrentTerritoryTypeId);
			if (val.HasValue)
			{
				TerritoryType valueOrDefault = val.GetValueOrDefault();
				if (valueOrDefault.TerritoryIntendedUse.RowId == 31)
				{
					goto IL_004c;
				}
			}
			return ((UIState)UIState.Instance()).IsUnlockLinkUnlockedOrQuestCompleted(link, (byte)0, true);
		}
		goto IL_004c;
		IL_004c:
		return true;
	}

	private unsafe void ExecuteHints()
	{
		_movementOverride.DesiredDirection = _hints.ForcedMovement;
		_movementOverride.MisdirectionThreshold = _hints.MisdirectionThreshold;
		_movementOverride.DesiredSpinDirection = _hints.SpinDirection;
		TargetSystem* ptr = TargetSystem.Instance();
		SetTarget(_hints.ForcedTarget, &((TargetSystem)ptr).Target);
		SetTarget(_hints.ForcedFocusTarget, &((TargetSystem)ptr).FocusTarget);
		foreach (var item in _hints.StatusesToCancel)
		{
			bool value = StatusManager.ExecuteStatusOff(item.statusId, (uint)((item.sourceId != 0L) ? item.sourceId : 3758096384u));
			Service.Log($"[ExecHints] Canceling status {item.statusId} from {item.sourceId:X} -> {value}");
		}
		if (_hints.WantJump && _ws.CurrentTime > _throttleJump)
		{
			((ActionManager)ActionManager.Instance()).UseAction((ActionType)5, 2u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
			_throttleJump = _ws.FutureTime(0.1f);
		}
		if (_hints.ShouldLeaveDuty && _ws.CurrentTime >= _throttleLeaveDuty)
		{
			EventFramework.LeaveCurrentContent(false);
			_throttleLeaveDuty = _ws.FutureTime(1f);
		}
		if (CheckInteractRange(_ws.Party.Player(), _hints.InteractWithTarget))
		{
			_movementOverride.DesiredDirection = null;
			if (_amex.EffectiveAnimationLock == 0f && _ws.CurrentTime >= _throttleInteract)
			{
				((TargetSystem)TargetSystem.Instance()).InteractWithObject(GetActorObject(_hints.InteractWithTarget), false);
				_throttleInteract = _ws.FutureTime(0.1f);
			}
		}
		HandleFateSync();
	}

	private unsafe void SetTarget(Actor? target, GameObject** targetPtr)
	{
		if (target != null && target.IsTargetable)
		{
			GameObject* actorObject = GetActorObject(target);
			Actor actor = _ws.Party.Player();
			if (actor != null && (actor.PosRot.XYZ() - target.PosRot.XYZ()).LengthSquared() < 2500f)
			{
				*targetPtr = actorObject;
			}
		}
	}

	private unsafe bool CheckInteractRange(Actor? player, Actor? target)
	{
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Invalid comparison between Unknown and I4
		GameObject* actorObject = GetActorObject(player);
		GameObject* actorObject2 = GetActorObject(target);
		if (actorObject == null || actorObject2 == null)
		{
			return false;
		}
		if ((int)((GameObject)actorObject2).ObjectKind == 4)
		{
			if (player == null)
			{
				return false;
			}
			return player.DistanceToHitbox(target) <= 2.09f;
		}
		return ((EventFramework)EventFramework.Instance()).CheckInteractRange(actorObject, actorObject2, (byte)1, false);
	}

	private unsafe void HandleFateSync()
	{
		FateManager* ptr = FateManager.Instance();
		FateContext* currentFate = ((FateManager)ptr).CurrentFate;
		if (currentFate != null && _hints.WantFateSync switch
		{
			AIHints.FateSync.Enable => !((FateManager)ptr).IsSyncedToFate(currentFate), 
			AIHints.FateSync.Disable => ((FateManager)ptr).IsSyncedToFate(currentFate), 
			_ => false, 
		} && _ws.CurrentTime >= _throttleFateSync)
		{
			((FateManager)ptr).LevelSync();
			_throttleFateSync = _ws.FutureTime(0.5f);
		}
	}

	private unsafe GameObject* GetActorObject(Actor? actor)
	{
		if (actor == null)
		{
			return null;
		}
		GameObject* value = ((ObjectArrays)(&((GameObjectManager)GameObjectManager.Instance()).Objects)).IndexSorted[actor.SpawnIndex].Value;
		if (value == null)
		{
			return null;
		}
		if (((GameObject)value).EntityId != actor.InstanceID)
		{
			Service.Log($"[ExecHints] Unexpected actor: expected {actor.InstanceID:X} at #{actor.SpawnIndex}, but found {((GameObject)value).EntityId:X}");
		}
		return value;
	}

	private void OnConditionChanged(ConditionFlag flag, bool value)
	{
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		Service.Log($"Condition change: {flag}={value}");
	}
}
