using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Game.Config;
using Dalamud.Game.Gui.Toast;
using Dalamud.Plugin.Services;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using ECommons.Logging;
using RotationSolver.Basic;
using RotationSolver.Basic.Actions;
using RotationSolver.Basic.Configuration;
using RotationSolver.Basic.Configuration.RotationConfig;
using RotationSolver.Basic.Data;
using RotationSolver.Basic.Helpers;
using RotationSolver.Basic.Rotations;
using RotationSolver.Basic.Rotations.Duties;
using RotationSolver.Data;
using RotationSolver.Helpers;
using RotationSolver.IPC;
using RotationSolver.Updaters;

namespace RotationSolver.Commands;

public static class RSCommands
{
	[CompilerGenerated]
	private static class <>O
	{
		public static HandlerDelegate <0>__OnCommand;
	}

	private static DateTime _lastClickTime = DateTime.MinValue;

	private static bool _lastState;

	private static bool started = false;

	internal static DateTime _lastUsedTime = DateTime.MinValue;

	internal static uint _lastActionID;

	private static float _lastCountdownTime = 0f;

	private static Job _previousJob = Job.ADV;

	private static readonly Random random = Random.Shared;

	private static readonly HashSet<ulong> _targetedIds = new HashSet<ulong>();

	private static readonly HashSet<ulong> _hostileIds = new HashSet<ulong>();

	public static string _stateString = "Off";

	public static string _specialString = string.Empty;

	private static string _lastToastMessage = string.Empty;

	internal static IBaseAction? CurrentAction { get; set; } = null;

	internal static string EntryString => _stateString + ((DataCenter.SpecialTimeLeft < 0.0) ? string.Empty : $" - {_specialString}: {DataCenter.SpecialTimeLeft:F2}s");

	public static void IncrementState()
	{
		if (!DataCenter.State)
		{
			DoStateCommandType(StateCommandType.Auto);
		}
		else if (DataCenter.State && !DataCenter.IsManual && DataCenter.TargetingType == TargetingType.Big)
		{
			DoStateCommandType(StateCommandType.Auto);
		}
		else if (DataCenter.State && !DataCenter.IsManual)
		{
			DoStateCommandType(StateCommandType.Manual);
		}
		else if (DataCenter.State && DataCenter.IsManual)
		{
			DoStateCommandType(StateCommandType.Off);
		}
	}

	internal static bool CanDoAnAction(bool isGCD)
	{
		bool state = DataCenter.State;
		if (!_lastState || !state)
		{
			_lastState = state;
			return false;
		}
		_lastState = state;
		int val = (int)(Service.Config.ClickingDelay.X * 1000f);
		int val2 = (int)(Service.Config.ClickingDelay.Y * 1000f);
		TimeSpan timeSpan = TimeSpan.FromMilliseconds(random.Next(Math.Min(val, val2), Math.Max(val, val2)));
		if (DateTime.Now - _lastClickTime < timeSpan)
		{
			return false;
		}
		_lastClickTime = DateTime.Now;
		if (!isGCD && DataCenter.DefaultGCDRemain <= 0.5f && DataCenter.DefaultGCDRemain > 0f)
		{
			return false;
		}
		if (!isGCD && ActionUpdater.NextAction is IBaseAction { Info: var info })
		{
			return !info.IsRealGCD;
		}
		return true;
	}

	public static void DoAction()
	{
		if (Player.Object != null && ((IBattleChara)Player.Object).StatusList == null)
		{
			return;
		}
		IAction nextAction = ActionUpdater.NextAction;
		if (nextAction == null || DataCenter.AnimationLock > 0f || (nextAction is BaseAction { Info: { IsAbility: not false } } baseAction && !baseAction.Setting.IsMudra && DataCenter.DefaultGCDRemain <= 0.5f && DataCenter.DefaultGCDRemain > 0f))
		{
			return;
		}
		IPlayerCharacter val = Player.Object;
		if (val != null && !DataCenter.IsPvP && NoCastingStatusHelper.PlayerHasNoCastingStatus(out var minRemainingTime))
		{
			float num = ((IBattleChara)val).TotalCastTime - ((IBattleChara)val).CurrentCastTime;
			if (minRemainingTime > num && minRemainingTime < 3f)
			{
				return;
			}
		}
		if (DataCenter.BMRSpecialModeType == SpecialMode.Pyretic)
		{
			PluginLog.Verbose("Player has Pyretic special mode active, skipping action use to avoid potential issues.");
		}
		else if (StatusHelper.PlayerHasStatus(false, StatusID.MotionTracker))
		{
			PluginLog.Verbose("Player has Motion Tracker status, skipping action use to avoid potential issues.");
		}
		else
		{
			if (StatusHelper.PlayerHasStatus(false, StatusID.Transcendent) || StatusHelper.PlayerHasStatus(false, StatusID.WaningNocturne))
			{
				return;
			}
			SwitchTargetForAction(nextAction);
			CurrentAction = nextAction as IBaseAction;
			if (nextAction.Use())
			{
				_lastActionID = nextAction.AdjustedID;
				_lastUsedTime = DateTime.Now;
				try
				{
					if (DataCenter.CurrentInterceptedAction != null && DataCenter.CurrentInterceptedAction.AdjustedID == nextAction.AdjustedID)
					{
						DataCenter.CurrentInterceptedAction = null;
						DoSpecialCommandType(SpecialCommandType.EndSpecial, sayout: false);
					}
				}
				catch (Exception value)
				{
					PluginLog.Warning($"Failed to clear CurrentInterceptedAction after execution: {value}");
				}
				if (!(nextAction is BaseAction baseAction2))
				{
					return;
				}
				if ((bool)Service.Config.KeyboardNoise)
				{
					PulseSimulation(nextAction.AdjustedID);
					if ((bool)Service.Config.EnableClickingCount)
					{
						OtherConfiguration.RotationSolverRecord.ClickingCount++;
					}
				}
				if (baseAction2.Setting.EndSpecial)
				{
					ResetSpecial();
				}
			}
			else if ((bool)Service.Config.InDebug)
			{
				PluginLog.Verbose($"Failed to use the action {nextAction} ({nextAction.AdjustedID})");
			}
		}
	}

	private static void PulseSimulation(uint id)
	{
		if (started)
		{
			return;
		}
		started = true;
		try
		{
			int remainingPulses = random.Next(Service.Config.KeyboardNoisePresses.X, Service.Config.KeyboardNoisePresses.Y);
			PulseAction(id, remainingPulses);
		}
		catch (Exception ex)
		{
			PluginLog.Warning("Pulse Failed!: " + ex.Message);
			BasicWarningHelper.AddSystemWarning("Action bar failed to pulse because: " + ex.Message);
		}
		finally
		{
			started = false;
		}
	}

	private static void PulseAction(uint id, int remainingPulses)
	{
		if (remainingPulses <= 0)
		{
			started = false;
			return;
		}
		MiscUpdater.PulseActionBar(id);
		double value = (double)Service.Config.ClickingDelay.X + random.NextDouble() * (double)(Service.Config.ClickingDelay.Y - Service.Config.ClickingDelay.X);
		Svc.Framework.RunOnTick((Action)(() =>
		{
			PulseAction(id, remainingPulses - 1);
		}), TimeSpan.FromSeconds(value), 0, default(CancellationToken));
	}

	internal static void ResetSpecial()
	{
		DoSpecialCommandType(SpecialCommandType.EndSpecial, sayout: false);
	}

	internal static void CancelState()
	{
		DataCenter.ResetAllRecords();
		if (DataCenter.State)
		{
			DoStateCommandType(StateCommandType.Off);
		}
	}

	internal static void SetTargetWithDelay(IBattleChara? candidate)
	{
		if (candidate == null)
		{
			return;
		}
		float x = Service.Config.TargetDelay.X;
		float y = Service.Config.TargetDelay.Y;
		double num = Math.Max(0.0, (double)x + random.NextDouble() * (double)Math.Max(0f, y - x));
		if (num <= 0.0)
		{
			Svc.Targets.Target = (IGameObject)(object)candidate;
			return;
		}
		IGameObject target = Svc.Targets.Target;
		ulong initialTargetId = ((target != null) ? target.GameObjectId : 0);
		ulong candidateId = ((IGameObject)candidate).GameObjectId;
		Svc.Framework.RunOnTick((Action)(() =>
		{
			try
			{
				IGameObject target2 = Svc.Targets.Target;
				if (((target2 != null) ? target2.GameObjectId : 0) == initialTargetId)
				{
					IBattleChara val = null;
					foreach (IGameObject item in (IEnumerable<IGameObject>)Svc.Objects)
					{
						if (item != null && item.GameObjectId == candidateId)
						{
							val = (IBattleChara)(object)((item is IBattleChara) ? item : null);
							break;
						}
					}
					if (val != null && ((IGameObject)val).IsTargetable)
					{
						Svc.Targets.Target = (IGameObject)(object)val;
					}
				}
			}
			catch
			{
			}
		}), TimeSpan.FromSeconds(num), 0, default(CancellationToken));
	}

	public static void UpdateTargetFromNextAction()
	{
		if (Player.Object != null)
		{
			SwitchTargetForAction(ActionUpdater.NextAction);
		}
	}

	private static void SwitchTargetForAction(IAction? action)
	{
		//IL_00b7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bd: Invalid comparison between Unknown and I4
		if (!(action is BaseAction { Target: var target }))
		{
			return;
		}
		IBattleChara target2 = target.Target;
		if (target2 == null)
		{
			return;
		}
		ulong gameObjectId = ((IGameObject)target2).GameObjectId;
		IPlayerCharacter? val = Player.Object;
		if (gameObjectId == ((val != null) ? new ulong?(((IGameObject)val).GameObjectId) : ((ulong?)null)) || (!Service.Config.SwitchTargetFriendly2 && !((IGameObject)(object)target2).IsEnemy()))
		{
			return;
		}
		DataCenter.HostileTarget = target2;
		if (DataCenter.IsManual)
		{
			return;
		}
		if (!Service.Config.SwitchTargetFriendly2)
		{
			IGameObject target3 = Svc.Targets.Target;
			if (target3 != null && !target3.IsEnemy())
			{
				IGameObject target4 = Svc.Targets.Target;
				if (target4 == null || (int)target4.GetObjectKind() != 4)
				{
					return;
				}
			}
		}
		Svc.Targets.Target = (IGameObject)(object)target2;
	}

	internal static void UpdateRotationState()
	{
		try
		{
			if (Player.Object == null)
			{
				return;
			}
			if (ActionUpdater.AutoCancelTime != DateTime.MinValue && (!DataCenter.State || DataCenter.InCombat))
			{
				ActionUpdater.AutoCancelTime = DateTime.MinValue;
			}
			Job job = Player.Job;
			bool flag = job != _previousJob;
			_previousJob = job;
			if (Svc.Condition[(ConditionFlag)53] || ((bool)Service.Config.AutoOffWhenDead && DataCenter.Territory != null && !DataCenter.Territory.IsPvP && ((ICharacter)Player.Object).CurrentHp == 0) || ((bool)Service.Config.AutoOffWhenDeadPvP && DataCenter.Territory != null && DataCenter.Territory.IsPvP && ((ICharacter)Player.Object).CurrentHp == 0) || ((bool)Service.Config.AutoOffPvPMatchEnd && Svc.Condition[(ConditionFlag)62]) || ((bool)Service.Config.AutoOffCutScene && !DataCenter.IsAutoDuty && Svc.Condition[(ConditionFlag)35]) || ((bool)Service.Config.AutoOffSwitchClass & flag) || ((bool)Service.Config.AutoOffBetweenArea && !DataCenter.IsAutoDuty && (Svc.Condition[(ConditionFlag)45] || Svc.Condition[(ConditionFlag)51])) || ((bool)Service.Config.CancelStateOnCombatBeforeCountdown && Service.CountDownTime > 0.2f && DataCenter.InCombat) || (ActionUpdater.AutoCancelTime != DateTime.MinValue && DateTime.Now > ActionUpdater.AutoCancelTime))
			{
				if (DataCenter.State)
				{
					CancelState();
				}
				ActionUpdater.AutoCancelTime = DateTime.MinValue;
				return;
			}
			if ((bool)Service.Config.AutoOnPvPMatchStart && Svc.Condition[(ConditionFlag)45] && Svc.Condition[(ConditionFlag)34] && !DataCenter.State)
			{
				TerritoryInfo? territory = DataCenter.Territory;
				if (territory != null && territory.IsPvP)
				{
					DoStateCommandType(StateCommandType.Auto);
					return;
				}
			}
			if ((bool)Service.Config.AutoOnYes && !DataCenter.State)
			{
				HashSet<ulong> hashSet = null;
				if ((bool)Service.Config.StartOnPartyIsInCombat2 && DataCenter.PartyMembers.Count > 1)
				{
					if (hashSet == null)
					{
						hashSet = CollectHostileTargetObjectIds();
					}
					if (AnyInCombatOrTargeted(DataCenter.PartyMembers, hashSet))
					{
						DoStateCommandType(StateCommandType.Auto);
						return;
					}
				}
				bool flag2 = DataCenter.IsInBozjanFieldOp || DataCenter.IsInBozjanFieldOpCE || DataCenter.IsInOccultCrescentOp;
				if ((bool)Service.Config.StartOnAllianceIsInCombat2 && DataCenter.AllianceMembers.Count > 1 && !flag2)
				{
					if (hashSet == null)
					{
						hashSet = CollectHostileTargetObjectIds();
					}
					if (AnyInCombatOrTargeted(DataCenter.AllianceMembers, hashSet))
					{
						DoStateCommandType(StateCommandType.Auto);
						return;
					}
				}
				if ((bool)Service.Config.StartOnFieldOpInCombat2 & flag2)
				{
					if (hashSet == null)
					{
						hashSet = CollectHostileTargetObjectIds();
					}
					_hostileIds.Clear();
					foreach (IBattleChara allHostileTarget in DataCenter.AllHostileTargets)
					{
						_hostileIds.Add(((IGameObject)allHostileTarget).GameObjectId);
					}
					List<IBattleChara> targetsByRange = TargetHelper.GetTargetsByRange(30f);
					for (int i = 0; i < targetsByRange.Count; i++)
					{
						IBattleChara val = targetsByRange[i];
						if (val != null && (!_hostileIds.Contains(((IGameObject)val).GameObjectId) || val.IsDummy()) && (val.InCombat() || hashSet.Contains(((IGameObject)val).GameObjectId)))
						{
							DoStateCommandType(StateCommandType.Auto);
							return;
						}
					}
				}
				if ((bool)Service.Config.StartOnAttackedBySomeone2)
				{
					IBattleChara val2 = null;
					ulong gameObjectId = ((IGameObject)Player.Object).GameObjectId;
					for (int j = 0; j < DataCenter.AllHostileTargets.Count; j++)
					{
						IBattleChara val3 = DataCenter.AllHostileTargets[j];
						if (val3 != null && ((IGameObject)val3).IsValid() && ((IGameObject)val3).Address != IntPtr.Zero && ((IGameObject)val3).TargetObjectId == gameObjectId)
						{
							val2 = val3;
							break;
						}
					}
					if (val2 != null && !val2.IsDummy())
					{
						DoStateCommandType(StateCommandType.Manual);
					}
				}
			}
			if (!Service.Config.StartOnCountdown || DataCenter.IsInDutyReplay())
			{
				return;
			}
			if (Service.CountDownTime > 0f)
			{
				_lastCountdownTime = Service.CountDownTime;
				if (!DataCenter.State)
				{
					DoStateCommandType((!Service.Config.CountdownStartsManualMode) ? StateCommandType.Auto : StateCommandType.Manual);
				}
			}
			else if (Service.CountDownTime == 0f && _lastCountdownTime > 0.2f)
			{
				_lastCountdownTime = 0f;
				CancelState();
			}
		}
		catch (Exception ex)
		{
			PluginLog.Error("Exception in UpdateRotationState: " + ex.Message);
		}
	}

	private static HashSet<ulong> CollectHostileTargetObjectIds()
	{
		_targetedIds.Clear();
		foreach (IBattleChara allHostileTarget in DataCenter.AllHostileTargets)
		{
			if (allHostileTarget != null && ((IGameObject)allHostileTarget).IsValid() && ((IGameObject)allHostileTarget).Address != IntPtr.Zero && ((IGameObject)allHostileTarget).TargetObjectId != 0L)
			{
				_targetedIds.Add(((IGameObject)allHostileTarget).TargetObjectId);
			}
		}
		return _targetedIds;
	}

	private static bool AnyInCombatOrTargeted(List<IBattleChara> members, HashSet<ulong> targetedIds)
	{
		foreach (IBattleChara member in members)
		{
			if (member != null && (member.InCombat() || targetedIds.Contains(((IGameObject)member).GameObjectId)))
			{
				return true;
			}
		}
		return false;
	}

	internal static void Enable()
	{
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_006a: Expected Obj, but got Unknown
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Expected Obj, but got Unknown
		//IL_0090: Unknown result type (might be due to invalid IL or missing references)
		//IL_0095: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Expected Obj, but got Unknown
		//IL_0085: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0090: Expected Obj, but got Unknown
		//IL_00d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f8: Expected Obj, but got Unknown
		//IL_00cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d7: Expected Obj, but got Unknown
		//IL_011e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0123: Unknown result type (might be due to invalid IL or missing references)
		//IL_0133: Unknown result type (might be due to invalid IL or missing references)
		//IL_013f: Expected Obj, but got Unknown
		//IL_0113: Unknown result type (might be due to invalid IL or missing references)
		//IL_0118: Unknown result type (might be due to invalid IL or missing references)
		//IL_011e: Expected Obj, but got Unknown
		DataCenter.OnSpecialTypeChanged = (SpecialCommandType specialType) =>
		{
			//IL_000c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0011: Unknown result type (might be due to invalid IL or missing references)
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			IPlayerCharacter? val9 = Player.Object;
			JobRole role = ((val9 != null) ? ((ICharacter)val9).ClassJob.Value.GetJobRole() : JobRole.None);
			_specialString = specialType.ToSpecialString(role);
		};
		ICommandManager commands = Svc.Commands;
		HandlerDelegate val = <>O.<0>__OnCommand;
		if (val == null)
		{
			HandlerDelegate val2 = OnCommand;
			<>O.<0>__OnCommand = val2;
			val = val2;
		}
		commands.AddHandler("/rotation", new CommandInfo(val)
		{
			HelpMessage = UiString.Commands_Rotation.GetDescription(),
			ShowInHelp = true
		});
		ICommandManager commands2 = Svc.Commands;
		HandlerDelegate val3 = <>O.<0>__OnCommand;
		if (val3 == null)
		{
			HandlerDelegate val4 = OnCommand;
			<>O.<0>__OnCommand = val4;
			val3 = val4;
		}
		commands2.AddHandler("/rsr", new CommandInfo(val3)
		{
			HelpMessage = UiString.Commands_Rotation.GetDescription(),
			ShowInHelp = true
		});
		ICommandManager commands3 = Svc.Commands;
		HandlerDelegate val5 = <>O.<0>__OnCommand;
		if (val5 == null)
		{
			HandlerDelegate val6 = OnCommand;
			<>O.<0>__OnCommand = val6;
			val5 = val6;
		}
		commands3.AddHandler("/rotation Auto", new CommandInfo(val5)
		{
			HelpMessage = UiString.Commands_Start.GetDescription(),
			ShowInHelp = true
		});
		ICommandManager commands4 = Svc.Commands;
		HandlerDelegate val7 = <>O.<0>__OnCommand;
		if (val7 == null)
		{
			HandlerDelegate val8 = OnCommand;
			<>O.<0>__OnCommand = val8;
			val7 = val8;
		}
		commands4.AddHandler("/rotation Off", new CommandInfo(val7)
		{
			HelpMessage = UiString.Commands_Off.GetDescription(),
			ShowInHelp = true
		});
	}

	internal static void Disable()
	{
		Svc.Commands.RemoveHandler("/rotation");
		Svc.Commands.RemoveHandler("/rsr");
		Svc.Commands.RemoveHandler("/rotation Auto");
		Svc.Commands.RemoveHandler("/rotation Off");
	}

	private static void OnCommand(string command, string arguments)
	{
		DoOneCommand(arguments ?? string.Empty);
	}

	private static void DoOneCommand(string command)
	{
		command = (command ?? string.Empty).Trim();
		if (command.Length == 0)
		{
			RotationSolverPlugin.OpenConfigWindow();
			return;
		}
		if (string.Equals(command, "cancel", StringComparison.OrdinalIgnoreCase))
		{
			command = "off";
		}
		SpecialCommandType type2;
		OtherCommandType type3;
		if (TryGetOneEnum<StateCommandType>(command, out var type))
		{
			string[] array = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			int result = -1;
			if (array.Length > 1)
			{
				string text = array[1];
				if (Enum.TryParse(typeof(TargetingType), text, ignoreCase: true, out object result2))
				{
					TargetingType targetingType = (TargetingType)result2;
					int num = Service.Config.TargetingTypes.IndexOf(targetingType);
					if (num < 0)
					{
						Svc.Chat.PrintError($"{targetingType} is not in TargetingTypes list.", (string)null, (ushort?)null);
						return;
					}
					Service.Config.TargetingIndex = num;
					if ((bool)Service.Config.ShowToggledSettingInChat)
					{
						Svc.Chat.Print($"Set current TargetingType to {targetingType}.", (string)null, (ushort?)null);
					}
					result = num;
				}
				else if (!int.TryParse(text, out result))
				{
					result = -1;
				}
			}
			DoStateCommandType(type, result);
		}
		else if (TryGetOneEnum<SpecialCommandType>(command, out type2))
		{
			DoSpecialCommandType(type2);
		}
		else if (TryGetOneEnum<OtherCommandType>(command, out type3))
		{
			string str = command.Substring(type3.ToString().Length).Trim();
			DoOtherCommand(type3, str);
		}
		else
		{
			RotationSolverPlugin.OpenConfigWindow();
		}
	}

	private static bool TryGetOneEnum<T>(string command, out T type) where T : struct, Enum
	{
		type = default;
		if (string.IsNullOrWhiteSpace(command))
		{
			return false;
		}
		int num = command.IndexOf(' ');
		return Enum.TryParse<T>((num >= 0) ? command.Substring(0, num) : command, ignoreCase: true, out type);
	}

	internal static string GetCommandStr(this Enum command, string extraCommand = "")
	{
		string text = $"{"/rotation"} {command}";
		if (!string.IsNullOrEmpty(extraCommand))
		{
			text = text + " " + extraCommand;
		}
		return text;
	}

	public static void DoOtherCommand(OtherCommandType otherType, string str)
	{
		switch (otherType)
		{
		case OtherCommandType.Cycle:
			ExecuteCycleCommand();
			break;
		case OtherCommandType.Rotations:
			ExecuteRotationCommand(str);
			break;
		case OtherCommandType.DutyRotations:
			ExecuteDutyRotationCommand(str);
			break;
		case OtherCommandType.DoActions:
			DoActionCommand(str);
			break;
		case OtherCommandType.ToggleActions:
			ToggleActionCommand(str);
			break;
		case OtherCommandType.Settings:
			DoSettingCommand(str);
			break;
		case OtherCommandType.NextAction:
			DoAction();
			break;
		}
	}

	private static void ExecuteCycleCommand()
	{
		if (Service.Config.CycleType == CycleType.CycleNormal)
		{
			CycleStateWithOneTargetTypes();
		}
		else if (Service.Config.CycleType == CycleType.CycleAllAuto)
		{
			CycleStateWithAllTargetTypes();
		}
		else if (Service.Config.CycleType == CycleType.CycleAuto)
		{
			CycleStateAuto();
		}
		else if (Service.Config.CycleType == CycleType.CycleManual)
		{
			CycleStateManual();
		}
		else if (Service.Config.CycleType == CycleType.CycleManualAuto)
		{
			CycleStateManualAuto();
		}
	}

	private static void ExecuteRotationCommand(string str)
	{
		ICustomRotation currentRotation = DataCenter.CurrentRotation;
		if (currentRotation != null)
		{
			DoRotationCommand(currentRotation, str);
		}
	}

	private static void ExecuteDutyRotationCommand(string str)
	{
		DutyRotation currentDutyRotation = DataCenter.CurrentDutyRotation;
		if (currentDutyRotation != null)
		{
			DoDutyRotationCommand(currentDutyRotation, str);
		}
	}

	private static void DoSettingCommand(string str)
	{
		string[] array = str.Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
		string text = array[0];
		string command = ((array.Length > 1) ? array[1] : null);
		if (string.IsNullOrEmpty(text))
		{
			Svc.Chat.PrintError("Invalid setting command format.", (string)null, (ushort?)null);
		}
		else if (text.Equals("TargetingTypes", StringComparison.OrdinalIgnoreCase))
		{
			HandleTargetingTypesCommand(command);
		}
		else
		{
			UpdateSetting(text, command);
		}
	}

	private static void UpdateSetting(string settingName, string? command)
	{
		PropertyInfo[] array = typeof(Configs).GetRuntimeProperties().ToArray();
		foreach (PropertyInfo propertyInfo in array)
		{
			MethodInfo getMethod = propertyInfo.GetMethod;
			if (getMethod == null || !getMethod.IsPublic || !settingName.Equals(propertyInfo.Name, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (!TryConvertValue((propertyInfo.PropertyType == typeof(ConditionBoolean)) ? typeof(bool) : propertyInfo.PropertyType, command, out object convertedValue))
			{
				if (!(propertyInfo.GetValue(Service.Config) is ConditionBoolean conditionBoolean))
				{
					Svc.Chat.PrintError("Failed to parse the value.", (string)null, (ushort?)null);
					return;
				}
				conditionBoolean.Value = !conditionBoolean.Value;
				convertedValue = conditionBoolean.Value;
			}
			if (propertyInfo.PropertyType == typeof(ConditionBoolean))
			{
				if (!(convertedValue is bool value))
				{
					Svc.Chat.PrintError("Failed to parse the value as boolean.", (string)null, (ushort?)null);
					return;
				}
				ConditionBoolean conditionBoolean2 = (ConditionBoolean)propertyInfo.GetValue(Service.Config);
				conditionBoolean2.Value = value;
				convertedValue = conditionBoolean2;
			}
			propertyInfo.SetValue(Service.Config, convertedValue);
			command = convertedValue?.ToString();
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Changed setting " + propertyInfo.Name + " to " + command, (string)null, (ushort?)null);
			}
			return;
		}
		Svc.Chat.PrintError("Failed to find the config in this rotation, please check it.", (string)null, (ushort?)null);
	}

	private static bool TryConvertValue(Type type, string? command, out object? convertedValue)
	{
		convertedValue = null;
		if (type.IsEnum)
		{
			return Enum.TryParse(type, command, ignoreCase: true, out convertedValue);
		}
		try
		{
			convertedValue = Convert.ChangeType(command, type);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void HandleTargetingTypesCommand(string? command)
	{
		if (string.IsNullOrEmpty(command))
		{
			Svc.Chat.PrintError("Invalid command for TargetingTypes.", (string)null, (ushort?)null);
			return;
		}
		string[] array = command.Split(' ', 2);
		if (array.Length < 1)
		{
			Svc.Chat.PrintError("Invalid command format for TargetingTypes.", (string)null, (ushort?)null);
			return;
		}
		string obj = array[0];
		string value = ((array.Length > 1) ? array[1] : null);
		switch (obj.ToLower())
		{
		case "add":
			AddTargetingType(value);
			break;
		case "remove":
			RemoveTargetingType(value);
			break;
		case "removeall":
			Service.Config.TargetingTypes.Clear();
			if (DataCenter.IsActivated())
			{
				Svc.Chat.Print("Removed all TargetingTypes and reset to default list.", (string)null, (ushort?)null);
			}
			else
			{
				Svc.Chat.Print("Removed all TargetingTypes.", (string)null, (ushort?)null);
			}
			break;
		default:
			Svc.Chat.PrintError("Invalid action for TargetingTypes.", (string)null, (ushort?)null);
			break;
		}
		Service.Config.Save();
	}

	private static void AddTargetingType(string? value)
	{
		if (string.IsNullOrEmpty(value) || !Enum.TryParse(typeof(TargetingType), value, ignoreCase: true, out object result))
		{
			Svc.Chat.PrintError("Invalid TargetingType value.", (string)null, (ushort?)null);
			return;
		}
		TargetingType targetingType = (TargetingType)result;
		if (!Service.Config.TargetingTypes.Contains(targetingType))
		{
			Service.Config.TargetingTypes.Add(targetingType);
			Svc.Chat.Print($"Added {targetingType} to TargetingTypes.", (string)null, (ushort?)null);
		}
		else
		{
			Svc.Chat.Print($"{targetingType} is already in TargetingTypes.", (string)null, (ushort?)null);
		}
	}

	private static void RemoveTargetingType(string? value)
	{
		if (string.IsNullOrEmpty(value) || !Enum.TryParse(typeof(TargetingType), value, ignoreCase: true, out object result))
		{
			Svc.Chat.PrintError("Invalid TargetingType value.", (string)null, (ushort?)null);
			return;
		}
		TargetingType targetingType = (TargetingType)result;
		if (Service.Config.TargetingTypes.Contains(targetingType))
		{
			Service.Config.TargetingTypes.Remove(targetingType);
			Svc.Chat.Print($"Removed {targetingType} from TargetingTypes.", (string)null, (ushort?)null);
		}
		else
		{
			Svc.Chat.Print($"{targetingType} is not in TargetingTypes.", (string)null, (ushort?)null);
		}
	}

	private static IAction[] GetCommandableActions()
	{
		IAction[] array = RotationUpdater.CurrentRotationActions ?? Array.Empty<IAction>();
		IAction[] array2 = DataCenter.CurrentDutyRotation?.AllActions ?? Array.Empty<IAction>();
		List<IAction> allActions = new List<IAction>(array.Length + array2.Length);
		HashSet<IAction> seen = new HashSet<IAction>();
		AddActions(array);
		AddActions(array2);
		return allActions.ToArray();
		void AddActions(IAction[] actions)
		{
			foreach (IAction action in actions)
			{
				if ((!(action is IBaseAction { Info: var info }) || info.IsPvP == DataCenter.IsPvP) && seen.Add(action))
				{
					allActions.Add(action);
				}
			}
		}
	}

	private static void ToggleActionCommand(string str)
	{
		string text = str.Trim();
		IAction[] commandableActions = GetCommandableActions();
		int num = commandableActions.Length;
		IAction[] array = new IAction[num];
		Array.Copy(commandableActions, array, num);
		for (int i = 0; i < num - 1; i++)
		{
			for (int j = 0; j < num - i - 1; j++)
			{
				if (array[j].Name.Length < array[j + 1].Name.Length)
				{
					IAction[] array2 = array;
					int num2 = j + 1;
					int num3 = j;
					IAction action = array[j];
					IAction action2 = array[j + 1];
					array2[num2] = action;
					array[num3] = action2;
				}
			}
		}
		for (int k = 0; k < num; k++)
		{
			IAction action3 = array[k];
			if (text.Equals(action3.Name, StringComparison.OrdinalIgnoreCase))
			{
				action3.IsEnabled = !action3.IsEnabled;
				if ((bool)Service.Config.ShowToggledSettingInChat)
				{
					Svc.Chat.Print($"Toggled {action3.Name} : {action3.IsEnabled}", (string)null, (ushort?)null);
				}
				break;
			}
			if (text.StartsWith(action3.Name + " ", StringComparison.OrdinalIgnoreCase))
			{
				string value = text.Substring(action3.Name.Length).Trim();
				action3.IsEnabled = (bool.TryParse(value, out var result) ? result : (!action3.IsEnabled));
				if ((bool)Service.Config.ShowToggledSettingInChat)
				{
					Svc.Chat.Print($"Toggled {action3.Name} : {action3.IsEnabled}", (string)null, (ushort?)null);
				}
				break;
			}
		}
	}

	public static void DoActionCommand(string str)
	{
		//IL_00e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f9: Expected Obj, but got Unknown
		int num = str.LastIndexOf('-');
		if (num == -1 || num == str.Length - 1)
		{
			Svc.Chat.PrintError(UiString.CommandsInsertActionFailure.GetDescription(), (string)null, (ushort?)null);
			return;
		}
		string text = str.Substring(0, num).Trim();
		if (double.TryParse(str.Substring(num + 1).Trim(), out var result))
		{
			IAction[] commandableActions = GetCommandableActions();
			foreach (IAction action in commandableActions)
			{
				if (text.Equals(action.Name, StringComparison.OrdinalIgnoreCase))
				{
					DataCenter.AddCommandAction(action, result);
					if ((bool)Service.Config.ShowToastsAboutDoAction)
					{
						Svc.Toasts.ShowQuest($"Inserted action {action.Name} with time {result}", new QuestToastOptions
						{
							IconId = action.IconID
						});
					}
					return;
				}
			}
		}
		Svc.Chat.PrintError(UiString.CommandsInsertActionFailure.GetDescription(), (string)null, (ushort?)null);
	}

	private static void DoRotationCommand(ICustomRotation customCombo, string str)
	{
		IRotationConfigSet configs = customCombo.Configs;
		foreach (IRotationConfig item in configs)
		{
			if (item.DoCommand(configs, str))
			{
				if ((bool)Service.Config.ShowToggledSettingInChat)
				{
					Svc.Chat.Print("Changed setting " + item.DisplayName + " to " + item.Value, (string)null, (ushort?)null);
				}
				break;
			}
		}
	}

	private static void DoDutyRotationCommand(DutyRotation dutyRotation, string str)
	{
		IRotationConfigSet configs = dutyRotation.Configs;
		foreach (IRotationConfig item in configs)
		{
			if (item.DoCommand(configs, str))
			{
				if ((bool)Service.Config.ShowToggledSettingInChat)
				{
					Svc.Chat.Print("Changed setting " + item.DisplayName + " to " + item.Value, (string)null, (ushort?)null);
				}
				break;
			}
		}
	}

	private static void UpdateToast()
	{
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Expected Obj, but got Unknown
		if ((bool)Service.Config.ShowInfoOnToast)
		{
			string text = " " + EntryString;
			if (!(text == _lastToastMessage))
			{
				Svc.Toasts.ShowQuest(text, new QuestToastOptions
				{
					IconId = 101u
				});
				_lastToastMessage = text;
			}
		}
	}

	public static void DoStateCommandType(StateCommandType stateType, int index = -1)
	{
		DoOneCommandType((StateCommandType type, JobRole role) => type.ToStateString(role), (JobRole role) =>
		{
			//IL_00b5: Unknown result type (might be due to invalid IL or missing references)
			if (!DataCenter.State && DataCenter.IsPvP && !DataCenter.IsPvPStateEnabled && (bool)Service.Config.PvpStateControl)
			{
				stateType = AdjustStateType(StateCommandType.PvP, ref index);
			}
			if (DataCenter.State && DataCenter.IsPvP && DataCenter.IsPvPStateEnabled && (bool)Service.Config.PvpStateControl)
			{
				stateType = AdjustStateType(StateCommandType.Off, ref index);
			}
			if (DataCenter.State)
			{
				stateType = AdjustStateType(stateType, ref index);
			}
			UpdateState(stateType, role);
			if (!DataCenter.AutoFaceTargetOnActionSetting() && DataCenter.MoveModeSetting() == 1)
			{
				Svc.GameConfig.UiControl.Set(((object)(UiControlOption)24/*cast due to constrained. prefix*/).ToString(), 1u);
			}
			return stateType;
		});
	}

	public static void DoAutodutyStateCommandType(StateCommandType stateType, TargetingType targetingType)
	{
		DoOneCommandType((StateCommandType type, JobRole role) => type.ToStateString(role), (JobRole role) =>
		{
			AutodutyUpdateState(stateType, role, targetingType);
			return stateType;
		});
	}

	private static StateCommandType AdjustStateType(StateCommandType stateType, ref int index)
	{
		if (DataCenter.IsInDutyReplay())
		{
			return StateCommandType.Off;
		}
		if (!DataCenter.State && DataCenter.IsPvP && !DataCenter.IsPvPStateEnabled && (bool)Service.Config.PvpStateControl)
		{
			return StateCommandType.PvP;
		}
		if (DataCenter.State && DataCenter.IsPvP && DataCenter.IsPvPStateEnabled && (bool)Service.Config.PvpStateControl)
		{
			return StateCommandType.Off;
		}
		if (DataCenter.IsManual && stateType == StateCommandType.Manual && (bool)Service.Config.ToggleManual)
		{
			return StateCommandType.Off;
		}
		if (stateType == StateCommandType.Auto)
		{
			if ((bool)Service.Config.ToggleAuto)
			{
				return StateCommandType.Off;
			}
			if (index == -1)
			{
				DataCenter.TargetingTypeOverride = null;
			}
			UpdateTargetingIndex(ref index);
		}
		return stateType;
	}

	public static void CycleStateManualAuto()
	{
		if (!DataCenter.State && DataCenter.IsPvP && (bool)Service.Config.PvpStateControl)
		{
			DoStateCommandType(StateCommandType.PvP);
		}
		else if (!DataCenter.State && (!DataCenter.IsPvP || (DataCenter.IsPvP && !Service.Config.PvpStateControl)))
		{
			DoStateCommandType(StateCommandType.Manual);
		}
		else if (DataCenter.IsManual)
		{
			DoStateCommandType(StateCommandType.Auto);
		}
		else
		{
			DoStateCommandType(StateCommandType.Manual);
		}
	}

	public static void CycleStateAuto()
	{
		if (!DataCenter.State && DataCenter.IsPvP && (bool)Service.Config.PvpStateControl)
		{
			DoStateCommandType(StateCommandType.PvP);
		}
		else if (!DataCenter.State && (!DataCenter.IsPvP || (DataCenter.IsPvP && !Service.Config.PvpStateControl)))
		{
			DoStateCommandType(StateCommandType.Auto);
		}
		else if (DataCenter.State && !DataCenter.IsManual)
		{
			DoStateCommandType(StateCommandType.Off);
		}
		else
		{
			DoStateCommandType(StateCommandType.Auto);
		}
	}

	public static void CycleStateManual()
	{
		if (!DataCenter.State && DataCenter.IsPvP && (bool)Service.Config.PvpStateControl)
		{
			DoStateCommandType(StateCommandType.PvP);
		}
		else if (!DataCenter.State && (!DataCenter.IsPvP || (DataCenter.IsPvP && !Service.Config.PvpStateControl)))
		{
			DoStateCommandType(StateCommandType.Manual);
		}
		else if (DataCenter.IsManual)
		{
			DoStateCommandType(StateCommandType.Off);
		}
		else
		{
			DoStateCommandType(StateCommandType.Manual);
		}
	}

	public static void CycleStateWithAllTargetTypes()
	{
		if (!DataCenter.State && DataCenter.IsPvP && (bool)Service.Config.PvpStateControl)
		{
			DoStateCommandType(StateCommandType.PvP);
		}
		else if (!DataCenter.State && (!DataCenter.IsPvP || (DataCenter.IsPvP && !Service.Config.PvpStateControl)))
		{
			if (Service.Config.TargetingTypes.Count > 0)
			{
				Service.Config.TargetingIndex = 0;
				DoStateCommandType(StateCommandType.Auto, 0);
			}
			else
			{
				DoStateCommandType(StateCommandType.Manual);
			}
		}
		else if (DataCenter.State && !DataCenter.IsManual)
		{
			int num = Service.Config.TargetingIndex + 1;
			if (num >= Service.Config.TargetingTypes.Count)
			{
				DoStateCommandType(StateCommandType.Manual);
				return;
			}
			Service.Config.TargetingIndex = num;
			DoStateCommandType(StateCommandType.Auto, num);
		}
		else if (DataCenter.State && DataCenter.IsManual)
		{
			DoStateCommandType(StateCommandType.Off);
		}
	}

	public static void CycleStateWithOneTargetTypes()
	{
		if (!DataCenter.State && DataCenter.IsPvP && (bool)Service.Config.PvpStateControl)
		{
			DoStateCommandType(StateCommandType.PvP);
		}
		else if (!DataCenter.State && (!DataCenter.IsPvP || (DataCenter.IsPvP && !Service.Config.PvpStateControl)))
		{
			if (Service.Config.TargetingTypes.Count > 0)
			{
				int num = Service.Config.TargetingTypes.Count - 1;
				Service.Config.TargetingIndex = num;
				DoStateCommandType(StateCommandType.Auto, num);
			}
			else
			{
				DoStateCommandType(StateCommandType.Manual);
			}
		}
		else if (DataCenter.State && !DataCenter.IsManual)
		{
			DoStateCommandType(StateCommandType.Manual);
		}
		else if (DataCenter.State && DataCenter.IsManual)
		{
			DoStateCommandType(StateCommandType.Off);
		}
	}

	private static void UpdateTargetingIndex(ref int index)
	{
		int count = Service.Config.TargetingTypes.Count;
		if (count == 0)
		{
			index = 0;
			Service.Config.TargetingIndex = 0;
			return;
		}
		if (index == -1)
		{
			index = Service.Config.TargetingIndex + 1;
		}
		index %= count;
		Service.Config.TargetingIndex = index;
	}

	public static void UpdateState(StateCommandType stateType, JobRole role)
	{
		if (DataCenter.PvPAutomationBlocked && stateType != StateCommandType.Off)
		{
			Svc.Chat.PrintError("Rotation Solver Reborn: Autorotation is blocked in PvP while 'Auto PVP Series Grind' is enabled. It is an AI generated plugin and has been breaking RSR installations.", (string)null, (ushort?)null);
			stateType = StateCommandType.Off;
		}
		switch (stateType)
		{
		case StateCommandType.Off:
			DataCenter.State = false;
			DataCenter.IsManual = false;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = false;
			DataCenter.ResetAllRecords();
			Wrath_IPCSubscriber.Release();
			ActionUpdater.NextAction = (ActionUpdater.NextGCDAction = null);
			DataCenter.TargetingTypeOverride = null;
			Service.CanMove = true;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Targeting : Off", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.Auto:
			DataCenter.State = true;
			DataCenter.IsManual = false;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = false;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = null;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print($"Auto Targeting : {DataCenter.TargetingType}", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.TargetOnly:
			DataCenter.State = true;
			DataCenter.IsManual = false;
			DataCenter.IsTargetOnly = true;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = false;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = null;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print($"Auto Targeting Only : {DataCenter.TargetingType}", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.Manual:
			DataCenter.State = true;
			DataCenter.IsManual = true;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = false;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = null;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Targeting : Manual", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.AutoDuty:
			DataCenter.State = true;
			DataCenter.IsManual = false;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = true;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = false;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = null;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Targeting : AutoDuty", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.Henched:
			DataCenter.State = true;
			DataCenter.IsManual = true;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = true;
			DataCenter.IsPvPStateEnabled = false;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = null;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Targeting : Henched", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.PvP:
			DataCenter.State = true;
			DataCenter.IsManual = false;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = true;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = TargetingType.LowHP;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Targeting : PvP", (string)null, (ushort?)null);
			}
			break;
		}
		_stateString = stateType.ToStateString(role);
		UpdateToast();
	}

	public static void AutodutyUpdateState(StateCommandType stateType, JobRole role, TargetingType targetingType)
	{
		if (DataCenter.PvPAutomationBlocked && stateType != StateCommandType.Off)
		{
			Svc.Chat.PrintError("Rotation Solver Reborn: Autorotation is blocked in PvP while 'Auto PVP Series Grind' is enabled. It is an AI generated plugin and has been breaking RSR installations.", (string)null, (ushort?)null);
			stateType = StateCommandType.Off;
		}
		switch (stateType)
		{
		case StateCommandType.Off:
			DataCenter.State = false;
			DataCenter.IsManual = false;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = false;
			DataCenter.ResetAllRecords();
			Wrath_IPCSubscriber.Release();
			ActionUpdater.NextAction = (ActionUpdater.NextGCDAction = null);
			DataCenter.TargetingTypeOverride = null;
			Service.CanMove = true;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Targeting : Off", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.Auto:
			DataCenter.State = true;
			DataCenter.IsManual = false;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = false;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = null;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print($"Auto Targeting : {DataCenter.TargetingType}", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.TargetOnly:
			DataCenter.State = true;
			DataCenter.IsManual = false;
			DataCenter.IsTargetOnly = true;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = false;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = targetingType;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print($"Auto Targeting Only : {DataCenter.TargetingType}", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.Manual:
			DataCenter.State = true;
			DataCenter.IsManual = true;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = false;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = null;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Targeting : Manual", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.AutoDuty:
			DataCenter.State = true;
			DataCenter.IsManual = false;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = true;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = false;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = targetingType;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Targeting : AutoDuty", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.Henched:
			DataCenter.State = true;
			DataCenter.IsManual = true;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = true;
			DataCenter.IsPvPStateEnabled = false;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = null;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Targeting : Henched", (string)null, (ushort?)null);
			}
			break;
		case StateCommandType.PvP:
			DataCenter.State = true;
			DataCenter.IsManual = false;
			DataCenter.IsTargetOnly = false;
			DataCenter.IsAutoDuty = false;
			DataCenter.IsHenched = false;
			DataCenter.IsPvPStateEnabled = true;
			ActionUpdater.AutoCancelTime = DateTime.MinValue;
			DataCenter.TargetingTypeOverride = TargetingType.LowHP;
			if ((bool)Service.Config.ShowToggledSettingInChat)
			{
				Svc.Chat.Print("Targeting : PvP", (string)null, (ushort?)null);
			}
			break;
		}
		_stateString = ((stateType == StateCommandType.AutoDuty) ? $"{stateType.ToStateString(role)} ({targetingType})" : stateType.ToStateString(role));
		UpdateToast();
	}

	public static void DoSpecialCommandType(SpecialCommandType specialType, bool sayout = true)
	{
		DoOneCommandType((SpecialCommandType type, JobRole role) => type.ToSpecialString(role), (JobRole role) =>
		{
			_specialString = specialType.ToSpecialString(role);
			DataCenter.SpecialType = specialType;
			if (sayout)
			{
				UpdateToast();
			}
			return specialType;
		});
	}

	private static void DoOneCommandType<T>(Func<T, JobRole, string> sayout, Func<JobRole, T> doingSomething) where T : struct, Enum
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		IPlayerCharacter? val = Player.Object;
		JobRole jobRole = ((val != null) ? ((ICharacter)val).ClassJob.Value.GetJobRole() : JobRole.None);
		if (jobRole != JobRole.None)
		{
			doingSomething(jobRole);
		}
	}
}
