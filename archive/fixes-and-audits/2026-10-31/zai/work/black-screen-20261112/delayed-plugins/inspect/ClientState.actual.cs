using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Configuration.Internal;
using Dalamud.Data;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects;
using Dalamud.Game.Gui;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Hooking;
using Dalamud.Logging.Internal;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Application.Network;
using FFXIVClientStructs.FFXIV.Client.Enums;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Network;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.Network;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace Dalamud.Game.ClientState;

[ServiceManager.EarlyLoadedService]
internal sealed class ClientState : IInternalDisposableService, IServiceType, IClientState, IDalamudService
{
	private unsafe delegate void SetCurrentInstanceDelegate(NetworkModuleProxy* thisPtr, short instanceId);

	private static readonly ModuleLog Log = ModuleLog.Create<ClientState>();

	[ServiceManager.ServiceDependency]
	private readonly GameLifecycle gameLifecycle = Service<GameLifecycle>.Get();

	[ServiceManager.ServiceDependency]
	private readonly DalamudConfiguration configuration = Service<DalamudConfiguration>.Get();

	[ServiceManager.ServiceDependency]
	private readonly Framework framework = Service<Framework>.Get();

	[ServiceManager.ServiceDependency]
	private readonly ObjectTable objectTable = Service<ObjectTable>.Get();

	[ServiceManager.ServiceDependency]
	private readonly ChatGui chatGui = Service<ChatGui>.Get();

	private readonly Hook<UIModule.Delegates.HandlePacket> uiModuleHandlePacketHook;

	private readonly Hook<PacketDispatcher.Delegates.HandleContentsFinderNotificationPacket> cfPopHook;

	private Hook<LogoutCallbackInterface.Delegates.OnLogout>? onLogoutHook;

	private bool initialized;

	private bool lastConditionNone = true;

	public ClientLanguage ClientLanguage { get; }

	public uint TerritoryType
	{
		get;
		private set
		{
			if (field != value)
			{
				field = value;
				if (initialized)
				{
					Log.Debug("TerritoryType changed: {0}", value);
					TerritoryChanged?.InvokeSafely(value);
				}
			}
		}
	}

	public uint MapId
	{
		get;
		private set
		{
			if (field != value)
			{
				field = value;
				if (initialized)
				{
					Log.Debug("MapId changed: {0}", value);
					MapIdChanged?.InvokeSafely(value);
				}
			}
		}
	}

	public uint Instance
	{
		get;
		private set
		{
			if (field != value)
			{
				field = value;
				if (initialized)
				{
					Log.Debug("Instance changed: {0}", value);
					InstanceChanged?.InvokeSafely(value);
				}
			}
		}
	}

	public unsafe bool IsLoggedIn
	{
		get
		{
			AgentLobby* ptr = AgentLobby.Instance();
			if (ptr != null)
			{
				return ptr->IsLoggedIn;
			}
			return false;
		}
	}

	public bool IsPvP
	{
		get;
		private set
		{
			if (field == value)
			{
				return;
			}
			field = value;
			if (initialized)
			{
				if (value)
				{
					Log.Debug("EnterPvP");
					EnterPvP?.InvokeSafely();
				}
				else
				{
					Log.Debug("LeavePvP");
					LeavePvP?.InvokeSafely();
				}
			}
		}
	}

	public bool IsPvPExcludingDen
	{
		get
		{
			if (IsPvP)
			{
				return TerritoryType != 250;
			}
			return false;
		}
	}

	public bool IsGPosing => GameMain.IsInGPose();

	public event Action<ZoneInitEventArgs>? ZoneInit;

	public event Action<uint>? TerritoryChanged;

	public event Action<uint>? MapIdChanged;

	public event Action<uint>? InstanceChanged;

	public event IClientState.ClassJobChangeDelegate? ClassJobChanged;

	public event IClientState.LevelChangeDelegate? LevelChanged;

	public event System.Action? Login;

	public event IClientState.LogoutDelegate? Logout;

	public event System.Action? EnterPvP;

	public event System.Action? LeavePvP;

	public event Action<ContentFinderCondition>? CfPop;

	[ServiceManager.ServiceConstructor]
	private unsafe ClientState(Dalamud dalamud)
	{
		Log.Verbose("===== C L I E N T  S T A T E =====");
		ClientLanguage = (ClientLanguage)dalamud.StartInfo.Language;
		uiModuleHandlePacketHook = Hook<UIModule.Delegates.HandlePacket>.FromAddress((nint)UIModule.StaticVirtualTablePointer->HandlePacket, UIModuleHandlePacketDetour);
		cfPopHook = Hook<PacketDispatcher.Delegates.HandleContentsFinderNotificationPacket>.FromAddress(PacketDispatcher.Addresses.HandleContentsFinderNotificationPacket.Value, HandleContentsFinderNotificationPacketDetour);
		uiModuleHandlePacketHook.Enable();
		cfPopHook.Enable();
		framework.RunOnTick((System.Action)Setup, default(TimeSpan), 0, default(CancellationToken));
	}

	public bool IsClientIdle(out ConditionFlag blockingFlag)
	{
		blockingFlag = ConditionFlag.None;
		if (!IsLoggedIn)
		{
			return true;
		}
		global::Dalamud.Game.ClientState.Conditions.Condition nullable = Service<global::Dalamud.Game.ClientState.Conditions.Condition>.GetNullable();
		IEnumerable<ConditionFlag> source = nullable.AsReadOnlySet().Except(new <>z__ReadOnlyArray<ConditionFlag>(new ConditionFlag[9]
		{
			ConditionFlag.NormalConditions,
			ConditionFlag.Emoting,
			ConditionFlag.Jumping,
			ConditionFlag.Mounted,
			ConditionFlag.InFlight,
			ConditionFlag.Swimming,
			ConditionFlag.Diving,
			ConditionFlag.UsingFashionAccessory,
			ConditionFlag.OnFreeTrial
		}));
		blockingFlag = source.FirstOrDefault();
		return blockingFlag == ConditionFlag.None;
	}

	public bool IsClientIdle()
	{
		ConditionFlag blockingFlag;
		return IsClientIdle(out blockingFlag);
	}

	void IInternalDisposableService.DisposeService()
	{
		uiModuleHandlePacketHook.Dispose();
		cfPopHook.Dispose();
		onLogoutHook?.Dispose();
		framework.Update -= OnFrameworkUpdate;
	}

	private unsafe void Setup()
	{
		onLogoutHook = Hook<LogoutCallbackInterface.Delegates.OnLogout>.FromAddress((nint)AgentLobby.Instance()->LogoutCallbackInterface.VirtualTable->OnLogout, OnLogoutDetour);
		onLogoutHook.Enable();
		IsPvP = GameMain.IsInPvPArea();
		TerritoryType = GameMain.Instance()->CurrentTerritoryTypeId;
		MapId = AgentMap.Instance()->CurrentMapId;
		Instance = UIState.Instance()->PublicInstance.InstanceId;
		initialized = true;
		framework.Update += OnFrameworkUpdate;
	}

	private unsafe void UIModuleHandlePacketDetour(UIModule* thisPtr, UIModulePacketType type, uint uintParam, void* packet)
	{
		uiModuleHandlePacketHook.Original(thisPtr, type, uintParam, packet);
		switch (type)
		{
		case UIModulePacketType.ClassJobChange:
			foreach (IClientState.ClassJobChangeDelegate item in Delegate.EnumerateInvocationList(ClassJobChanged))
			{
				try
				{
					item(uintParam);
				}
				catch (Exception exception)
				{
					Log.Error(exception, "Exception during raise of {handler}", item.Method);
				}
			}
			break;
		case UIModulePacketType.LevelChange:
		{
			uint classJobId = *(uint*)packet;
			ushort level = ((ushort*)packet)[2];
			foreach (IClientState.LevelChangeDelegate item2 in Delegate.EnumerateInvocationList(LevelChanged))
			{
				try
				{
					item2(classJobId, level);
				}
				catch (Exception exception2)
				{
					Log.Error(exception2, "Exception during raise of {handler}", item2.Method);
				}
			}
			break;
		}
		case UIModulePacketType.ZoneInit:
		{
			ZoneInitEventArgs e = ZoneInitEventArgs.Read((ZoneInitPacket*)packet);
			Log.Debug($"ZoneInit: {e}");
			ZoneInit?.InvokeSafely(e);
			TerritoryType = e.TerritoryType.RowId;
			Instance = e.Instance;
			IsPvP = e.TerritoryType.Value.IsPvpZone;
			break;
		}
		case UIModulePacketType.ShowLogMessage:
			break;
		}
	}

	private unsafe void HandleContentsFinderNotificationPacketDetour(ContentsFinderNotificationPacket* packet)
	{
		cfPopHook.OriginalDisposeSafe(packet);
		try
		{
			if (packet->QueueState != ContentsFinderQueueState.Ready)
			{
				return;
			}
			if (configuration.DutyFinderTaskbarFlash)
			{
				Util.FlashWindow();
			}
			ushort contentFinderConditionId = packet->ContentFinderConditionId;
			RowRef<ContentFinderCondition> cfCondition = LuminaUtils.CreateRef<ContentFinderCondition>(contentFinderConditionId);
			if (!cfCondition.IsValid)
			{
				Log.Error("CFC key {cfcId} not found", contentFinderConditionId);
				return;
			}
			SeString cfcName = cfCondition.Value.Name.ToDalamudString();
			if (cfcName.Payloads.Count == 0)
			{
				cfcName = "Duty Roulette";
			}
			Task.Run(() =>
			{
				if (configuration.DutyFinderChatMessage)
				{
					SeStringBuilder seStringBuilder = new SeStringBuilder();
					seStringBuilder.Append("Duty pop: ");
					seStringBuilder.Append(cfcName);
					chatGui.Print(seStringBuilder.Build());
				}
				CfPop.InvokeSafely(cfCondition.Value);
			}).ContinueWith((Task task) =>
			{
				Log.Error(task.Exception, "CfPop.Invoke failed");
			}, TaskContinuationOptions.OnlyOnFaulted);
		}
		catch (Exception exception)
		{
			Log.Error(exception, "CfPopDetour threw an exception");
		}
	}

	private unsafe void OnFrameworkUpdate(IFramework frameworkArg)
	{
		MapId = AgentMap.Instance()->CurrentMapId;
		global::Dalamud.Game.ClientState.Conditions.Condition nullable = Service<global::Dalamud.Game.ClientState.Conditions.Condition>.GetNullable();
		GameGui nullable2 = Service<GameGui>.GetNullable();
		DataManager nullable3 = Service<DataManager>.GetNullable();
		if (nullable != null && nullable2 != null && nullable3 != null && nullable.Any() && lastConditionNone && objectTable.LocalPlayer != null)
		{
			Log.Debug("Is login");
			lastConditionNone = false;
			Login?.InvokeSafely();
			nullable2.ResetUiHideState();
			gameLifecycle.ResetLogout();
		}
	}

	private unsafe void OnLogoutDetour(LogoutCallbackInterface* thisPtr, LogoutCallbackInterface.LogoutParams* logoutParams)
	{
		GameGui nullable = Service<GameGui>.GetNullable();
		if (logoutParams != null)
		{
			try
			{
				int type = logoutParams->Type;
				int code = logoutParams->Code;
				Log.Debug("Logout: Type {type}, Code {code}", type, code);
				foreach (IClientState.LogoutDelegate item in Delegate.EnumerateInvocationList(Logout))
				{
					try
					{
						item(type, code);
					}
					catch (Exception exception)
					{
						Log.Error(exception, "Exception during raise of {handler}", item.Method);
					}
				}
				nullable?.ResetUiHideState();
				lastConditionNone = true;
				gameLifecycle.SetLogout();
			}
			catch (Exception exception2)
			{
				Log.Error(exception2, "Exception during OnLogoutDetour");
			}
		}
		onLogoutHook.Original(thisPtr, logoutParams);
	}

	private void NetworkHandlersOnCfPop(ContentFinderCondition e)
	{
		CfPop?.InvokeSafely(e);
	}
}
