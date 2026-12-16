using ECommons.EzIpcManager;
using TextAdvance.Navmesh;

namespace TextAdvance.Services;

public class IPCProvider
{
	public ExternalTerritoryConfig ExternalConfig;

	public string Requester;

	private IPCProvider()
	{
		EzIPC.Init(this);
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool EnableExternalControl(string requester, ExternalTerritoryConfig config)
	{
		if (!IsInExternalControl() || Requester == requester)
		{
			ExternalConfig = config;
			Requester = requester;
			return true;
		}
		return false;
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool DisableExternalControl(string requester)
	{
		if (!IsInExternalControl() || Requester == requester)
		{
			ExternalConfig = null;
			Requester = null;
			return true;
		}
		return false;
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool IsInExternalControl()
	{
		if (Requester != null)
		{
			return ExternalConfig != null;
		}
		return false;
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool IsEnabled()
	{
		return TextAdvance.P.IsEnabled(pure: true);
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool GetEnableQuestAccept()
	{
		return TextAdvance.C.GetEnableQuestAccept();
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool GetEnableQuestComplete()
	{
		return TextAdvance.C.GetEnableQuestComplete();
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool GetEnableRewardPick()
	{
		return TextAdvance.C.GetEnableRewardPick();
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool GetEnableCutsceneEsc()
	{
		return TextAdvance.C.GetEnableCutsceneEsc();
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool GetEnableCutsceneSkipConfirm()
	{
		return TextAdvance.C.GetEnableCutsceneSkipConfirm();
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool GetEnableRequestHandin()
	{
		return TextAdvance.C.GetEnableRequestHandin();
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool GetEnableRequestFill()
	{
		return TextAdvance.C.GetEnableRequestFill();
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool GetEnableTalkSkip()
	{
		return TextAdvance.C.GetEnableTalkSkip();
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool GetEnableAutoInteract()
	{
		return TextAdvance.C.GetEnableAutoInteract();
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool IsPaused()
	{
		return TextAdvance.P.BlockList.Count != 0;
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public void EnqueueMoveAndInteract(MoveData data)
	{
		ServiceManager.MoveManager.EnqueueMoveAndInteract(data, 3f);
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public void EnqueueMoveTo2DPoint(MoveData data, float distance)
	{
		ServiceManager.MoveManager.MoveTo2DPoint(data, distance);
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public void EnqueueMoveTo3DPoint(MoveData data, float distance)
	{
		ServiceManager.MoveManager.MoveTo3DPoint(data, distance);
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public void Stop()
	{
		ServiceManager.EntityOverlay.TaskManager.Abort();
		if (TextAdvance.C.Navmesh)
		{
			TextAdvance.P.NavmeshManager.Stop();
		}
	}

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public bool IsBusy()
	{
		return ServiceManager.EntityOverlay.TaskManager.IsBusy;
	}
}
