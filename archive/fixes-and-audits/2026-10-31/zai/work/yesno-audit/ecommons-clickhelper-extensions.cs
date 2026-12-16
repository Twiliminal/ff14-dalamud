using System;
using ECommons.DalamudServices;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace ECommons.Automation.UIInput;

public static class ClickHelperExtensions
{
	public unsafe static void ClickAddonButton(this AtkComponentButton target, AtkComponentBase* addon, uint which, EventType type = EventType.CHANGE, EventData? eventData = null)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		ClickHelper.ClickAddonComponent(addon, target.AtkComponentBase.OwnerNode, which, type, eventData);
	}

	public unsafe static void ClickRadioButton(this AtkComponentRadioButton target, AtkComponentBase* addon, uint which, EventType type = EventType.CHANGE)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		ClickHelper.ClickAddonComponent(addon, target.OwnerNode, which, type);
	}

	public unsafe static void ClickAddonButton(this AtkComponentButton target, AtkUnitBase* addon, AtkEvent* eventData)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		ClickHelper.Listener((nint)addon, ((AtkEventState)(&((AtkEvent)eventData).State)).EventType, ((AtkEvent)eventData).Param, eventData);
	}

	public unsafe static void ClickAddonButton(this AtkCollisionNode target, AtkUnitBase* addon, AtkEvent* eventData)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		ClickHelper.Listener((nint)addon, ((AtkEventState)(&((AtkEvent)eventData).State)).EventType, ((AtkEvent)eventData).Param, eventData);
	}

	public unsafe static void ClickAddonButton(this AtkComponentButton target, AtkUnitBase* addon)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		AtkResNode atkResNode = ((AtkComponentNode)target.AtkComponentBase.OwnerNode).AtkResNode;
		AtkEvent* ptr = atkResNode.AtkEventManager.Event;
		((AtkUnitBase)addon).ReceiveEvent(((AtkEventState)(&((AtkEvent)ptr).State)).EventType, (int)((AtkEvent)ptr).Param, atkResNode.AtkEventManager.Event, (AtkEventData*)null);
	}

	public unsafe static void ClickAddonButton(this AtkCollisionNode target, AtkUnitBase* addon)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_0029: Invalid comparison between Unknown and I4
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		AtkResNode atkResNode = target.AtkResNode;
		AtkEvent* ptr = atkResNode.AtkEventManager.Event;
		while ((int)((AtkEventState)(&((AtkEvent)ptr).State)).EventType != 9)
		{
			ptr = ((AtkEvent)ptr).NextEvent;
		}
		((AtkUnitBase)addon).ReceiveEvent(((AtkEventState)(&((AtkEvent)ptr).State)).EventType, (int)((AtkEvent)ptr).Param, atkResNode.AtkEventManager.Event, (AtkEventData*)null);
	}

	public unsafe static void ClickRadioButton(this AtkComponentRadioButton target, AtkUnitBase* addon)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_0074: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		AtkResNode atkResNode = ((AtkComponentNode)target.OwnerNode).AtkResNode;
		AtkEvent* ptr = atkResNode.AtkEventManager.Event;
		Svc.Log.Debug($"{((AtkEventState)(&((AtkEvent)ptr).State)).EventType} {((AtkEvent)ptr).Param}", Array.Empty<object>());
		((AtkUnitBase)addon).ReceiveEvent(((AtkEventState)(&((AtkEvent)ptr).State)).EventType, (int)((AtkEvent)ptr).Param, atkResNode.AtkEventManager.Event, (AtkEventData*)null);
	}

	public unsafe static void ClickCheckBox(this AtkComponentCheckBox target, AtkUnitBase* addon)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		AtkEvent* ptr = ((AtkComponentNode)target.OwnerNode).AtkResNode.AtkEventManager.Event;
		AtkEventData* ptr2 = stackalloc AtkEventData[1];
		((AtkUnitBase)addon).ReceiveEvent(((AtkEventState)(&((AtkEvent)ptr).State)).EventType, (int)((AtkEvent)ptr).Param, ptr, ptr2);
	}
}
