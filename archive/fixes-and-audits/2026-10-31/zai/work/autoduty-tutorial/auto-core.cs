using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using AutoDuty.Configurations;
using AutoDuty.Data;
using AutoDuty.External;
using AutoDuty.Helpers;
using AutoDuty.IPC;
using AutoDuty.Managers;
using AutoDuty.Multibox;
using AutoDuty.Properties;
using AutoDuty.Updater;
using AutoDuty.Windows;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Game.DutyState;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.Automation;
using ECommons.Automation.NeoTaskManager;
using ECommons.Configuration;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.EzIpcManager;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using ECommons.IPC.Subscribers;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Arrays;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;
using Pictomancy;
using Serilog.Events;

namespace AutoDuty;

public sealed class AutoDuty : IDalamudPlugin, IDisposable
{
	public class DutyDataTemporary : IDisposable
	{
		[Serializable]
		[CompilerGenerated]
		private sealed class <>c
		{
			public static readonly <>c <>9 = new <>c();

			public static OnUpdateDelegate <>9__12_0;

			public static OnUpdateDelegate <>9__13_0;

			internal void <Dispose>b__12_0(IFramework _)
			{
			}

			internal void <.ctor>b__13_0(IFramework _)
			{
			}
		}

		[CompilerGenerated]
		private OnUpdateDelegate m_FrameworkUpdateInDuty;

		public bool StayCloseToTank
		{
			get;
			set
			{
				BossMod_IPCSubscriber.StayCloseToTank(value);
				field = value;
			}
		}

		public bool StopForCombat { get; set; }

		public event OnUpdateDelegate FrameworkUpdateInDuty
		{
			[CompilerGenerated]
			add
			{
				//IL_0010: Unknown result type (might be due to invalid IL or missing references)
				//IL_0016: Expected Obj, but got Unknown
				OnUpdateDelegate val = this.m_FrameworkUpdateInDuty;
				OnUpdateDelegate val2;
				do
				{
					val2 = val;
					OnUpdateDelegate value2 = (OnUpdateDelegate)Delegate.Combine((Delegate?)(object)val2, (Delegate?)(object)value);
					val = Interlocked.CompareExchange(ref this.m_FrameworkUpdateInDuty, value2, val2);
				}
				while (val != val2);
			}
			[CompilerGenerated]
			remove
			{
				//IL_0010: Unknown result type (might be due to invalid IL or missing references)
				//IL_0016: Expected Obj, but got Unknown
				OnUpdateDelegate val = this.m_FrameworkUpdateInDuty;
				OnUpdateDelegate val2;
				do
				{
					val2 = val;
					OnUpdateDelegate value2 = (OnUpdateDelegate)Delegate.Remove((Delegate?)(object)val2, (Delegate?)(object)value);
					val = Interlocked.CompareExchange(ref this.m_FrameworkUpdateInDuty, value2, val2);
				}
				while (val != val2);
			}
		}

		public void FrameworkUpdate(IFramework framework)
		{
			this.m_FrameworkUpdateInDuty.Invoke(framework);
		}

		public void Dispose()
		{
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			//IL_001a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0020: Expected Obj, but got Unknown
			OnUpdateDelegate val = <>c.<>9__12_0;
			if (val == null)
			{
				OnUpdateDelegate val2 = (IFramework _) =>
				{
				};
				<>c.<>9__12_0 = val2;
				val = val2;
			}
			this.m_FrameworkUpdateInDuty = val;
			GC.SuppressFinalize(this);
		}

		public DutyDataTemporary()
		{
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			//IL_001a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0020: Expected Obj, but got Unknown
			OnUpdateDelegate val = <>c.<>9__13_0;
			if (val == null)
			{
				OnUpdateDelegate val2 = (IFramework _) =>
				{
				};
				<>c.<>9__13_0 = val2;
				val = val2;
			}
			this.m_FrameworkUpdateInDuty = val;
			<StayCloseToTank>k__BackingField = true;
			StopForCombat = true;
			base..ctor();
		}
	}

	[CompilerGenerated]
	private static class <>O
	{
		public static Func<IGameObject, float> <0>__GetDistanceToPlayer;

		public static Action <1>__Invoke;

		public static Action <2>__Invoke;

		public static Action <3>__Invoke;

		public static OnUpdateDelegate <4>__ScheduleInvoker;

		public static Func<uint, bool> <5>__SpellUnlocked;

		public static Action <6>__GotoLauda;
	}

	internal int currentLoop;

	internal KeyValuePair<ushort, Job?> currentPlayerItemLevelAndClassJob = new KeyValuePair<ushort, Job?>(0, null);

	internal uint currentTerritoryType;

	internal int currentPath = -1;

	internal int playlistIndex;

	internal readonly DirectoryInfo pathsDirectory;

	internal readonly FileInfo assemblyFileInfo;

	internal readonly FileInfo configFile;

	internal readonly DirectoryInfo? dalamudDirectory;

	internal DirectoryInfo? assemblyDirectoryInfo;

	internal readonly WindowSystem windowSystem = new WindowSystem("AutoDuty");

	internal DateTime runStartTime = DateTime.UnixEpoch;

	internal Enums.Stage previousStage;

	internal int indexer = -1;

	internal bool mainListClicked;

	internal IBattleChara? bossObject;

	internal readonly OverrideCamera overrideCamera;

	internal bool skipTreasureCoffer;

	internal string action = "";

	internal string pathFile = "";

	internal readonly TaskManager taskManager;

	internal Job jobLastKnown;

	internal Enums.DutyState dutyState;

	internal Classes.PathAction pathAction = new Classes.PathAction();

	internal readonly List<Classes.LogMessage> dalamudLogEntries = new List<Classes.LogMessage>();

	private Enums.LevelingMode levelingModeEnum;

	private const string CommandName = "/autoduty";

	private readonly DirectoryInfo configDirectory;

	public readonly ActionsManager actions;

	private readonly SquadronManager squadronManager;

	private readonly VariantManager variantManager;

	private readonly CrucibleManager crucibleManager;

	private readonly OverrideAFK overrideAfk;

	private readonly IPCProvider ipcProvider;

	private IGameObject? treasureCofferGameObject;

	private bool recentlyWatchedCutscene;

	private bool lootTreasure;

	private Enums.SettingsActive settingsActive;

	private Enums.SettingsActive bareModeSettingsActive;

	private DateTime lastRotationSetTime = DateTime.MinValue;

	public readonly bool isDev;

	private readonly (string[], string, Action<string[]>)[] commands;

	private DateTime lastDutyStart = DateTime.MinValue;

	[PluginService]
	internal static IDalamudPluginInterface PluginInterface { get; private set; }

	internal List<Classes.PathAction> Actions { get; set; } = new List<Classes.PathAction>();

	internal List<uint> Interactables { get; set; } = new List<uint>();

	internal Classes.Content? CurrentTerritoryContent
	{
		get
		{
			if (Configuration.Meta.AutoDutyModeEnum == Enums.AutoDutyMode.Playlist && (States.HasFlag(Enums.PluginState.Looping) || !InDungeon))
			{
				return (PlaylistCurrent.Entries.Count >= 0 && playlistIndex < PlaylistCurrent.Entries.Count && playlistIndex >= 0) ? PlaylistCurrent.Entries[playlistIndex].Content : null;
			}
			return field;
		}
		set
		{
			currentPlayerItemLevelAndClassJob = (PlayerHelper.IsValid ? new KeyValuePair<ushort, Job?>(InventoryHelper.CurrentItemLevel, Player.Job) : new KeyValuePair<ushort, Job?>(0, null));
			field = value;
		}
	}

	internal byte VariantPath
	{
		get
		{
			if (Configuration.Meta.AutoDutyModeEnum == Enums.AutoDutyMode.Playlist && (States.HasFlag(Enums.PluginState.Looping) || !InDungeon))
			{
				return (byte)((PlaylistCurrent.Entries.Count >= 0 && playlistIndex < PlaylistCurrent.Entries.Count && playlistIndex >= 0) ? PlaylistCurrent.Entries[playlistIndex].variantPathIndex : 0);
			}
			return field;
		}
		set;
	}

	internal Classes.Playlist PlaylistCurrent
	{
		get
		{
			return field;
		}
		set
		{
			if (field != value)
			{
				field = value;
				playlistIndex = 0;
			}
		}
	} = new Classes.Playlist();

	internal Classes.PlaylistEntry? PlaylistCurrentEntry
	{
		get
		{
			if (playlistIndex < 0 || playlistIndex >= PlaylistCurrent.Entries.Count)
			{
				return null;
			}
			return PlaylistCurrent.Entries[playlistIndex];
		}
	}

	internal bool SupportLevelingEnabled => LevelingModeEnum == Enums.LevelingMode.Support;

	internal bool TrustLevelingEnabled => LevelingModeEnum.IsTrustLeveling();

	internal bool LevelingEnabled => LevelingModeEnum != Enums.LevelingMode.None;

	internal static string Name => "AutoDuty";

	internal static AutoDuty Plugin { get; private set; }

	internal static ConfigurationProfileV2 Configuration => ConfigurationMain.Instance.GetCurrentConfig;

	public int Version { get; set; }

	internal Enums.Stage Stage
	{
		get;
		set
		{
			switch (value)
			{
			case Enums.Stage.Stopped:
				StopAndResetAll();
				break;
			case Enums.Stage.Paused:
				previousStage = Stage;
				if (VNavmesh_IPCSubscriber.Path_NumWaypoints > 0)
				{
					VNavmesh_IPCSubscriber.Path_Stop();
				}
				FollowHelper.SetFollow(null);
				taskManager.StepMode = true;
				States |= Enums.PluginState.Paused;
				break;
			case Enums.Stage.Action:
				ActionInvoke();
				break;
			case Enums.Stage.Condition:
				action = "ConditionChange";
				SchedulerHelper.ScheduleAction("ConditionChangeStageReadingPath", () =>
				{
					field = Enums.Stage.Reading_Path;
				}, () => !Svc.Condition[(ConditionFlag)45] && !Svc.Condition[(ConditionFlag)51] && !Svc.Condition[(ConditionFlag)61]);
				break;
			case Enums.Stage.Waiting_For_Combat:
				BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat);
				break;
			case Enums.Stage.Reading_Path:
			{
				Enums.Stage stage = field;
				if (stage != Enums.Stage.Waiting_For_Combat && stage != Enums.Stage.Revived && stage != Enums.Stage.Looping && stage != Enums.Stage.Idle)
				{
					MultiboxUtility.MultiboxBlockingNextStep = true;
				}
				break;
			}
			case Enums.Stage.Idle:
				if (VNavmesh_IPCSubscriber.Path_NumWaypoints > 0)
				{
					VNavmesh_IPCSubscriber.Path_Stop();
				}
				break;
			case Enums.Stage.Looping:
				if (runStartTime.Equals(DateTime.UnixEpoch))
				{
					runStartTime = DateTime.UtcNow;
				}
				break;
			}
			if (value != Enums.Stage.Paused)
			{
				taskManager.StepMode = false;
				States &= ~Enums.PluginState.Paused;
			}
			bool flag = ((value == Enums.Stage.Stopped || value == Enums.Stage.Paused) ? true : false);
			if (flag && !runStartTime.Equals(DateTime.UnixEpoch))
			{
				ConfigurationMain.Instance.stats.timeSpent += DateTime.UtcNow.Subtract(runStartTime);
				runStartTime = DateTime.UnixEpoch;
				ConfigurationProfileV2.Save();
			}
			Svc.Log.Debug("Stage from " + field.ToCustomString() + " to " + value.ToCustomString(), Array.Empty<object>());
			field = value;
		}
	}

	internal Enums.LevelingMode LevelingModeEnum
	{
		get
		{
			return levelingModeEnum;
		}
		set
		{
			if (value != Enums.LevelingMode.None)
			{
				Svc.Log.Debug($"Setting Leveling mode to {value}", Array.Empty<object>());
				Classes.Content content = LevelingHelper.SelectHighestLevelingRelevantDuty(value);
				if (content != null)
				{
					levelingModeEnum = value;
					MainTab.DutySelected = ContentPathsManager.DictionaryPaths[content.TerritoryType];
					CurrentTerritoryContent = content;
					MainTab.DutySelected.SelectPath(out currentPath);
					Svc.Log.Debug("Leveling Mode: Setting duty to " + content.Name, Array.Empty<object>());
				}
				else
				{
					MainTab.DutySelected = null;
					mainListClicked = false;
					CurrentTerritoryContent = null;
					levelingModeEnum = Enums.LevelingMode.None;
					Svc.Log.Debug("Leveling Mode: No appropriate leveling duty found", Array.Empty<object>());
				}
			}
			else
			{
				MainTab.DutySelected = null;
				mainListClicked = false;
				CurrentTerritoryContent = null;
				levelingModeEnum = Enums.LevelingMode.None;
			}
		}
	}

	internal Enums.PluginState States
	{
		get;
		set
		{
			field = value;
			if (Configuration.DutyConfig.DisableRenderWhileActive)
			{
				if (field == Enums.PluginState.None)
				{
					RenderDisableManager.RemoveRequest();
				}
				else
				{
					RenderDisableManager.PlaceRequest();
				}
			}
		}
	}

	internal static IGameObject? ClosestObject
	{
		get
		{
			if (!((IEnumerable<IGameObject>)Svc.Objects).Where((IGameObject o) =>
			{
				//IL_0009: Unknown result type (might be due to invalid IL or missing references)
				return o.IsTargetable && o.ObjectKind.EqualsAny<ObjectKind>(new ObjectKind[2]
				{
					(ObjectKind)7,
					(ObjectKind)2
				});
			}).OrderBy(ObjectHelper.GetDistanceToPlayer).TryGetFirst(out var value))
			{
				return null;
			}
			return value;
		}
	}

	internal MainWindow MainWindow { get; init; }

	internal Overlay Overlay { get; init; }

	internal static bool InDungeon => ContentHelper.DictionaryContent.ContainsKey(Svc.ClientState.TerritoryType);

	public DutyDataTemporary? DutyData { get; set; } = new DutyDataTemporary();

	private unsafe bool StopLoop
	{
		get
		{
			if (Configuration.Loop.Termination.Enabled)
			{
				if (CurrentTerritoryContent != null && (!Configuration.Loop.Termination.StopLevel || Player.Level < Configuration.Loop.Termination.StopLevelInt) && (!Configuration.Loop.Termination.StopNoRestedXP || ((AgentHUD)AgentHUD.Instance()).ExpRestedExperience != 0) && (!Configuration.Loop.Termination.TerminationBLUSpellsEnabled || !(Configuration.Loop.Termination.TerminationBLUSpellsAll ? Configuration.Loop.Termination.TerminationBLUSpells.All(BLUHelper.SpellUnlocked) : Configuration.Loop.Termination.TerminationBLUSpells.Any(BLUHelper.SpellUnlocked))) && (!Configuration.Loop.Termination.StopItemQty || !(Configuration.Loop.Termination.StopItemAll ? Configuration.Loop.Termination.StopItemQtyItemDictionary.All((KeyValuePair<uint, KeyValuePair<string, int>> x) => ((InventoryManager)InventoryManager.Instance()).GetInventoryItemCount(x.Key, false, true, true, (short)0) >= x.Value.Value) : Configuration.Loop.Termination.StopItemQtyItemDictionary.Any((KeyValuePair<uint, KeyValuePair<string, int>> x) => ((InventoryManager)InventoryManager.Instance()).GetInventoryItemCount(x.Key, false, true, true, (short)0) >= x.Value.Value))) && (!Configuration.Loop.Termination.StopWhenDutyGathered || !GlamourLog_IPCSubscriber.AllStoredFromDungeon(Plugin.CurrentTerritoryContent.TerritoryType)) && (!Configuration.Loop.Termination.TerminationInventoryFree || Configuration.Loop.Termination.TerminationInventoryFreeSlots < InventoryHelper.SlotsFree))
				{
					if (Configuration.Loop.Termination.TerminationiLvl)
					{
						return InventoryHelper.CurrentItemLevel >= Configuration.Loop.Termination.TerminationiLvlInt;
					}
					return false;
				}
				return true;
			}
			return false;
		}
	}

	public AutoDuty()
	{
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected Obj, but got Unknown
		//IL_06ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_06b7: Expected Obj, but got Unknown
		//IL_06b2: Unknown result type (might be due to invalid IL or missing references)
		//IL_06bc: Expected Obj, but got Unknown
		//IL_06ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_06d8: Expected Obj, but got Unknown
		//IL_06d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_06d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0717: Expected Obj, but got Unknown
		//IL_0775: Unknown result type (might be due to invalid IL or missing references)
		//IL_077f: Expected Obj, but got Unknown
		//IL_07dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_07e6: Expected Obj, but got Unknown
		//IL_07f2: Unknown result type (might be due to invalid IL or missing references)
		//IL_07fc: Expected Obj, but got Unknown
		//IL_0808: Unknown result type (might be due to invalid IL or missing references)
		//IL_0812: Expected Obj, but got Unknown
		//IL_081e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0828: Expected Obj, but got Unknown
		//IL_0834: Unknown result type (might be due to invalid IL or missing references)
		//IL_083e: Expected Obj, but got Unknown
		//IL_0794: Unknown result type (might be due to invalid IL or missing references)
		//IL_0799: Unknown result type (might be due to invalid IL or missing references)
		//IL_079f: Expected Obj, but got Unknown
		try
		{
			Plugin = this;
			IPCBase.DefaultWrapper = SafeWrapper.IPCException;
			ECommonsMain.Init(PluginInterface, Plugin, Module.DalamudReflector, Module.ObjectFunctions);
			PctService.Initialize(PluginInterface);
			isDev = PluginInterface.IsDev;
			EzConfig.DefaultSerializationFactory = new ConfigurationMain.AutoDutySerializationFactory();
			configDirectory = PluginInterface.ConfigDirectory;
			configFile = PluginInterface.ConfigFile;
			dalamudDirectory = configFile.Directory?.Parent;
			pathsDirectory = new DirectoryInfo(configDirectory.FullName + "/paths");
			assemblyFileInfo = PluginInterface.AssemblyLocation;
			assemblyDirectoryInfo = assemblyFileInfo.Directory;
			Version = (PluginInterface.IsDev ? new Version(0, 0, 0, 344) : (PluginInterface.IsTesting ? (PluginInterface.Manifest.TestingAssemblyVersion ?? PluginInterface.Manifest.AssemblyVersion) : PluginInterface.Manifest.AssemblyVersion)).Revision;
			if (!configDirectory.Exists)
			{
				configDirectory.Create();
			}
			if (!pathsDirectory.Exists)
			{
				pathsDirectory.Create();
			}
			taskManager = new TaskManager(new TaskManagerConfiguration
			{
				AbortOnTimeout = false,
				TimeoutSilently = true,
				TimeLimitMS = 10000,
				ShowDebug = true
			});
			TrustHelper.PopulateTrustMembers();
			ContentHelper.PopulateDuties();
			RepairNPCHelper.PopulateRepairNPCs();
			FileHelper.Init();
			ConfigurationMain.Initialization();
			Patcher.Patch(skipMD5: false, startup: true);
			LocalizationManager.Initialize();
			overrideAfk = new OverrideAFK();
			ipcProvider = new IPCProvider();
			DailyRoutinesIpc.Initialize(PluginInterface);
			squadronManager = new SquadronManager(taskManager);
			variantManager = new VariantManager(taskManager);
			crucibleManager = new CrucibleManager(taskManager);
			actions = new ActionsManager(Plugin, taskManager);
			overrideCamera = new OverrideCamera();
			Overlay = new Overlay();
			MainWindow = new MainWindow();
			windowSystem.AddWindow((IWindow)(object)MainWindow);
			windowSystem.AddWindow((IWindow)(object)Overlay);
			if (Svc.ClientState.IsLoggedIn)
			{
				ClientStateOnLogin();
			}
			ActiveHelper.InvokeAllHelpers();
			commands = new (string[], string, Action<string[]>)[13]
			{
				(new string[2] { "config", "cfg" }, "opens config window / modifies config", (string[] argsArray) =>
				{
					if (argsArray.Length < 2)
					{
						OpenConfigUI();
					}
					else if (argsArray[1] == "list")
					{
						ConfigHelper.ListConfig();
					}
					else
					{
						ConfigHelper.ModifyConfig(argsArray[1], argsArray[2..]);
					}
				}),
				(new string[1] { "start" }, "starts autoduty when in a Duty", (string[] _) =>
				{
					Run(Svc.ClientState.TerritoryType, 1);
				}),
				(new string[1] { "stop" }, "stops everything", (string[] _) =>
				{
					Plugin.Stage = Enums.Stage.Stopped;
				}),
				(new string[1] { "pause" }, "pause route", (string[] _) =>
				{
					Plugin.Stage = Enums.Stage.Paused;
				}),
				(new string[1] { "resume" }, "resume route", (string[] _) =>
				{
					if (Plugin.Stage == Enums.Stage.Paused)
					{
						Plugin.taskManager.StepMode = false;
						Plugin.Stage = Plugin.previousStage;
						Plugin.States &= ~Enums.PluginState.Paused;
					}
				}),
				(new string[1] { "queue" }, "queues duty", (string[] argsArray) =>
				{
					QueueHelper.Invoke(ContentHelper.DictionaryContent.FirstOrDefault((KeyValuePair<uint, Classes.Content> x) => x.Value.Name.Equals(string.Join(" ", argsArray).Replace("queue ", string.Empty), StringComparison.InvariantCultureIgnoreCase)).Value ?? null, Configuration.Meta.DutyModeEnum);
				}),
				(new string[1] { "overlay" }, "opens overlay", (string[] argsArray) =>
				{
					//IL_007f: Unknown result type (might be due to invalid IL or missing references)
					//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
					//IL_00b7: Unknown result type (might be due to invalid IL or missing references)
					//IL_009d: Unknown result type (might be due to invalid IL or missing references)
					//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
					//IL_00c4: Unknown result type (might be due to invalid IL or missing references)
					//IL_00fe: Unknown result type (might be due to invalid IL or missing references)
					//IL_0108: Unknown result type (might be due to invalid IL or missing references)
					//IL_00e6: Unknown result type (might be due to invalid IL or missing references)
					//IL_00f0: Unknown result type (might be due to invalid IL or missing references)
					if (argsArray.Length == 1)
					{
						Configuration.Overlay.Show = true;
						((Window)Overlay).IsOpen = true;
						if (!Plugin.States.HasAnyFlag(Enums.PluginState.Looping, Enums.PluginState.Navigating))
						{
							Configuration.Overlay.HideWhenStopped = false;
						}
					}
					else
					{
						string text = argsArray[1].ToLower();
						if (!(text == "lock"))
						{
							if (text == "nobg")
							{
								if (((Enum)((Window)Overlay).Flags).HasFlag((Enum)(object)(ImGuiWindowFlags)128))
								{
									Overlay overlay = Overlay;
									((Window)overlay).Flags = (ImGuiWindowFlags)(((Window)overlay).Flags - 128);
								}
								else
								{
									Overlay overlay2 = Overlay;
									((Window)overlay2).Flags = (ImGuiWindowFlags)(((Window)overlay2).Flags | 0x80);
								}
							}
						}
						else if (((Enum)((Window)Overlay).Flags).HasFlag((Enum)(object)(ImGuiWindowFlags)4))
						{
							Overlay overlay3 = Overlay;
							((Window)overlay3).Flags = (ImGuiWindowFlags)(((Window)overlay3).Flags - 4);
						}
						else
						{
							Overlay overlay4 = Overlay;
							((Window)overlay4).Flags = (ImGuiWindowFlags)(((Window)overlay4).Flags | 4);
						}
					}
				}),
				(new string[1] { "skipstep" }, "skips the current step", (string[] _) =>
				{
					if (States.HasFlag(Enums.PluginState.Navigating))
					{
						indexer++;
						Stage = Enums.Stage.Reading_Path;
					}
				}),
				(new string[1] { "movetoflag" }, "moves to the flag map marker", (string[] _) =>
				{
					MapHelper.MoveToMapMarker();
				}),
				(new string[1] { "ttfull" }, "opens packs, registers cards and sells the rest", (string[] _) =>
				{
					taskManager.Enqueue((Action)ActiveHelperBase<CofferHelper, CofferOpenLoopActionConfig>.Invoke, (TaskManagerConfiguration?)null);
					taskManager.Enqueue(() => ActiveHelperBase<CofferHelper, CofferOpenLoopActionConfig>.State == Enums.ActionState.None, new TaskManagerConfiguration(600000));
					taskManager.Enqueue((Action)ActiveHelperBase<TripleTriadCardUseHelper, TripleTriadUseLoopActionConfig>.Invoke, (TaskManagerConfiguration?)null);
					taskManager.EnqueueDelay(200);
					taskManager.Enqueue(() => ActiveHelperBase<TripleTriadCardUseHelper, TripleTriadUseLoopActionConfig>.State == Enums.ActionState.None, new TaskManagerConfiguration(600000));
					taskManager.EnqueueDelay(200);
					taskManager.Enqueue((Action)ActiveHelperBase<TripleTriadCardSellHelper, TripleTriadSellLoopActionConfig>.Invoke, (TaskManagerConfiguration?)null);
					taskManager.Enqueue(() => ActiveHelperBase<TripleTriadCardSellHelper, TripleTriadSellLoopActionConfig>.State == Enums.ActionState.None, new TaskManagerConfiguration(120000));
				}),
				(new string[1] { "run" }, "starts auto duty in territory type specified", (string[] argsArray) =>
				{
					Enums.DutyMode result2;
					uint result3;
					int result4;
					Classes.Content value2;
					if (Plugin.LevelingEnabled)
					{
						int result;
						if (argsArray.Length < 2)
						{
							Svc.Log.Info($"{"Run Error: Incorrect usage: "}Argument count must be at least 3, you inputted {argsArray.Length - 1}{"\nCorrect usage: /autoduty run LoopTimesInteger\nexample: /autoduty run 10"}", Array.Empty<object>());
						}
						else if (!int.TryParse(argsArray[1], out result))
						{
							Svc.Log.Info("Run Error: Incorrect usage: Argument 1 must be an integer, you inputted " + argsArray[3] + "\nCorrect usage: /autoduty run LoopTimesInteger\nexample: /autoduty run 10", Array.Empty<object>());
						}
						else
						{
							Run(0u, result);
						}
					}
					else if (argsArray.Length < 4)
					{
						Svc.Log.Info($"{"Run Error: Incorrect usage: "}Argument count must be at least 3, you inputted {argsArray.Length - 1}{"\nCorrect usage: /autoduty run DutyMode TerritoryTypeInteger LoopTimesInteger (optional)BareModeBool\nexample: /autoduty run Support 1036 10 true\nYou can get the TerritoryTypeInteger from /autoduty tt name of territory (will be logged and copied to clipboard)"}", Array.Empty<object>());
					}
					else if (!Enum.TryParse<Enums.DutyMode>(argsArray[1], ignoreCase: true, out result2))
					{
						Svc.Log.Info("Run Error: Incorrect usage: Argument 1 must be a DutyMode enum Type, you inputted " + argsArray[1] + "\nCorrect usage: /autoduty run DutyMode TerritoryTypeInteger LoopTimesInteger (optional)BareModeBool\nexample: /autoduty run Support 1036 10 true\nYou can get the TerritoryTypeInteger from /autoduty tt name of territory (will be logged and copied to clipboard)", Array.Empty<object>());
					}
					else if (!uint.TryParse(argsArray[2], out result3))
					{
						Svc.Log.Info("Run Error: Incorrect usage: Argument 2 must be an unsigned integer, you inputted " + argsArray[2] + "\nCorrect usage: /autoduty run DutyMode TerritoryTypeInteger LoopTimesInteger (optional)BareModeBool\nexample: /autoduty run Support 1036 10 true\nYou can get the TerritoryTypeInteger from /autoduty tt name of territory (will be logged and copied to clipboard)", Array.Empty<object>());
					}
					else if (!int.TryParse(argsArray[3], out result4))
					{
						Svc.Log.Info("Run Error: Incorrect usage: Argument 3 must be an integer, you inputted " + argsArray[3] + "\nCorrect usage: /autoduty run DutyMode TerritoryTypeInteger LoopTimesInteger (optional)BareModeBool\nexample: /autoduty run Support 1036 10 true\nYou can get the TerritoryTypeInteger from /autoduty tt name of territory (will be logged and copied to clipboard)", Array.Empty<object>());
					}
					else if (!ContentHelper.DictionaryContent.TryGetValue(result3, out value2))
					{
						Svc.Log.Info("Run Error: Incorrect usage: Argument 2 value was not in our ContentList or has no Path, you inputted " + argsArray[2] + "\nCorrect usage: /autoduty run DutyMode TerritoryTypeInteger LoopTimesInteger (optional)BareModeBool\nexample: /autoduty run Support 1036 10 true\nYou can get the TerritoryTypeInteger from /autoduty tt name of territory (will be logged and copied to clipboard)", Array.Empty<object>());
					}
					else if (!value2.DutyModes.HasFlag(result2))
					{
						Svc.Log.Info($"{"Run Error: Incorrect usage: "}Argument 2 value was not of type {result2}, which you inputted in Argument 1, Argument 2 value was {argsArray[2]}{"\nCorrect usage: /autoduty run DutyMode TerritoryTypeInteger LoopTimesInteger (optional)BareModeBool\nexample: /autoduty run Support 1036 10 true\nYou can get the TerritoryTypeInteger from /autoduty tt name of territory (will be logged and copied to clipboard)"}", Array.Empty<object>());
					}
					else if (!value2.CanRun(-1, result2))
					{
						string value3 = ((!UIState.IsInstanceContentCompleted(value2.Id)) ? "You don't have it unlocked" : ((!ContentPathsManager.DictionaryPaths.ContainsKey(value2.TerritoryType)) ? "There is no path file" : ((PlayerHelper.GetCurrentLevelFromSheet() < value2.ClassJobLevelRequired) ? $"Your Lvl({PlayerHelper.GetCurrentLevelFromSheet()}) is less than {value2.ClassJobLevelRequired}" : ((InventoryHelper.CurrentItemLevel < value2.ItemLevelRequired) ? $"Your iLvl({InventoryHelper.CurrentItemLevel}) is less than {value2.ItemLevelRequired}" : "Your trust party is not of correct levels"))));
						Svc.Log.Info($"Unable to run {value2.Name}, {value3} {value2.CanTrustRun()}", Array.Empty<object>());
					}
					else
					{
						Configuration.Meta.DutyModeEnum = result2;
						bool result5 = default;
						Run(result3, result4, startFromZero: true, (argsArray.Length > 4 && bool.TryParse(argsArray[4], out result5)) & result5);
					}
				}),
				(new string[1] { "dataid" }, "Logs and copies your target's dataid to clipboard", (string[] argsArray) =>
				{
					//IL_0097: Unknown result type (might be due to invalid IL or missing references)
					//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
					IGameObject val3 = null;
					if (argsArray.Length == 2)
					{
						val3 = Svc.Objects[int.TryParse(argsArray[1], out var result) ? result : (-1)] ?? null;
					}
					else
					{
						IGameObject target = Svc.Targets.Target;
						val3 = ObjectHelper.GetObjectByName(((target != null) ? target.Name.TextValue : null) ?? "");
					}
					Svc.Log.Info($"{((val3 != null) ? new uint?(val3.BaseId) : ((uint?)null))}", Array.Empty<object>());
					ImU8String clipboardText = new ImU8String(0, 1);
					clipboardText.AppendFormatted<uint?>((val3 != null) ? new uint?(val3.BaseId) : ((uint?)null));
					ImGui.SetClipboardText(clipboardText);
				}),
				(new string[1] { "leveling" }, "Enables leveling mode (0 = disabled)", (string[] argsArray) =>
				{
					if (argsArray.Length == 2 && int.TryParse(argsArray[1], out var result))
					{
						LevelingModeEnum = (Enums.LevelingMode)result;
					}
					else
					{
						LevelingModeEnum = Enums.LevelingMode.None;
					}
				})
			};
			commands = commands.Concat(from iah in ActiveHelper.activeHelpers
				where iah.Commands != null
				select ((string[], string, Action<string[]>))(iah.Commands, iah.CommandDescription, iah.OnCommand)).ToArray();
			Svc.Commands.AddHandler("/ad", new CommandInfo((HandlerDelegate)OnCommand));
			Svc.Commands.AddHandler("/autoduty", new CommandInfo((HandlerDelegate)OnCommand)
			{
				HelpMessage = string.Join("\n", commands.Select(((string[], string, Action<string[]>) tuple) => "/autoduty or /ad " + string.Join(" / ", tuple.Item1) + " -> " + tuple.Item2))
			});
			PluginInterface.UiBuilder.Draw += DrawUI;
			PluginInterface.UiBuilder.OpenConfigUi += OpenConfigUI;
			PluginInterface.UiBuilder.OpenMainUi += OpenMainUI;
			Svc.Framework.Update += Framework_Update;
			IFramework framework = Svc.Framework;
			OnUpdateDelegate val = <>O.<4>__ScheduleInvoker;
			if (val == null)
			{
				OnUpdateDelegate val2 = SchedulerHelper.ScheduleInvoker;
				<>O.<4>__ScheduleInvoker = val2;
				val = val2;
			}
			framework.Update += val;
			Svc.ClientState.TerritoryChanged += ClientState_TerritoryChanged;
			Svc.ClientState.Login += ClientStateOnLogin;
			Svc.Condition.ConditionChange += Condition_ConditionChange;
			Svc.DutyState.DutyStarted += DutyState_DutyStarted;
			Svc.DutyState.DutyWiped += DutyState_DutyWiped;
			Svc.DutyState.DutyRecommenced += DutyState_DutyRecommenced;
			Svc.DutyState.DutyCompleted += DutyState_DutyCompleted;
			Svc.Log.MinimumLogLevel = (LogEventLevel)1;
			PluginInterface.UiBuilder.Draw += UiBuilderOnDraw;
		}
		catch (Exception value)
		{
			Svc.Log.Info($"Failed loading plugin\n{value}", Array.Empty<object>());
		}
	}

	private unsafe void OnCommand(string command, string args)
	{
		Match match = RegexHelper.ArgumentParserRegex().Match(args.ToLower());
		List<string> list = new List<string>();
		while (match.Success)
		{
			list.Add(match.Groups[(match.Groups[1].Length > 0) ? 1 : 0].Value);
			match = match.NextMatch();
		}
		string[] array = ((list.Count > 0) ? list.ToArray() : new string[1] { string.Empty });
		string check = array[0];
		Svc.Log.Debug("command with: " + args, Array.Empty<object>());
		(string[], string, Action<string[]>)[] array2 = commands;
		for (int i = 0; i < array2.Length; i++)
		{
			var (array3, _, action) = array2[i];
			if (array3.Any((string key) => check.StartsWith(key)))
			{
				Svc.Log.Debug("Activating command: " + string.Join(" / ", array3), Array.Empty<object>());
				action(array);
				return;
			}
		}
		string text = array[0];
		if (!(text == "moveto"))
		{
			if (text == "spew")
			{
				IGameObject val = null;
				IGameObject? val2;
				if (array.Length != 2)
				{
					IGameObject target = Svc.Targets.Target;
					val2 = ObjectHelper.GetObjectByName(((target != null) ? target.Name.TextValue : null) ?? "");
				}
				else
				{
					val2 = ObjectHelper.GetObjectByDataId(uint.TryParse(array[1], out var result) ? result : 0u);
				}
				val = val2;
				if (val != null)
				{
					GameObject* gObj = val.Struct();
					PrintInfo(() => "Spewing Object Information for: " + ((GameObject)gObj).NameString);
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"Spewing Object Information for: {((GameObject)gObj).GetName()}";
					});
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"DefaultPosition: {((GameObject)gObj).DefaultPosition}";
					});
					PrintInfo(() => $"DefaultRotation: {((GameObject)gObj).DefaultRotation}");
					PrintInfo(() => $"EventState: {((GameObject)gObj).EventState}");
					PrintInfo(() => $"EntityId {((GameObject)gObj).EntityId}");
					PrintInfo(() => $"LayoutId: {((GameObject)gObj).LayoutId}");
					PrintInfo(() => $"BaseId {((GameObject)gObj).BaseId}");
					PrintInfo(() => $"OwnerId: {((GameObject)gObj).OwnerId}");
					PrintInfo(() => $"ObjectIndex: {((GameObject)gObj).ObjectIndex}");
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"ObjectKind {((GameObject)gObj).ObjectKind}";
					});
					PrintInfo(() => $"SubKind: {((GameObject)gObj).SubKind}");
					PrintInfo(() => $"Sex: {((GameObject)gObj).Sex}");
					PrintInfo(() => $"CurrentDistance (YalmDistanceFromPlayerX): {((GameObject)gObj).CurrentDistance}");
					PrintInfo(() => $"TargetStatus: {((GameObject)gObj).NextTargetStatus}");
					PrintInfo(() => $"NextDistance (YalmDistanceFromPlayerZ): {((GameObject)gObj).NextDistance}");
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"TargetableStatus: {((GameObject)gObj).TargetableStatus}";
					});
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"Position: {((GameObject)gObj).Position}";
					});
					PrintInfo(() => $"Rotation: {((GameObject)gObj).Rotation}");
					PrintInfo(() => $"Scale: {((GameObject)gObj).Scale}");
					PrintInfo(() => $"Height: {((GameObject)gObj).Height}");
					PrintInfo(() => $"VfxScale: {((GameObject)gObj).VfxScale}");
					PrintInfo(() => $"HitboxRadius: {((GameObject)gObj).HitboxRadius}");
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"DrawOffset: {((GameObject)gObj).DrawOffset}";
					});
					PrintInfo(() => $"EventId: {((EventId)(&((GameObject)gObj).EventId)).Id}");
					PrintInfo(() => $"FateId: {((GameObject)gObj).FateId}");
					PrintInfo(() => $"NamePlateIconId: {((GameObject)gObj).NamePlateIconId}");
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"RenderFlags: {((GameObject)gObj).RenderFlags}";
					});
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"GetGameObjectId().ObjectId: {((GameObject)gObj).GetGameObjectId().ObjectId}";
					});
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"GetGameObjectId().Type: {((GameObject)gObj).GetGameObjectId().Type}";
					});
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"GetObjectKind: {((GameObject)gObj).GetObjectKind()}";
					});
					PrintInfo(() => $"GetIsTargetable: {((GameObject)gObj).GetIsTargetable()}");
					PrintInfo(() =>
					{
						//IL_001e: Unknown result type (might be due to invalid IL or missing references)
						return $"GetName: {((GameObject)gObj).GetName()}";
					});
					PrintInfo(() => $"GetRadius: {((GameObject)gObj).GetRadius(true)}");
					PrintInfo(() => $"GetHeight: {((GameObject)gObj).GetHeight()}");
					PrintInfo(() =>
					{
						//IL_0023: Unknown result type (might be due to invalid IL or missing references)
						return $"GetDrawObject: {*((GameObject)gObj).GetDrawObject()}";
					});
					PrintInfo(() => $"GetNameId: {((GameObject)gObj).GetNameId()}");
					PrintInfo(() => $"IsDead: {((GameObject)gObj).IsDead()}");
					PrintInfo(() => $"IsNotMounted: {((GameObject)gObj).IsNotMounted()}");
					PrintInfo(() => $"IsCharacter: {((GameObject)gObj).IsCharacter()}");
					PrintInfo(() => $"IsReadyToDraw: {((GameObject)gObj).IsReadyToDraw()}");
				}
			}
			else
			{
				OpenMainUI();
			}
		}
		else
		{
			string[] array4 = args.Replace("moveto ", "").Split("|");
			string[] array5 = array4[1].Split(", ");
			Vector3 vector = new Vector3(float.Parse(array5[0]), float.Parse(array5[1]), float.Parse(array5[2]));
			uint territoryType = Convert.ToUInt32(array4[0]);
			int i = 1;
			List<Vector3> list2 = new List<Vector3>(i);
			CollectionsMarshal.SetCount(list2, i);
			CollectionsMarshal.AsSpan(list2)[0] = vector;
			GotoHelper.Invoke(territoryType, list2, (array4.Length > 2) ? float.Parse(array4[2]) : 0.25f, (array4.Length > 3) ? float.Parse(array4[3]) : 0.25f);
		}
		static void PrintInfo(Func<string> info)
		{
			try
			{
				Svc.Log.Info(info(), Array.Empty<object>());
			}
			catch (Exception value)
			{
				Svc.Log.Info($": {value}", Array.Empty<object>());
			}
		}
	}

	private void ClientStateOnLogin()
	{
		if (Stage != Enums.Stage.Stopped || ActiveHelperBase<AutoRetainerMultiModeHelper, AutoRetainerMultiModeLoopActionConfig>.State == Enums.ActionState.Running)
		{
			return;
		}
		ConfigurationMain.Instance.SetProfileToDefault();
		SchedulerHelper.ScheduleAction("LoginConfig", () =>
		{
			if (!ConfigurationMain.Instance.charByCID.ContainsKey(Player.CID))
			{
				ConfigurationMain.Instance.charByCID.Add(Player.CID, new ConfigurationMain.CharData
				{
					CID = Player.CID,
					Name = Player.Name,
					World = Player.HomeWorldName
				});
			}
			if (Configuration.Overlay.Show && (!Configuration.Overlay.HideWhenStopped || States.HasFlag(Enums.PluginState.Looping) || States.HasFlag(Enums.PluginState.Navigating)))
			{
				SchedulerHelper.ScheduleAction("ShowOverlay", () =>
				{
					((Window)Overlay).IsOpen = true;
				}, () => PlayerHelper.IsReady);
			}
			if (Configuration.Meta.ShowMainWindowOnStartup)
			{
				SchedulerHelper.ScheduleAction("ShowMainWindowOnStartup", OpenMainUI, () => PlayerHelper.IsReady);
			}
		}, () => ConfigurationMain.Instance.Initialized);
	}

	private void UiBuilderOnDraw()
	{
		if (!PlayerHelper.IsValid)
		{
			return;
		}
		using PctDrawList pctDrawList = PctService.Draw();
		if (pctDrawList == null)
		{
			return;
		}
		BuildTab.DrawHelper(pctDrawList);
		if (!Configuration.DutyConfig.PathDrawEnabled || CurrentTerritoryContent?.TerritoryType != Svc.ClientState.TerritoryType || Actions.Count == 0 || (indexer >= 0 && indexer < Actions.Count && Actions[indexer].Name.Equals("Boss") && Stage == Enums.Stage.Action))
		{
			return;
		}
		Vector3 position = Player.Position;
		float num = 1f / (float)Configuration.DutyConfig.PathDrawStepCount;
		for (int i = Math.Clamp(indexer, 0, Actions.Count - 1); i < Actions.Count; i++)
		{
			Classes.PathAction pathAction = Actions[i];
			if (!(pathAction.Position.LengthSquared() > 1f))
			{
				continue;
			}
			float num2 = MathF.Max(0f, 1f - (float)(i - indexer) * num);
			if (num2 > 0f)
			{
				uint colorU = ImGui.GetColorU32(new Vector4(1f, 0.2f, 0f, num2));
				pctDrawList.AddCircle(pathAction.Position, 3f, colorU, 0u, 3f);
				if (i > 0)
				{
					pctDrawList.AddLine(position, pathAction.Position, 0f, ImGui.GetColorU32(new Vector4(0.8f, 0.8f, 0.8f, num2)));
				}
				if (i == indexer)
				{
					pctDrawList.AddLine(Player.Position, pathAction.Position, 0f, 16777215u);
				}
				pctDrawList.AddText(pathAction.Position, ImGui.GetColorU32(new Vector4(num2 + 0.25f)), i.ToString(), 2f);
				if (pathAction.Name.Equals("KillInRange") && int.TryParse(pathAction.Arguments[0], out var result) && result > 0)
				{
					uint colorU2 = ImGui.GetColorU32(new Vector4(0.4f, 0.2f, 0f, num2 * 0.1f));
					pctDrawList.AddCircleFilled(pathAction.Position, result, colorU2, colorU, 0u, new PctDxParams
					{
						ProjectionHeight = 5f
					});
				}
			}
			position = pathAction.Position;
		}
	}

	private void DutyState_DutyStarted(IDutyStateEventArgs args)
	{
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		dutyState = Enums.DutyState.DutyStarted;
		lastDutyStart = DateTime.UtcNow;
		DeathHelper.deathCount = 0;
		if (ContentHelper.DictionaryContent.TryGetValue(Player.Territory.RowId, out Classes.Content value) && value.DutyModes.HasFlag(Enums.DutyMode.Regular))
		{
			if (ConfigurationMain.Instance.dutyCountResetDate <= DateTime.UtcNow)
			{
				ConfigurationMain.Instance.dutyCountSinceReset.Clear();
			}
			if (ConfigurationMain.Instance.dutyCountSinceReset.TryAdd(Player.CID, 0))
			{
				ConfigurationMain.Instance.dutyCountResetDate = TimeHelper.GetNextDateTimeForHour(8);
				Svc.Log.Debug($"[DutyCount] Added {Player.CID} and set date to {TimeHelper.GetNextDateTimeForHour(8)}", Array.Empty<object>());
			}
			ConfigurationMain.Instance.dutyCountSinceReset[Player.CID]++;
		}
	}

	private void DutyState_DutyWiped(IDutyStateEventArgs args)
	{
		dutyState = Enums.DutyState.DutyWiped;
	}

	private void DutyState_DutyRecommenced(IDutyStateEventArgs args)
	{
		dutyState = Enums.DutyState.DutyRecommenced;
	}

	private void DutyState_DutyCompleted(IDutyStateEventArgs args)
	{
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		Svc.Log.Warning("Duty Done", Array.Empty<object>());
		dutyState = Enums.DutyState.DutyComplete;
		Enums.PluginState states = States;
		if ((states != Enums.PluginState.None && states != Enums.PluginState.Paused) || 1 == 0)
		{
			TimeSpan duration = DateTime.UtcNow.Subtract(lastDutyStart);
			ConfigurationMain.StatData stats = ConfigurationMain.Instance.stats;
			stats.dutyRecords.Add(new Classes.DutyDataRecord(DateTime.UtcNow, duration, Player.Territory.RowId, Player.CID, InventoryHelper.CurrentItemLevel, Player.Job, DeathHelper.deathCount));
			stats.dungeonsRun++;
			ConfigurationProfileV2.Save();
			StatsTab.refilter = true;
		}
		CheckFinishing();
	}

	internal void ExitDuty()
	{
		actions.ExitDuty(new Classes.PathAction());
	}

	internal void LoadPath()
	{
		try
		{
			if (CurrentTerritoryContent == null || (CurrentTerritoryContent != null && CurrentTerritoryContent.TerritoryType != Svc.ClientState.TerritoryType))
			{
				if (!ContentHelper.DictionaryContent.TryGetValue(Svc.ClientState.TerritoryType, out Classes.Content value))
				{
					Actions.Clear();
					pathFile = "";
					return;
				}
				CurrentTerritoryContent = value;
			}
			if (MultiboxUtility.Config.MultiBox && MultiboxUtility.Config.SynchronizePath && !MultiboxUtility.Config.Host)
			{
				return;
			}
			Actions.Clear();
			if (!ContentPathsManager.DictionaryPaths.TryGetValue(Svc.ClientState.TerritoryType, out ContentPathsManager.ContentPathContainer value2))
			{
				pathFile = $"{pathsDirectory.FullName}{Path.DirectorySeparatorChar}({Svc.ClientState.TerritoryType}) {CurrentTerritoryContent?.EnglishName?.Replace(":", "")}.json";
				return;
			}
			if (States.HasFlag(Enums.PluginState.Looping) && Configuration.Meta.AutoDutyModeEnum == Enums.AutoDutyMode.Playlist)
			{
				string s = PlaylistCurrentEntry?.Path ?? null;
				if (s != null)
				{
					currentPath = value2.Paths.IndexOf((ContentPathsManager.DutyPath dp) => dp.FileName.Equals(s, StringComparison.InvariantCultureIgnoreCase));
				}
			}
			ContentPathsManager.DutyPath dutyPath = ((currentPath < 0) ? value2.SelectPath(out currentPath) : value2.Paths[(currentPath > -1) ? currentPath : 0]);
			pathFile = dutyPath?.FilePath ?? "";
			if (dutyPath?.Actions != null)
			{
				Actions = dutyPath.Actions.ToList();
			}
			if (MultiboxUtility.Config.MultiBox && MultiboxUtility.Config.SynchronizePath && MultiboxUtility.Config.Host)
			{
				MultiboxUtility.Server.SendPath();
			}
		}
		catch (Exception ex)
		{
			Svc.Log.Error(ex.ToString(), Array.Empty<object>());
		}
	}

	private void TrustLeveling()
	{
		if (TrustLevelingEnabled && TrustHelper.Members.Any((KeyValuePair<Enums.TrustMemberName, Classes.TrustMember> tm) => tm.Value.Level < tm.Value.LevelCap))
		{
			taskManager.Enqueue(() =>
			{
				Svc.Log.Debug("Trust Leveling Enabled", Array.Empty<object>());
			}, "TrustLeveling-Debug");
			taskManager.Enqueue(() =>
			{
				TrustHelper.ClearCachedLevels(CurrentTerritoryContent);
			}, "TrustLeveling-ClearCachedLevels");
			taskManager.Enqueue(() =>
			{
				TrustHelper.GetLevels(CurrentTerritoryContent);
			}, "TrustLeveling-GetLevels");
			taskManager.EnqueueDelay(50);
			taskManager.Enqueue(() => TrustHelper.State != Enums.ActionState.Running, "TrustLeveling-RecheckingTrustLevels");
		}
	}

	private void ClientState_TerritoryChanged(uint t)
	{
		if (MultiboxUtility.Config.MultiBox)
		{
			bool flag = ContentHelper.DictionaryContent.ContainsKey(t);
			if (!MultiboxUtility.Config.Host)
			{
				if (flag)
				{
					Run(t, 1);
				}
			}
			else if (!flag)
			{
				MultiboxUtility.Server.ExitDuty();
			}
		}
		Enums.Stage stage = Stage;
		if ((stage == Enums.Stage.Stopped || stage == Enums.Stage.Paused) ? true : false)
		{
			return;
		}
		Svc.Log.Debug($"ClientState_TerritoryChanged: t={t}", Array.Empty<object>());
		currentTerritoryType = t;
		mainListClicked = false;
		DutyData = null;
		if (t == 0)
		{
			return;
		}
		currentPath = -1;
		LoadPath();
		if (!States.HasFlag(Enums.PluginState.Looping) || ActiveHelperBase<GCTurninHelper, GCTurnInLoopActionConfig>.State == Enums.ActionState.Running || ActiveHelperBase<RepairHelper, RepairLoopActionConfig>.State == Enums.ActionState.Running || ActiveHelperBase<GotoHelper, LoopActionConfigBare>.State == Enums.ActionState.Running || ActiveHelperBase<GotoInnHelper, LoopActionConfigBare>.State == Enums.ActionState.Running || ActiveHelperBase<GotoBarracksHelper, LoopActionConfigBare>.State == Enums.ActionState.Running || ActiveHelperBase<GotoHousingHelper, LoopActionConfigBare>.State == Enums.ActionState.Running || CurrentTerritoryContent == null)
		{
			Svc.Log.Debug("We Changed Territories but are doing after loop actions or not running at all or in a Territory not supported by AutoDuty", Array.Empty<object>());
			return;
		}
		ConfigurationProfileV2 configuration = Configuration;
		if (configuration != null)
		{
			ConfigurationProfileV2.OverlayConfig overlay = configuration.Overlay;
			if (overlay != null && overlay.Show && overlay.HideWhenStopped && !States.HasFlag(Enums.PluginState.Looping))
			{
				((Window)Overlay).IsOpen = false;
				((Window)MainWindow).IsOpen = true;
			}
		}
		action = "";
		if (t == CurrentTerritoryContent.TerritoryType)
		{
			return;
		}
		if (currentLoop < Configuration.Meta.LoopTimes || Configuration.Meta.AutoDutyModeEnum == Enums.AutoDutyMode.Playlist)
		{
			taskManager.Abort();
			taskManager.Enqueue(() =>
			{
				Svc.Log.Debug($"Loop {currentLoop} of {Configuration.Meta.LoopTimes}", Array.Empty<object>());
			}, "Loop-Debug");
			taskManager.Enqueue(() =>
			{
				Stage = Enums.Stage.Looping;
			}, "Loop-SetStage=99");
			taskManager.Enqueue(() =>
			{
				States &= ~Enums.PluginState.Navigating;
			}, "Loop-RemoveNavigationState");
			taskManager.Enqueue(() => PlayerHelper.IsReady, "Loop-WaitPlayerReady", new TaskManagerConfiguration(int.MaxValue));
			TrustLeveling();
			taskManager.Enqueue(() =>
			{
				if (!StopLoop)
				{
					LoopTasks(queue: true, Configuration.Loop.Between.Enabled);
					return;
				}
				taskManager.Enqueue(() =>
				{
					Svc.Log.Info("Loop Stop Condition Encountered, Stopping Loop", Array.Empty<object>());
				});
				ConfigurationProfileV2 configuration2 = Configuration;
				int between2;
				if (configuration2 != null)
				{
					ConfigurationProfileV2.LoopConfig loop = configuration2.Loop;
					if (loop != null)
					{
						ConfigurationProfileV2.LoopConfig.BetweenLoopConfig between = loop.Between;
						if (between != null && between.Enabled)
						{
							between2 = (between.ExecuteLastLoop ? 1 : 0);
							goto IL_0063;
						}
					}
				}
				between2 = 0;
				goto IL_0063;
				IL_0063:
				LoopTasks(queue: false, (byte)between2 != 0);
			}, "Loop-CheckStopLoop");
			return;
		}
		taskManager.Enqueue(() =>
		{
			Svc.Log.Debug("Loops Done", Array.Empty<object>());
		}, "Loop-Debug");
		taskManager.Enqueue(() =>
		{
			States &= ~Enums.PluginState.Navigating;
		}, "Loop-RemoveNavigationState");
		taskManager.Enqueue(() => PlayerHelper.IsReady, "Loop-WaitPlayerReady", new TaskManagerConfiguration(int.MaxValue));
		taskManager.Enqueue(() =>
		{
			Svc.Log.Debug($"Loop {currentLoop} == {Configuration.Meta.LoopTimes} we are done Looping, Invoking Loop Actions", Array.Empty<object>());
		}, "Loop-Debug");
		taskManager.Enqueue(() =>
		{
			ConfigurationProfileV2 configuration2 = Configuration;
			int between2;
			if (configuration2 != null)
			{
				ConfigurationProfileV2.LoopConfig loop = configuration2.Loop;
				if (loop != null)
				{
					ConfigurationProfileV2.LoopConfig.BetweenLoopConfig between = loop.Between;
					if (between != null && between.Enabled)
					{
						between2 = (between.ExecuteLastLoop ? 1 : 0);
						goto IL_0030;
					}
				}
			}
			between2 = 0;
			goto IL_0030;
			IL_0030:
			LoopTasks(queue: false, (byte)between2 != 0);
		}, "Loop-LoopCompleteActions");
	}

	private unsafe void Condition_ConditionChange(ConditionFlag flag, bool value)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Invalid comparison between Unknown and I4
		//IL_00ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Invalid comparison between Unknown and I4
		//IL_00c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c7: Invalid comparison between Unknown and I4
		//IL_00b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Invalid comparison between Unknown and I4
		//IL_0152: Unknown result type (might be due to invalid IL or missing references)
		//IL_0155: Invalid comparison between Unknown and I4
		//IL_00c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cc: Invalid comparison between Unknown and I4
		//IL_00b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bb: Invalid comparison between Unknown and I4
		//IL_0157: Unknown result type (might be due to invalid IL or missing references)
		//IL_015a: Invalid comparison between Unknown and I4
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d1: Invalid comparison between Unknown and I4
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c0: Invalid comparison between Unknown and I4
		//IL_015c: Unknown result type (might be due to invalid IL or missing references)
		//IL_015f: Invalid comparison between Unknown and I4
		//IL_00de: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e1: Invalid comparison between Unknown and I4
		if (Stage == Enums.Stage.Stopped)
		{
			return;
		}
		if ((int)flag == 2)
		{
			if (value)
			{
				if (Stage != Enums.Stage.Dead || DeathHelper.DeathState != Enums.PlayerLifeState.Dead)
				{
					Svc.Log.Debug("We Died, Setting Stage to Dead", Array.Empty<object>());
					DeathHelper.DeathState = Enums.PlayerLifeState.Dead;
					Stage = Enums.Stage.Dead;
				}
			}
			else if (Stage != Enums.Stage.Revived || DeathHelper.DeathState != Enums.PlayerLifeState.Revived)
			{
				Svc.Log.Debug("We Revived, Setting Stage to Revived", Array.Empty<object>());
				DeathHelper.DeathState = Enums.PlayerLifeState.Revived;
				Stage = Enums.Stage.Revived;
			}
			return;
		}
		Enums.Stage stage = Stage;
		bool flag2 = ((stage == Enums.Stage.Action || (uint)(stage - 8) <= 1u) ? true : false);
		bool flag3 = !flag2 && !recentlyWatchedCutscene && !((Conditions)Conditions.Instance()).WatchingCutscene;
		bool flag4;
		if (flag3)
		{
			if ((int)flag <= 51)
			{
				if ((int)flag != 35 && ((int)flag == 45 || (int)flag == 51))
				{
					goto IL_00d5;
				}
			}
			else if ((int)flag != 58)
			{
				if ((int)flag == 61)
				{
					goto IL_00d5;
				}
				if ((int)flag == 78)
				{
				}
			}
			flag4 = false;
			goto IL_00db;
		}
		goto IL_00f9;
		IL_00db:
		flag3 = flag4 || ((int)flag == 63 && PlayerHelper.HasStatus(1268u));
		goto IL_00f9;
		IL_00d5:
		flag4 = true;
		goto IL_00db;
		IL_00f9:
		if ((flag3 & value) && States.HasFlag(Enums.PluginState.Navigating))
		{
			Svc.Log.Info("Condition_ConditionChange: Indexer Increase and Change Stage to Condition", Array.Empty<object>());
			indexer++;
			VNavmesh_IPCSubscriber.Path_Stop();
			Stage = Enums.Stage.Condition;
		}
		flag3 = ((Conditions)Conditions.Instance()).WatchingCutscene;
		if (!flag3)
		{
			flag2 = (((int)flag == 35 || (int)flag == 58 || (int)flag == 78) ? true : false);
			flag3 = flag2;
		}
		if (flag3)
		{
			recentlyWatchedCutscene = true;
			SchedulerHelper.ScheduleAction("RecentlyWatchedCutsceneTimer", () =>
			{
				recentlyWatchedCutscene = false;
			}, 5000);
		}
	}

	public unsafe void Run(uint territoryType = 0u, int loops = 0, bool startFromZero = true, bool bareMode = false)
	{
		if (InDungeon)
		{
			Configuration.Meta.AutoDutyModeEnum = Enums.AutoDutyMode.Looping;
		}
		Svc.Log.Debug($"Run: territoryType={territoryType} loops={loops} bareMode={bareMode}", Array.Empty<object>());
		if (territoryType != 0 && !LevelingEnabled)
		{
			if (!ContentHelper.DictionaryContent.TryGetValue(territoryType, out Classes.Content value))
			{
				Svc.Log.Error($"({territoryType}) is not in our Dictionary as a compatible Duty", Array.Empty<object>());
				return;
			}
			CurrentTerritoryContent = value;
		}
		if (CurrentTerritoryContent == null)
		{
			return;
		}
		if (loops > 0)
		{
			Configuration.Meta.LoopTimes = loops;
		}
		if (bareMode)
		{
			bareModeSettingsActive |= Enums.SettingsActive.BareMode_Active;
			if (Configuration.Loop.Pre.Enabled)
			{
				bareModeSettingsActive |= Enums.SettingsActive.PreLoop_Enabled;
			}
			if (Configuration.Loop.Between.Enabled)
			{
				bareModeSettingsActive |= Enums.SettingsActive.BetweenLoop_Enabled;
			}
			if (Configuration.Loop.Termination.Enabled)
			{
				bareModeSettingsActive |= Enums.SettingsActive.TerminationActions_Enabled;
			}
			Configuration.Loop.Pre.Enabled = false;
			Configuration.Loop.Between.Enabled = false;
			Configuration.Loop.Termination.Enabled = false;
		}
		Svc.Log.Info($"Running AutoDuty in {CurrentTerritoryContent.EnglishName}, Looping {Configuration.Meta.LoopTimes} times{(bareMode ? " in BareMode (No Pre, Between or Termination Loop Actions)" : "")}", Array.Empty<object>());
		if (Configuration.Overlay.Show)
		{
			((Window)Overlay).IsOpen = true;
		}
		DailyRoutinesIpc.EnsureAutoCutsceneSkipForCurrentRun();
		Stage = Enums.Stage.Looping;
		States |= Enums.PluginState.Looping;
		SetGeneralSettings(on: false);
		VNavmesh_IPCSubscriber.SetMovementAllowed(move: true);
		taskManager.Abort();
		Svc.Log.Info($"Running {CurrentTerritoryContent.Name} {Configuration.Meta.LoopTimes} Times", Array.Empty<object>());
		if (!InDungeon)
		{
			currentLoop = 0;
			if (Configuration.Loop.Pre.Enabled)
			{
				if (Configuration.Meta.AutoDutyModeEnum == Enums.AutoDutyMode.Playlist && Plugin.PlaylistCurrentEntry != null && Plugin.PlaylistCurrentEntry.gearset.HasValue && ((RaptureGearsetModule)RaptureGearsetModule.Instance()).IsValidGearset((int)Plugin.PlaylistCurrentEntry.gearset.Value))
				{
					taskManager.Enqueue(() =>
					{
						((RaptureGearsetModule)RaptureGearsetModule.Instance()).EquipGearset((int)Plugin.PlaylistCurrentEntry.gearset.Value, (byte)0);
					});
					taskManager.Enqueue(() => PlayerHelper.IsReadyFull);
				}
				foreach (LoopActionConfig action in Configuration.Loop.Pre.Actions)
				{
					bool queue = false;
					action.Run(ref queue);
				}
			}
			taskManager.Enqueue(() =>
			{
				Svc.Log.Debug("Queueing First Run", Array.Empty<object>());
			});
			Queue(CurrentTerritoryContent);
		}
		taskManager.Enqueue(() =>
		{
			Svc.Log.Debug("Done Queueing-WaitDutyStarted, NavIsReady", Array.Empty<object>());
		});
		taskManager.Enqueue(() => Svc.DutyState.IsDutyStarted, "Run-WaitDutyStarted");
		taskManager.Enqueue(() => VNavmesh_IPCSubscriber.Nav_IsReady, "Run-WaitNavIsReady", new TaskManagerConfiguration(int.MaxValue));
		taskManager.Enqueue(() =>
		{
			Svc.Log.Debug("Start Navigation", Array.Empty<object>());
		});
		taskManager.Enqueue(() =>
		{
			StartNavigation(startFromZero);
		}, "Run-StartNavigation");
		if (currentLoop == 0)
		{
			currentLoop = 1;
			if (Configuration.Meta.AutoDutyModeEnum == Enums.AutoDutyMode.Playlist)
			{
				Configuration.Meta.LoopTimes = Plugin.PlaylistCurrentEntry?.count ?? Configuration.Meta.LoopTimes;
				Plugin.PlaylistCurrentEntry.curCount = 0;
			}
		}
	}

	internal void LoopTasks(bool queue = true, bool between = true)
	{
		taskManager.Enqueue(() => CurrentTerritoryContent != null, "Loop-WaitTillTerritory");
		MultiboxUtility.MultiboxConfiguration config = MultiboxUtility.Config;
		bool flag = config != null && config.MultiBox && !config.Host;
		if (flag)
		{
			queue = true;
		}
		if (between)
		{
			foreach (LoopActionConfig action in Configuration.Loop.Between.Actions)
			{
				action.Run(ref queue);
			}
		}
		if (flag)
		{
			queue = false;
		}
		if (MultiboxUtility.Config.MultiBox)
		{
			if (MultiboxUtility.Config.Host)
			{
				MultiboxUtility.MultiboxBlockingNextStep = true;
			}
			else
			{
				taskManager.Enqueue(() => MultiboxUtility.MultiboxBlockingNextStep = true);
			}
		}
		if (!queue)
		{
			LoopsCompleteActions();
			return;
		}
		SchedulerHelper.ScheduleAction("LoopContinueTask", () =>
		{
			if (Plugin.States != Enums.PluginState.None)
			{
				if (Configuration.Meta.AutoDutyModeEnum == Enums.AutoDutyMode.Looping && LevelingEnabled)
				{
					Svc.Log.Info("Leveling Enabled", Array.Empty<object>());
					Classes.Content content = LevelingHelper.SelectHighestLevelingRelevantDuty(LevelingModeEnum);
					if (content == null)
					{
						currentLoop = Configuration.Meta.LoopTimes;
						LoopsCompleteActions();
						return;
					}
					if (LevelingModeEnum == Enums.LevelingMode.Support && Configuration.Meta.PreferTrustOverSupportLeveling && content.ClassJobLevelRequired > 70)
					{
						levelingModeEnum = Enums.LevelingMode.Trust_Solo;
						Configuration.Meta.dutyModeEnum = Enums.DutyMode.Trust;
						Classes.Content content2 = LevelingHelper.SelectHighestLevelingRelevantDuty(LevelingModeEnum);
						if (content != content2)
						{
							levelingModeEnum = Enums.LevelingMode.Support;
							Configuration.Meta.dutyModeEnum = Enums.DutyMode.Support;
						}
					}
					Svc.Log.Info("Next Leveling Duty: " + content.Name, Array.Empty<object>());
					CurrentTerritoryContent = content;
					ContentPathsManager.DictionaryPaths[content.TerritoryType].SelectPath(out currentPath);
				}
				taskManager.Enqueue(() =>
				{
					Svc.Log.Debug("Registering New Loop", Array.Empty<object>());
				});
				Queue(CurrentTerritoryContent);
				taskManager.Enqueue(() =>
				{
					Svc.Log.Debug("Incrementing LoopCount, Setting Action Var, Wait for CorrectTerritory, PlayerIsValid, DutyStarted, and NavIsReady", Array.Empty<object>());
				});
				taskManager.Enqueue(() =>
				{
					if (Configuration.Meta.AutoDutyModeEnum == Enums.AutoDutyMode.Playlist)
					{
						currentLoop = PlaylistCurrentEntry?.curCount ?? (currentLoop + 1);
						Configuration.Meta.LoopTimes = PlaylistCurrentEntry?.count ?? Configuration.Meta.LoopTimes;
					}
					else
					{
						currentLoop++;
					}
				}, "Loop-IncrementCurrentLoop");
				taskManager.Enqueue(() =>
				{
					this.action = $"Looping: {CurrentTerritoryContent?.Name} {currentLoop} of {Configuration.Meta.LoopTimes}";
				}, "Loop-SetAction");
				taskManager.Enqueue(() => Svc.ClientState.TerritoryType == CurrentTerritoryContent?.TerritoryType, "Loop-WaitCorrectTerritory", new TaskManagerConfiguration(int.MaxValue));
				taskManager.Enqueue(() => PlayerHelper.IsValid, "Loop-WaitPlayerValid", new TaskManagerConfiguration(int.MaxValue));
				taskManager.Enqueue(() => Svc.DutyState.IsDutyStarted, "Loop-WaitDutyStarted", new TaskManagerConfiguration(int.MaxValue));
				taskManager.Enqueue(() => VNavmesh_IPCSubscriber.Nav_IsReady, "Loop-WaitNavReady", new TaskManagerConfiguration(int.MaxValue));
				taskManager.Enqueue(() =>
				{
					Svc.Log.Debug("StartNavigation", Array.Empty<object>());
				});
				taskManager.Enqueue(() =>
				{
					StartNavigation();
				}, "Loop-StartNavigation");
			}
		}, () => !MultiboxUtility.MultiboxBlockingNextStep);
	}

	private void LoopsCompleteActions()
	{
		SetGeneralSettings(on: false);
		if (Configuration.Loop.Termination.Enabled)
		{
			taskManager.Enqueue(() => PlayerHelper.IsReadyFull);
			foreach (LoopActionConfig action in Configuration.Loop.Termination.Actions)
			{
				bool queue = false;
				action.Run(ref queue);
			}
			switch (Configuration.Loop.Termination.TerminationMethodEnum)
			{
			case Enums.TerminationMode.Kill_PC:
				taskManager.Enqueue(() =>
				{
					Svc.Log.Debug("Killing PC", Array.Empty<object>());
				});
				if (!Configuration.Loop.Termination.TerminationKeepActive)
				{
					Configuration.Loop.Termination.TerminationMethodEnum = Enums.TerminationMode.Do_Nothing;
					ConfigurationProfileV2.Save();
				}
				taskManager.Enqueue(() =>
				{
					if (OperatingSystem.IsWindows())
					{
						Process.Start(new ProcessStartInfo("shutdown.exe", "-s -t 20"));
					}
					else if (OperatingSystem.IsLinux())
					{
						Process.Start(new ProcessStartInfo("shutdown", "-t 20"));
					}
					else
					{
						OperatingSystem.IsMacOS();
					}
				}, "Enqueuing SystemShutdown");
				taskManager.Enqueue(() =>
				{
					Chat.ExecuteCommand("/xlkill");
				}, "Killing the game");
				break;
			case Enums.TerminationMode.Kill_Client:
				taskManager.Enqueue(() =>
				{
					Svc.Log.Debug("Killing Client", Array.Empty<object>());
				});
				if (!Configuration.Loop.Termination.TerminationKeepActive)
				{
					Configuration.Loop.Termination.TerminationMethodEnum = Enums.TerminationMode.Do_Nothing;
					ConfigurationProfileV2.Save();
				}
				taskManager.Enqueue(() =>
				{
					Chat.ExecuteCommand("/xlkill");
				}, "Killing the game");
				break;
			case Enums.TerminationMode.Logout:
				taskManager.Enqueue(() =>
				{
					Svc.Log.Debug("Logging Out", Array.Empty<object>());
				});
				if (!Configuration.Loop.Termination.TerminationKeepActive)
				{
					Configuration.Loop.Termination.TerminationMethodEnum = Enums.TerminationMode.Do_Nothing;
					ConfigurationProfileV2.Save();
				}
				taskManager.Enqueue(() => PlayerHelper.IsReady);
				taskManager.EnqueueDelay(2000);
				taskManager.Enqueue(() =>
				{
					Chat.ExecuteCommand("/logout");
				});
				taskManager.Enqueue(() => AddonHelper.ClickSelectYesno());
				break;
			case Enums.TerminationMode.Start_AR_Multi_Mode:
				taskManager.Enqueue(() =>
				{
					Svc.Log.Debug("Starting AR Multi Mode", Array.Empty<object>());
				});
				taskManager.Enqueue(() =>
				{
					Chat.ExecuteCommand("/ays multi e");
				});
				break;
			case Enums.TerminationMode.Start_AR_Night_Mode:
				taskManager.Enqueue(() =>
				{
					Svc.Log.Debug("Starting AR Night Mode", Array.Empty<object>());
				});
				taskManager.Enqueue(() =>
				{
					Chat.ExecuteCommand("/ays night e");
				});
				break;
			}
		}
		Svc.Log.Debug("Removing Looping, Setting CurrentLoop to 0, and Setting Stage to Stopped", Array.Empty<object>());
		States &= ~Enums.PluginState.Looping;
		currentLoop = 0;
		taskManager.Enqueue(() =>
		{
			SchedulerHelper.ScheduleAction("SetStageStopped", () =>
			{
				Stage = Enums.Stage.Stopped;
			}, 1);
		});
	}

	private void Queue(Classes.Content content)
	{
		if (Configuration.Meta.DutyModeEnum == Enums.DutyMode.Variant)
		{
			variantManager.RegisterVariantDuty(content);
		}
		else if (Configuration.Meta.DutyModeEnum.EqualsAny(Enums.DutyMode.Regular, Enums.DutyMode.Trial, Enums.DutyMode.Raid, Enums.DutyMode.Support, Enums.DutyMode.Trust, Enums.DutyMode.NoviceHall))
		{
			taskManager.Enqueue(() =>
			{
				QueueHelper.Invoke(content, Configuration.Meta.DutyModeEnum);
			}, "Queue-Invoke");
			taskManager.EnqueueDelay(50);
			taskManager.Enqueue(() => ActiveHelperBase<QueueHelper, LoopActionConfigBare>.State != Enums.ActionState.Running, "Queue-WaitQueueComplete", new TaskManagerConfiguration(int.MaxValue));
		}
		else if (Configuration.Meta.DutyModeEnum == Enums.DutyMode.Squadron)
		{
			taskManager.Enqueue(() =>
			{
				ActiveHelperBase<GotoBarracksHelper, LoopActionConfigBare>.Invoke();
			}, "Queue-GotoBarracksInvoke");
			taskManager.EnqueueDelay(50);
			taskManager.Enqueue(() => ActiveHelperBase<GotoBarracksHelper, LoopActionConfigBare>.State != Enums.ActionState.Running && ActiveHelperBase<GotoInnHelper, LoopActionConfigBare>.State != Enums.ActionState.Running, "Queue-WaitGotoComplete", new TaskManagerConfiguration(int.MaxValue));
			squadronManager.RegisterSquadron(content);
		}
		else if (Configuration.Meta.DutyModeEnum == Enums.DutyMode.Crucible)
		{
			taskManager.Enqueue((Action)CrucibleManager.GotoLauda, "Queue-GotoLaudaInvoke", (TaskManagerConfiguration?)null);
			taskManager.EnqueueDelay(50);
			taskManager.Enqueue(() => ActiveHelperBase<GotoHelper, LoopActionConfigBare>.State != Enums.ActionState.Running, "Queue-WaitGotoComplete", new TaskManagerConfiguration(int.MaxValue));
			crucibleManager.RegisterCrucible(content);
		}
		taskManager.Enqueue(() => !PlayerHelper.IsValid, "Queue-WaitNotValid");
		taskManager.Enqueue(() => PlayerHelper.IsValid, "Queue-WaitValid", new TaskManagerConfiguration(int.MaxValue));
	}

	private void StageReadingPath()
	{
		if (!PlayerHelper.IsValid || !EzThrottler.Check("PathFindFailure") || indexer == -1 || indexer >= Actions.Count)
		{
			return;
		}
		action = ((Actions.Count >= indexer) ? Plugin.Actions[indexer].ToCustomString() : "") ?? "";
		this.pathAction = Actions[indexer];
		if (MultiboxUtility.MultiboxBlockingNextStep)
		{
			if (!PartyHelper.PartyInCombat())
			{
				return;
			}
			DutyDataTemporary? dutyData = Plugin.DutyData;
			if (dutyData != null && !dutyData.StopForCombat)
			{
				return;
			}
			ConfigurationProfileV2 configuration = Configuration;
			if (configuration != null)
			{
				ConfigurationProfileV2.DutyConfigConfig dutyConfig = configuration.DutyConfig;
				if (dutyConfig != null && dutyConfig.AutoManageRotationPluginState && !dutyConfig.UsingAlternativeRotationPlugin)
				{
					SetRotationPluginSettings(on: true);
				}
			}
			VNavmesh_IPCSubscriber.Path_Stop();
			if (this.pathAction.Name.Equals("Boss") && this.pathAction.Position != Vector3.Zero && ObjectHelper.BelowDistanceToPlayer(this.pathAction.Position, 50f, 10f))
			{
				bossObject = ObjectHelper.GetBossObject(25);
				if (bossObject != null)
				{
					if (MultiboxUtility.Config.Host)
					{
						MultiboxUtility.MultiboxBlockingNextStep = false;
					}
					Stage = Enums.Stage.Action;
					return;
				}
			}
			Stage = Enums.Stage.Waiting_For_Combat;
			return;
		}
		Svc.Log.Debug("Starting Action " + this.pathAction.ToCustomString(), Array.Empty<object>());
		bool flag = QueueHelper.ShouldBeUnSynced();
		if (this.pathAction.Tag.HasFlag(Enums.ActionTag.Unsynced) && !flag)
		{
			Svc.Log.Debug($"Skipping path entry {Actions[indexer]} because we are synced", Array.Empty<object>());
			indexer++;
			return;
		}
		if (this.pathAction.Tag.HasFlag(Enums.ActionTag.W2W))
		{
			ConfigurationProfileV2.DutyConfigConfig dutyConfig2 = Configuration.DutyConfig;
			bool? unsync = flag;
			if (!dutyConfig2.IsW2W(null, unsync))
			{
				Svc.Log.Debug($"Skipping path entry {Actions[indexer]} because we are not W2W-ing", Array.Empty<object>());
				indexer++;
				return;
			}
		}
		if (this.pathAction.Tag.HasFlag(Enums.ActionTag.Synced) & flag)
		{
			Svc.Log.Debug($"Skipping path entry {Actions[indexer]} because we are unsynced", Array.Empty<object>());
			indexer++;
			return;
		}
		if (this.pathAction.Tag.HasFlag(Enums.ActionTag.Comment))
		{
			Svc.Log.Debug("Skipping path entry " + Actions[indexer].Name + " because it is a comment", Array.Empty<object>());
			indexer++;
			return;
		}
		if (this.pathAction.Tag.HasFlag(Enums.ActionTag.Revival))
		{
			Svc.Log.Debug("Skipping path entry " + Actions[indexer].Name + " because it is a Revival Tag", Array.Empty<object>());
			indexer++;
			return;
		}
		if ((skipTreasureCoffer || !Configuration.DutyConfig.LootTreasure || Configuration.DutyConfig.LootBossTreasureOnly) && this.pathAction.Tag.HasFlag(Enums.ActionTag.Treasure))
		{
			Svc.Log.Debug("Skipping path entry " + Actions[indexer].Name + " because we are either in revival mode, LootTreasure is off or BossOnly", Array.Empty<object>());
			indexer++;
			return;
		}
		if (this.pathAction.Conditions.Any((PathActionCondition pac) => !pac.IsFulfilled()))
		{
			Svc.Log.Debug("Skipping path entry " + this.pathAction.Name + " because one of the conditions is not fulfilled", Array.Empty<object>());
			indexer++;
			return;
		}
		DutyDataTemporary? dutyData2 = DutyData;
		if (dutyData2 != null)
		{
			dutyData2.StayCloseToTank = !this.pathAction.Name.Equals("Boss") && !this.pathAction.Flags.HasFlag(Enums.PathActionFlags.NoPartyCoherency);
		}
		if (MultiboxUtility.Config.Host)
		{
			MultiboxUtility.MultiboxBlockingNextStep = false;
		}
		if (this.pathAction.Position == Vector3.Zero)
		{
			Stage = Enums.Stage.Action;
			return;
		}
		if (VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress || VNavmesh_IPCSubscriber.Path_IsRunning)
		{
			return;
		}
		Chat.ExecuteCommand("/automove off");
		VNavmesh_IPCSubscriber.Path_SetTolerance(0.25f);
		Classes.PathAction pathAction = this.pathAction;
		if (pathAction != null && pathAction.Name == "MoveTo")
		{
			List<string> arguments = pathAction.Arguments;
			if (arguments != null && arguments.Count > 0 && bool.TryParse(this.pathAction.Arguments[0], out var result) && !result)
			{
				int num = 1;
				List<Vector3> list = new List<Vector3>(num);
				CollectionsMarshal.SetCount(list, num);
				CollectionsMarshal.AsSpan(list)[0] = this.pathAction.Position;
				VNavmesh_IPCSubscriber.Path_MoveTo(list, fly: false);
				goto IL_0630;
			}
		}
		VNavmesh_IPCSubscriber.SimpleMove_PathfindAndMoveTo(this.pathAction.Position, canFly: false);
		goto IL_0630;
		IL_0630:
		Stage = Enums.Stage.Moving;
	}

	private unsafe void StageMoving()
	{
		if (!PlayerHelper.IsValid || indexer == -1 || indexer >= Actions.Count)
		{
			return;
		}
		action = Plugin.Actions[indexer].ToCustomString() ?? "";
		if (EzThrottler.Throttle("BossChecker", 25) && pathAction.Name.Equals("Boss") && pathAction.Position != Vector3.Zero && ObjectHelper.BelowDistanceToPlayer(pathAction.Position, 50f, 10f))
		{
			bossObject = ObjectHelper.GetBossObject(25);
			if (bossObject != null)
			{
				VNavmesh_IPCSubscriber.Path_Stop();
				Stage = Enums.Stage.Action;
				return;
			}
		}
		if (PartyHelper.PartyInCombat())
		{
			DutyDataTemporary? dutyData = Plugin.DutyData;
			if (dutyData == null || dutyData.StopForCombat)
			{
				ConfigurationProfileV2 configuration = Configuration;
				if (configuration != null)
				{
					ConfigurationProfileV2.DutyConfigConfig dutyConfig = configuration.DutyConfig;
					if (dutyConfig != null && dutyConfig.AutoManageRotationPluginState && !dutyConfig.UsingAlternativeRotationPlugin)
					{
						SetRotationPluginSettings(on: true);
					}
				}
				VNavmesh_IPCSubscriber.Path_Stop();
				Stage = Enums.Stage.Waiting_For_Combat;
				return;
			}
		}
		if (((ActionManager)ActionManager.Instance()).CastActionId == 6)
		{
			return;
		}
		if (!PlayerHelper.IsCasting && StuckHelper.IsStuck(out var count))
		{
			VNavmesh_IPCSubscriber.Path_Stop();
			if (Configuration.DutyConfig.Stuck.StuckReturn && count >= Configuration.DutyConfig.Stuck.StuckReturnX)
			{
				Svc.Log.Debug("Using Stuck Return Action", Array.Empty<object>());
				if (((ActionManager)ActionManager.Instance()).GetActionStatus((ActionType)1, 6u, 3758096384uL, true, true, (uint*)null) == 0)
				{
					BossMod_IPCSubscriber.SetMovement(on: false);
					SetRotationPluginSettings(on: false, ignoreConfig: false, ignoreTimer: true);
					((ActionManager)ActionManager.Instance()).UseAction((ActionType)1, 6u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
					SchedulerHelper.ScheduleAction("StuckHelperReturnInsurance", () =>
					{
						VNavmesh_IPCSubscriber.Path_Stop();
						((ActionManager)ActionManager.Instance()).UseAction((ActionType)1, 6u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
					}, () => ((ActionManager)ActionManager.Instance()).CastActionId != 6 && ((ActionManager)ActionManager.Instance()).GetActionStatus((ActionType)1, 6u, 3758096384uL, true, true, (uint*)null) == 0 && PlayerHelper.IsReady, runOnce: false);
					SchedulerHelper.ScheduleAction("StuckHelperReturn", () =>
					{
						VNavmesh_IPCSubscriber.Path_Stop();
						Plugin.Stage = Enums.Stage.Revived;
						DeathHelper.DeathState = Enums.PlayerLifeState.Revived;
						SchedulerHelper.ScheduleAction("StuckHelperUnschedule", () =>
						{
							SchedulerHelper.DescheduleAction("StuckHelperReturnInsurance");
						}, () => DeathHelper.DeathState == Enums.PlayerLifeState.Alive);
					}, () => ((ActionManager)ActionManager.Instance()).CastActionId != 6 && PlayerHelper.IsReady);
					return;
				}
				Svc.Log.Debug("Return action not available", Array.Empty<object>());
			}
			else if (Configuration.DutyConfig.Stuck.RebuildNavmeshOnStuck && count >= Configuration.DutyConfig.Stuck.RebuildNavmeshAfterStuckXTimes)
			{
				VNavmesh_IPCSubscriber.GetNav_Rebuild();
			}
			Stage = Enums.Stage.Idle;
			Stage = Enums.Stage.Reading_Path;
		}
		else if ((!VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress && VNavmesh_IPCSubscriber.Path_NumWaypoints == 0) || (!pathAction.Name.IsNullOrEmpty() && pathAction.Position != Vector3.Zero && ObjectHelper.GetDistanceToPlayer(pathAction.Position) <= (pathAction.Name.EqualsIgnoreCase("Interactable") ? 2f : 0.25f)))
		{
			if (pathAction.Name.IsNullOrEmpty() || pathAction.Name.Equals("MoveTo") || pathAction.Name.Equals("TreasureCoffer") || pathAction.Name.Equals("Revival"))
			{
				Stage = Enums.Stage.Reading_Path;
				indexer++;
			}
			else
			{
				VNavmesh_IPCSubscriber.Path_Stop();
				Stage = Enums.Stage.Action;
			}
		}
	}

	private void StageAction()
	{
		if (indexer == -1 || indexer >= Actions.Count)
		{
			return;
		}
		ConfigurationProfileV2 configuration = Configuration;
		if (configuration != null)
		{
			ConfigurationProfileV2.DutyConfigConfig dutyConfig = configuration.DutyConfig;
			if (dutyConfig != null && dutyConfig.AutoManageRotationPluginState && !dutyConfig.UsingAlternativeRotationPlugin && !Svc.Condition[(ConditionFlag)35])
			{
				SetRotationPluginSettings(on: true);
			}
		}
		if (!taskManager.IsBusy)
		{
			Stage = Enums.Stage.Reading_Path;
			indexer++;
		}
	}

	private unsafe void StageWaitingForCombat()
	{
		if (!EzThrottler.Throttle("CombatCheck", 250) || !PlayerHelper.IsReady || indexer == -1 || indexer >= Actions.Count || pathAction == null)
		{
			return;
		}
		action = "Waiting For Combat";
		if (ReflectionHelper.Avarice_Reflection.PositionalChanged(out var positional))
		{
			BossMod_IPCSubscriber.SetPositional(positional);
		}
		if (pathAction.Name.Equals("Boss") && pathAction.Position != Vector3.Zero && ObjectHelper.GetDistanceToPlayer(pathAction.Position) < 50f)
		{
			bossObject = ObjectHelper.GetBossObject(25);
			if (bossObject != null)
			{
				VNavmesh_IPCSubscriber.Path_Stop();
				Stage = Enums.Stage.Action;
				return;
			}
		}
		if (PartyHelper.PartyInCombat())
		{
			if (Plugin.pathAction?.Name != "Boss")
			{
				IBattleChara[] array = ((EnemyListNumberArray)EnemyListNumberArray.Instance()).Enemies.ToArray().Where((EnemyListEnemyNumberArray x) =>
				{
					//IL_0000: Unknown result type (might be due to invalid IL or missing references)
					return x.MaxHPPercent > 0;
				}).Select((EnemyListEnemyNumberArray x) =>
				{
					//IL_0007: Unknown result type (might be due to invalid IL or missing references)
					//IL_0008: Unknown result type (might be due to invalid IL or missing references)
					IGameObject? val2 = ((IEnumerable<IGameObject>)Svc.Objects).FirstOrDefault((IGameObject y) => y.EntityId == x.EntityId);
					return (IBattleChara)(object)((val2 is IBattleChara) ? val2 : null);
				})
					.ToArray();
				if (array.Length != 0 && array.All((IBattleChara x) => x != null && !ObjectHelper.IsBoss((IGameObject)(object)x) && (ObjectHelper.GetDistanceToPlayer((IGameObject)(object)x) > 25f || !((IGameObject)x).IsTargetable)))
				{
					if (!EzThrottler.Throttle("CombatRangeCheck"))
					{
						return;
					}
					IBattleChara[] array2 = array;
					for (int num = 0; num < array2.Length; num++)
					{
						Vector3? vector = VNavmesh_IPCSubscriber.Query_Mesh_PointOnFloor(((IGameObject)array2[num]).Position, a: false, 5f);
						if (vector.HasValue)
						{
							VNavmesh_IPCSubscriber.SimpleMove_PathfindAndMoveTo(vector.Value, canFly: false);
							return;
						}
					}
				}
				else
				{
					VNavmesh_IPCSubscriber.Path_Stop();
				}
			}
			if (Svc.Targets.Target == null)
			{
				IGameObject val = ObjectHelper.GetObjectsByObjectKind((ObjectKind)2)?.FirstOrDefault((IGameObject o) =>
				{
					NameplateKind nameplateKind = o.GetNameplateKind();
					return ((nameplateKind == NameplateKind.HostileEngagedSelfDamaged || nameplateKind == NameplateKind.HostileEngagedSelfUndamaged) ? true : false) && ObjectHelper.GetBattleDistanceToPlayer(o) <= 75f;
				});
				if (val != null)
				{
					Svc.Targets.Target = val;
				}
			}
			if (Configuration.DutyConfig.AutoManageBossModAISettings)
			{
				if (Svc.Targets.Target != null)
				{
					int attackableEnemyCountAroundPoint = ObjectFunctions.GetAttackableEnemyCountAroundPoint(Svc.Targets.Target.Position, 15f);
					if (!VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress && VNavmesh_IPCSubscriber.Path_IsRunning)
					{
						VNavmesh_IPCSubscriber.Path_Stop();
					}
					if (attackableEnemyCountAroundPoint > 2)
					{
						Svc.Log.Debug($"Changing MaxDistanceToTarget to {Configuration.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat}, because enemy count = {attackableEnemyCountAroundPoint}", Array.Empty<object>());
						BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat);
					}
					else
					{
						Svc.Log.Debug($"Changing MaxDistanceToTarget to {Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat}, because enemy count = {attackableEnemyCountAroundPoint}", Array.Empty<object>());
						BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat);
					}
				}
			}
			else if (!VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress && VNavmesh_IPCSubscriber.Path_IsRunning)
			{
				VNavmesh_IPCSubscriber.Path_Stop();
			}
		}
		else if (!PartyHelper.PartyInCombat() && !VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress)
		{
			BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat);
			VNavmesh_IPCSubscriber.Path_Stop();
			Stage = Enums.Stage.Reading_Path;
		}
	}

	public void StartNavigation(bool startFromZero = true)
	{
		Svc.Log.Debug($"StartNavigation: startFromZero={startFromZero}", Array.Empty<object>());
		if (ContentHelper.DictionaryContent.TryGetValue(Svc.ClientState.TerritoryType, out Classes.Content value))
		{
			CurrentTerritoryContent = value;
			pathFile = $"{Plugin.pathsDirectory.FullName}/({Svc.ClientState.TerritoryType}) {value.EnglishName?.Replace(":", "")}.json";
			LoadPath();
			if (Configuration.Overlay.Show)
			{
				((Window)Overlay).IsOpen = true;
			}
			mainListClicked = false;
			Stage = Enums.Stage.Reading_Path;
			States |= Enums.PluginState.Navigating;
			DutyData = new DutyDataTemporary();
			if (Configuration.DutyConfig.AutoManageVnavAlignCamera && !VNavmesh_IPCSubscriber.Path_GetAlignCamera)
			{
				VNavmesh_IPCSubscriber.Path_SetAlignCamera(align: true);
			}
			ConfigurationProfileV2 configuration = Configuration;
			if (configuration != null)
			{
				ConfigurationProfileV2.DutyConfigConfig dutyConfig = configuration.DutyConfig;
				if (dutyConfig != null && dutyConfig.AutoManageBossModAISettings)
				{
					ConfigurationProfileV2.DutyConfigConfig.BossModConfig bossMod = dutyConfig.BossMod;
					if (bossMod != null && bossMod.UpdatePresetsAutomatically)
					{
						BossMod_IPCSubscriber.RefreshPreset("AutoDuty", Resources.AutoDutyPreset);
						BossMod_IPCSubscriber.RefreshPreset("AutoDuty Passive", Resources.AutoDutyPassivePreset);
					}
				}
			}
			if (Configuration.DutyConfig.AutoManageBossModAISettings)
			{
				SetBMSettings();
			}
			configuration = Configuration;
			if (configuration != null)
			{
				ConfigurationProfileV2.DutyConfigConfig dutyConfig = configuration.DutyConfig;
				if (dutyConfig != null && dutyConfig.AutoManageRotationPluginState && !dutyConfig.UsingAlternativeRotationPlugin)
				{
					SetRotationPluginSettings(on: true);
				}
			}
			if (Configuration.DutyConfig.LootTreasure)
			{
				Enums.LootMethod lootMethodEnum;
				bool enabled;
				if (PandorasBox_IPCSubscriber.IsEnabled)
				{
					lootMethodEnum = Configuration.DutyConfig.LootMethodEnum;
					enabled = (uint)(lootMethodEnum - 2) <= 1u;
					PandorasBox_IPCSubscriber.SetFeatureEnabled("Automatically Open Chests", enabled);
				}
				lootMethodEnum = Configuration.DutyConfig.LootMethodEnum;
				enabled = ((lootMethodEnum == Enums.LootMethod.AutoDuty || lootMethodEnum == Enums.LootMethod.All) ? true : false);
				lootTreasure = enabled;
			}
			else
			{
				if (PandorasBox_IPCSubscriber.IsEnabled)
				{
					PandorasBox_IPCSubscriber.SetFeatureEnabled("Automatically Open Chests", enabled: false);
				}
				lootTreasure = false;
			}
			Svc.Log.Info("Starting Navigation", Array.Empty<object>());
			if (startFromZero)
			{
				indexer = 0;
			}
		}
		else
		{
			CurrentTerritoryContent = null;
			pathFile = "";
			global::AutoDuty.Windows.MainWindow.ShowPopup("Error", "Unable to load content for Territory");
		}
	}

	private void DoneNavigating()
	{
		States &= ~Enums.PluginState.Navigating;
		CheckFinishing();
	}

	private void CheckFinishing()
	{
		if (Configuration.DutyConfig.AutoExitDuty || currentLoop < Configuration.Meta.LoopTimes)
		{
			if (Stage.EqualsAny(Enums.Stage.Stopped, Enums.Stage.Paused) || (Configuration.DutyConfig.OnlyExitWhenDutyDone && dutyState != Enums.DutyState.DutyComplete) || States.HasFlag(Enums.PluginState.Navigating))
			{
				return;
			}
			if (ActiveHelperBase<ExitDutyHelper, LoopActionConfigBare>.State != Enums.ActionState.Running)
			{
				ExitDuty();
			}
			ConfigurationProfileV2 configuration = Configuration;
			if (configuration != null)
			{
				ConfigurationProfileV2.DutyConfigConfig dutyConfig = configuration.DutyConfig;
				if (dutyConfig != null && dutyConfig.AutoManageRotationPluginState && !dutyConfig.UsingAlternativeRotationPlugin)
				{
					SetRotationPluginSettings(on: false);
				}
			}
			if (Configuration.DutyConfig.AutoManageBossModAISettings)
			{
				BossMod_IPCSubscriber.DisablePresets();
			}
		}
		else
		{
			Stage = Enums.Stage.Stopped;
		}
	}

	private void GetGeneralSettings()
	{
		if (YesAlready_IPCSubscriber.IsEnabled && YesAlready_IPCSubscriber.IsPluginEnabled)
		{
			settingsActive |= Enums.SettingsActive.YesAlready;
		}
		if (PandorasBox_IPCSubscriber.IsEnabled && PandorasBox_IPCSubscriber.GetFeatureEnabled("Auto-interact with Objects in Instances") == true)
		{
			settingsActive |= Enums.SettingsActive.Pandora_Interact_Objects;
		}
		Svc.Log.Debug($"General Settings Active: {settingsActive}", Array.Empty<object>());
	}

	internal void SetGeneralSettings(bool on)
	{
		if (!on)
		{
			GetGeneralSettings();
		}
		if (Configuration.DutyConfig.AutoManageVnavAlignCamera && settingsActive.HasFlag(Enums.SettingsActive.Vnav_Align_Camera_Off))
		{
			Svc.Log.Debug($"Setting VnavAlignCamera: {on}", Array.Empty<object>());
			VNavmesh_IPCSubscriber.Path_SetAlignCamera(on);
		}
		if (PandorasBox_IPCSubscriber.IsEnabled && settingsActive.HasFlag(Enums.SettingsActive.Pandora_Interact_Objects))
		{
			Svc.Log.Debug($"Setting PandorasBos Auto-interact with Objects in Instances: {on}", Array.Empty<object>());
			PandorasBox_IPCSubscriber.SetFeatureEnabled("Auto-interact with Objects in Instances", on);
		}
		if (YesAlready_IPCSubscriber.IsEnabled && settingsActive.HasFlag(Enums.SettingsActive.YesAlready))
		{
			Svc.Log.Debug($"Setting YesAlready Enabled: {on}", Array.Empty<object>());
			YesAlready_IPCSubscriber.SetState(on);
		}
	}

	internal void SetRotationPluginSettings(bool on, bool ignoreConfig = false, bool ignoreTimer = false)
	{
		if (on && (DateTime.Now - lastRotationSetTime).TotalSeconds < 5.0 && !ignoreTimer)
		{
			return;
		}
		if (on)
		{
			lastRotationSetTime = DateTime.Now;
		}
		if (!ignoreConfig && !Configuration.DutyConfig.AutoManageRotationPluginState)
		{
			return;
		}
		bool flag = on;
		ConfigurationProfileV2 configuration = Configuration;
		bool flag2;
		if (configuration != null)
		{
			ConfigurationProfileV2.DutyConfigConfig dutyConfig = configuration.DutyConfig;
			if (dutyConfig != null)
			{
				Enums.RotationPlugin rotationPlugin = dutyConfig.RotationPlugin;
				if (rotationPlugin == Enums.RotationPlugin.WrathCombo || rotationPlugin == Enums.RotationPlugin.All)
				{
					ConfigurationProfileV2.MetaConfig meta = configuration.Meta;
					if (meta != null && meta.DutyModeEnum != Enums.DutyMode.NoviceHall)
					{
						flag2 = true;
						goto IL_009e;
					}
				}
			}
		}
		flag2 = false;
		goto IL_009e;
		IL_0111:
		bool flag3 = flag2;
		bool? flag4 = EnableRSR(flag & on & flag3);
		if ((on & flag3) && flag4.HasValue)
		{
			flag = !flag4.Value;
		}
		flag2 = on;
		bool flag5 = flag;
		if (flag5)
		{
			Enums.RotationPlugin rotationPlugin = Configuration.DutyConfig.RotationPlugin;
			bool flag6 = ((rotationPlugin == Enums.RotationPlugin.BossMod || rotationPlugin == Enums.RotationPlugin.All) ? true : false);
			flag5 = flag6 || Configuration.Meta.DutyModeEnum == Enums.DutyMode.NoviceHall;
		}
		EnableBM(flag2, flag5);
		return;
		IL_009e:
		bool flag7 = flag2;
		bool? flag8 = EnableWrath(on & flag7);
		if ((on & flag7) && flag8.HasValue)
		{
			flag = !flag8.Value;
		}
		configuration = Configuration;
		if (configuration != null)
		{
			ConfigurationProfileV2.DutyConfigConfig dutyConfig = configuration.DutyConfig;
			if (dutyConfig != null)
			{
				Enums.RotationPlugin rotationPlugin = dutyConfig.RotationPlugin;
				if (rotationPlugin == Enums.RotationPlugin.RotationSolverReborn || rotationPlugin == Enums.RotationPlugin.All)
				{
					ConfigurationProfileV2.MetaConfig meta = configuration.Meta;
					if (meta != null && meta.DutyModeEnum != Enums.DutyMode.NoviceHall)
					{
						flag2 = true;
						goto IL_0111;
					}
				}
			}
		}
		flag2 = false;
		goto IL_0111;
		static bool? EnableBM(bool active, bool rotation)
		{
			if (BossMod_IPCSubscriber.IsEnabled)
			{
				if (active)
				{
					BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat);
					if (rotation)
					{
						BossMod_IPCSubscriber.SetPreset("AutoDuty", Resources.AutoDutyPreset);
					}
					else if (Configuration.DutyConfig.AutoManageBossModAISettings)
					{
						BossMod_IPCSubscriber.SetPreset("AutoDuty Passive", Resources.AutoDutyPassivePreset);
					}
					return true;
				}
				if (!rotation || Configuration.DutyConfig.AutoManageBossModAISettings)
				{
					BossMod_IPCSubscriber.DisablePresets();
					return true;
				}
				return false;
			}
			return null;
		}
		static bool? EnableRSR(bool active)
		{
			if (RSR_IPCSubscriber.IsEnabled)
			{
				Svc.Log.Debug("RSR: " + active, Array.Empty<object>());
				if (active)
				{
					RSR_IPCSubscriber.RotationAuto();
				}
				else
				{
					RSR_IPCSubscriber.RotationStop();
				}
				return true;
			}
			return null;
		}
		static bool? EnableWrath(bool active)
		{
			if (Wrath_IPCSubscriber.IsEnabled)
			{
				bool flag9 = true;
				if (active)
				{
					flag9 = Wrath_IPCSubscriber.IsCurrentJobAutoRotationReady || (Configuration.DutyConfig.Wrath.AutoSetupJobs && Wrath_IPCSubscriber.SetJobAutoReady());
				}
				if (!active | flag9)
				{
					Svc.Log.Debug("Wrath rotation:" + active, Array.Empty<object>());
					Wrath_IPCSubscriber.SetAutoMode(active);
					return true;
				}
				return false;
			}
			return null;
		}
	}

	internal static void SetBMSettings(bool defaults = false)
	{
		BMRoleChecks();
		if (defaults)
		{
			Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased = true;
			Configuration.DutyConfig.BossMod.PositionalRoleBased = true;
		}
		BossMod_IPCSubscriber.SetMovement(on: true);
		BossMod_IPCSubscriber.SetRange(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat);
	}

	internal static void BMRoleChecks()
	{
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		//IL_012b: Unknown result type (might be due to invalid IL or missing references)
		//IL_014b: Unknown result type (might be due to invalid IL or missing references)
		if (PlayerHelper.IsValid && Configuration.DutyConfig.BossMod.PositionalRoleBased && Configuration.DutyConfig.BossMod.PositionalEnum != (Enums.Positional)((Player.ClassJob.Value.GetJobRole() == Enums.JobRole.Melee) ? 2 : 0))
		{
			Configuration.DutyConfig.BossMod.PositionalEnum = ((Player.ClassJob.Value.GetJobRole() == Enums.JobRole.Melee) ? Enums.Positional.Rear : Enums.Positional.Any);
			ConfigurationProfileV2.Save();
		}
		ClassJob value = Player.ClassJob.Value;
		Enums.JobRole jobRole = value.GetJobRole();
		bool flag = (uint)(jobRole - 1) <= 1u;
		float num = (flag ? Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleMelee : Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleRanged);
		if (PlayerHelper.IsValid && Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased && Math.Abs(Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat - num) > 0.01f)
		{
			Configuration.DutyConfig.BossMod.MaxDistanceToTargetFloat = num;
			ConfigurationProfileV2.Save();
		}
		jobRole = value.GetJobRole();
		flag = (((uint)(jobRole - 1) <= 1u || jobRole == Enums.JobRole.Ranged_Physical) ? true : false);
		float num2 = ((flag || (value.GetJobRole() == Enums.JobRole.Healer && value.RowId != 33)) ? Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleMelee : Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleRanged);
		if (PlayerHelper.IsValid && Configuration.DutyConfig.BossMod.MaxDistanceToTargetRoleBased && Math.Abs(Configuration.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat - num2) > 0.01f)
		{
			Configuration.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat = num2;
			ConfigurationProfileV2.Save();
		}
	}

	private void ActionInvoke()
	{
		if (pathAction != null && !taskManager.IsBusy && !pathAction.Name.IsNullOrEmpty())
		{
			actions.InvokeAction(pathAction);
			pathAction = new Classes.PathAction();
		}
	}

	private void GetJobAndLevelingCheck()
	{
		Job job = Player.Job;
		if (job != jobLastKnown && LevelingEnabled)
		{
			Svc.Log.Info($"{(Configuration.Meta.DutyModeEnum == Enums.DutyMode.Support || Configuration.Meta.DutyModeEnum == Enums.DutyMode.Trust) && (Configuration.Meta.DutyModeEnum == Enums.DutyMode.Support || SupportLevelingEnabled) && (Configuration.Meta.DutyModeEnum != Enums.DutyMode.Trust || TrustLevelingEnabled)} ({Configuration.Meta.DutyModeEnum == Enums.DutyMode.Support} || {Configuration.Meta.DutyModeEnum == Enums.DutyMode.Trust}) && ({Configuration.Meta.DutyModeEnum == Enums.DutyMode.Support} || {SupportLevelingEnabled}) && ({Configuration.Meta.DutyModeEnum != Enums.DutyMode.Trust} || {TrustLevelingEnabled})", Array.Empty<object>());
			Classes.Content content = LevelingHelper.SelectHighestLevelingRelevantDuty(LevelingModeEnum);
			if (content != null)
			{
				Plugin.CurrentTerritoryContent = content;
				mainListClicked = true;
				ContentPathsManager.DictionaryPaths[Plugin.CurrentTerritoryContent.TerritoryType].SelectPath(out currentPath);
			}
			else
			{
				Plugin.CurrentTerritoryContent = null;
				currentPath = -1;
			}
		}
		jobLastKnown = job;
	}

	private void CheckRetainerWindow()
	{
		if (ActiveHelperBase<AutoRetainerHelper, AutoRetainerLoopActionConfig>.State != Enums.ActionState.Running && !AutoRetainer_IPCSubscriber.IsBusy() && Stage != Enums.Stage.Paused && Svc.Condition[(ConditionFlag)50])
		{
			ActiveHelperBase<AutoRetainerHelper, AutoRetainerLoopActionConfig>.Instance.CloseAddons();
		}
	}

	private void InteractablesCheck()
	{
		if (Interactables.Count == 0 || !((IEnumerable<IGameObject>)Svc.Objects).Where((IGameObject x) => Interactables.Contains(x.BaseId)).Any())
		{
			return;
		}
		int item = Actions.Select((Classes.PathAction value, int index) => (Value: value, Index: index)).First(((Classes.PathAction Value, int Index) x) => Interactables.Contains(x.Value.Arguments.Any((string y) => y.Any((char z) => z == ' ')) ? uint.Parse(x.Value.Arguments[0].Split(" ")[0]) : uint.Parse(x.Value.Arguments[0]))).Index;
		if (item > indexer)
		{
			indexer = item;
			Stage = Enums.Stage.Reading_Path;
		}
	}

	private void PreStageChecks()
	{
		if (Stage == Enums.Stage.Stopped)
		{
			return;
		}
		CheckRetainerWindow();
		InteractablesCheck();
		if (EzThrottler.Throttle("OverrideAFK") && States.HasFlag(Enums.PluginState.Navigating) && PlayerHelper.IsValid)
		{
			overrideAfk.ResetTimers();
		}
		if (!Player.Available)
		{
			return;
		}
		if (!InDungeon && CurrentTerritoryContent != null)
		{
			GetJobAndLevelingCheck();
		}
		if (PlayerHelper.IsValid && BossMod_IPCSubscriber.IsEnabled && VNavmesh_IPCSubscriber.IsEnabled && (RSR_IPCSubscriber.IsEnabled || BossMod_IPCSubscriber.IsEnabled || Configuration.DutyConfig.UsingAlternativeRotationPlugin))
		{
			if (currentTerritoryType == 0 && Svc.ClientState.TerritoryType != 0 && InDungeon)
			{
				ClientState_TerritoryChanged(Svc.ClientState.TerritoryType);
			}
			if (States.HasFlag(Enums.PluginState.Navigating) && Configuration.DutyConfig.LootTreasure && (!Configuration.DutyConfig.LootBossTreasureOnly || (pathAction?.Name == "Boss" && Stage == Enums.Stage.Action)) && (treasureCofferGameObject = ObjectHelper.GetObjectsByObjectKind((ObjectKind)4)?.FirstOrDefault((IGameObject x) => ObjectHelper.GetDistanceToPlayer(x) < 2f)) != null)
			{
				BossMod_IPCSubscriber.SetRange(30f);
				ObjectHelper.InteractWithObject(treasureCofferGameObject, face: false);
			}
			if (indexer >= Actions.Count && Actions.Count > 0 && States.HasFlag(Enums.PluginState.Navigating))
			{
				DoneNavigating();
			}
			if (Stage > Enums.Stage.Condition && !States.HasFlag(Enums.PluginState.Other))
			{
				action = Stage.ToCustomString();
			}
		}
	}

	public void Framework_Update(IFramework framework)
	{
		PreStageChecks();
		DutyData?.FrameworkUpdate(framework);
		crucibleManager.Update();
		switch (Stage)
		{
		case Enums.Stage.Reading_Path:
			StageReadingPath();
			break;
		case Enums.Stage.Moving:
			StageMoving();
			break;
		case Enums.Stage.Action:
			StageAction();
			break;
		case Enums.Stage.Waiting_For_Combat:
			StageWaitingForCombat();
			break;
		case Enums.Stage.Stopped:
		case Enums.Stage.Looping:
		case Enums.Stage.Condition:
		case Enums.Stage.Paused:
		case Enums.Stage.Dead:
		case Enums.Stage.Revived:
		case Enums.Stage.Interactable:
		case Enums.Stage.Idle:
			break;
		}
	}

	private void StopAndResetAll()
	{
		ConfigOverrideHelper.Pop();
		if (bareModeSettingsActive != Enums.SettingsActive.None)
		{
			Configuration.Loop.Pre.Enabled = bareModeSettingsActive.HasFlag(Enums.SettingsActive.PreLoop_Enabled);
			Configuration.Loop.Between.Enabled = bareModeSettingsActive.HasFlag(Enums.SettingsActive.BetweenLoop_Enabled);
			Configuration.Loop.Termination.Enabled = bareModeSettingsActive.HasFlag(Enums.SettingsActive.TerminationActions_Enabled);
			bareModeSettingsActive = Enums.SettingsActive.None;
		}
		States = Enums.PluginState.None;
		if (taskManager != null)
		{
			taskManager.StepMode = false;
			taskManager.Abort();
		}
		mainListClicked = false;
		DutyData = null;
		if (!InDungeon)
		{
			currentLoop = 0;
		}
		if (Configuration.DutyConfig.AutoManageBossModAISettings)
		{
			BossMod_IPCSubscriber.DisablePresets();
		}
		actions?.Rotation(on: true, rotationPlugins: false);
		SetGeneralSettings(on: true);
		ConfigurationProfileV2.DutyConfigConfig dutyConfig = Configuration.DutyConfig;
		if (dutyConfig != null && dutyConfig.AutoManageRotationPluginState && !dutyConfig.UsingAlternativeRotationPlugin)
		{
			SetRotationPluginSettings(on: false);
		}
		if (indexer > 0 && !mainListClicked)
		{
			indexer = -1;
		}
		ConfigurationProfileV2.OverlayConfig overlay = Configuration.Overlay;
		if (overlay != null && overlay.Show && overlay.HideWhenStopped)
		{
			((Window)Overlay).IsOpen = false;
		}
		if (VNavmesh_IPCSubscriber.IsEnabled && VNavmesh_IPCSubscriber.Path_GetTolerance > 0.25f)
		{
			VNavmesh_IPCSubscriber.Path_SetTolerance(0.25f);
		}
		FollowHelper.SetFollow(null);
		if (VNavmesh_IPCSubscriber.IsEnabled && VNavmesh_IPCSubscriber.Path_IsRunning)
		{
			VNavmesh_IPCSubscriber.Path_Stop();
		}
		if (MapHelper.State == Enums.ActionState.Running)
		{
			MapHelper.StopMoveToMapMarker();
		}
		if (DeathHelper.DeathState == Enums.PlayerLifeState.Revived)
		{
			DeathHelper.Stop();
		}
		foreach (IActiveHelper activeHelper in ActiveHelper.activeHelpers)
		{
			activeHelper.StopIfRunning();
		}
		DailyRoutinesIpc.RecoverTemporarilyEnabledModules();
		Wrath_IPCSubscriber.Release();
		action = "";
	}

	public void Dispose()
	{
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Expected Obj, but got Unknown
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Expected Obj, but got Unknown
		//IL_00d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e0: Expected Obj, but got Unknown
		GitHubHelper.Dispose();
		StopAndResetAll();
		DailyRoutinesIpc.Dispose();
		MultiboxUtility.MultiboxConfiguration config = MultiboxUtility.Config;
		if (config != null)
		{
			config.MultiBox = false;
		}
		Svc.Framework.Update -= Framework_Update;
		IFramework framework = Svc.Framework;
		OnUpdateDelegate val = <>O.<4>__ScheduleInvoker;
		if (val == null)
		{
			OnUpdateDelegate val2 = SchedulerHelper.ScheduleInvoker;
			<>O.<4>__ScheduleInvoker = val2;
			val = val2;
		}
		framework.Update -= val;
		FileHelper.FileSystemWatcher?.Dispose();
		FileHelper.fileWatcher?.Dispose();
		WindowSystem val3 = windowSystem;
		if (val3 != null)
		{
			val3.RemoveAllWindows();
		}
		ECommonsMain.Dispose();
		MainWindow?.Dispose();
		overrideCamera?.Dispose();
		Svc.ClientState.TerritoryChanged -= ClientState_TerritoryChanged;
		Svc.Condition.ConditionChange -= Condition_ConditionChange;
		PctService.Dispose();
		PluginInterface.UiBuilder.Draw -= UiBuilderOnDraw;
		Svc.Commands.RemoveHandler("/autoduty");
	}

	private void DrawUI()
	{
		windowSystem.Draw();
	}

	public void OpenConfigUI()
	{
		if (MainWindow != null)
		{
			((Window)MainWindow).IsOpen = true;
			global::AutoDuty.Windows.MainWindow.OpenTab("Config");
		}
	}

	public void OpenMainUI()
	{
		MainWindow mainWindow = MainWindow;
		if (mainWindow != null)
		{
			((Window)mainWindow).IsOpen = true;
		}
	}
}
