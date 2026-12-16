using System;
using System.ComponentModel;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using ECommons.Reflection;
using Microsoft.Extensions.Logging;
using Questionable.Model.Common;

namespace Questionable.External;

internal sealed class RotationSolverRebornIpc(IDalamudPluginInterface pluginInterface, Configuration configuration, ILogger<RotationSolverRebornIpc> logger, IFramework framework) : Ipc
{
	public enum StateCommandType : byte
	{
		[Description("Stop the addon. Always remember to turn it off when it is not in use!")]
		Off,
		[Description("Start the addon in Auto mode. When out of combat or when combat starts, switches the target according to the set condition. \r\n Optionally: You can add the target type to the end of the command you want RSR to do. For example: /rotation Auto Big")]
		Auto,
		[Description("Start in Target-Only mode. RSR will auto-select targets per normal logic but will not perform any actions.")]
		TargetOnly,
		[Description("Start the addon in Manual mode. You need to choose the target manually. This will bypass any engage settings that you have set up and will start attacking immediately once something is targeted.")]
		Manual,
		[Description("This mode is managed by the AutoDuty plugin")]
		AutoDuty,
		[Description("This mode is managed by the Henchman plugin, or any other plugin that requires RSR just do rotation and not targetting.")]
		Henched
	}

	public enum OtherCommandType : byte
	{
		[Description("Open the settings.")]
		Settings,
		[Description("Open the rotations.")]
		Rotations,
		[Description("Open the duty rotations.")]
		DutyRotations,
		[Description("Perform the actions.")]
		DoActions,
		[Description("Toggle the actions.")]
		ToggleActions,
		[Description("Do the next action.")]
		NextAction
	}

	public enum TargetHostileType : byte
	{
		[Description("All targets that are in range for any abilities (Tanks/Autoduty)")]
		AllTargetsCanAttack,
		[Description("Previously engaged targets (Non-Tanks)")]
		TargetsHaveTarget,
		[Description("All targets when solo in duty (includes Occult Crescent), or previously engaged.")]
		AllTargetsWhenSoloInDuty,
		[Description("All targets when solo, or previously engaged.")]
		AllTargetsWhenSolo
	}

	public enum TargetingType
	{
		[Description("Big")]
		Big,
		[Description("Small")]
		Small,
		[Description("High HP")]
		HighHP,
		[Description("Low HP")]
		LowHP,
		[Description("High HP%")]
		HighHPPercent,
		[Description("Low HP%")]
		LowHPPercent,
		[Description("High Max HP")]
		HighMaxHP,
		[Description("Low Max HP")]
		LowMaxHP,
		[Description("Nearest")]
		Nearest,
		[Description("Farthest")]
		Farthest
	}

	private readonly ICallGateSubscriber<StateCommandType, object> ChangeOperatingMode = pluginInterface.GetIpcSubscriber<StateCommandType, object>("RotationSolverReborn.ChangeOperatingMode");

	private readonly ICallGateSubscriber<string, object> Test = pluginInterface.GetIpcSubscriber<string, object>("RotationSolverReborn.Test");

	public override string InternalName => "RotationSolverReborn";

	public bool IsEnabled => IsReady("RotationSolver");

	public override Version? GetVersion()
	{
		return IPCUtils.IPCSubscriber.Version(InternalName);
	}

	public override bool IsReady()
	{
		return IpcInvoke.SafeFunc(() =>
		{
			Test.InvokeFunc("Validate RSR is callable from Questionable");
			return GetVersion() != null;
		}, fallback: false);
	}

	public bool RotationAuto()
	{
		if (configuration.General.CombatModule != ECombatModule.RotationSolverReborn)
		{
			return false;
		}
		InvokeChangeOperatingMode(StateCommandType.Henched);
		return true;
	}

	public void RotationStop()
	{
		if (configuration.General.CombatModule == ECombatModule.RotationSolverReborn)
		{
			InvokeChangeOperatingMode(StateCommandType.Off);
		}
	}

	private void InvokeChangeOperatingMode(StateCommandType mode)
	{
		IpcInvoke.TryOnFrameworkThread(framework, () =>
		{
			IpcInvoke.SafeFunc(() =>
			{
				ChangeOperatingMode.InvokeAction(mode);
				return true;
			}, fallback: false);
		}, logger);
	}

	internal void Dispose()
	{
		RotationStop();
	}

	internal bool IsReady(string pluginName)
	{
		if (configuration.General.CombatModule != ECombatModule.RotationSolverReborn)
		{
			return false;
		}
		try
		{
			Test.InvokeAction("Validate RSR is callable from Questionable");
			object instance;
			return DalamudReflector.TryGetDalamudPlugin(pluginName, out instance, suppressErrors: false, ignoreCache: true);
		}
		catch (Exception ex)
		{
			logger.LogDebug("RotationSolverRebornIpc.IsReady: reflection check failed: " + ex.Message);
			return false;
		}
	}

	public static string GetHostileTypeDescription(TargetHostileType type)
	{
		return type switch
		{
			TargetHostileType.AllTargetsCanAttack => "All Targets Can Attack aka Tank/Autoduty Mode", 
			TargetHostileType.TargetsHaveTarget => "Targets Have A Target", 
			TargetHostileType.AllTargetsWhenSoloInDuty => "All Targets When Solo In Duty", 
			TargetHostileType.AllTargetsWhenSolo => "All Targets When Solo", 
			_ => "Unknown Target Type", 
		};
	}
}
