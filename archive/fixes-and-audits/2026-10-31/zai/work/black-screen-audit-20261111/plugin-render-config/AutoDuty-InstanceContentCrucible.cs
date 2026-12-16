using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using ECommons.DalamudServices;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using InteropGenerator.Runtime;

namespace AutoDuty.External;

public static class InstanceContentCrucible
{
	public unsafe delegate void UseItemDelegate(InstanceContentDirector* thisPtr, uint slot, int beastId);

	private static Hook<UseItemDelegate> useItemDelegate;

	unsafe static InstanceContentCrucible()
	{
		if (useItemDelegate == null)
		{
			useItemDelegate = Svc.Hook.HookFromSignature<UseItemDelegate>("E8 ?? ?? ?? ?? 83 7F 44 00 48 8D 57 44", (UseItemDelegate)UseItem, (HookBackend)0);
		}
		useItemDelegate.Enable();
	}

	public static void Dispose()
	{
		useItemDelegate?.Dispose();
	}

	public unsafe static void UseItem(uint slot, int beastId)
	{
		if (!useItemDelegate.IsEnabled)
		{
			ThrowHelper.ThrowNullAddress("InstanceContentCrucible.UseItem", "E8 ?? ?? ?? ?? 83 7F 44 00 48 8D 57 44");
		}
		UseItem(((EventFramework)EventFramework.Instance()).GetInstanceContentDirector(), slot, beastId);
	}

	private unsafe static void UseItem(InstanceContentDirector* instance, uint slot, int beastId)
	{
		useItemDelegate.OriginalDisposeSafe(instance, slot, beastId);
	}
}
