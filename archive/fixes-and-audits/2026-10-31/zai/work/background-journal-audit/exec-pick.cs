using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.ChatMethods;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers.LegacyPlayer;
using ECommons.Logging;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using TextAdvance.Services;

namespace TextAdvance.Executors;

internal static class ExecPickReward
{
	[CompilerGenerated]
	private static class <>O
	{
		public static AddonEventDelegate <0>__OnJournalResultSetup;
	}

	internal static bool IsEnabled = false;

	internal static readonly uint[] CofferIcons = new uint[12]
	{
		26557u, 26509u, 26558u, 26559u, 26560u, 26561u, 26562u, 25916u, 26564u, 26565u,
		26566u, 26567u
	};

	internal static readonly uint[] GilIcons = new uint[1] { 26001u };

	internal static Random Random = new Random();

	internal static readonly uint[] GearCats = new uint[55]
	{
		1u, 2u, 3u, 4u, 5u, 6u, 7u, 8u, 9u, 10u,
		11u, 12u, 13u, 14u, 15u, 16u, 17u, 18u, 19u, 20u,
		21u, 22u, 23u, 24u, 25u, 26u, 27u, 28u, 29u, 30u,
		31u, 32u, 33u, 34u, 35u, 36u, 37u, 38u, 40u, 41u,
		42u, 43u, 84u, 87u, 88u, 89u, 96u, 97u, 98u, 99u,
		105u, 106u, 107u, 108u, 109u
	};

	internal static void Init()
	{
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Expected Obj, but got Unknown
		IAddonLifecycle addonLifecycle = Svc.AddonLifecycle;
		AddonEventDelegate val = <>O.<0>__OnJournalResultSetup;
		if (val == null)
		{
			AddonEventDelegate val2 = OnJournalResultSetup;
			<>O.<0>__OnJournalResultSetup = val2;
			val = val2;
		}
		addonLifecycle.RegisterListener((AddonEvent)1, "JournalResult", val);
	}

	private unsafe static void OnJournalResultSetup(AddonEvent type, AddonArgs args)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		AtkUnitBase* address = (AtkUnitBase*)args.Addon.Address;
		AtkComponentBase* component = ((AtkComponentNode)((AtkUldManager)(&((AtkUnitBase)address).UldManager)).NodeList[7]).Component;
		PluginLog.Information($"Component: {(nint)component:X16}");
		if (!IsEnabled)
		{
			return;
		}
		ReaderJournalResult readerJournalResult = new ReaderJournalResult(address);
		if (readerJournalResult.OptionalRewards.Count <= 0)
		{
			return;
		}
		PluginLog.Information($"Preparing to select optional reward item. Candidates: ({readerJournalResult.OptionalRewards.Count})\n{readerJournalResult.OptionalRewards.Select((ReaderJournalResult.OptionalReward x) => $"ID:{x.ItemID} / Icon:{x.IconID} / Amount:{x.Amount} / Name:{x.Name} ").Print("\n")}");
		foreach (ReaderJournalResult.OptionalReward optionalReward in readerJournalResult.OptionalRewards)
		{
			if (!Svc.Data.GetExcelSheet<Item>((Nullable)null, (string)null).GetRowOrDefault(optionalReward.ItemID).HasValue)
			{
				DuoLog.Warning($"Encountered unknown item id: {optionalReward.ItemID}. Selecting cancelled. Please report this error with logs and screenshot.");
				return;
			}
		}
		foreach (PickRewardMethod item in TextAdvance.C.PickRewardOrder)
		{
			if (item == PickRewardMethod.Gil_sacks && TrySelectGil(readerJournalResult.OptionalRewards, out var index))
			{
				PluginLog.Information($"Selecting {index} = {readerJournalResult.OptionalRewards[index].Name} because it's gil sack");
				if (!TextAdvance.C.PickRewardSilent)
				{
					ChatPrinter.Green($"[TextAdvance] Auto-selected optional reward {index + 1}/{readerJournalResult.OptionalRewards.Count}: {readerJournalResult.OptionalRewards[index].Name} (gil)");
				}
				ServiceManager.Memory.PickRewardItemUnsafe((nint)component, index);
				return;
			}
			if (item == PickRewardMethod.Highest_vendor_value && TrySelectHighestVendorValue(readerJournalResult.OptionalRewards, out var index2))
			{
				PluginLog.Information($"Selecting {index2} = {readerJournalResult.OptionalRewards[index2].Name} because it's highest vendor value");
				if (!TextAdvance.C.PickRewardSilent)
				{
					ChatPrinter.Green($"[TextAdvance] Auto-selected optional reward {index2 + 1}/{readerJournalResult.OptionalRewards.Count}: {readerJournalResult.OptionalRewards[index2].Name} (highest value)");
				}
				ServiceManager.Memory.PickRewardItemUnsafe((nint)component, index2);
				return;
			}
			if (item == PickRewardMethod.Gear_coffer && TrySelectCoffer(readerJournalResult.OptionalRewards, out var index3))
			{
				PluginLog.Information($"Selecting {index3} = {readerJournalResult.OptionalRewards[index3].Name} because it's coffer");
				if (!TextAdvance.C.PickRewardSilent)
				{
					ChatPrinter.Green($"[TextAdvance] Auto-selected optional reward {index3 + 1}/{readerJournalResult.OptionalRewards.Count}: {readerJournalResult.OptionalRewards[index3].Name} (coffer)");
				}
				ServiceManager.Memory.PickRewardItemUnsafe((nint)component, index3);
				return;
			}
			if (item == PickRewardMethod.Equipable_item_for_current_job && TrySelectCurrentJobItem(readerJournalResult.OptionalRewards, out var index4))
			{
				PluginLog.Information($"Selecting {index4} = {readerJournalResult.OptionalRewards[index4].Name} because it's current job item");
				if (!TextAdvance.C.PickRewardSilent)
				{
					ChatPrinter.Green($"[TextAdvance] Auto-selected optional reward {index4 + 1}/{readerJournalResult.OptionalRewards.Count}: {readerJournalResult.OptionalRewards[index4].Name} (equipable)");
				}
				ServiceManager.Memory.PickRewardItemUnsafe((nint)component, index4);
				return;
			}
			if (item == PickRewardMethod.High_quality_gear && TrySelectHighQualityGear(readerJournalResult.OptionalRewards, out var index5))
			{
				PluginLog.Information($"Selecting {index5} = {readerJournalResult.OptionalRewards[index5].Name} because it's high quality gear item");
				if (!TextAdvance.C.PickRewardSilent)
				{
					ChatPrinter.Green($"[TextAdvance] Auto-selected optional reward {index5 + 1}/{readerJournalResult.OptionalRewards.Count}: {readerJournalResult.OptionalRewards[index5].Name} (HQ gear item)");
				}
				ServiceManager.Memory.PickRewardItemUnsafe((nint)component, index5);
				return;
			}
		}
		int num = Random.Next(readerJournalResult.OptionalRewards.Count);
		PluginLog.Information($"Selecting random reward: {num} - {readerJournalResult.OptionalRewards[num].Name}");
		if (!TextAdvance.C.PickRewardSilent)
		{
			ChatPrinter.Green($"[TextAdvance] Auto-selected optional reward {num + 1}/{readerJournalResult.OptionalRewards.Count}: {readerJournalResult.OptionalRewards[num].Name} (random)");
		}
		ServiceManager.Memory.PickRewardItemUnsafe((nint)component, num);
	}

	internal static void Shutdown()
	{
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Expected Obj, but got Unknown
		IAddonLifecycle addonLifecycle = Svc.AddonLifecycle;
		AddonEventDelegate val = <>O.<0>__OnJournalResultSetup;
		if (val == null)
		{
			AddonEventDelegate val2 = OnJournalResultSetup;
			<>O.<0>__OnJournalResultSetup = val2;
			val = val2;
		}
		addonLifecycle.UnregisterListener((AddonEvent)1, "JournalResult", val);
		Random = null;
	}

	internal static string[] DetermineGearCoffer()
	{
		//IL_00a1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ae: Unknown result type (might be due to invalid IL or missing references)
		if (((ICharacter)(object)Player.Object).GetRole() == CombatRole.Tank)
		{
			return Lang.CofferOfFending;
		}
		if (((ICharacter)(object)Player.Object).GetRole() == CombatRole.Healer)
		{
			return Lang.CofferOfHealing;
		}
		if (Player.Job.GetUpgradedJob().EqualsAny(Job.BRD, Job.DNC, Job.MCH))
		{
			return Lang.CofferOfAiming;
		}
		if (Player.Job.GetUpgradedJob().EqualsAny(Job.DRG, Job.RPR))
		{
			return Lang.CofferOfMaiming;
		}
		if (Player.Job.GetUpgradedJob().EqualsAny(Job.NIN, Job.VPR))
		{
			return Lang.CofferOfScouting;
		}
		ClassJob value = ((ICharacter)Player.Object).ClassJob.Value;
		if (value.Role == 2)
		{
			return Lang.CofferOfSlaying;
		}
		if (((ICharacter)(object)Player.Object).GetRole() == CombatRole.DPS)
		{
			return Lang.CofferOfCasting;
		}
		return null;
	}

	internal static string[] DetermineAccessoryCoffer()
	{
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		if (((ICharacter)(object)Player.Object).GetRole() == CombatRole.Tank)
		{
			return Lang.CofferOfFending;
		}
		if (((ICharacter)(object)Player.Object).GetRole() == CombatRole.Healer)
		{
			return Lang.CofferOfHealing;
		}
		if (Player.Job.GetUpgradedJob().EqualsAny(Job.BRD, Job.DNC, Job.MCH, Job.NIN, Job.VPR))
		{
			return Lang.CofferOfAiming;
		}
		ClassJob value = ((ICharacter)Player.Object).ClassJob.Value;
		if (value.Role == 3)
		{
			return Lang.CofferOfCasting;
		}
		if (((ICharacter)(object)Player.Object).GetRole() == CombatRole.DPS)
		{
			return Lang.CofferOfStriking;
		}
		return null;
	}

	internal static bool TrySelectCoffer(List<ReaderJournalResult.OptionalReward> data, out int index)
	{
		List<int> list = new List<int>();
		string[] array = DetermineAccessoryCoffer();
		string[] array2 = DetermineGearCoffer();
		for (int i = 0; i < data.Count; i++)
		{
			if (array2 != null && data[i].Name.ContainsAny(StringComparison.OrdinalIgnoreCase, array2))
			{
				PluginLog.Information("Gear string was " + array2.Print());
				index = i;
				return true;
			}
			if (array != null && data[i].Name.ContainsAny(StringComparison.OrdinalIgnoreCase, array2))
			{
				PluginLog.Information("Accessory string was " + array2.Print());
				index = i;
				return true;
			}
		}
		for (int j = 0; j < data.Count; j++)
		{
			ReaderJournalResult.OptionalReward optionalReward = data[j];
			if (CofferIcons.Contains(optionalReward.IconID))
			{
				list.Add(j);
			}
		}
		if (list.Count > 0)
		{
			index = list[Random.Next(list.Count)];
			return true;
		}
		index = 0;
		return false;
	}

	internal static bool TrySelectGil(List<ReaderJournalResult.OptionalReward> data, out int index)
	{
		for (int i = 0; i < data.Count; i++)
		{
			ReaderJournalResult.OptionalReward optionalReward = data[i];
			if (GilIcons.Contains(optionalReward.IconID))
			{
				index = i;
				return true;
			}
		}
		index = 0;
		return false;
	}

	internal static bool TrySelectHighestVendorValue(List<ReaderJournalResult.OptionalReward> data, out int index)
	{
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		uint num = 0u;
		index = 0;
		for (int i = 0; i < data.Count; i++)
		{
			ReaderJournalResult.OptionalReward optionalReward = data[i];
			Nullable rowOrDefault = Svc.Data.GetExcelSheet<Item>((Nullable)null, (string)null).GetRowOrDefault(optionalReward.ItemID);
			if (rowOrDefault.HasValue)
			{
				Item value = rowOrDefault.Value;
				if (value.PriceLow * optionalReward.Amount > num)
				{
					index = i;
					value = rowOrDefault.Value;
					num = value.PriceLow * optionalReward.Amount;
				}
			}
		}
		return num != 0;
	}

	internal static bool TrySelectCurrentJobItem(List<ReaderJournalResult.OptionalReward> data, out int index)
	{
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		//IL_0059: Unknown result type (might be due to invalid IL or missing references)
		//IL_006f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0074: Unknown result type (might be due to invalid IL or missing references)
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0081: Unknown result type (might be due to invalid IL or missing references)
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0090: Unknown result type (might be due to invalid IL or missing references)
		List<int> list = new List<int>();
		if (Player.Available)
		{
			for (int i = 0; i < data.Count; i++)
			{
				ReaderJournalResult.OptionalReward optionalReward = data[i];
				Nullable rowOrDefault = Svc.Data.GetExcelSheet<Item>((Nullable)null, (string)null).GetRowOrDefault(optionalReward.ItemID);
				if (!rowOrDefault.HasValue)
				{
					continue;
				}
				Item value = rowOrDefault.Value;
				if (value.ClassJobCategory.ValueNullable.HasValue)
				{
					value = rowOrDefault.Value;
					if (value.ClassJobCategory.Value.IsJobInCategory((Job)((ICharacter)Player.Object).ClassJob.RowId))
					{
						list.Add(i);
					}
				}
			}
		}
		if (list.Count > 0)
		{
			index = list[Random.Next(list.Count)];
			return true;
		}
		index = 0;
		return false;
	}

	internal static bool TrySelectHighQualityGear(List<ReaderJournalResult.OptionalReward> data, out int index)
	{
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		List<int> list = new List<int>();
		for (int i = 0; i < data.Count; i++)
		{
			ReaderJournalResult.OptionalReward optionalReward = data[i];
			Nullable rowOrDefault = Svc.Data.GetExcelSheet<Item>((Nullable)null, (string)null).GetRowOrDefault(optionalReward.ItemID);
			if (!optionalReward.IsHQ || !rowOrDefault.HasValue)
			{
				continue;
			}
			Item value = rowOrDefault.Value;
			Nullable valueNullable = value.ItemUICategory.ValueNullable;
			if (valueNullable.HasValue)
			{
				ItemUICategory valueOrDefault = valueNullable.GetValueOrDefault();
				if (valueOrDefault.RowId.EqualsAny(GearCats))
				{
					list.Add(i);
				}
			}
		}
		if (list.Count > 0)
		{
			index = list[Random.Next(list.Count)];
			return true;
		}
		index = 0;
		return false;
	}
}
