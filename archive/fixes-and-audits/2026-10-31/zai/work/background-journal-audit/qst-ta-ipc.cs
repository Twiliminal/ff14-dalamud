using System;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Questionable.Controller;

namespace Questionable.External;

internal sealed class TextAdvanceIpc : Ipc, IDisposable
{
	private sealed class ExternalTerritoryConfig
	{
		public bool? EnableQuestAccept;

		public bool? EnableQuestComplete;

		public bool? EnableRewardPick;

		public bool? EnableRequestHandin;

		public bool? EnableCutsceneEsc;

		public bool? EnableCutsceneSkipConfirm;

		public bool? EnableTalkSkip;

		public bool? EnableRequestFill;

		public bool? EnableAutoInteract;
	}

	private readonly Configuration _configuration;

	private readonly ICallGateSubscriber<string, bool> _disableExternalControl;

	private readonly ICallGateSubscriber<string, ExternalTerritoryConfig, bool> _enableExternalControl;

	private readonly IFramework _framework;

	private readonly ICallGateSubscriber<bool> _isInExternalControl;

	private readonly string _pluginName;

	private readonly QuestController _questController;

	private bool _isExternalControlActivated;

	public override string InternalName => "TextAdvance";

	public override Version? GetVersion()
	{
		return IPCUtils.IPCSubscriber.Version(InternalName);
	}

	public override bool IsReady()
	{
		return IpcInvoke.SafeFunc(() =>
		{
			_isInExternalControl.InvokeFunc();
			return GetVersion() != null;
		}, fallback: false);
	}

	public TextAdvanceIpc(IDalamudPluginInterface pluginInterface, IFramework framework, QuestController questController, Configuration configuration)
	{
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_0072: Expected Obj, but got Unknown
		_framework = framework;
		_questController = questController;
		_configuration = configuration;
		_isInExternalControl = pluginInterface.GetIpcSubscriber<bool>("TextAdvance.IsInExternalControl");
		_enableExternalControl = pluginInterface.GetIpcSubscriber<string, ExternalTerritoryConfig, bool>("TextAdvance.EnableExternalControl");
		_disableExternalControl = pluginInterface.GetIpcSubscriber<string, bool>("TextAdvance.DisableExternalControl");
		_pluginName = pluginInterface.InternalName;
		_framework.Update += OnUpdate;
	}

	public void Dispose()
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected Obj, but got Unknown
		_framework.Update -= OnUpdate;
		if (_isExternalControlActivated)
		{
			IpcInvoke.TryOnFrameworkThread(_framework, () =>
			{
				_disableExternalControl.InvokeFunc(_pluginName);
			});
		}
	}

	private void OnUpdate(IFramework framework)
	{
		bool flag = _questController.IsRunning || _questController.AutomationType != QuestController.EAutomationType.Manual;
		if (_configuration.General.ConfigureTextAdvance & flag)
		{
			if (!_isInExternalControl.InvokeFunc() && _enableExternalControl.InvokeFunc(_pluginName, CreateExternalTerritoryConfig(_configuration.General.DontSkipCutscenes)))
			{
				_isExternalControlActivated = true;
			}
		}
		else if (_isExternalControlActivated && (_disableExternalControl.InvokeFunc(_pluginName) || !_isInExternalControl.InvokeFunc()))
		{
			_isExternalControlActivated = false;
		}
	}

	private static ExternalTerritoryConfig CreateExternalTerritoryConfig(bool dontSkipCutscenes)
	{
		return new ExternalTerritoryConfig
		{
			EnableQuestAccept = true,
			EnableQuestComplete = true,
			EnableRewardPick = true,
			EnableRequestHandin = true,
			EnableCutsceneEsc = !dontSkipCutscenes,
			EnableCutsceneSkipConfirm = !dontSkipCutscenes,
			EnableTalkSkip = !dontSkipCutscenes,
			EnableRequestFill = true,
			EnableAutoInteract = false
		};
	}
}
