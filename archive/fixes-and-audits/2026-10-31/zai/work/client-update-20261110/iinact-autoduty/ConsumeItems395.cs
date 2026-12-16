using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AutoDuty.Helpers;
using AutoDuty.Managers;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using ECommons;
using ECommons.DalamudServices;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;

namespace AutoDuty.Configurations;

public class ConsumeItemsLoopActionConfig : LoopActionConfig<ConsumeItemsLoopActionConfig>
{
	[JsonObject(/*Could not decode attribute arguments.*/)]
	public class ConsumableItem
	{
		public uint ItemId;

		public string Name = string.Empty;

		public bool CanBeHq;

		public ushort StatusId;
	}

	private static string consumableItemsItemNameInput;

	private static ConsumableItem consumableItemsSelectedItem;

	public override string? HelpText => Loc.Get("LoopActions.ConsumeItems.AutoConsumeHelp");

	public override string OverlayName => Loc.Get("Overlay.Button.ConsumeItems");

	[JsonProperty]
	public bool AutoConsumeIgnoreStatus { get; set; }

	[JsonProperty]
	public int AutoConsumeTime { get; set; } = 29;

	[JsonProperty]
	public List<KeyValuePair<ushort, ConsumableItem>> AutoConsumeItemsList { get; set; } = new List<KeyValuePair<ushort, ConsumableItem>>();

	private static List<ConsumableItem> ConsumableItems { get; }

	static ConsumeItemsLoopActionConfig()
	{
		List<ConsumableItem> list = new List<ConsumableItem>();
		list.AddRange(((IEnumerable<Item>)Svc.Data.GetExcelSheet<Item>((Nullable)null, (string)null)).Where((Item x) =>
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_0023: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_008a: Unknown result type (might be due to invalid IL or missing references)
			//IL_008f: Unknown result type (might be due to invalid IL or missing references)
			//IL_004a: Unknown result type (might be due to invalid IL or missing references)
			//IL_004f: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
			//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
			bool flag = !((object)x.Name/*cast due to constrained. prefix*/).ToString().IsNullOrEmpty();
			bool flag2;
			if (flag)
			{
				Nullable valueNullable = x.ItemUICategory.ValueNullable;
				uint? num;
				if (!valueNullable.HasValue)
				{
					num = null;
				}
				else
				{
					ItemUICategory valueOrDefault = valueNullable.GetValueOrDefault();
					num = valueOrDefault.RowId;
				}
				uint? num2 = num;
				if (num2.HasValue)
				{
					uint valueOrDefault2 = num2.GetValueOrDefault();
					if (valueOrDefault2 - 44 <= 2)
					{
						flag2 = true;
						goto IL_0080;
					}
				}
				flag2 = false;
				goto IL_0080;
			}
			goto IL_0083;
			IL_00f2:
			bool flag3 = flag2;
			goto IL_00f5;
			IL_0080:
			flag = flag2;
			goto IL_0083;
			IL_00f5:
			return flag3;
			IL_0083:
			flag3 = flag;
			if (flag3)
			{
				Nullable valueNullable2 = x.ItemAction.ValueNullable;
				ushort? num3;
				if (!valueNullable2.HasValue)
				{
					num3 = null;
				}
				else
				{
					ItemAction valueOrDefault3 = valueNullable2.GetValueOrDefault();
					num3 = valueOrDefault3.Data[0];
				}
				ushort? num4 = num3;
				if (num4.HasValue)
				{
					ushort valueOrDefault4 = num4.GetValueOrDefault();
					if ((uint)(valueOrDefault4 - 48) <= 1u)
					{
						flag2 = true;
						goto IL_00f2;
					}
				}
				flag2 = false;
				goto IL_00f2;
			}
			goto IL_00f5;
		}).Select((Item x) =>
		{
			//IL_0008: Unknown result type (might be due to invalid IL or missing references)
			//IL_000d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0010: Unknown result type (might be due to invalid IL or missing references)
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			//IL_0018: Unknown result type (might be due to invalid IL or missing references)
			//IL_001d: Unknown result type (might be due to invalid IL or missing references)
			//IL_003b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0040: Unknown result type (might be due to invalid IL or missing references)
			ConsumableItem consumableItem = new ConsumableItem();
			ItemAction value = x.ItemAction.Value;
			consumableItem.StatusId = value.Data[0];
			consumableItem.ItemId = x.RowId;
			consumableItem.Name = ((object)x.Name/*cast due to constrained. prefix*/).ToString();
			consumableItem.CanBeHq = x.CanBeHq;
			return consumableItem;
		}));
		list.Add(new ConsumableItem
		{
			StatusId = 1086,
			ItemId = 14945u,
			Name = "Squadron Enlistment Manual",
			CanBeHq = false
		});
		list.Add(new ConsumableItem
		{
			StatusId = 1080,
			ItemId = 14948u,
			Name = "Squadron Battle Manual",
			CanBeHq = false
		});
		list.Add(new ConsumableItem
		{
			StatusId = 1081,
			ItemId = 14949u,
			Name = "Squadron Survival Manual",
			CanBeHq = false
		});
		list.Add(new ConsumableItem
		{
			StatusId = 1082,
			ItemId = 14950u,
			Name = "Squadron Engineering Manual",
			CanBeHq = false
		});
		list.Add(new ConsumableItem
		{
			StatusId = 1083,
			ItemId = 14951u,
			Name = "Squadron Spiritbonding Manual",
			CanBeHq = false
		});
		list.Add(new ConsumableItem
		{
			StatusId = 1084,
			ItemId = 14952u,
			Name = "Squadron Rationing Manual",
			CanBeHq = false
		});
		list.Add(new ConsumableItem
		{
			StatusId = 1085,
			ItemId = 14953u,
			Name = "Squadron Gear Maintenance Manual",
			CanBeHq = false
		});
		ConsumableItems = list;
		consumableItemsItemNameInput = "";
		consumableItemsSelectedItem = new ConsumableItem();
		LoopActionConfig<ConsumeItemsLoopActionConfig>.Name = "Consume Items";
		LoopActionConfig<ConsumeItemsLoopActionConfig>.LoopActionCategory = LoopActionCategory.Pre;
	}

	public ConsumeItemsLoopActionConfig()
	{
		EnabledOnlyWhenQueuing = true;
	}

	protected override void RunInternal(ref bool queue)
	{
		AutoDuty.Plugin.taskManager.Enqueue(() =>
		{
			Svc.Log.Debug("AutoConsume Action", Array.Empty<object>());
		});
		AutoConsumeItemsList.Each((KeyValuePair<ushort, ConsumableItem> x) =>
		{
			bool flag = InventoryHelper.IsItemAvailable(x.Value.ItemId, x.Value.CanBeHq);
			if (flag)
			{
				if (AutoConsumeIgnoreStatus)
				{
					AutoDuty.Plugin.taskManager.Enqueue(() => InventoryHelper.UseItemUntilAnimationLock(x.Value.ItemId, x.Value.CanBeHq), $"AutoConsume - {x.Value.Name} is available: {flag}");
				}
				else
				{
					AutoDuty.Plugin.taskManager.Enqueue(() => InventoryHelper.UseItemUntilStatus(x.Value.ItemId, x.Key, AutoConsumeTime * 60, x.Value.CanBeHq), $"AutoConsume - {x.Value.Name} is available: {flag}");
				}
			}
			AutoDuty.Plugin.taskManager.EnqueueDelay(50);
			AutoDuty.Plugin.taskManager.Enqueue(() => PlayerHelper.IsReadyFull, "AutoConsume-WaitPlayerIsReadyFull");
			AutoDuty.Plugin.taskManager.EnqueueDelay(250);
		});
	}

	public override void OnGuiSettings()
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0088: Unknown result type (might be due to invalid IL or missing references)
		//IL_008e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_010a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0124: Unknown result type (might be due to invalid IL or missing references)
		//IL_0133: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fe: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0187: Unknown result type (might be due to invalid IL or missing references)
		//IL_018c: Unknown result type (might be due to invalid IL or missing references)
		//IL_019b: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_02fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0312: Unknown result type (might be due to invalid IL or missing references)
		ImGui.Columns(2, ImU8String.op_Implicit("##AutoConsumeColumns"), true);
		bool autoConsumeIgnoreStatus = AutoConsumeIgnoreStatus;
		if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("LoopActions.ConsumeItems.IgnoreStatus")), ref autoConsumeIgnoreStatus))
		{
			AutoConsumeIgnoreStatus = autoConsumeIgnoreStatus;
			ConfigurationProfileV2.Save();
		}
		ImGuiComponents.HelpMarker(Loc.Get("LoopActions.ConsumeItems.IgnoreStatusHelp"));
		ImGui.NextColumn();
		ImGui.PushItemWidth(80f * ImGuiHelpers.GlobalScale);
		DisabledDisposable val = ImRaii.Disabled(AutoConsumeIgnoreStatus);
		ImU8String val3;
		try
		{
			int autoConsumeTime = AutoConsumeTime;
			ImU8String val2 = ImU8String.op_Implicit(Loc.Get("LoopActions.ConsumeItems.MinTimeRemaining"));
			val3 = default;
			if (ImGui.InputInt(val2, ref autoConsumeTime, 1, 0, val3, (ImGuiInputTextFlags)0))
			{
				AutoConsumeTime = Math.Clamp(autoConsumeTime, 0, 59);
				ConfigurationProfileV2.Save();
			}
			ImGuiComponents.HelpMarker(Loc.Get("LoopActions.ConsumeItems.MinTimeRemainingHelp"));
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		ImGui.PopItemWidth();
		val3 = default;
		ImGui.Columns(1, val3, true);
		ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - 115f * ImGuiHelpers.GlobalScale);
		if (ImGui.BeginCombo(ImU8String.op_Implicit("##SelectAutoConsumeItem"), ImU8String.op_Implicit(consumableItemsSelectedItem.Name), (ImGuiComboFlags)0))
		{
			ImGui.InputTextWithHint(ImU8String.op_Implicit(Loc.Get("LoopActions.ConsumeItems.ItemName")), ImU8String.op_Implicit(Loc.Get("LoopActions.ConsumeItems.ItemNameHint")), ref consumableItemsItemNameInput, 1000, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
			foreach (ConsumableItem item2 in ConsumableItems.Where((ConsumableItem x) => x.Name.Contains(consumableItemsItemNameInput, StringComparison.InvariantCultureIgnoreCase)))
			{
				val3 = new ImU8String(0, 1);
				val3.AppendFormatted<string>(item2.Name);
				if (ImGui.Selectable(val3, false, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					consumableItemsSelectedItem = item2;
				}
			}
			ImGui.EndCombo();
		}
		ImGui.PopItemWidth();
		ImGui.SameLine(0f, 5f);
		val = ImRaii.Disabled(consumableItemsSelectedItem == null);
		try
		{
			if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("LoopActions.ConsumeItems.AddItem")), default(Vector2)))
			{
				if (AutoConsumeItemsList.Any((KeyValuePair<ushort, ConsumableItem> x) => x.Key == consumableItemsSelectedItem.StatusId))
				{
					AutoConsumeItemsList.RemoveAll((KeyValuePair<ushort, ConsumableItem> x) => x.Key == consumableItemsSelectedItem.StatusId);
				}
				AutoConsumeItemsList.Add(new KeyValuePair<ushort, ConsumableItem>(consumableItemsSelectedItem.StatusId, consumableItemsSelectedItem));
				ConfigurationProfileV2.Save();
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		ListBoxDisposable val4 = ImRaii.ListBox(ImU8String.op_Implicit("##ConsumableItemList"), new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeightWithSpacing() * (float)AutoConsumeItemsList.Count + 5f));
		try
		{
			bool flag = false;
			KeyValuePair<ushort, ConsumableItem> item = default;
			foreach (KeyValuePair<ushort, ConsumableItem> autoConsumeItems in AutoConsumeItemsList)
			{
				ImU8String val5 = new ImU8String(0, 1);
				val5.AppendFormatted<string>(autoConsumeItems.Value.Name);
				ImGui.Selectable(val5, false, (ImGuiSelectableFlags)0, default(Vector2));
				if (ImGui.IsItemClicked((ImGuiMouseButton)1))
				{
					flag = true;
					item = autoConsumeItems;
				}
			}
			if (flag)
			{
				AutoConsumeItemsList.Remove(item);
				ConfigurationProfileV2.Save();
			}
		}
		finally
		{
			val4.Dispose();
		}
	}
}
