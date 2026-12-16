using System;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Microsoft.Extensions.Logging;

namespace Questionable.Controller.GameUi;

internal sealed class CreditsController : IDisposable
{
	private readonly IAddonLifecycle _addonLifecycle;

	private readonly ILogger<CreditsController> _logger;

	public CreditsController(IAddonLifecycle addonLifecycle, ILogger<CreditsController> logger)
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Expected Obj, but got Unknown
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Expected Obj, but got Unknown
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Expected Obj, but got Unknown
		_addonLifecycle = addonLifecycle;
		_logger = logger;
		_addonLifecycle.RegisterListener((AddonEvent)1, "CreditScroll", (AddonEventDelegate)CreditScrollPostSetup);
		_addonLifecycle.RegisterListener((AddonEvent)1, "Credit", (AddonEventDelegate)CreditPostSetup);
		_addonLifecycle.RegisterListener((AddonEvent)1, "CreditPlayer", (AddonEventDelegate)CreditPlayerPostSetup);
	}

	public void Dispose()
	{
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Expected Obj, but got Unknown
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Expected Obj, but got Unknown
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Expected Obj, but got Unknown
		_addonLifecycle.UnregisterListener((AddonEvent)1, "CreditPlayer", (AddonEventDelegate)CreditPlayerPostSetup);
		_addonLifecycle.UnregisterListener((AddonEvent)1, "Credit", (AddonEventDelegate)CreditPostSetup);
		_addonLifecycle.UnregisterListener((AddonEvent)1, "CreditScroll", (AddonEventDelegate)CreditScrollPostSetup);
	}

	private unsafe void CreditScrollPostSetup(AddonEvent type, AddonArgs args)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		_logger.LogInformation("Closing Credits sequence");
		AtkUnitBase* address = (AtkUnitBase*)args.Addon.Address;
		((AtkUnitBase)address).FireCallbackInt(-2);
	}

	private unsafe void CreditPostSetup(AddonEvent type, AddonArgs args)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		_logger.LogInformation("Closing Credits sequence");
		AtkUnitBase* address = (AtkUnitBase*)args.Addon.Address;
		((AtkUnitBase)address).FireCallbackInt(-2);
	}

	private unsafe void CreditPlayerPostSetup(AddonEvent type, AddonArgs args)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		_logger.LogInformation("Closing CreditPlayer");
		AtkUnitBase* address = (AtkUnitBase*)args.Addon.Address;
		((AtkUnitBase)address).Close(true);
	}
}
