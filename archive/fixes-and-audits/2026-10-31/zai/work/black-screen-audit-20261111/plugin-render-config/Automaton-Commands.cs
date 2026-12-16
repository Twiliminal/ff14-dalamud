using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ComplexTweaks.Attributes;
using ComplexTweaks.IPC;
using ComplexTweaks.Tasks;
using ComplexTweaks.TweakSystem;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using ECommons.Logging;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FFXIVClientStructs.Interop;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using clib.Extensions;
using clib.Services;
using clib.TaskSystem;
using clib.Utils;

namespace ComplexTweaks.Tweaks;

[Tweak(false, false, false, null)]
public class Commands : Tweak<CommandsConfiguration>
{
	private class GoToFlagTask : TaskBase
	{
		protected override async Task Execute()
		{
			await MoveToFlag(MovementConfig.Everything);
		}
	}

	private class LowerQualityAll : TaskBase
	{
		protected override async Task Execute()
		{
			foreach (ItemHandle i in InventoryManagerExtensions.GetHqItems(InventoryTypeExtensions.get_Bags()))
			{
				while (!i.LowerItemQuality())
				{
					await NextFrame();
				}
			}
		}
	}

	public override string Name => "Commands";

	public override string Description => "Miscellanous commands";

	[CommandHandler("/desynth", "Desynth an item by ID", "EnableDesynth", new string[] { })]
	internal unsafe void OnCommmandDesynth(string command, string arguments)
	{
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00db: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0101: Unknown result type (might be due to invalid IL or missing references)
		//IL_010e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0110: Unknown result type (might be due to invalid IL or missing references)
		if (!uint.TryParse(arguments, out var result))
		{
			return;
		}
		ItemHandle itemHandle = new ItemHandle(result);
		if (!itemHandle.TrySetItemLocation((ItemFlags)0))
		{
			DuoLog.Error($"Failed to find item {itemHandle} in inventory");
			return;
		}
		Item value = itemHandle.GameData.Value;
		if (value.Desynth == 0)
		{
			DuoLog.Error($"Item {itemHandle} is not desynthable");
			return;
		}
		((AgentSalvage)AgentSalvage.Instance()).SalvageItem(itemHandle.ItemLocation.GetInventoryItem(), 0, (byte)0);
		AtkValue val = new AtkValue();
		InlineArray2<AtkValue> buffer = default;
		buffer[0] = new AtkValue
		{
			Type = (AtkValueType)3,
			Int = 0
		};
		buffer[1] = new AtkValue
		{
			Type = (AtkValueType)2,
			Byte = 1
		};
		Span<AtkValue> span = buffer;
		((AgentInterface)(&((AgentSalvage)AgentSalvage.Instance()).AgentInterface)).ReceiveEvent(&val, SpanExtensions.GetPointer<AtkValue>(span, 0), 2u, 1uL);
	}

	[CommandHandler("/norender", "Toggle 3D rendering", "DisableRender", new string[] { })]
	internal unsafe void OnCommmandNoRender(string command, string arguments)
	{
		bool* is3DRenderingDisabled = &((Manager)Manager.Instance()).Is3DRenderingDisabled;
		*is3DRenderingDisabled = !(*is3DRenderingDisabled);
	}

	[CommandHandler("/equip", "Equip an item by ID", "EnableEquip", new string[] { })]
	internal void OnCommmandEquip(string _, string arguments)
	{
		//IL_0096: Unknown result type (might be due to invalid IL or missing references)
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		if (uint.TryParse(arguments, out var result))
		{
			ItemHandle itemHandle = new ItemHandle(result);
			if (!itemHandle.TrySetItemLocation((ItemFlags)0))
			{
				DuoLog.Error($"Failed to find item {result} in inventory");
				return;
			}
			if (itemHandle.CanEquip(out var errorMsg))
			{
				itemHandle.Equip();
				return;
			}
			IPluginLog log = Svc.Log;
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(23, 2);
			defaultInterpolatedStringHandler.AppendLiteral("Unable to equip item ");
			defaultInterpolatedStringHandler.AppendFormatted(itemHandle);
			defaultInterpolatedStringHandler.AppendLiteral(": ");
			LogMessage value = errorMsg.Value;
			defaultInterpolatedStringHandler.AppendFormatted<ReadOnlySeString>(value.Text);
			log.Warning(defaultInterpolatedStringHandler.ToStringAndClear(), Array.Empty<object>());
		}
	}

	[Requires(Ipc.Navmesh)]
	[CommandHandler(new string[] { "/gotoflag", "/gtf" }, "Goes to flag location", "EnableGoToFlag", new string[] { })]
	internal void OnGoToFlagCommand(string _, string __)
	{
		Svc.Automation.Start(new GoToFlagTask());
	}

	[Requires(Ipc.BossMod | Ipc.Navmesh)]
	[CommandHandler(new string[] { "/killflag", "/kf" }, "Goes to flag, kills hunt mob at destination.", "EnableKillFlag", new string[] { })]
	internal void OnCommandKillFlag(string _, string arguments)
	{
		Svc.Automation.Start(new KillFlag(arguments));
	}

	[CommandHandler("/lowerquality", "Lower the quality of an item by ID, or pass all", "EnableLowerQuality", new string[] { })]
	internal void OnCommmandLowerQuality(string _, string arguments)
	{
		if (!uint.TryParse(arguments, out var result) && arguments != "all")
		{
			return;
		}
		if (arguments == "all")
		{
			Svc.Automation.Start(new LowerQualityAll());
			return;
		}
		ItemHandle itemHandle = new ItemHandle(result);
		if (itemHandle != null && itemHandle.TrySetItemLocation((ItemFlags)1))
		{
			Log($"Lowering quality on item [{itemHandle}] in {itemHandle.ItemLocation}");
			itemHandle.LowerItemQuality();
		}
	}

	[CommandHandler(new string[] { "/tpf", "/tpflag" }, "Teleport to the aetheryte nearest your flag", "EnableTPFlag", new string[] { })]
	internal void OnCommmandTeleportFlag(string _, string __)
	{
		uint? num = Coords.FindClosestAetheryteToFlag(includeAethernet: false);
		if (num.HasValue)
		{
			uint valueOrDefault = num.GetValueOrDefault();
			ActionManagerExtensions.Teleport(valueOrDefault, 0);
		}
	}

	[CommandHandler("/travel", "Invoke world travel. Still have to be in a starting city.", "EnableTravel", new string[] { })]
	private unsafe void OnTravelCommand(string command, string arguments)
	{
		AgentWorldTravel.Instance()->Travel(arguments);
	}

	[CommandHandler("/item", "Use an item by ID", "EnableUseItem", new string[] { })]
	internal unsafe void OnCommandUseItem(string command, string arguments)
	{
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Invalid comparison between Unknown and I4
		if (uint.TryParse(arguments, out var result))
		{
			ActionManager* ptr = ActionManager.Instance();
			if (ptr != null)
			{
				((ActionManager)ptr).UseAction((ActionType)(((int)ItemUtil.GetBaseId(result).Item2 == 2000000) ? 3 : 2), result, 3758096384uL, 65535u, (UseActionMode)0, 0u, (bool*)null);
			}
		}
	}
}
