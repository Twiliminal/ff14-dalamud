using System.Runtime.CompilerServices;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.NativeWrapper;
using Dalamud.Plugin.Services;
using ECommons.DalamudServices;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace TextAdvance.Executors;

internal static class ExecSkipTalk
{
	[CompilerGenerated]
	private static class <>O
	{
		public static AddonEventDelegate <0>__Click;
	}

	internal static bool IsEnabled;

	internal static void Init()
	{
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Expected Obj, but got Unknown
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Expected Obj, but got Unknown
		IAddonLifecycle addonLifecycle = Svc.AddonLifecycle;
		AddonEventDelegate val = <>O.<0>__Click;
		if (val == null)
		{
			AddonEventDelegate val2 = Click;
			<>O.<0>__Click = val2;
			val = val2;
		}
		addonLifecycle.RegisterListener((AddonEvent)1, "Talk", val);
		IAddonLifecycle addonLifecycle2 = Svc.AddonLifecycle;
		AddonEventDelegate val3 = <>O.<0>__Click;
		if (val3 == null)
		{
			AddonEventDelegate val4 = Click;
			<>O.<0>__Click = val4;
			val3 = val4;
		}
		addonLifecycle2.RegisterListener((AddonEvent)3, "Talk", val3);
	}

	internal static void Shutdown()
	{
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Expected Obj, but got Unknown
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Expected Obj, but got Unknown
		IAddonLifecycle addonLifecycle = Svc.AddonLifecycle;
		AddonEventDelegate val = <>O.<0>__Click;
		if (val == null)
		{
			AddonEventDelegate val2 = Click;
			<>O.<0>__Click = val2;
			val = val2;
		}
		addonLifecycle.UnregisterListener((AddonEvent)1, "Talk", val);
		IAddonLifecycle addonLifecycle2 = Svc.AddonLifecycle;
		AddonEventDelegate val3 = <>O.<0>__Click;
		if (val3 == null)
		{
			AddonEventDelegate val4 = Click;
			<>O.<0>__Click = val4;
			val3 = val4;
		}
		addonLifecycle2.UnregisterListener((AddonEvent)3, "Talk", val3);
	}

	private static void Click(AddonEvent type, AddonArgs args)
	{
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		if (IsEnabled && ((AtkUnitBase)args.Addon.Address).IsVisible)
		{
			new AddonMaster.Talk(AtkUnitBasePtr.op_Implicit(args.Addon)).Click();
		}
	}
}
