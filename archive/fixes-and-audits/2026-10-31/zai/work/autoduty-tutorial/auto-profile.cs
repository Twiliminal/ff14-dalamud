using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using AutoDuty.Data;
using AutoDuty.Helpers;
using AutoDuty.Managers;
using AutoDuty.Multibox;
using AutoDuty.Windows;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using ECommons;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using ECommons.IPC.Subscribers.RotationSolverReborn;
using ECommons.ImGuiMethods;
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
			public Enums.CrucibleTeamMode TeamMode { get; set; }

			public List<uint> CustomTeam { get; set; } = new List<uint>();

			public bool FightPicks { get; set; } = true;

			public bool Loot { get; set; } = true;

			public bool Treasure { get; set; } = true;

			public bool Shop { get; set; } = true;

			public bool Rest { get; set; } = true;

			public bool Items { get; set; } = true;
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
		public class TerminationConfig(LoopConfig config)
		{
			private readonly LoopConfig config = config;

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

		public LoopActionConfig? FindConfig<T>() where T : LoopActionConfig
		{
			return this.FirstOrDefault((LoopActionConfig lac) => lac is T);
		}

		public bool RunConfig<T>(bool queue = true) where T : LoopActionConfig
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
