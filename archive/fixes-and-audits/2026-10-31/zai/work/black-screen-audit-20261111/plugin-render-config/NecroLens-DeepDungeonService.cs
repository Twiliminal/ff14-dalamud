using System;
using System.Collections.Generic;
using System.Linq;
using System.Timers;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.Automation;
using ECommons.Automation.NeoTaskManager;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using NecroLens.Model;
using NecroLens.util;

namespace NecroLens.Service;

public class DeepDungeonService : IDisposable
{
	private delegate void ActorControlSelfDelegate(uint category, uint eventId, uint param1, uint param2, uint param3, uint param4, uint param5, uint param6, uint targetId, uint param7, ulong param8, byte param9);

	private unsafe delegate void SystemLogMessageDelegate(uint entityId, uint logMessageId, void* args, uint argCount);

	private readonly Configuration conf;

	private readonly Timer floorTimer;

	public readonly Dictionary<int, int> FloorTimes;

	public int CurrentContentId;

	public DeepDungeonContentInfo.DeepDungeonFloorSetInfo? FloorSetInfo;

	public bool Ready;

	private readonly TaskManager taskManager;

	public readonly FloorDetails FloorDetails;

	public readonly Dictionary<Pomander, string> PomanderNames;

	private const string ActorControlSig = "E8 ?? ?? ?? ?? 0F B7 0B 83 E9 64";

	private Hook<ActorControlSelfDelegate>? actorControlSelfHook;

	private const string SystemLogSig = "E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 0F B6 47 28";

	private Hook<SystemLogMessageDelegate>? systemLogMessageHook;

	public unsafe DeepDungeonService()
	{
		//IL_0146: Unknown result type (might be due to invalid IL or missing references)
		//IL_0167: Unknown result type (might be due to invalid IL or missing references)
		//IL_016c: Unknown result type (might be due to invalid IL or missing references)
		//IL_017d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0182: Unknown result type (might be due to invalid IL or missing references)
		nint num = PluginService.SigScanner.ScanText("E8 ?? ?? ?? ?? 0F B7 0B 83 E9 64");
		actorControlSelfHook = PluginService.GameInteropProvider.HookFromAddress<ActorControlSelfDelegate>(num, (ActorControlSelfDelegate)ActorControlSelf, (HookBackend)0);
		actorControlSelfHook.Enable();
		nint num2 = PluginService.SigScanner.ScanText("E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 0F B6 47 28");
		systemLogMessageHook = PluginService.GameInteropProvider.HookFromAddress<SystemLogMessageDelegate>(num2, (SystemLogMessageDelegate)SystemLogMessage, (HookBackend)0);
		systemLogMessageHook.Enable();
		FloorTimes = new Dictionary<int, int>();
		floorTimer = new Timer();
		floorTimer.Elapsed += OnTimerUpdate;
		floorTimer.Interval = 1000.0;
		Ready = false;
		conf = PluginService.Config;
		FloorDetails = new FloorDetails();
		taskManager = new TaskManager(new TaskManagerConfiguration
		{
			TimeoutSilently = true
		});
		PomanderNames = new Dictionary<Pomander, string>();
		foreach (DeepDungeonItem item in ((IEnumerable<DeepDungeonItem>)PluginService.DataManager.GetExcelSheet<DeepDungeonItem>((Nullable)PluginService.ClientState.ClientLanguage, (string)null)).Skip(1))
		{
			DeepDungeonItem current = item;
			PomanderNames[(Pomander)current.RowId] = ((object)current.Name/*cast due to constrained. prefix*/).ToString();
		}
	}

	public void Dispose()
	{
		actorControlSelfHook?.Disable();
		actorControlSelfHook?.Dispose();
		systemLogMessageHook?.Disable();
		systemLogMessageHook?.Dispose();
	}

	private void EnterDeepDungeon(int contentId, DeepDungeonContentInfo.DeepDungeonFloorSetInfo info)
	{
		FloorSetInfo = info;
		CurrentContentId = contentId;
		PluginService.PluginLog.Debug($"Entering ContentID {CurrentContentId}", Array.Empty<object>());
		FloorTimes.Clear();
		PluginService.MobService.TryReloadIfEmpty();
		for (int i = info.StartFloor; i < info.StartFloor + 10; i++)
		{
			FloorTimes[i] = 0;
		}
		FloorDetails.CurrentFloor = info.StartFloor - 1;
		FloorDetails.RespawnTime = info.RespawnTime;
		FloorDetails.FloorTransfer = true;
		FloorDetails.NextFloor();
		if (PluginService.Config.AutoOpenOnEnter)
		{
			PluginService.Plugin.ShowMainWindow();
		}
		floorTimer.Start();
		Ready = true;
	}

	private void ExitDeepDungeon()
	{
		PluginService.PluginLog.Debug($"ContentID {CurrentContentId} - Exiting", Array.Empty<object>());
		FloorDetails.DumpFloorObjects(CurrentContentId);
		floorTimer.Stop();
		FloorSetInfo = null;
		FloorDetails.Clear();
		Ready = false;
		PluginService.Plugin.CloseMainWindow();
	}

	private void OnTimerUpdate(object? sender, ElapsedEventArgs e)
	{
		if (!DeepDungeonUtil.InDeepDungeon)
		{
			PluginService.PluginLog.Debug("Failsafe exit", Array.Empty<object>());
			ExitDeepDungeon();
		}
		if (!FloorDetails.FloorVerified)
		{
			FloorDetails.VerifyFloorNumber();
		}
		int value = FloorDetails.UpdateFloorTime();
		FloorTimes[FloorDetails.CurrentFloor] = value;
	}

	private void ActorControlSelf(uint category, uint eventId, uint param1, uint param2, uint param3, uint param4, uint param5, uint param6, uint targetId, uint param7, ulong param8, byte param9)
	{
		actorControlSelfHook.Original(category, eventId, param1, param2, param3, param4, param5, param6, targetId, param7, param8, param9);
		if (eventId == 100 && !Ready && DeepDungeonContentInfo.ContentInfo.TryGetValue((int)param2, out DeepDungeonContentInfo.DeepDungeonFloorSetInfo value))
		{
			EnterDeepDungeon((int)param2, value);
		}
		if (eventId == 200 && Ready && FloorDetails.FloorTransfer)
		{
			FloorDetails.NextFloor();
		}
	}

	private unsafe void SystemLogMessage(uint entityId, uint logMessageId, void* args, uint argCount)
	{
		systemLogMessageHook.Original(entityId, logMessageId, args, argCount);
		if (!DeepDungeonUtil.InDeepDungeon)
		{
			return;
		}
		switch (logMessageId)
		{
		case 7254u:
		{
			Pomander pomander2 = ((Pomander*)args)[1];
			FloorDetails.OnPomanderUsed(pomander2);
			break;
		}
		case 1534u:
			ExitDeepDungeon();
			break;
		case 7248u:
			FloorDetails.FloorTransfer = true;
			FloorDetails.DumpFloorObjects(CurrentContentId);
			FloorDetails.FloorObjects.Clear();
			break;
		case 7270u:
			if (Ready && FloorDetails.FloorTransfer)
			{
				FloorDetails.NextFloor();
			}
			break;
		case 7274u:
		case 7275u:
		case 7276u:
			FloorDetails.HoardFound = true;
			break;
		case 7222u:
		case 9208u:
		{
			Pomander pomander = *(Pomander*)args;
			if (pomander > (Pomander)0)
			{
				IPlayerCharacter player = PluginService.ObjectTable.LocalPlayer;
				IGameObject val = ((IEnumerable<IGameObject>)PluginService.ObjectTable).Where((IGameObject o) => o.BaseId == 2007358).FirstOrDefault((IGameObject o) => o.Position.Distance2D(((IGameObject)player).Position) <= 4.6f);
				if (val != null)
				{
					FloorDetails.DoubleChests[val.EntityId] = pomander;
				}
			}
			break;
		}
		}
	}

	private bool CheckChestOpenSafe(ESPObject.ESPType type)
	{
		DeepDungeonContentInfo.DeepDungeonFloorSetInfo floorSetInfo = PluginService.DungeonService.FloorSetInfo;
		bool flag = false;
		if (floorSetInfo != null)
		{
			flag = (floorSetInfo.MimicChests == DeepDungeonContentInfo.MimicChests.Silver && type == ESPObject.ESPType.SilverChest) || (floorSetInfo.MimicChests == DeepDungeonContentInfo.MimicChests.Gold && type == ESPObject.ESPType.GoldChest);
		}
		if (flag)
		{
			if (flag)
			{
				return conf.OpenUnsafeChests;
			}
			return false;
		}
		return true;
	}

	internal unsafe void TryInteract(ESPObject espObj)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		IPlayerCharacter localPlayer = PluginService.ObjectTable.LocalPlayer;
		if ((((ICharacter)localPlayer).StatusFlags & 2) == 0 && conf.OpenChests && espObj.IsChest())
		{
			ESPObject.ESPType type = espObj.Type;
			if ((conf.OpenBronzeCoffers || type != ESPObject.ESPType.BronzeChest) && (conf.OpenSilverCoffers || type != ESPObject.ESPType.SilverChest) && (conf.OpenGoldCoffers || type != ESPObject.ESPType.GoldChest) && (conf.OpenHoards || type != ESPObject.ESPType.AccursedHoardCoffer) && (type != ESPObject.ESPType.SilverChest || !((double)((ICharacter)localPlayer).CurrentHp <= (double)((ICharacter)localPlayer).MaxHp * 0.77)) && CheckChestOpenSafe(type) && espObj.Distance() <= espObj.InteractionDistance() && !FloorDetails.InteractionList.Contains(espObj.GameObject.EntityId))
			{
				((TargetSystem)TargetSystem.Instance()).InteractWithObject((GameObject*)espObj.GameObject.Address, true);
				FloorDetails.InteractionList.Add(espObj.GameObject.EntityId);
			}
		}
	}

	public unsafe void TryNearestOpenChest()
	{
		foreach (IGameObject item in (IEnumerable<IGameObject>)PluginService.ObjectTable)
		{
			if (!item.IsValid())
			{
				continue;
			}
			uint baseId = item.BaseId;
			if (DataIds.BronzeChestIDs.Contains(baseId) || 2007357 == baseId || 2007358 == baseId || 2007543 == baseId)
			{
				ESPObject eSPObject = new ESPObject(item);
				if (CheckChestOpenSafe(eSPObject.Type) && eSPObject.Distance() <= eSPObject.InteractionDistance())
				{
					((TargetSystem)TargetSystem.Instance()).InteractWithObject((GameObject*)eSPObject.GameObject.Address, true);
					break;
				}
			}
		}
	}

	public unsafe void OnPomanderCommand(string pomanderName)
	{
		if (DeepDungeonUtil.TryFindPomanderByName(pomanderName, out var pomander) && DeepDungeonUtil.IsPomanderUsable(pomander))
		{
			DeepDungeonUtil.PrintChatMessage($"Using found pomander: {pomander}");
			if (!GenericHelpers.TryGetAddonByName<AtkUnitBase>("DeepDungeonStatus", out AtkUnitBase* _))
			{
				((AgentInterface)(&((AgentDeepDungeonStatus)AgentDeepDungeonStatus.Instance()).AgentInterface)).Show();
			}
			taskManager.Enqueue(() => GenericHelpers.TryGetAddonByName<AtkUnitBase>("DeepDungeonStatus", out AtkUnitBase* AddonPtr2) && GenericHelpers.IsAddonReady(AddonPtr2));
			taskManager.Enqueue(() =>
			{
				GenericHelpers.TryGetAddonByName<AtkUnitBase>("DeepDungeonStatus", out AtkUnitBase* AddonPtr2);
				Callback.Fire(AddonPtr2, true, 11, (int)pomander);
			});
		}
	}

	public void TrackFloorObjects(ESPObject espObj)
	{
		FloorDetails.TrackFloorObjects(espObj, CurrentContentId);
	}
}
