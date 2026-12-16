using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using ECommons.Configuration;
using ECommons.DalamudServices;
using ECommons.Interop;
using TextAdvance.Services;

namespace TextAdvance;

[Serializable]
public class Config : IEzConfig
{
	public HashSet<string> AutoEnableNames = new HashSet<string>();

	public Button TempEnableButton;

	public Button TempDisableButton;

	public TerritoryConfig MainConfig = new TerritoryConfig();

	public Dictionary<uint, TerritoryConfig> TerritoryConditions = new Dictionary<uint, TerritoryConfig>();

	public bool GlobalOverridesLocal;

	public bool EnableOverlay = true;

	public Vector2 OverlayOffset = new Vector2(0f, -10f);

	public bool NotifyDisableManualState;

	public bool NotifyDisableOnLogin;

	public bool QTIEnabled;

	public List<PickRewardMethod> PickRewardOrder;

	public bool PickRewardSilent;

	public bool ENpcFinder;

	public bool EObjFinder;

	public LimitedKeys FinderKey;

	public bool DontAutoDisable;

	public bool Navmesh;

	public bool NavmeshAutoInteract;

	public int Mount;

	public bool NavStatusChat;

	public bool DisplayFunding;

	public bool EnableFlight;

	public uint? AllowUnsafeOptions;

	public bool EnableTeleportToFlag;

	public bool QTAEnabledWhenTADisable;

	public bool QTAFinderEnabledWhenTADisable;

	public float AutoInteractMaxRadius;

	public bool UseSprintPeloton;

	public int Version { get; set; } = 2;

	public bool GetEnableQuestAccept()
	{
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			return ServiceManager.IPCProvider.ExternalConfig.Merge(MainConfig).EnableQuestAccept;
		}
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.EnableQuestAccept;
		}
		return MainConfig.EnableQuestAccept;
	}

	public bool GetEnableQuestComplete()
	{
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			return ServiceManager.IPCProvider.ExternalConfig.Merge(MainConfig).EnableQuestComplete;
		}
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.EnableQuestComplete;
		}
		return MainConfig.EnableQuestComplete;
	}

	public bool GetEnableRequestHandin()
	{
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			return ServiceManager.IPCProvider.ExternalConfig.Merge(MainConfig).EnableRequestHandin;
		}
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.EnableRequestHandin;
		}
		return MainConfig.EnableRequestHandin;
	}

	public bool GetEnableCutsceneEsc()
	{
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			return ServiceManager.IPCProvider.ExternalConfig.Merge(MainConfig).EnableCutsceneEsc;
		}
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.EnableCutsceneEsc;
		}
		return MainConfig.EnableCutsceneEsc;
	}

	public bool GetEnableCutsceneSkipConfirm()
	{
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			return ServiceManager.IPCProvider.ExternalConfig.Merge(MainConfig).EnableCutsceneSkipConfirm;
		}
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.EnableCutsceneSkipConfirm;
		}
		return MainConfig.EnableCutsceneSkipConfirm;
	}

	public bool GetEnableTalkSkip()
	{
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			return ServiceManager.IPCProvider.ExternalConfig.Merge(MainConfig).EnableTalkSkip;
		}
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.EnableTalkSkip;
		}
		return MainConfig.EnableTalkSkip;
	}

	public bool GetEnableRequestFill()
	{
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			return ServiceManager.IPCProvider.ExternalConfig.Merge(MainConfig).EnableRequestFill;
		}
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.EnableRequestFill;
		}
		return MainConfig.EnableRequestFill;
	}

	public Vector4 GetQTAQuestColor()
	{
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.QTIQuestColor;
		}
		return MainConfig.QTIQuestColor;
	}

	public bool GetQTAQuestTether()
	{
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.QTIQuestTether;
		}
		return MainConfig.QTIQuestTether;
	}

	public float GetQTAQuestThickness()
	{
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.QTIQuestThickness;
		}
		return MainConfig.QTIQuestThickness;
	}

	public bool GetQTAQuestHideWhenTargeted()
	{
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.QTIQuestHideWhenTargeted;
		}
		return MainConfig.QTIQuestHideWhenTargeted;
	}

	public bool GetQTAQuestEnabled()
	{
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.QTIQuestEnabled;
		}
		return MainConfig.QTIQuestEnabled;
	}

	public bool GetQTAlwaysEnabled()
	{
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.QTIAlwaysEnabled;
		}
		return MainConfig.QTIAlwaysEnabled;
	}

	public bool GetEnableRewardPick()
	{
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			return ServiceManager.IPCProvider.ExternalConfig.Merge(MainConfig).EnableRewardPick;
		}
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.EnableRewardPick;
		}
		return MainConfig.EnableRewardPick;
	}

	public bool GetEnableAutoInteract()
	{
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			return ServiceManager.IPCProvider.ExternalConfig.Merge(MainConfig).EnableAutoInteract;
		}
		if ((!GlobalOverridesLocal || !TextAdvance.P.Enabled) && TerritoryConditions.TryGetValue(Svc.ClientState.TerritoryType, out var value))
		{
			return value.EnableAutoInteract;
		}
		return MainConfig.EnableAutoInteract;
	}

	public Config()
	{
		int num = 5;
		List<PickRewardMethod> list = new List<PickRewardMethod>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<PickRewardMethod> span = CollectionsMarshal.AsSpan(list);
		span[0] = PickRewardMethod.Gear_coffer;
		span[1] = PickRewardMethod.High_quality_gear;
		span[2] = PickRewardMethod.Highest_vendor_value;
		span[3] = PickRewardMethod.Gil_sacks;
		span[4] = PickRewardMethod.Equipable_item_for_current_job;
		PickRewardOrder = list;
		FinderKey = LimitedKeys.LeftControlKey;
		DisplayFunding = true;
		AutoInteractMaxRadius = 10f;
		UseSprintPeloton = true;
		base..ctor();
	}
}
