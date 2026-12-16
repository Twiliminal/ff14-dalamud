using ECommons;
using ECommons.Automation.UIInput;
using ECommons.Logging;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace TextAdvance.Executors;

internal static class ExecQuestAccept
{
	internal unsafe static void Tick()
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("JournalAccept", out AtkUnitBase* AddonPtr) && GenericHelpers.IsAddonReady(AddonPtr))
		{
			AtkComponentButton* componentButtonById = ((AtkUnitBase)AddonPtr).GetComponentButtonById(44u);
			if (((AtkComponentButton)componentButtonById).IsEnabled && EzThrottler.Throttle("JournalAcceptAccept"))
			{
				PluginLog.Debug("Accepting quest");
				componentButtonById->ClickAddonButton(AddonPtr);
			}
		}
	}
}
