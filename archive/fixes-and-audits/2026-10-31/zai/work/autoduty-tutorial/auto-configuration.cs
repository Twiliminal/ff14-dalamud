using System;
using System.Collections.Generic;
using System.Numerics;
using AutoDuty.Data;
using AutoDuty.Helpers;
using AutoDuty.Multibox;
using AutoDuty.Windows;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using ECommons;
using ECommons.Configuration;
using ECommons.ExcelServices;
using ECommons.IPC.Subscribers.AutoRetainer;
using ECommons.IPC.Subscribers.RotationSolverReborn;
using Serilog.Events;
using WrathCombo.API.Enum;

namespace AutoDuty.Configurations;

[Serializable]
[Obsolete("Use ConfigurationProfileV2 instead")]
public class Configuration
{
	public HashSet<string> DoNotUpdatePathFiles = new HashSet<string>();

	public Dictionary<uint, Dictionary<string, Enums.JobWithRole>?> PathSelectionsByPath = new Dictionary<uint, Dictionary<string, Enums.JobWithRole>>();

	public bool AutoScroll = true;

	public LogEventLevel LogEventLevel = (LogEventLevel)1;

	internal Enums.AutoDutyMode autoDutyModeEnum;

	public int LoopTimes = 1;

	internal Enums.DutyMode dutyModeEnum = Enums.DutyMode.Support;

	public bool Unsynced;

	public bool HideUnavailableDuties;

	public bool PreferTrustOverSupportLeveling;

	public bool SquadronAssignLowestMembers = true;

	public bool ShowMainWindowOnStartup;

	internal bool showOverlay = true;

	internal bool hideOverlayWhenStopped;

	internal bool lockOverlay;

	internal bool overlayNoBG;

	public bool OverlayAnchorBottom;

	public bool ShowDutyLoopText = true;

	public bool ShowActionText = true;

	public bool UseSliderInputs;

	public bool OverrideOverlayButtons = true;

	public bool GotoButton = true;

	public bool TurninButton = true;

	public bool DesynthButton = true;

	public bool ExtractButton = true;

	public bool RepairButton = true;

	public bool EquipButton = true;

	public bool CofferButton = true;

	public bool TTButton = true;

	public bool AutoExitDuty = true;

	public bool OnlyExitWhenDutyDone;

	public bool AutoManageRotationPluginState = true;

	public Enums.RotationPlugin rotationPlugin = Enums.RotationPlugin.All;

	public DPSRotationMode Wrath_TargetingTank = DPSRotationMode.Highest_Max;

	public DPSRotationMode Wrath_TargetingNonTank = DPSRotationMode.Lowest_Current;

	public RotationSolverRebornIPC.TargetHostileType RSR_TargetHostileType;

	public RotationSolverRebornIPC.TargetingType RSR_TargetingTypeTank = RotationSolverRebornIPC.TargetingType.HighHP;

	public RotationSolverRebornIPC.TargetingType RSR_TargetingTypeNonTank = RotationSolverRebornIPC.TargetingType.LowHP;

	internal bool autoManageBossModAISettings = true;

	public bool HideBossModAIConfig;

	public bool BM_UpdatePresetsAutomatically = true;

	internal bool maxDistanceToTargetRoleBased = true;

	public float MaxDistanceToTargetFloat = 2.6f;

	public float MaxDistanceToTargetAoEFloat = 12f;

	internal bool positionalRoleBased = true;

	public float MaxDistanceToTargetRoleMelee = 2.6f;

	public float MaxDistanceToTargetRoleRanged = 10f;

	internal bool positionalAvarice = true;

	public Enums.Positional PositionalEnum;

	public bool AutoManageVnavAlignCamera = true;

	public bool LootTreasure = true;

	public Enums.LootMethod LootMethodEnum;

	public bool LootBossTreasureOnly;

	public int TreasureCofferScanDistance = 25;

	public bool RebuildNavmeshOnStuck = true;

	public byte RebuildNavmeshAfterStuckXTimes = 5;

	public int MinStuckTime = 500;

	public bool StuckOnStep = true;

	public bool stuckReturn = true;

	public int StuckReturnX = 10;

	public bool PathDrawEnabled;

	public int PathDrawStepCount = 5;

	public bool DisableRenderWhileActive;

	public bool OverridePartyValidation;

	public bool UsingAlternativeRotationPlugin;

	public bool UsingAlternativeMovementPlugin;

	public bool UsingAlternativeBossPlugin;

	public bool TreatUnsyncAsW2W = true;

	public Enums.JobWithRole W2WJobs = Enums.JobWithRole.Tanks;

	public bool EnablePreLoopActions = true;

	public bool ExecuteCommandsPreLoop;

	public List<string> CustomCommandsPreLoop = new List<string>();

	public bool RetireMode;

	public Enums.RetireLocation RetireLocationEnum;

	public List<Vector3> PersonalHomeEntrancePath = new List<Vector3>();

	public List<Vector3> FCEstateEntrancePath = new List<Vector3>();

	public bool AutoEquipRecommendedGear;

	public Enums.GearsetUpdateSource AutoEquipRecommendedGearSource;

	public bool AutoEquipRecommendedGearGearsetterOldToInventory;

	public bool AutoRepair;

	public uint AutoRepairPct = 50u;

	public bool AutoRepairSelf;

	public RepairNPCHelper.RepairNpcData? PreferredRepairNPC;

	public bool AutoConsume;

	public bool AutoConsumeIgnoreStatus;

	public int AutoConsumeTime = 29;

	public List<KeyValuePair<ushort, ConsumeItemsLoopActionConfig.ConsumableItem>> AutoConsumeItemsList = new List<KeyValuePair<ushort, ConsumeItemsLoopActionConfig.ConsumableItem>>();

	public bool EnableBetweenLoopActions = true;

	public bool ExecuteBetweenLoopActionLastLoop;

	public int WaitTimeBeforeAfterLoopActions;

	public bool ExecuteCommandsBetweenLoop;

	public List<string> CustomCommandsBetweenLoop = new List<string>();

	public bool AutoExtract;

	public bool AutoOpenCoffers;

	public byte? AutoOpenCoffersGearset;

	public bool AutoOpenCoffersBlacklistUse;

	public Dictionary<uint, string> AutoOpenCoffersBlacklist = new Dictionary<uint, string>();

	internal bool autoExtractAll;

	internal bool autoDesynth;

	internal bool autoDesynthSkillUp;

	public int AutoDesynthSkillUpLimit = 50;

	public bool AutoDesynthNQOnly;

	public bool AutoDesynthNoGearset = true;

	public ulong AutoDesynthCategories = 1uL;

	internal bool autoGCTurnin;

	public int AutoGCTurninSlotsLeft = 5;

	public bool AutoGCTurninSlotsLeftBool;

	public bool AutoGCTurninUseTicket;

	public bool ArmoireEntrust;

	public bool GlamourChestEntrust;

	public bool TripleTriadRegister;

	public bool TripleTriadSell;

	public int TripleTriadSellMinItemCount = 1;

	public int TripleTriadSellMinSlotCount = 1;

	public bool DiscardItems;

	public bool EnableAutoRetainer;

	public Enums.SummoningBellLocations PreferredSummoningBellEnum;

	public long AutoRetainer_RemainingTime;

	public bool EnableAutoRetainerMultiMode;

	public MultiModeType AutoRetainerMultiModeType = MultiModeType.Everything;

	public bool EnableTerminationActions = true;

	public bool StopLevel;

	public int StopLevelInt = 1;

	public bool StopNoRestedXP;

	public bool StopItemQty;

	public bool StopItemAll;

	public Dictionary<uint, KeyValuePair<string, int>> StopItemQtyItemDictionary = new Dictionary<uint, KeyValuePair<string, int>>();

	public int StopItemQtyInt = 1;

	public bool StopWhenDutyGathered;

	public bool TerminationBLUSpellsEnabled;

	public List<uint> TerminationBLUSpells = new List<uint>();

	public bool TerminationBLUSpellsAll;

	public bool TerminationInventoryFree;

	public int TerminationInventoryFreeSlots;

	public bool TerminationiLvl;

	public int TerminationiLvlInt;

	public bool ExecuteCommandsTermination;

	public List<string> CustomCommandsTermination = new List<string>();

	public bool PlayEndSound;

	public bool CustomSound;

	public float CustomSoundVolume = 0.5f;

	public Enums.Sounds SoundEnum;

	public string SoundPath = "";

	public Enums.TerminationMode TerminationMethodEnum;

	public bool TerminationKeepActive = true;

	public Enums.TrustMemberName?[] SelectedTrustMembers = new Enums.TrustMemberName?[3];

	public Enums.AutoDutyMode AutoDutyModeEnum
	{
		get
		{
			return autoDutyModeEnum;
		}
		set
		{
			autoDutyModeEnum = value;
			AutoDuty.Plugin.CurrentTerritoryContent = null;
			MainTab.DutySelected = null;
			AutoDuty.Plugin.LevelingModeEnum = Enums.LevelingMode.None;
		}
	}

	public Enums.DutyMode DutyModeEnum
	{
		get
		{
			if (AutoDutyModeEnum == Enums.AutoDutyMode.Playlist)
			{
				return AutoDuty.Plugin.PlaylistCurrentEntry?.DutyMode ?? dutyModeEnum;
			}
			return dutyModeEnum;
		}
		set
		{
			dutyModeEnum = value;
			AutoDuty.Plugin.CurrentTerritoryContent = null;
			MainTab.DutySelected = null;
			AutoDuty.Plugin.LevelingModeEnum = Enums.LevelingMode.None;
		}
	}

	public bool ShowOverlay
	{
		get
		{
			return showOverlay;
		}
		set
		{
			showOverlay = value;
			Overlay overlay = AutoDuty.Plugin.Overlay;
			if (overlay != null)
			{
				((Window)overlay).IsOpen = value;
			}
		}
	}

	public bool HideOverlayWhenStopped
	{
		get
		{
			return hideOverlayWhenStopped;
		}
		set
		{
			hideOverlayWhenStopped = value;
			if (AutoDuty.Plugin.Overlay != null)
			{
				SchedulerHelper.ScheduleAction("LockOverlaySetter", () =>
				{
					((Window)AutoDuty.Plugin.Overlay).IsOpen = !value || AutoDuty.Plugin.States.HasAnyFlag(Enums.PluginState.Looping, Enums.PluginState.Navigating);
				}, () => AutoDuty.Plugin.Overlay != null);
			}
		}
	}

	public bool LockOverlay
	{
		get
		{
			return lockOverlay;
		}
		set
		{
			lockOverlay = value;
			if (value)
			{
				SchedulerHelper.ScheduleAction("LockOverlaySetter", () =>
				{
					//IL_000a: Unknown result type (might be due to invalid IL or missing references)
					//IL_002c: Unknown result type (might be due to invalid IL or missing references)
					//IL_0032: Unknown result type (might be due to invalid IL or missing references)
					if (!((Enum)((Window)AutoDuty.Plugin.Overlay).Flags).HasFlag((Enum)(object)(ImGuiWindowFlags)4))
					{
						Overlay overlay = AutoDuty.Plugin.Overlay;
						((Window)overlay).Flags = (ImGuiWindowFlags)(((Window)overlay).Flags | 4);
					}
				}, () => AutoDuty.Plugin.Overlay != null);
				return;
			}
			SchedulerHelper.ScheduleAction("LockOverlaySetter", () =>
			{
				//IL_000a: Unknown result type (might be due to invalid IL or missing references)
				//IL_002c: Unknown result type (might be due to invalid IL or missing references)
				//IL_0032: Unknown result type (might be due to invalid IL or missing references)
				if (((Enum)((Window)AutoDuty.Plugin.Overlay).Flags).HasFlag((Enum)(object)(ImGuiWindowFlags)4))
				{
					Overlay overlay = AutoDuty.Plugin.Overlay;
					((Window)overlay).Flags = (ImGuiWindowFlags)(((Window)overlay).Flags - 4);
				}
			}, () => AutoDuty.Plugin.Overlay != null);
		}
	}

	public bool OverlayNoBG
	{
		get
		{
			return overlayNoBG;
		}
		set
		{
			overlayNoBG = value;
			if (value)
			{
				SchedulerHelper.ScheduleAction("OverlayNoBGSetter", () =>
				{
					//IL_000a: Unknown result type (might be due to invalid IL or missing references)
					//IL_0030: Unknown result type (might be due to invalid IL or missing references)
					//IL_003a: Unknown result type (might be due to invalid IL or missing references)
					if (!((Enum)((Window)AutoDuty.Plugin.Overlay).Flags).HasFlag((Enum)(object)(ImGuiWindowFlags)128))
					{
						Overlay overlay = AutoDuty.Plugin.Overlay;
						((Window)overlay).Flags = (ImGuiWindowFlags)(((Window)overlay).Flags | 0x80);
					}
				}, () => AutoDuty.Plugin.Overlay != null);
				return;
			}
			SchedulerHelper.ScheduleAction("OverlayNoBGSetter", () =>
			{
				//IL_000a: Unknown result type (might be due to invalid IL or missing references)
				//IL_0030: Unknown result type (might be due to invalid IL or missing references)
				//IL_003a: Unknown result type (might be due to invalid IL or missing references)
				if (((Enum)((Window)AutoDuty.Plugin.Overlay).Flags).HasFlag((Enum)(object)(ImGuiWindowFlags)128))
				{
					Overlay overlay = AutoDuty.Plugin.Overlay;
					((Window)overlay).Flags = (ImGuiWindowFlags)(((Window)overlay).Flags - 128);
				}
			}, () => AutoDuty.Plugin.Overlay != null);
		}
	}

	public bool Wrath_AutoSetupJobs { get; set; } = true;

	public bool AutoManageBossModAISettings
	{
		get
		{
			return autoManageBossModAISettings;
		}
		set
		{
			autoManageBossModAISettings = value;
			HideBossModAIConfig = !value;
		}
	}

	public bool MaxDistanceToTargetRoleBased
	{
		get
		{
			return maxDistanceToTargetRoleBased;
		}
		set
		{
			maxDistanceToTargetRoleBased = value;
			if (value)
			{
				SchedulerHelper.ScheduleAction("MaxDistanceToTargetRoleBasedBMRoleChecks", () =>
				{
					AutoDuty.BMRoleChecks();
				}, () => PlayerHelper.IsReady);
			}
		}
	}

	public bool PositionalRoleBased
	{
		get
		{
			return positionalRoleBased;
		}
		set
		{
			positionalRoleBased = value;
			if (value)
			{
				SchedulerHelper.ScheduleAction("PositionalRoleBasedBMRoleChecks", () =>
				{
					AutoDuty.BMRoleChecks();
				}, () => PlayerHelper.IsReady);
			}
		}
	}

	public bool StuckReturn
	{
		get
		{
			if (stuckReturn)
			{
				return !MultiboxUtility.Config.MultiBox;
			}
			return false;
		}
		set
		{
			stuckReturn = value;
		}
	}

	public bool LevelingListExperimentalEntries
	{
		get;
		set
		{
			if (field != value)
			{
				LevelingHelper.ResetLevelingDuties();
			}
			field = value;
		}
	}

	public bool AutoExtractAll
	{
		get
		{
			return autoExtractAll;
		}
		set
		{
			autoExtractAll = value;
		}
	}

	public bool AutoDesynth
	{
		get
		{
			return autoDesynth;
		}
		set
		{
			autoDesynth = value;
			if (value && !AutoDesynthSkillUp)
			{
				AutoGCTurnin = false;
			}
		}
	}

	public bool AutoDesynthSkillUp
	{
		get
		{
			return autoDesynthSkillUp;
		}
		set
		{
			autoDesynthSkillUp = value;
			if (!value && AutoGCTurnin)
			{
				AutoDesynth = false;
			}
		}
	}

	public bool AutoGCTurnin
	{
		get
		{
			return autoGCTurnin;
		}
		set
		{
			autoGCTurnin = value;
			if (value && !AutoDesynthSkillUp)
			{
				AutoDesynth = false;
			}
		}
	}

	public bool IsW2W(Job? job = null, bool? unsync = null)
	{
		Job valueOrDefault = job.GetValueOrDefault();
		if (!job.HasValue)
		{
			valueOrDefault = PlayerHelper.GetJob();
			job = valueOrDefault;
		}
		if (W2WJobs.HasJob(job.Value))
		{
			return true;
		}
		bool valueOrDefault2 = unsync == true;
		if (!unsync.HasValue)
		{
			valueOrDefault2 = Unsynced && DutyModeEnum.EqualsAny(Enums.DutyMode.Raid, Enums.DutyMode.Regular, Enums.DutyMode.Trial);
			unsync = valueOrDefault2;
		}
		if (!MultiboxUtility.Config.MultiBox)
		{
			if (unsync.Value)
			{
				return TreatUnsyncAsW2W;
			}
			return false;
		}
		return true;
	}

	public static void Save()
	{
		if (!ConfigOverrideHelper.HasOverrides)
		{
			EzConfig.Save();
		}
	}

	public Configuration()
	{
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
	}
}
