using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using AutoDuty.Data;
using AutoDuty.Helpers;
using AutoDuty.IPC;
using AutoDuty.Managers;
using AutoDuty.Multibox;
using AutoDuty.Windows;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using ECommons;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using ECommons.IPC.Subscribers.RotationSolverReborn;
using ECommons.ImGuiMethods;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;
using Serilog.Events;
using WrathCombo.API.Enum;

namespace AutoDuty.Configurations;

[JsonObject(/*Could not decode attribute arguments.*/)]
public class ConfigurationProfileV2
{
	[JsonObject(/*Could not decode attribute arguments.*/)]
	public class MetaConfig(ConfigurationProfileV2 config)
	{
		[JsonObject(/*Could not decode attribute arguments.*/)]
		public class CrucibleConfig
		{
			public Enums.CrucibleDegree Degree { get; set; }

			public Enums.CrucibleTeamMode TeamMode { get; set; }

			public Enums.CrucibleLevelingMode LevelingMode { get; set; } = Enums.CrucibleLevelingMode.Minus_3;

			public List<uint> CustomTeam { get; set; } = new List<uint>();

			public List<CrucibleShopList> ShopLists { get; set; } = new List<CrucibleShopList>();

			public int ShopListIndex { get; set; }

			public List<uint> ShopGearOrder { get; set; } = new List<uint>();

			public List<BeastTierList> BeastTierLists { get; set; } = new List<BeastTierList>();

			public int BeastTierListIndex { get; set; }

			public bool FightPicks { get; set; } = true;

			public bool Loot { get; set; } = true;

			public bool Treasure { get; set; } = true;

			public bool Shop { get; set; } = true;

			public bool Rest { get; set; } = true;

			public bool Items { get; set; } = true;

			public bool RespectGearRequirements { get; set; } = true;

			public int RecommendedTeamCap
			{
				get;
				set
				{
					field = Math.Clamp(value, 3, 15);
				}
			} = 15;

			public int ClassificationLock { get; set; }
		}

		public interface ICrucibleList
		{
			string Name { get; set; }
		}

		[JsonObject(/*Could not decode attribute arguments.*/)]
		public class CrucibleShopList : ICrucibleList
		{
			[JsonObject(/*Could not decode attribute arguments.*/)]
			public class Entry
			{
				public required uint ID { get; set; }

				public bool Blocked { get; set; }

				[JsonIgnore]
				public CrucibleItemData.CrucibleItemCategory GetCategory => CrucibleItemData.GetCategoryOf(ID);

				public static implicit operator Entry(long id)
				{
					return (uint)id;
				}

				public static implicit operator Entry(uint id)
				{
					return new Entry
					{
						ID = id
					};
				}
			}

			public string Name { get; set; } = "Default";

			public List<Entry> Order { get; set; } = new List<Entry>();

			[JsonIgnore]
			public bool IsCompleted => CrucibleItemData.ShopItems.All((uint id) => Order.Any((Entry e) => e.ID == id));

			[JsonIgnore]
			public bool OrderChanged
			{
				get
				{
					if (CrucibleItemData.ShopItems.Length == Order.Count)
					{
						return CrucibleItemData.ShopItems.Where((uint id, int index) => id != Order[index].ID).Any();
					}
					return true;
				}
			}

			public CrucibleShopList CompleteList()
			{
				IEnumerable<uint> uints = Order.Select((Entry e) => e.ID);
				foreach (uint item in CrucibleItemData.ShopItems.Where((uint id) => !uints.Contains(id)).ToList())
				{
					Order.Add(item);
				}
				return this;
			}
		}

		[JsonIgnore]
		private readonly ConfigurationProfileV2 config = config;

		public Enums.DutyMode dutyModeEnum = Enums.DutyMode.Support;

		public Dictionary<uint, Dictionary<string, Enums.JobWithRole>?> PathSelectionsByPath { get; set; } = new Dictionary<uint, Dictionary<string, Enums.JobWithRole>>();

		public Enums.AutoDutyMode AutoDutyModeEnum
		{
			get;
			set
			{
				field = value;
				AutoDuty.Plugin.CurrentTerritoryContent = null;
				MainTab.DutySelected = null;
				AutoDuty.Plugin.LevelingModeEnum = Enums.LevelingMode.None;
			}
		}

		public int LoopTimes { get; set; } = 1;

		public Enums.DutyMode DutyModeEnum
		{
			get
			{
				if (AutoDutyModeEnum == Enums.AutoDutyMode.Playlist)
				{
					return AutoDuty.Plugin.PlaylistCurrentEntry?.DutyMode ?? dutyModeEnum;
				}
				return field;
			}
			set
			{
				field = value;
				AutoDuty.Plugin.CurrentTerritoryContent = null;
				MainTab.DutySelected = null;
				AutoDuty.Plugin.LevelingModeEnum = Enums.LevelingMode.None;
			}
		}

		public bool Unsynced { get; set; }

		public bool HideUnavailableDuties { get; set; }

		public bool PreferTrustOverSupportLeveling { get; set; }

		public bool SquadronAssignLowestMembers { get; set; } = true;

		public CrucibleConfig Crucible { get; set; } = new CrucibleConfig();

		public bool ShowMainWindowOnStartup { get; set; }

		public bool UseSliderInputs { get; set; }

		public bool LoopActionsOpenByDefault { get; set; } = true;
	}

	[JsonObject(/*Could not decode attribute arguments.*/)]
	public class LogConfig
	{
		[JsonIgnore]
		private readonly ConfigurationProfileV2 config;

		public bool AutoScroll { get; set; }

		public LogEventLevel LogEventLevel
		{
			[CompilerGenerated]
			get
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				return field;
			}
			[CompilerGenerated]
			set
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				//IL_0002: Unknown result type (might be due to invalid IL or missing references)
				field = value;
			}
		}

		public LogConfig(ConfigurationProfileV2 config)
		{
			//IL_0010: Unknown result type (might be due to invalid IL or missing references)
			this.config = config;
			AutoScroll = true;
			LogEventLevel = (LogEventLevel)1;
			base..ctor();
		}
	}

	[JsonObject(/*Could not decode attribute arguments.*/)]
	public class OverlayConfig(ConfigurationProfileV2 config)
	{
		[JsonIgnore]
		private readonly ConfigurationProfileV2 config = config;

		public bool Show
		{
			get;
			set
			{
				field = value;
				Overlay overlay = AutoDuty.Plugin.Overlay;
				if (overlay != null)
				{
					((Window)overlay).IsOpen = value;
				}
			}
		} = true;

		public bool HideWhenStopped
		{
			get;
			set
			{
				field = value;
				if (AutoDuty.Plugin.Overlay != null)
				{
					SchedulerHelper.ScheduleAction("LockOverlaySetter", () =>
					{
						((Window)AutoDuty.Plugin.Overlay).IsOpen = !value || AutoDuty.Plugin.States.HasAnyFlag(Enums.PluginState.Looping, Enums.PluginState.Navigating);
					}, () => AutoDuty.Plugin.Overlay != null);
				}
			}
		}

		public bool Lock
		{
			get;
			set
			{
				field = value;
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

		public bool NoBG
		{
			get;
			set
			{
				field = value;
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

		public bool AnchorBottom { get; set; }

		public bool ShowDutyLoopText { get; set; } = true;

		public bool ShowActionText { get; set; } = true;

		public bool GoToActions { get; set; } = true;

		public LoopActions LoopActions { get; set; } = new LoopActions
		{
			new GCTurnInLoopActionConfig(),
			new DesynthLoopActionConfig(),
			new ExtractLoopActionConfig(),
			new RepairLoopActionConfig(),
			new AutoEquipLoopActionConfig(),
			new CofferOpenLoopActionConfig(),
			new TripleTriadUseLoopActionConfig(),
			new TripleTriadSellLoopActionConfig()
		};
	}

	[JsonObject(/*Could not decode attribute arguments.*/)]
	public class DutyConfigConfig
	{
		[JsonObject(/*Could not decode attribute arguments.*/)]
		public class WrathConfig
		{
			public bool AutoSetupJobs { get; set; } = true;

			public DPSRotationMode TargetingTank { get; set; } = DPSRotationMode.Highest_Max;

			public DPSRotationMode TargetingNonTank { get; set; } = DPSRotationMode.Lowest_Current;
		}

		[JsonObject(/*Could not decode attribute arguments.*/)]
		public class RSRConfig
		{
			public RotationSolverRebornIPC.TargetHostileType TargetHostileType { get; set; }

			public RotationSolverRebornIPC.TargetingType TargetingTypeTank { get; set; } = RotationSolverRebornIPC.TargetingType.HighHP;

			public RotationSolverRebornIPC.TargetingType TargetingTypeNonTank { get; set; } = RotationSolverRebornIPC.TargetingType.LowHP;
		}

		[JsonObject(/*Could not decode attribute arguments.*/)]
		public class BossModConfig
		{
			public bool UpdatePresetsAutomatically { get; set; } = true;

			public bool MaxDistanceToTargetRoleBased
			{
				get;
				set
				{
					field = value;
					if (value)
					{
						SchedulerHelper.ScheduleAction("MaxDistanceToTargetRoleBasedBMRoleChecks", AutoDuty.BMRoleChecks, () => PlayerHelper.IsReady);
					}
				}
			} = true;

			public float MaxDistanceToTargetFloat { get; set; } = 2.6f;

			public float MaxDistanceToTargetAoEFloat { get; set; } = 12f;

			public bool PositionalRoleBased
			{
				get;
				set
				{
					field = value;
					if (value)
					{
						SchedulerHelper.ScheduleAction("PositionalRoleBasedBMRoleChecks", AutoDuty.BMRoleChecks, () => PlayerHelper.IsReady);
					}
				}
			} = true;

			public float MaxDistanceToTargetRoleMelee { get; set; } = 2.6f;

			public float MaxDistanceToTargetRoleRanged { get; set; } = 10f;

			internal bool PositionalAvarice { get; set; } = true;

			public Enums.Positional PositionalEnum { get; set; }
		}

		[JsonObject(/*Could not decode attribute arguments.*/)]
		public class StuckConfig(DutyConfigConfig config)
		{
			[JsonIgnore]
			private readonly DutyConfigConfig config = config;

			public bool RebuildNavmeshOnStuck { get; set; } = true;

			public byte RebuildNavmeshAfterStuckXTimes { get; set; } = 5;

			public int MinStuckTime { get; set; } = 500;

			public bool StuckOnStep { get; set; } = true;

			public int StuckReturnX { get; set; } = 10;

			public bool StuckReturn
			{
				get
				{
					if (field)
					{
						return !MultiboxUtility.Config.MultiBox;
					}
					return false;
				}
				set;
			} = true;
		}

		[JsonIgnore]
		private readonly ConfigurationProfileV2 config;

		public bool AutoExitDuty { get; set; } = true;

		public bool OnlyExitWhenDutyDone { get; set; }

		public bool AutoManageRotationPluginState { get; set; } = true;

		public Enums.RotationPlugin RotationPlugin { get; set; } = Enums.RotationPlugin.All;

		public WrathConfig Wrath { get; set; } = new WrathConfig();

		public RSRConfig RSR { get; set; } = new RSRConfig();

		public bool AutoManageBossModAISettings { get; set; } = true;

		public BossModConfig BossMod { get; set; } = new BossModConfig();

		public bool AutoManageVnavAlignCamera { get; set; } = true;

		public bool LootTreasure { get; set; } = true;

		public Enums.LootMethod LootMethodEnum { get; set; }

		public bool LootBossTreasureOnly { get; set; }

		public int TreasureCofferScanDistance { get; set; } = 25;

		public StuckConfig Stuck { get; set; }

		public uint WaitBeforeLeaving { get; set; }

		public bool PathDrawEnabled { get; set; }

		public int PathDrawStepCount { get; set; } = 5;

		public bool DisableRenderWhileActive
		{
			get;
			set
			{
				field = value;
				if (!value)
				{
					RenderDisableManager.RemoveRequest();
				}
				else if (AutoDuty.Plugin.States != Enums.PluginState.None)
				{
					RenderDisableManager.PlaceRequest();
				}
			}
		}

		public bool OverridePartyValidation { get; set; }

		public bool UsingAlternativeRotationPlugin { get; set; }

		public bool UsingAlternativeMovementPlugin { get; set; }

		public bool UsingAlternativeBossPlugin { get; set; }

		public bool TreatUnsyncAsW2W { get; set; } = true;

		public Enums.JobWithRole W2WJobs { get; set; } = Enums.JobWithRole.Tanks;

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

		public DutyConfigConfig(ConfigurationProfileV2 config)
		{
			this.config = config;
			Stuck = new StuckConfig(this);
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
				valueOrDefault2 = config.Meta.Unsynced && config.Meta.DutyModeEnum.EqualsAny(Enums.DutyMode.Raid, Enums.DutyMode.Regular, Enums.DutyMode.Trial);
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
	}

	[JsonObject(/*Could not decode attribute arguments.*/)]
	public class LoopConfig
	{
		[JsonObject(/*Could not decode attribute arguments.*/)]
		public class PreLoopConfig(LoopConfig config)
		{
			[JsonIgnore]
			private readonly LoopConfig config = config;

			public bool Enabled { get; set; } = true;

			public LoopActions Actions { get; set; } = new LoopActions
			{
				new ExecuteCommandsLoopActionConfig
				{
					Enabled = false
				},
				new PlaylistPreLoopActionConfig(),
				new ConsumeItemsLoopActionConfig
				{
					Enabled = false
				},
				new AutoEquipLoopActionConfig
				{
					Enabled = false
				},
				new RepairLoopActionConfig
				{
					Enabled = false
				},
				new RetireLoopActionConfig
				{
					Enabled = false
				}
			};
		}

		[JsonObject(/*Could not decode attribute arguments.*/)]
		public class BetweenLoopConfig(LoopConfig config)
		{
			[JsonIgnore]
			private readonly LoopConfig config = config;

			public bool Enabled { get; set; } = true;

			public bool ExecuteLastLoop { get; set; }

			public LoopActions Actions { get; set; } = new LoopActions
			{
				new WaitLoopActionConfig
				{
					Enabled = false
				},
				new ExecuteCommandsLoopActionConfig
				{
					Enabled = false
				},
				new CofferOpenLoopActionConfig
				{
					Enabled = false
				},
				new AutoRetainerLoopActionConfig
				{
					Enabled = false
				},
				new AutoRetainerMultiModeLoopActionConfig
				{
					Enabled = false
				},
				new PlaylistSwitchLoopActionConfig(),
				new AutoEquipLoopActionConfig
				{
					Enabled = false
				},
				new ExtractLoopActionConfig
				{
					Enabled = false
				},
				new DesynthLoopActionConfig
				{
					Enabled = false
				},
				new GCTurnInLoopActionConfig
				{
					Enabled = false
				},
				new TripleTriadUseLoopActionConfig
				{
					Enabled = false
				},
				new TripleTriadSellLoopActionConfig
				{
					Enabled = false
				},
				new DiscardItemsLoopActionConfig
				{
					Enabled = false
				},
				new ConsumeItemsLoopActionConfig
				{
					Enabled = false
				}
			};
		}

		[JsonObject(/*Could not decode attribute arguments.*/)]
		public class TerminationConfig(LoopConfig? config)
		{
			private readonly LoopConfig? config = config;

			[JsonIgnore]
			private static string stopItemQtyItemNameInput = "";

			[JsonIgnore]
			private static KeyValuePair<uint, string> stopItemQtySelectedItem = new KeyValuePair<uint, string>(0u, "");

			public bool Enabled { get; set; } = true;

			public bool StopLevel { get; set; }

			public int StopLevelInt { get; set; } = 1;

			public bool StopNoRestedXP { get; set; }

			public bool StopItemQty { get; set; }

			public bool StopItemAll { get; set; }

			public Dictionary<uint, KeyValuePair<string, int>> StopItemQtyItemDictionary { get; set; } = new Dictionary<uint, KeyValuePair<string, int>>();

			public int StopItemQtyInt { get; set; } = 1;

			public bool StopWhenDutyGathered { get; set; }

			public bool TerminationBLUSpellsEnabled { get; set; }

			public List<uint> TerminationBLUSpells { get; set; } = new List<uint>();

			public bool TerminationBLUSpellsAll { get; set; }

			public bool TerminationInventoryFree { get; set; }

			public int TerminationInventoryFreeSlots { get; set; }

			public bool TerminationiLvl { get; set; }

			public int TerminationiLvlInt { get; set; }

			public unsafe bool ShouldStop
			{
				get
				{
					if (Enabled)
					{
						if (AutoDuty.Plugin.CurrentTerritoryContent != null && (!StopLevel || Player.Level < StopLevelInt) && (!StopNoRestedXP || ((AgentHUD)AgentHUD.Instance()).ExpRestedExperience != 0) && (!TerminationBLUSpellsEnabled || !(TerminationBLUSpellsAll ? TerminationBLUSpells.All(BLUHelper.SpellUnlocked) : TerminationBLUSpells.Any(BLUHelper.SpellUnlocked))) && (!StopItemQty || !(StopItemAll ? StopItemQtyItemDictionary.All((KeyValuePair<uint, KeyValuePair<string, int>> x) => ((InventoryManager)InventoryManager.Instance()).GetInventoryItemCount(x.Key, false, true, true, (short)0) >= x.Value.Value) : StopItemQtyItemDictionary.Any((KeyValuePair<uint, KeyValuePair<string, int>> x) => ((InventoryManager)InventoryManager.Instance()).GetInventoryItemCount(x.Key, false, true, true, (short)0) >= x.Value.Value))) && (!StopWhenDutyGathered || !GlamourLog_IPCSubscriber.AllStoredFromDungeon(AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType)) && (!TerminationInventoryFree || TerminationInventoryFreeSlots < InventoryHelper.SlotsFree))
						{
							if (TerminationiLvl)
							{
								return InventoryHelper.CurrentItemLevel >= TerminationiLvlInt;
							}
							return false;
						}
						return true;
					}
					return false;
				}
			}

			public LoopActions Actions { get; set; } = new LoopActions
			{
				new ExecuteCommandsLoopActionConfig
				{
					Enabled = false
				},
				new PlaySoundLoopActionConfig
				{
					Enabled = false
				}
			};

			public Enums.TerminationMode TerminationMethodEnum { get; set; }

			public bool TerminationKeepActive { get; set; } = true;

			internal void Draw()
			{
				//IL_000c: Unknown result type (might be due to invalid IL or missing references)
				//IL_002e: Unknown result type (might be due to invalid IL or missing references)
				//IL_0078: Unknown result type (might be due to invalid IL or missing references)
				//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
				//IL_012c: Unknown result type (might be due to invalid IL or missing references)
				//IL_01ba: Unknown result type (might be due to invalid IL or missing references)
				//IL_0205: Unknown result type (might be due to invalid IL or missing references)
				//IL_0214: Unknown result type (might be due to invalid IL or missing references)
				//IL_059c: Unknown result type (might be due to invalid IL or missing references)
				//IL_0354: Unknown result type (might be due to invalid IL or missing references)
				//IL_0360: Unknown result type (might be due to invalid IL or missing references)
				//IL_0366: Unknown result type (might be due to invalid IL or missing references)
				//IL_022e: Unknown result type (might be due to invalid IL or missing references)
				//IL_023d: Unknown result type (might be due to invalid IL or missing references)
				//IL_05e8: Unknown result type (might be due to invalid IL or missing references)
				//IL_03ac: Unknown result type (might be due to invalid IL or missing references)
				//IL_0860: Unknown result type (might be due to invalid IL or missing references)
				//IL_0618: Unknown result type (might be due to invalid IL or missing references)
				//IL_0627: Unknown result type (might be due to invalid IL or missing references)
				//IL_044b: Unknown result type (might be due to invalid IL or missing references)
				//IL_0291: Unknown result type (might be due to invalid IL or missing references)
				//IL_0296: Unknown result type (might be due to invalid IL or missing references)
				//IL_029c: Unknown result type (might be due to invalid IL or missing references)
				//IL_02a1: Unknown result type (might be due to invalid IL or missing references)
				//IL_02a5: Unknown result type (might be due to invalid IL or missing references)
				//IL_02aa: Unknown result type (might be due to invalid IL or missing references)
				//IL_02be: Unknown result type (might be due to invalid IL or missing references)
				//IL_0721: Unknown result type (might be due to invalid IL or missing references)
				//IL_02dc: Unknown result type (might be due to invalid IL or missing references)
				//IL_02e1: Unknown result type (might be due to invalid IL or missing references)
				//IL_02e5: Unknown result type (might be due to invalid IL or missing references)
				//IL_02ea: Unknown result type (might be due to invalid IL or missing references)
				//IL_0925: Unknown result type (might be due to invalid IL or missing references)
				//IL_0952: Unknown result type (might be due to invalid IL or missing references)
				//IL_0962: Unknown result type (might be due to invalid IL or missing references)
				//IL_08a6: Unknown result type (might be due to invalid IL or missing references)
				//IL_08c2: Unknown result type (might be due to invalid IL or missing references)
				//IL_08cd: Unknown result type (might be due to invalid IL or missing references)
				//IL_08d3: Unknown result type (might be due to invalid IL or missing references)
				//IL_0824: Unknown result type (might be due to invalid IL or missing references)
				//IL_04a0: Unknown result type (might be due to invalid IL or missing references)
				//IL_04a5: Unknown result type (might be due to invalid IL or missing references)
				//IL_04ed: Unknown result type (might be due to invalid IL or missing references)
				//IL_0782: Unknown result type (might be due to invalid IL or missing references)
				//IL_0787: Unknown result type (might be due to invalid IL or missing references)
				//IL_07bd: Unknown result type (might be due to invalid IL or missing references)
				//IL_065f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0664: Unknown result type (might be due to invalid IL or missing references)
				//IL_069a: Unknown result type (might be due to invalid IL or missing references)
				//IL_055b: Unknown result type (might be due to invalid IL or missing references)
				//IL_0a3c: Unknown result type (might be due to invalid IL or missing references)
				//IL_09b2: Unknown result type (might be due to invalid IL or missing references)
				bool enabled = Enabled;
				ImU8String val = new ImU8String(20, 1);
				val.AppendFormatted<string>(Loc.Get("ConfigTab.Termination.Enable"));
				val.AppendLiteral("###TerminationEnable");
				if (ImGui.Checkbox(val, ref enabled))
				{
					Enabled = enabled;
					Save();
				}
				ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Termination.Help"));
				DisabledDisposable val2 = ImRaii.Disabled(!Enabled);
				try
				{
					ImGui.Separator();
					bool stopLevel = StopLevel;
					if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.StopAtLevel")), ref stopLevel))
					{
						StopLevel = stopLevel;
						Save();
					}
					if (StopLevel)
					{
						ImGui.SameLine(0f, 10f);
						ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
						int configValue = StopLevelInt;
						if (ConfigTab.MakeSliderOrInput(ref configValue, "##Level", 1, 100))
						{
							StopLevelInt = Math.Clamp(configValue, 1, 100);
							Save();
						}
						ImGui.PopItemWidth();
					}
					bool stopNoRestedXP = StopNoRestedXP;
					if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.StopNoRestedXP")), ref stopNoRestedXP))
					{
						StopNoRestedXP = stopNoRestedXP;
						Save();
					}
					bool terminationiLvl = TerminationiLvl;
					if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.StopAtILevel")), ref terminationiLvl))
					{
						TerminationiLvl = terminationiLvl;
						Save();
					}
					if (TerminationiLvl)
					{
						ImGui.SameLine(0f, 10f);
						ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
						int configValue2 = TerminationiLvlInt;
						if (ConfigTab.MakeSliderOrInput(ref configValue2, "##ItemLevel", 1, 999))
						{
							TerminationiLvlInt = Math.Clamp(configValue2, 1, 999);
							Save();
						}
						ImGui.PopItemWidth();
					}
					bool stopItemQty = StopItemQty;
					if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.StopAtItemQty")), ref stopItemQty))
					{
						StopItemQty = stopItemQty;
						Save();
					}
					if (StopItemQty)
					{
						ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - 125f * ImGuiHelpers.GlobalScale);
						if (ImGui.BeginCombo(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.SelectItem")), ImU8String.op_Implicit(stopItemQtySelectedItem.Value), (ImGuiComboFlags)0))
						{
							ImGui.InputTextWithHint(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.ItemName")), ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.ItemNameHint")), ref stopItemQtyItemNameInput, 1000, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
							foreach (KeyValuePair<uint, Item> item in ConfigTab.Items.Where((KeyValuePair<uint, Item> x) =>
							{
								//IL_0002: Unknown result type (might be due to invalid IL or missing references)
								//IL_0007: Unknown result type (might be due to invalid IL or missing references)
								//IL_000a: Unknown result type (might be due to invalid IL or missing references)
								//IL_000f: Unknown result type (might be due to invalid IL or missing references)
								Item value2 = x.Value;
								return ((object)value2.Name/*cast due to constrained. prefix*/).ToString().Contains(stopItemQtyItemNameInput, StringComparison.InvariantCultureIgnoreCase);
							}))
							{
								ImU8String val3 = new ImU8String(0, 1);
								Item value = item.Value;
								val3.AppendFormatted<string>(((object)value.Name/*cast due to constrained. prefix*/).ToString());
								if (ImGui.Selectable(val3, false, (ImGuiSelectableFlags)0, default(Vector2)))
								{
									uint key = item.Key;
									value = item.Value;
									stopItemQtySelectedItem = new KeyValuePair<uint, string>(key, ((object)value.Name/*cast due to constrained. prefix*/).ToString());
								}
							}
							ImGui.EndCombo();
						}
						ImGui.PopItemWidth();
						ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - 220f * ImGuiHelpers.GlobalScale);
						int stopItemQtyInt = StopItemQtyInt;
						ImU8String val4 = ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.Quantity"));
						ImU8String val5 = default;
						if (ImGui.InputInt(val4, ref stopItemQtyInt, 1, 10, val5, (ImGuiInputTextFlags)0))
						{
							StopItemQtyInt = stopItemQtyInt;
							Save();
						}
						ImGui.SameLine(0f, 5f);
						DisabledDisposable val6 = ImRaii.Disabled(stopItemQtySelectedItem.Value.IsNullOrEmpty());
						try
						{
							if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.AddItem")), default(Vector2)))
							{
								if (!StopItemQtyItemDictionary.TryAdd(stopItemQtySelectedItem.Key, new KeyValuePair<string, int>(stopItemQtySelectedItem.Value, StopItemQtyInt)))
								{
									StopItemQtyItemDictionary.Remove(stopItemQtySelectedItem.Key);
									StopItemQtyItemDictionary.Add(stopItemQtySelectedItem.Key, new KeyValuePair<string, int>(stopItemQtySelectedItem.Value, StopItemQtyInt));
								}
								Save();
							}
						}
						finally
						{
							((IDisposable)val6)?.Dispose();
						}
						ImGui.PopItemWidth();
						if (!ImGui.BeginListBox(ImU8String.op_Implicit("##ItemList"), new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeightWithSpacing() * (float)StopItemQtyItemDictionary.Count + 5f)))
						{
							return;
						}
						foreach (KeyValuePair<uint, KeyValuePair<string, int>> item2 in StopItemQtyItemDictionary)
						{
							val5 = new ImU8String(8, 2);
							val5.AppendFormatted<string>(item2.Value.Key);
							val5.AppendLiteral(" (Qty: ");
							val5.AppendFormatted<int>(item2.Value.Value);
							val5.AppendLiteral(")");
							ImGui.Selectable(val5, false, (ImGuiSelectableFlags)0, default(Vector2));
							if (ImGui.IsItemClicked((ImGuiMouseButton)1))
							{
								StopItemQtyItemDictionary.Remove(item2);
								Save();
							}
						}
						ImGui.EndListBox();
						bool stopItemAll = StopItemAll;
						if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.StopOnlyWhenAllItems")), ref stopItemAll))
						{
							StopItemAll = stopItemAll;
							Save();
						}
					}
					using (ImGuiHelper.RequiresPlugin(Enums.ExternalPlugin.GlamourLog, "StopWhenDutyGatheredGlamourLog", null, inline: true))
					{
						bool stopWhenDutyGathered = StopWhenDutyGathered;
						if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.StopWhenDutyGathered")), ref stopWhenDutyGathered))
						{
							StopWhenDutyGathered = stopWhenDutyGathered;
							Save();
						}
						ImGuiComponents.HelpMarker(Loc.Get("ConfigTab.Termination.StopWhenDutyGatheredHelp"));
					}
					bool terminationBLUSpellsEnabled = TerminationBLUSpellsEnabled;
					if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.StopBLUSpell")), ref terminationBLUSpellsEnabled))
					{
						TerminationBLUSpellsEnabled = terminationBLUSpellsEnabled;
						Save();
					}
					if (TerminationBLUSpellsEnabled)
					{
						ImGui.Indent();
						if (ImGui.BeginCombo(ImU8String.op_Implicit("##TerminationBlueSpell"), ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.SelectBLUSpell")), (ImGuiComboFlags)0))
						{
							foreach (BLUHelper.BLUSpell spell in BLUHelper.spells)
							{
								if (BLUHelper.SpellUnlocked(spell))
								{
									continue;
								}
								ImU8String val7 = new ImU8String(3, 2);
								val7.AppendLiteral("(");
								val7.AppendFormatted<byte>(spell.Entry);
								val7.AppendLiteral(") ");
								val7.AppendFormatted<string>(spell.Name);
								if (ImGui.Selectable(val7, false, (ImGuiSelectableFlags)0, default(Vector2)))
								{
									TerminationBLUSpells.Add(spell.ID);
									TerminationBLUSpells = TerminationBLUSpells.OrderBy((uint sp) => BLUHelper.spellsById[sp].Entry).ToList();
									Save();
								}
							}
							ImGui.EndCombo();
						}
						if (ImGui.BeginListBox(ImU8String.op_Implicit("##TerminationBluSpellList"), new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeightWithSpacing() * (float)TerminationBLUSpells.Count + 5f)))
						{
							foreach (uint terminationBLUSpell in TerminationBLUSpells)
							{
								BLUHelper.BLUSpell bLUSpell = BLUHelper.spellsById[terminationBLUSpell];
								ImU8String val8 = new ImU8String(3, 2);
								val8.AppendLiteral("(");
								val8.AppendFormatted<byte>(bLUSpell.Entry);
								val8.AppendLiteral(") ");
								val8.AppendFormatted<string>(bLUSpell.Name);
								ImGui.Selectable(val8, false, (ImGuiSelectableFlags)0, default(Vector2));
								if (ImGui.IsItemClicked((ImGuiMouseButton)1))
								{
									TerminationBLUSpells.Remove(terminationBLUSpell);
									Save();
									return;
								}
							}
							ImGui.EndListBox();
						}
						bool terminationBLUSpellsAll = TerminationBLUSpellsAll;
						if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.StopOnlyWhenAllSpells")), ref terminationBLUSpellsAll))
						{
							TerminationBLUSpellsAll = terminationBLUSpellsAll;
							Save();
						}
						ImGui.Unindent();
					}
					bool terminationInventoryFree = TerminationInventoryFree;
					if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.StopWhenInventoryFull") + "###StopWhenInventoryFull"), ref terminationInventoryFree))
					{
						TerminationInventoryFree = terminationInventoryFree;
						Save();
					}
					if (TerminationInventoryFree)
					{
						ImGui.Indent();
						ImGui.PushItemWidth(150f.Scale());
						ImGui.AlignTextToFramePadding();
						ImGui.Text(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.StopWhenInventoryFullSlots")));
						ImGui.SameLine();
						int terminationInventoryFreeSlots = TerminationInventoryFreeSlots;
						if (ImGui.InputInt(ImU8String.op_Implicit("###StopWhenInventoryFullSlotsInput"), ref terminationInventoryFreeSlots, 1, 5, default(ImU8String), (ImGuiInputTextFlags)0))
						{
							TerminationInventoryFreeSlots = Math.Clamp(terminationInventoryFreeSlots, 0, 139);
							Save();
						}
						ImGui.PopItemWidth();
						ImGui.Unindent();
					}
					ImGui.Separator();
					Actions.OnGui("TerminationActions", LoopActionCategory.Termination);
					ImGui.Separator();
					ImGui.Text(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.OnCompletionOfAllLoops")));
					ImGui.SameLine(0f, 10f);
					ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
					if (ImGui.BeginCombo(ImU8String.op_Implicit("##ConfigTerminationMethod"), ImU8String.op_Implicit(TerminationMethodEnum.ToLocalizedString()), (ImGuiComboFlags)0))
					{
						foreach (Enums.TerminationMode value3 in Enum.GetValues(typeof(Enums.TerminationMode)))
						{
							if ((value3 != Enums.TerminationMode.Kill_PC || OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) && ImGui.Selectable(ImU8String.op_Implicit(value3.ToLocalizedString()), TerminationMethodEnum == value3, (ImGuiSelectableFlags)0, default(Vector2)))
							{
								TerminationMethodEnum = value3;
								Save();
							}
						}
						ImGui.EndCombo();
					}
					Enums.TerminationMode terminationMethodEnum = TerminationMethodEnum;
					if ((terminationMethodEnum == Enums.TerminationMode.Logout || (uint)(terminationMethodEnum - 3) <= 1u) ? true : false)
					{
						ImGui.Indent();
						bool terminationKeepActive = TerminationKeepActive;
						if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("ConfigTab.Termination.KeepTerminationActive")), ref terminationKeepActive))
						{
							TerminationKeepActive = terminationKeepActive;
							Save();
						}
						ImGui.Unindent();
					}
				}
				finally
				{
					((IDisposable)val2)?.Dispose();
				}
			}
		}

		[JsonIgnore]
		private readonly ConfigurationProfileV2 config;

		public PreLoopConfig Pre { get; set; }

		public BetweenLoopConfig Between { get; set; }

		public TerminationConfig Termination { get; set; }

		public LoopConfig(ConfigurationProfileV2 config)
		{
			this.config = config;
			Pre = new PreLoopConfig(this);
			Between = new BetweenLoopConfig(this);
			Termination = new TerminationConfig(this);
		}
	}

	public class LoopActions : List<LoopActionConfig>
	{
		private float imguiListX = 400f;

		public LoopActionConfig<T>? FindConfig<T>() where T : LoopActionConfig<T>, new()
		{
			return (LoopActionConfig<T>)this.FirstOrDefault((LoopActionConfig lac) => lac is T);
		}

		public bool RunConfig<T>(bool queue = true) where T : LoopActionConfig<T>, new()
		{
			LoopActionConfig loopActionConfig = FindConfig<T>();
			if (loopActionConfig == null)
			{
				return false;
			}
			loopActionConfig.Run(ref queue);
			return queue;
		}

		public void OnGui(string id, LoopActionCategory category = LoopActionCategory.All, bool startOpened = true)
		{
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_006b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0091: Unknown result type (might be due to invalid IL or missing references)
			//IL_02e5: Unknown result type (might be due to invalid IL or missing references)
			//IL_02f5: Unknown result type (might be due to invalid IL or missing references)
			//IL_02fa: Unknown result type (might be due to invalid IL or missing references)
			//IL_0326: Unknown result type (might be due to invalid IL or missing references)
			//IL_0346: Unknown result type (might be due to invalid IL or missing references)
			//IL_034b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0372: Unknown result type (might be due to invalid IL or missing references)
			//IL_039c: Unknown result type (might be due to invalid IL or missing references)
			//IL_03ab: Unknown result type (might be due to invalid IL or missing references)
			//IL_03d5: Unknown result type (might be due to invalid IL or missing references)
			//IL_03e7: Unknown result type (might be due to invalid IL or missing references)
			//IL_0411: Unknown result type (might be due to invalid IL or missing references)
			//IL_01a1: Unknown result type (might be due to invalid IL or missing references)
			//IL_01a6: Unknown result type (might be due to invalid IL or missing references)
			//IL_01e7: Unknown result type (might be due to invalid IL or missing references)
			//IL_01f7: Unknown result type (might be due to invalid IL or missing references)
			//IL_01fc: Unknown result type (might be due to invalid IL or missing references)
			//IL_023c: Unknown result type (might be due to invalid IL or missing references)
			ImU8String val = new ImU8String(14, 1);
			val.AppendLiteral("##LoopActions_");
			val.AppendFormatted<string>(id);
			if (!ImGui.BeginListBox(val, new Vector2(ImGui.GetContentRegionAvail().X, imguiListX)))
			{
				return;
			}
			ImGui.PushItemWidth(150f.Scale());
			FontDisposable val7;
			for (int i = 0; i < Count; i++)
			{
				ImU8String val2 = new ImU8String(1, 2);
				val2.AppendFormatted<string>(id);
				val2.AppendLiteral("_");
				val2.AppendFormatted<int>(i);
				IdDisposable val3 = ImRaii.PushId(val2, true);
				try
				{
					LoopActionConfig loopActionConfig = base[i];
					DisabledDisposable val4 = ImRaii.Disabled(i <= 0);
					try
					{
						if (ImGuiComponents.IconButton($"Order{i}Up", (FontAwesomeIcon)61538))
						{
							Remove(loopActionConfig);
							Insert(i - 1, loopActionConfig);
							Save();
						}
					}
					finally
					{
						((IDisposable)val4)?.Dispose();
					}
					ImGui.SameLine(0f, 2f);
					val4 = ImRaii.Disabled(Count <= i + 1);
					try
					{
						if (ImGuiComponents.IconButton($"Order{i}Down", (FontAwesomeIcon)61539))
						{
							Remove(loopActionConfig);
							Insert(i + 1, loopActionConfig);
							Save();
						}
					}
					finally
					{
						((IDisposable)val4)?.Dispose();
					}
					ImGui.SameLine();
					ImGuiIOPtr iO = ImGui.GetIO();
					if (iO.KeyCtrl)
					{
						Vector4 accentRed = ImGuiHelper.AccentRed;
						accentRed.W = 0.15f.Scale();
						ColorDisposable val5 = ImRaii.PushColor((ImGuiCol)21, accentRed, true);
						try
						{
							ColorDisposable val6 = ImRaii.PushColor((ImGuiCol)0, ImGuiHelper.AccentRed, true);
							try
							{
								val7 = ImRaii.PushFont(UiBuilder.IconFont, true);
								try
								{
									ImU8String val8 = new ImU8String(24, 3);
									val8.AppendFormatted<string>(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)62189));
									val8.AppendLiteral("###deleteDataLoopAction");
									val8.AppendFormatted<string>(id);
									val8.AppendLiteral("_");
									val8.AppendFormatted<int>(i);
									if (ImGui.Button(val8, new Vector2(28f.Scale(), 0f)))
									{
										Remove(loopActionConfig);
										i--;
										Save();
										continue;
									}
									ImGui.SameLine();
								}
								finally
								{
									((IDisposable)val7)?.Dispose();
								}
							}
							finally
							{
								((IDisposable)val6)?.Dispose();
							}
						}
						finally
						{
							((IDisposable)val5)?.Dispose();
						}
					}
					loopActionConfig.OnGUI(startOpened && AutoDuty.Configuration.Meta.LoopActionsOpenByDefault);
				}
				finally
				{
					((IDisposable)val3)?.Dispose();
				}
			}
			ImGui.PopItemWidth();
			imguiListX = ImGui.GetCursorPosY();
			ImGui.EndListBox();
			val7 = ImRaii.PushFont(UiBuilder.IconFont, true);
			try
			{
				ImU8String val9 = new ImU8String(16, 2);
				val9.AppendFormatted<string>(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61543));
				val9.AppendLiteral("###addLoopAction");
				val9.AppendFormatted<string>(id);
				if (ImGui.Button(val9, new Vector2(28f.Scale(), 0f)))
				{
					ImU8String val10 = new ImU8String(24, 1);
					val10.AppendLiteral("##LoopActions");
					val10.AppendFormatted<string>(id);
					val10.AppendLiteral("ContextMenu");
					ImGui.OpenPopup(val10, (ImGuiPopupFlags)0);
				}
			}
			finally
			{
				((IDisposable)val7)?.Dispose();
			}
			ImGui.SameLine();
			ImGui.TextColored(ref ImGuiHelper.VersionColor, ImU8String.op_Implicit(Loc.Get("LoopActions.Hint")));
			ImU8String val11 = new ImU8String(24, 1);
			val11.AppendLiteral("##LoopActions");
			val11.AppendFormatted<string>(id);
			val11.AppendLiteral("ContextMenu");
			if (!ImGui.IsPopupOpen(val11, (ImGuiPopupFlags)0))
			{
				return;
			}
			ImU8String val12 = new ImU8String(24, 1);
			val12.AppendLiteral("##LoopActions");
			val12.AppendFormatted<string>(id);
			val12.AppendLiteral("ContextMenu");
			if (!ImGui.BeginPopup(val12, (ImGuiWindowFlags)64))
			{
				return;
			}
			HashSet<Type> shownTypes = new HashSet<Type>();
			DrawLoopActions(LoopActionConfig.actionCategories[category]);
			if (category != LoopActionCategory.All)
			{
				LoopActionCategory[] values = Enum.GetValues<LoopActionCategory>();
				foreach (LoopActionCategory loopActionCategory in values)
				{
					if (loopActionCategory != category && loopActionCategory != LoopActionCategory.All)
					{
						ImGui.Separator();
						DrawLoopActions(LoopActionConfig.actionCategories[loopActionCategory]);
					}
				}
			}
			ImGui.EndPopup();
			void DrawLoopActions(List<Tuple<Type, string>> tuples)
			{
				//IL_0034: Unknown result type (might be due to invalid IL or missing references)
				//IL_0039: Unknown result type (might be due to invalid IL or missing references)
				//IL_0084: Unknown result type (might be due to invalid IL or missing references)
				foreach (var (type2, text2) in tuples)
				{
					if (shownTypes.Add(type2))
					{
						ImU8String val13 = new ImU8String(4, 4);
						val13.AppendFormatted<string>(text2);
						val13.AppendLiteral("##");
						val13.AppendFormatted<string>(id);
						val13.AppendLiteral("_");
						val13.AppendFormatted<Type>(type2);
						val13.AppendLiteral("_");
						val13.AppendFormatted<string>(text2);
						if (ImGui.Selectable(val13, false, (ImGuiSelectableFlags)0, default(Vector2)) && Activator.CreateInstance(type2) is LoopActionConfig item)
						{
							Add(item);
							Save();
						}
					}
				}
			}
		}
	}

	public MetaConfig Meta { get; set; }

	public LogConfig Log { get; set; }

	public OverlayConfig Overlay { get; set; }

	public DutyConfigConfig DutyConfig { get; set; }

	public LoopConfig Loop { get; set; }

	public Enums.TrustMemberName?[] SelectedTrustMembers { get; set; } = new Enums.TrustMemberName?[3];

	public ConfigurationProfileV2()
	{
		Log = new LogConfig(this);
		Overlay = new OverlayConfig(this);
		DutyConfig = new DutyConfigConfig(this);
		Loop = new LoopConfig(this);
		Meta = new MetaConfig(this);
	}

	public static void Save()
	{
		ConfigurationMain.Save();
	}
}
