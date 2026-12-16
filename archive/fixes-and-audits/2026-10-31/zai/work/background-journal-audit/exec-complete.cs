using ECommons;
using ECommons.Automation.UIInput;
using ECommons.Logging;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace TextAdvance.Executors;

internal static class ExecQuestComplete
{
	internal unsafe static void Tick()
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("JournalResult", out AtkUnitBase* AddonPtr) && GenericHelpers.IsAddonReady(AddonPtr))
		{
			AtkComponentButton* componentButtonById = ((AtkUnitBase)AddonPtr).GetComponentButtonById(37u);
			if (((AtkComponentButton)componentButtonById).IsEnabled && EzThrottler.Throttle("JournalResultComplete"))
			{
				PluginLog.Debug("Completing quest");
				componentButtonById->ClickAddonButton(AddonPtr);
			}
		}
	}
}
