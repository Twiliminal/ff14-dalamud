using System;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;
using Microsoft.Extensions.Logging;
using Questionable.Controller.Steps;
using Questionable.Data;
using Questionable.Model.Questing;
using Questionable.Utils;

namespace Questionable.External;

internal sealed class AutoDutyIpc(IDalamudPluginInterface pluginInterface, Configuration configuration, TerritoryData territoryData, ILogger<AutoDutyIpc> logger) : Ipc
{
	[Flags]
	public enum DutyMode
	{
		None = 0,
		Support = 1,
		Trust = 2,
		Squadron = 4,
		Regular = 8,
		Trial = 0x10,
		Raid = 0x20,
		Variant = 0x40,
		NoviceHall = 0x80
	}

	private readonly ICallGateSubscriber<uint, bool> _contentHasPath = pluginInterface.GetIpcSubscriber<uint, bool>("AutoDuty.ContentHasPath");

	private readonly ICallGateSubscriber<bool> _isStopped = pluginInterface.GetIpcSubscriber<bool>("AutoDuty.IsStopped");

	private readonly ICallGateSubscriber<uint, int, bool, object> _run = pluginInterface.GetIpcSubscriber<uint, int, bool, object>("AutoDuty.Run");

	private readonly ICallGateSubscriber<string, string, object> _setConfig = pluginInterface.GetIpcSubscriber<string, string, object>("AutoDuty.SetConfig");

	private readonly ICallGateSubscriber<object> _stop = pluginInterface.GetIpcSubscriber<object>("AutoDuty.Stop");

	public override string InternalName => "AutoDuty";

	public override Version? GetVersion()
	{
		return IPCUtils.IPCSubscriber.Version(InternalName);
	}

	public override bool IsReady()
	{
		return IpcInvoke.SafeFunc(() => GetVersion() != null && !_isStopped.InvokeFunc(), fallback: false);
	}

	public bool IsConfiguredToRunContent(DutyOptions? dutyOptions)
	{
		if (dutyOptions == null || dutyOptions.ContentFinderConditionId == 0)
		{
			return false;
		}
		if (!configuration.Duties.RunInstancedContentWithAutoDuty)
		{
			return false;
		}
		if (configuration.Duties.BlacklistedDutyCfcIds.Contains(dutyOptions.ContentFinderConditionId))
		{
			return false;
		}
		if (configuration.Duties.WhitelistedDutyCfcIds.Contains(dutyOptions.ContentFinderConditionId) && territoryData.TryGetContentFinderCondition(dutyOptions.ContentFinderConditionId, out TerritoryData.ContentFinderConditionData _))
		{
			return true;
		}
		if (dutyOptions.Enabled)
		{
			return HasPath(dutyOptions.ContentFinderConditionId);
		}
		return false;
	}

	public bool HasPath(uint cfcId)
	{
		if (!territoryData.TryGetContentFinderCondition(cfcId, out TerritoryData.ContentFinderConditionData cfcData))
		{
			return false;
		}
		return IpcInvoke.SafeFunc(() => _contentHasPath.InvokeFunc(cfcData.TerritoryId), false, logger, "Unable to query AutoDuty for path in territory {TerritoryType}", cfcData.TerritoryId);
	}

	public void StartInstance(uint cfcId, DutyMode dutyMode)
	{
		//IL_009f: Expected Obj, but got Unknown
		if (!territoryData.TryGetContentFinderCondition(cfcId, out TerritoryData.ContentFinderConditionData contentFinderConditionData))
		{
			throw new TaskException(LocalizeShortcut._LF("Unknown ContentFinderConditionId {0}", cfcId));
		}
		try
		{
			_setConfig.InvokeAction("Meta.Unsynced", $"{dutyMode == DutyMode.Regular}");
			_setConfig.InvokeAction("Meta.DutyModeEnum", dutyMode.ToString());
			_run.InvokeAction(contentFinderConditionData.TerritoryId, 1, !configuration.Advanced.DisableAutoDutyBareMode);
		}
		catch (IpcError val)
		{
			IpcError val2 = val;
			throw new TaskException(LocalizeShortcut._LF("Unable to run content with AutoDuty: {0}", ((Exception)(object)val2).Message), (Exception)(object)val2);
		}
	}

	public bool IsStopped()
	{
		return IpcInvoke.SafeFunc(() => _isStopped.InvokeFunc(), fallback: true);
	}

	public void Stop()
	{
		//IL_0023: Expected Obj, but got Unknown
		try
		{
			logger.LogInformation("Calling AutoDuty.Stop");
			_stop.InvokeAction();
		}
		catch (IpcError val)
		{
			IpcError val2 = val;
			throw new TaskException(LocalizeShortcut._LF("Unable to stop AutoDuty: {0}", ((Exception)(object)val2).Message), (Exception)(object)val2);
		}
	}
}
