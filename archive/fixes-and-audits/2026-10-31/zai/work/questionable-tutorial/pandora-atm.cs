using System;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.Automation;
using ECommons.DalamudServices;
using ECommons.Interop;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FFXIVClientStructs.Interop;
using PandorasBox.FeaturesSetup;

namespace PandorasBox.Features.Other;

internal class ATMSolver : Feature
{
	private Random random = new Random();

	private bool hasDirectChat;

	public override string Name { get; } = "Auto Active Time Maneuver";

	public override string Description { get; } = "Automatically hits a button or mashes for you when the ATM is on screen.";

	public override FeatureType FeatureType => FeatureType.Other;

	private long Throttler { get; set; } = Environment.TickCount64;

	public override void Enable()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected Obj, but got Unknown
		Svc.Framework.Update += RunFeature;
		base.Enable();
	}

	private unsafe void RunFeature(IFramework framework)
	{
		if ((GenericHelpers.TryGetAddonByName<AtkUnitBase>("QTE", out AtkUnitBase* AddonPtr) && ((AtkUnitBase)AddonPtr).IsVisible) || (GenericHelpers.TryGetAddonByName<AtkUnitBase>("QTE", out AtkUnitBase* AddonPtr2) && ((AtkUnitBase)AddonPtr2).IsVisible))
		{
			DisableDirectChatIfNeeded();
			if (Environment.TickCount64 >= Throttler)
			{
				if (ChatLogIsFocused())
				{
					WindowsKeypress.SendKeypress(LimitedKeys.Escape);
				}
				WindowsKeypress.SendKeypress(LimitedKeys.A);
				Throttler = Environment.TickCount64 + random.Next(25, 50);
			}
		}
		else
		{
			EnableDirectChatIfNeeded();
		}
	}

	private unsafe bool ChatLogIsFocused()
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		Span<Pointer<AtkUnitBase>> entries = ((AtkUnitList)(&((AtkUnitManager)(&((RaptureAtkUnitManager)((AtkStage)AtkStage.Instance()).RaptureAtkUnitManager).AtkUnitManager)).FocusedUnitsList)).Entries;
		for (int i = 0; i < entries.Length; i++)
		{
			Pointer<AtkUnitBase> val = entries[i];
			if (val.Value != null && ((AtkUnitBase)val.Value).NameString == "ChatLog")
			{
				return true;
			}
		}
		return false;
	}

	private void EnableDirectChatIfNeeded()
	{
		if (hasDirectChat)
		{
			Svc.GameConfig.UiControl.Set("DirectChat", true);
			hasDirectChat = false;
		}
	}

	private void DisableDirectChatIfNeeded()
	{
		if (Svc.GameConfig.UiControl.GetBool("DirectChat"))
		{
			Svc.GameConfig.UiControl.Set("DirectChat", false);
			hasDirectChat = true;
		}
	}

	public override void Disable()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected Obj, but got Unknown
		Svc.Framework.Update -= RunFeature;
		base.Disable();
	}
}
