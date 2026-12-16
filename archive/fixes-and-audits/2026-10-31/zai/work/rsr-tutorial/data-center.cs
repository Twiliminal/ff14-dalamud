using System;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using Dalamud.Game.ClientState.Buddy;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.GamePad;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Config;
using Dalamud.Plugin;
using Dalamud.Plugin.VersionInfo;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using ECommons.Logging;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using RotationSolver.Basic.Actions;
using RotationSolver.Basic.Configuration;
using RotationSolver.Basic.Data;
using RotationSolver.Basic.Helpers;
using RotationSolver.Basic.Rotations;
using RotationSolver.Basic.Rotations.Basic;
using RotationSolver.Basic.Rotations.Duties;

namespace RotationSolver.Basic;

internal static class DataCenter
{
	private static Dictionary<int, XBMPet>? _xbmPetByDataId;

	/// <summary>
	/// Affinity of every Beastmaster pet, indexed by <see cref="T:RotationSolver.Basic.Rotations.Basic.BeastmasterPet" /> (which matches the XBMPet row id).
	/// A pet's Trick grants the Heart status matching its affinity, and that Heart decides which Instinctual axe
	/// follows it: Volant -&gt; Avalanche Axe -&gt; Rampant -&gt; Mistral Axe -&gt; Durant -&gt; Spinning Axe -&gt; Eldritch -&gt; Gale Axe -&gt; Volant.
	/// This kinda sucks as a way to determine a pet's affinity, but it's the only way to do it right now. TODO: Future me figure out a better way that isnt hardcoded.
	/// </summary>
	private static readonly BeastmasterAffinity[] PetAffinities = new BeastmasterAffinity[51]
	{
		BeastmasterAffinity.None,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Volant,
		BeastmasterAffinity.Volant,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Volant,
		BeastmasterAffinity.Volant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Volant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Rampant,
		BeastmasterAffinity.Volant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Volant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Volant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Durant,
		BeastmasterAffinity.Eldritch,
		BeastmasterAffinity.Eldritch
	};

	private static ulong _hostileTargetId = 0uL;

	private static bool _hasCastScythe = false;

	private static bool _hasCastAxe = false;

	private static bool _wasCastingCharyb = false;

	private static bool _tyrantShouldStopHealing = false;

	public static bool DalamudStagingEnabled = false;

	private static readonly Lock _tankbusterLock;

	/// <summary>
	/// Only recorded 15s hps.
	/// </summary>
	public const int HP_RECORD_TIME = 240;

	public static bool HoldingRestore;

	private static readonly List<NextAct> NextActs;

	private static DateTime _specialStateStartTime;

	private static SpecialCommandType _specialType;

	private static RandomDelay _notInCombatDelay;

	private static DateTime _startRaidTime;

	private static float _cachedJobRange;

	private static int _cachedTargetCount;

	private static int _lastTargetFrame;

	private static float _avgTTK;

	private static long _avgTTKCacheTick;

	private const long AverageTtkTtlMs = 15L;

	private static readonly ushort[] _allianceTerritoryIds;

	private static readonly BaseItem PhoenixDownItem;

	private static Dictionary<ulong, float> _refinedHpCache;

	private static long _refinedHpCacheTick;

	private const long RefinedHpTtlMs = 15L;

	private static readonly Dictionary<ulong, uint> _lastHp;

	private static readonly float[] _hpBuffer;

	private static long _partyHpStatsCacheTick;

	private static float _minHpCache;

	private static float _avgHpCache;

	private static float _stdDevHpCache;

	private static float _lowestAvgHpCache;

	private static float _lowestStdDevHpCache;

	private const long PartyHpStatsTtlMs = 15L;

	private const int QUEUECAPACITY = 48;

	private static readonly Queue<ActionRec> _actions;

	private static readonly Queue<DamageRec> _damages;

	private static DateTime _timeLastActionUsed;

	private static readonly FrozenSet<string> TankbusterPaths;

	private static readonly FrozenSet<string> MultiHitSharedPaths;

	private static readonly FrozenSet<string> SharedDamagePaths;

	private static readonly FrozenSet<string> SpreadDamagePaths;

	private static readonly StringComparison PathCmp;

	private static bool _bmrEnabledCache;

	private static long _bmrEnabledCacheTick;

	private const long BmrEnabledTtlMs = 1000L;

	private static bool _autoPvpSeriesGrindCache;

	private static long _autoPvpSeriesGrindCacheTick;

	private const long AutoPvpSeriesGrindTtlMs = 1000L;

	public static List<IBattleChara> PartyMembers { get; set; } = new List<IBattleChara>();

	public static List<IBattleChara> AllianceMembers { get; set; } = new List<IBattleChara>();

	public static List<IBattleChara> AllHostileTargets { get; set; } = new List<IBattleChara>();

	public static IBattleChara? InterruptTarget { get; set; }

	public static IBattleChara? ProvokeTarget { get; set; }

	public static IBattleChara? DeathTarget { get; set; }

	public static IBattleChara? DispelTarget { get; set; }

	public static List<IBattleChara> AllTargets { get; set; } = new List<IBattleChara>();

	public static Dictionary<float, List<IBattleChara>> TargetsByRange { get; set; } = new Dictionary<float, List<IBattleChara>>();

	/// <summary>
	/// The action most recently queued via interception (current).
	/// Set by the interception logic when an action is queued for RSR to attempt.
	/// </summary>
	public static IAction? CurrentInterceptedAction { get; set; }

	/// <summary>
	///
	/// </summary>
	public unsafe static Nullable ActivePet
	{
		get
		{
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			return *((PetInfo)(&((Buddy)(&((UIState)UIState.Instance()).Buddy)).PetInfo)).Pet;
		}
	}

	private static Dictionary<int, XBMPet> XbmPetByDataId
	{
		get
		{
			//IL_0027: Unknown result type (might be due to invalid IL or missing references)
			//IL_002c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0031: Unknown result type (might be due to invalid IL or missing references)
			//IL_0036: Unknown result type (might be due to invalid IL or missing references)
			//IL_003f: Unknown result type (might be due to invalid IL or missing references)
			if (_xbmPetByDataId != null)
			{
				return _xbmPetByDataId;
			}
			Dictionary<int, XBMPet> dictionary = new Dictionary<int, XBMPet>();
			Enumerator<XBMPet> enumerator = Svc.Data.GetExcelSheet<XBMPet>((Nullable)null, (string)null).GetEnumerator();
			try
			{
				while (enumerator.MoveNext())
				{
					XBMPet current = enumerator.Current;
					dictionary.TryAdd(current.Unknown4, current);
				}
			}
			finally
			{
				((IDisposable)enumerator/*cast due to constrained. prefix*/).Dispose();
			}
			return _xbmPetByDataId = dictionary;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool BMPet
	{
		get
		{
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			byte? b = ActivePet?.DataId;
			if (b > 0)
			{
				return XbmPetByDataId.ContainsKey(b.Value);
			}
			return false;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static BeastmasterKinType BMPetKinType
	{
		get
		{
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			byte? b = ActivePet?.DataId;
			bool flag = ((!b.HasValue || b.GetValueOrDefault() <= 0) ? true : false);
			if (flag || !XbmPetByDataId.TryGetValue(b.Value, out var value))
			{
				return BeastmasterKinType.None;
			}
			return value.Unknown7 switch
			{
				1 => BeastmasterKinType.Beastkin, 
				2 => BeastmasterKinType.Vilekin, 
				3 => BeastmasterKinType.Cloudkin, 
				4 => BeastmasterKinType.Seedkin, 
				5 => BeastmasterKinType.Wavekin, 
				6 => BeastmasterKinType.Scalekin, 
				7 => BeastmasterKinType.Soulkin, 
				8 => BeastmasterKinType.Ashkin, 
				_ => BeastmasterKinType.None, 
			};
		}
	}

	/// <summary>
	/// The affinity of the currently summoned Beastmaster pet.
	/// </summary>
	public static BeastmasterAffinity BMPetAffinity
	{
		get
		{
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			byte? b = ActivePet?.DataId;
			bool flag = ((!b.HasValue || b.GetValueOrDefault() <= 0) ? true : false);
			if (!flag && XbmPetByDataId.TryGetValue(b.Value, out var value))
			{
				return AffinityOf((BeastmasterPet)value.RowId);
			}
			return BeastmasterAffinity.None;
		}
	}

	public static bool ResetActionConfigs { get; set; } = false;

	public unsafe static int PlayerCurrentLevel => ((PlayerState)PlayerState.Instance()).CurrentLevel;

	public static int PlayerMaxLevel => Player.MaxLevel;

	internal static IBattleChara? HostileTarget
	{
		get
		{
			IGameObject val = Svc.Objects.SearchById(_hostileTargetId);
			return (IBattleChara?)(object)((val is IBattleChara) ? val : null);
		}
		set
		{
			_hostileTargetId = ((value != null) ? ((IGameObject)value).GameObjectId : 0);
		}
	}

	internal static List<uint> PrioritizedNameIds { get; set; } = new List<uint>();

	internal static List<uint> BlacklistedNameIds { get; set; } = new List<uint>();

	/// <summary>
	/// List of hostile NameIds that should be excluded as valid targets when an action opts-in via IsRestrictedDOT.
	/// </summary>
	internal static List<uint> RestrictedDotNameIds { get; set; }

	/// <summary>
	///
	/// </summary>
	internal static List<uint> RestrictedActionNameIds { get; set; }

	internal static ConcurrentQueue<VfxNewData> VfxDataQueue { get; }

	/// <summary>
	/// Players currently targeted by tankbuster VFX markers (populated from VFX queue).
	/// </summary>
	internal static List<IBattleChara> TankbusterTargets { get; }

	internal static Queue<(DateTime time, Dictionary<ulong, float> hpRatios)> RecordedHP { get; }

	public static ICustomRotation? CurrentRotation { get; internal set; }

	public static DutyRotation? CurrentDutyRotation { get; internal set; }

	public static Dictionary<string, DateTime> SystemWarnings { get; set; }

	internal static bool NoPoslock
	{
		get
		{
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			if (!Svc.Condition[(ConditionFlag)31] && (bool)Service.Config.PoslockCasting && !Svc.KeyState[Service.Config.PoslockModifier.ToVirtual()] && !(Svc.GamepadState.Raw((GamepadButtons)2048) >= 0.5f))
			{
				if (Service.Config.PosLockMouse && InputManager.IsLeftMouseDown())
				{
					return InputManager.IsRightMouseDown();
				}
				return false;
			}
			return true;
		}
	}

	internal static DateTime EffectTime { private get; set; }

	internal static DateTime EffectEndTime { private get; set; }

	internal static int AttackedTargetsCount { get; set; }

	internal static Queue<(ulong id, DateTime time)> AttackedTargets { get; }

	internal static Queue<MacroItem> Macros { get; }

	internal static bool InEffectTime
	{
		get
		{
			if (DateTime.Now >= EffectTime)
			{
				return DateTime.Now <= EffectEndTime;
			}
			return false;
		}
	}

	internal static Dictionary<ulong, uint> HealHP { get; set; }

	internal static Dictionary<ulong, uint> ApplyStatus { get; set; }

	internal static uint MPGain { get; set; }

	public static AutoStatus MergedStatus => AutoStatus | CommandStatus;

	public static AutoStatus AutoStatus { get; set; }

	public static AutoStatus CommandStatus { get; set; }

	public static IAction? CommandNextAction
	{
		get
		{
			NextAct nextAct = null;
			if (NextActs.Count > 0)
			{
				nextAct = NextActs[0];
			}
			while (nextAct != null && NextActs.Count > 0 && (nextAct.DeadTime < DateTime.Now || IActionHelper.IsLastAction(false, nextAct.Act)))
			{
				NextActs.RemoveAt(0);
				nextAct = ((NextActs.Count > 0) ? NextActs[0] : null);
			}
			return nextAct?.Act;
		}
	}

	public static TargetHostileType CurrentTargetToHostileType => Service.Config.HostileType;

	public static TargetingType? TargetingTypeOverride { get; set; }

	public static TargetingType TargetingType
	{
		get
		{
			if (TargetingTypeOverride.HasValue)
			{
				return TargetingTypeOverride.Value;
			}
			if (Service.Config.TargetingTypes.Count == 0)
			{
				Service.Config.TargetingTypes.Add(TargetingType.LowHP);
				Service.Config.TargetingTypes.Add(TargetingType.HighHP);
				Service.Config.TargetingTypes.Add(TargetingType.Small);
				Service.Config.TargetingTypes.Add(TargetingType.Big);
				Service.Config.Save();
			}
			return Service.Config.TargetingTypes[Service.Config.TargetingIndex % Service.Config.TargetingTypes.Count];
		}
	}

	public static TinctureUseType CurrentTinctureUseType => Service.Config.TinctureType;

	public unsafe static ActionID LastComboAction
	{
		get
		{
			//IL_0060: Unknown result type (might be due to invalid IL or missing references)
			ActionManager* ptr = ActionManager.Instance();
			if (((ComboDetail)(&((ActionManager)ptr).Combo)).Timer <= 0f)
			{
				return ActionID.None;
			}
			uint action = ((ComboDetail)(&((ActionManager)ptr).Combo)).Action;
			ActionCate actionCate = (Svc.Data.GetExcelSheet<Action>((Nullable)null, (string)null)?.GetRowOrDefault(action))?.GetActionCate() ?? ActionCate.None;
			if (actionCate - 2 > ActionCate.Autoattack)
			{
				return ActionID.None;
			}
			return (ActionID)action;
		}
	}

	public unsafe static float ComboTime => ((ComboDetail)(&((ActionManager)ActionManager.Instance()).Combo)).Timer;

	public static bool IsMoving
	{
		get
		{
			if (!Player.IsMoving)
			{
				return BMRIsMoving;
			}
			return true;
		}
	}

	internal static float StopMovingRaw { get; set; }

	internal static float MovingRaw { get; set; }

	internal static float DeadTimeRaw { get; set; }

	internal static float AliveTimeRaw { get; set; }

	public static uint[] BluSlots { get; internal set; }

	public static uint[] DutyActions { get; internal set; }

	private static double SpecialTimeElapsed => (DateTime.Now - _specialStateStartTime).TotalSeconds;

	internal static double? SpecialDurationOverride { get; private set; }

	public static double SpecialTimeLeft => (SpecialDurationOverride ?? ((double)Service.Config.SpecialDuration)) - SpecialTimeElapsed;

	/// <summary>
	/// Raised whenever <see cref="P:RotationSolver.Basic.DataCenter.SpecialType" /> changes so that UI layers (e.g. RSCommands) can keep their display strings in sync.
	/// </summary>
	internal static Action<SpecialCommandType>? OnSpecialTypeChanged { get; set; }

	internal static SpecialCommandType SpecialType
	{
		get
		{
			if (!(SpecialTimeLeft < 0.0))
			{
				return _specialType;
			}
			return SpecialCommandType.EndSpecial;
		}
		set
		{
			_specialType = value;
			if (value == SpecialCommandType.EndSpecial)
			{
				SpecialDurationOverride = null;
				_specialStateStartTime = DateTime.MinValue;
			}
			else
			{
				SpecialDurationOverride = null;
				_specialStateStartTime = DateTime.Now;
			}
			OnSpecialTypeChanged?.Invoke(value);
		}
	}

	public static bool State { get; set; }

	public static bool IsManual { get; set; }

	public static bool IsAutoDuty { get; set; }

	public static bool IsHenched { get; set; }

	public static bool IsPvPStateEnabled { get; set; }

	public static bool IsTargetOnly { get; set; }

	public static bool InCombat { get; set; }

	public static bool DrawingActions { get; set; }

	/// <summary>
	/// Is out of combat.
	/// </summary>
	public static bool NotInCombatDelay => _notInCombatDelay.Delay(!InCombat);

	internal static float CombatTimeRaw { get; set; }

	internal static float RaidTimeRaw
	{
		get
		{
			if (_startRaidTime == DateTime.MinValue)
			{
				return 0f;
			}
			return (float)(DateTime.Now - _startRaidTime).TotalSeconds;
		}
		set
		{
			if (value < 0f)
			{
				_startRaidTime = DateTime.MinValue;
			}
			else
			{
				_startRaidTime = DateTime.Now - TimeSpan.FromSeconds(value);
			}
		}
	}

	public static bool MobsTime
	{
		get
		{
			int tickCount = Environment.TickCount;
			if (_lastTargetFrame != tickCount)
			{
				_cachedJobRange = JobRange;
				_cachedTargetCount = 0;
				List<IBattleChara> allHostileTargets = AllHostileTargets;
				int i = 0;
				for (int count = allHostileTargets.Count; i < count; i++)
				{
					IBattleChara battleChara = allHostileTargets[i];
					if (battleChara.DistanceToPlayer() < _cachedJobRange && battleChara.CanSee())
					{
						_cachedTargetCount++;
					}
				}
				_lastTargetFrame = tickCount;
			}
			return _cachedTargetCount >= Service.Config.AutoDefenseNumber;
		}
	}

	public static float AverageTTK
	{
		get
		{
			long tickCount = Environment.TickCount64;
			if (_avgTTKCacheTick != long.MinValue && tickCount - _avgTTKCacheTick < 15)
			{
				return _avgTTK;
			}
			float num = 0f;
			int num2 = 0;
			List<IBattleChara> allHostileTargets = AllHostileTargets;
			int i = 0;
			for (int count = allHostileTargets.Count; i < count; i++)
			{
				float tTK = allHostileTargets[i].GetTTK();
				if (!float.IsNaN(tTK))
				{
					num += tTK;
					num2++;
				}
			}
			_avgTTK = ((num2 > 0) ? (num / (float)num2) : 0f);
			_avgTTKCacheTick = tickCount;
			return _avgTTK;
		}
	}

	public static TerritoryInfo? Territory { get; set; }

	public static uint TerritoryID => (ushort)Svc.ClientState.TerritoryType;

	public static bool IsPvP => Territory?.IsPvP ?? false;

	/// <summary>
	/// When set to <c>true</c> by an external plugin via IPC, the TargetFreely behaviour is
	/// activated for the current session without modifying the user's <c>TargetFreely</c>
	/// config value.  Reset to <c>false</c> by calling the corresponding IPC method.
	/// </summary>
	public static bool TargetFreelyOverride { get; set; }

	public static bool IsInMaskedCarnivale
	{
		get
		{
			TerritoryInfo? territory = Territory;
			if (territory == null)
			{
				return false;
			}
			return territory.ContentType == TerritoryContentType.TheMaskedCarnivale;
		}
	}

	public static bool IsInDuty
	{
		get
		{
			if (!Svc.Condition[(ConditionFlag)34])
			{
				return Svc.Condition[(ConditionFlag)56];
			}
			return true;
		}
	}

	/// <summary>
	/// True when playing a Quest Battle, where the player's normal character/actions are replaced
	/// by an NPC with its own action set (e.g. Hardboiled). These duties set <see cref="F:Dalamud.Game.ClientState.Conditions.ConditionFlag.RolePlaying" />
	/// instead of <see cref="F:Dalamud.Game.ClientState.Conditions.ConditionFlag.BoundByDuty" />, and their duty actions replace the normal
	/// hotbars rather than occupying the dedicated duty action slots.
	/// </summary>
	public static bool IsInQuestBattle
	{
		get
		{
			TerritoryInfo? territory = Territory;
			if (territory == null)
			{
				return false;
			}
			return territory.ContentType == TerritoryContentType.QuestBattles;
		}
	}

	public static bool IsInAllianceRaid
	{
		get
		{
			uint territoryID = TerritoryID;
			for (int i = 0; i < _allianceTerritoryIds.Length; i++)
			{
				if (_allianceTerritoryIds[i] == territoryID)
				{
					return true;
				}
			}
			return false;
		}
	}

	public static bool IsInUCoB => TerritoryID == 733;

	public static bool IsInUwU => TerritoryID == 777;

	public static bool IsInTEA => TerritoryID == 887;

	public static bool IsInDSR => TerritoryID == 968;

	public static bool IsInTOP => TerritoryID == 1122;

	public static bool IsInFRU => TerritoryID == 1238;

	public static bool IsInDMU => TerritoryID == 1363;

	public static bool IsInCOD => TerritoryID == 1241;

	public static bool IsInM9S => TerritoryID == 1321;

	public static bool IsInM10S => TerritoryID == 1323;

	public static bool IsInM11S => TerritoryID == 1327;

	public static bool IsInM12S => TerritoryID == 1325;

	public static bool IsInCrucible
	{
		get
		{
			if (!IsinFirstBoard && !IsinSecondBoard && !IsinThirdBoard && !IsinFirstMasterBoard)
			{
				return IsinSecondMasterBoard;
			}
			return true;
		}
	}

	public static bool IsinFirstBoard => TerritoryID == 1339;

	public static bool IsinSecondBoard => TerritoryID == 1340;

	public static bool IsinThirdBoard => TerritoryID == 1341;

	public static bool IsinFirstMasterBoard => TerritoryID == 1342;

	public static bool IsinSecondMasterBoard => TerritoryID == 1343;

	public static bool IsTheUnmaking => TerritoryID == 1362;

	public static bool IsInWindurst => TerritoryID == 1368;

	/// <summary>
	///
	/// </summary>
	public unsafe static ushort PlayerFateId
	{
		get
		{
			try
			{
				if (FateManager.Instance() != (FateManager*)IntPtr.Zero && ((FateManager)FateManager.Instance()).CurrentFate != (FateContext*)IntPtr.Zero && PlayerSyncedLevel() <= ((FateContext)((FateManager)FateManager.Instance()).CurrentFate).MaxLevel)
				{
					return ((FateContext)((FateManager)FateManager.Instance()).CurrentFate).FateId;
				}
			}
			catch (Exception ex)
			{
				PluginLog.Error(ex.StackTrace ?? ex.Message);
			}
			return 0;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInFate
	{
		get
		{
			if (PlayerFateId != 0 && !IsInBozja)
			{
				return !IsInOccultCrescentOp;
			}
			return false;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInTreasureHunt
	{
		get
		{
			TerritoryInfo? territory = Territory;
			if (territory == null)
			{
				return false;
			}
			return territory.ContentType == TerritoryContentType.TreasureHunt;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInTheAquapolis => TerritoryID == 558;

	/// <summary>
	/// The Lost Canals of Uznair
	/// </summary>
	public static bool IsInTheLostCanalsofUznair => TerritoryID == 712;

	/// <summary>
	/// The Shifting Altars of Uznair
	/// </summary>
	public static bool IsInTheShiftingAltarsofUznair => TerritoryID == 794;

	/// <summary>
	/// The Hidden Canals of Uznair
	/// </summary>
	public static bool IsInTheHiddenCanalsofUznair => TerritoryID == 725;

	/// <summary>
	/// The Dungeons of Lyhe Ghiah
	/// </summary>
	public static bool IsInTheDungeonsofLyheGhiah => TerritoryID == 879;

	/// <summary>
	/// The Shifting Oubliettes of Lyhe Ghiah
	/// </summary>
	public static bool IsInTheShiftingOubliettesofLyheGhiah => TerritoryID == 924;

	/// <summary>
	/// The Excitatron 6000
	/// </summary>
	public static bool IsInTheExcitatron6000 => TerritoryID == 1000;

	/// <summary>
	/// The Shifting Gymnasion Agonon
	/// </summary>
	public static bool IsInTheShiftingGymnasionAgonon => TerritoryID == 1123;

	/// <summary>
	/// Cenote Ja Ja Gural
	/// </summary>
	public static bool IsInCenoteJaJaGural => TerritoryID == 1209;

	/// <summary>
	/// Vault Oneiron
	/// </summary>
	public static bool IsInVaultOneiron => TerritoryID == 1279;

	/// <summary>
	/// Determines if the current content is Bozjan Southern Front or Zadnor.
	/// </summary>
	public static bool IsInBozjanFieldOp
	{
		get
		{
			if (Content.ContentType == ContentType.FieldOperations)
			{
				TerritoryInfo? territory = Territory;
				if (territory == null)
				{
					return false;
				}
				return territory.ContentType == TerritoryContentType.SaveTheQueen;
			}
			return false;
		}
	}

	/// <summary>
	/// Determines if the current content is Bozjan Southern Front CE or Zadnor CE.
	/// </summary>
	public static bool IsInBozjanFieldOpCE
	{
		get
		{
			if (IsInBozjanFieldOp)
			{
				return StatusHelper.PlayerHasStatus(false, StatusID.DutiesAsAssigned);
			}
			return false;
		}
	}

	/// <summary>
	/// Determines if the current content is Delubrum Reginae.
	/// </summary>
	public static bool IsInDelubrumNormal
	{
		get
		{
			if (Content.ContentType == ContentType.FieldRaid)
			{
				TerritoryInfo? territory = Territory;
				if (territory == null)
				{
					return false;
				}
				return territory.ContentType == TerritoryContentType.SaveTheQueen;
			}
			return false;
		}
	}

	/// <summary>
	/// Determines if the current content is Delubrum Reginae (Savage).
	/// </summary>
	public static bool IsInDelubrumSavage
	{
		get
		{
			if (Content.ContentType == ContentType.FieldRaid && Content.ContentDifficulty == ContentDifficulty.FieldRaidsSavage)
			{
				TerritoryInfo? territory = Territory;
				if (territory == null)
				{
					return false;
				}
				return territory.ContentType == TerritoryContentType.SaveTheQueen;
			}
			return false;
		}
	}

	/// <summary>
	/// Determines if the current territory is Bozja and is either a field operation or field raid.
	/// </summary>
	public static bool IsInBozja
	{
		get
		{
			if (!IsInBozjanFieldOp && !IsInDelubrumNormal)
			{
				return IsInDelubrumSavage;
			}
			return true;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInFieldOperations => Content.ContentType == ContentType.FieldOperations;

	/// <summary>
	///
	/// </summary>
	public static bool IsInFieldRaid => Content.ContentType == ContentType.FieldRaid;

	/// <summary>
	/// Determines if the current content is Occult Crescent.
	/// </summary>
	public static bool IsInOccultCrescentOp
	{
		get
		{
			TerritoryInfo? territory = Territory;
			if (territory == null)
			{
				return false;
			}
			return territory.ContentType == TerritoryContentType.OccultCrescent;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInNorthHorn
	{
		get
		{
			if (IsInOccultCrescentOp)
			{
				return TerritoryID == 1346;
			}
			return false;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInSouthHorn
	{
		get
		{
			if (IsInOccultCrescentOp)
			{
				return TerritoryID == 1252;
			}
			return false;
		}
	}

	/// <summary>
	/// Determines if the current content is Forked Tower.
	/// </summary>
	public static bool IsInForkedTowerBlood
	{
		get
		{
			if (IsInOccultCrescentOp)
			{
				return StatusHelper.PlayerHasStatus(false, StatusID.DutiesAsAssigned_4228);
			}
			return false;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool TheMerchantsTaleAdvanced => IsInTerritory(1316);

	/// <summary>
	///
	/// </summary>
	public static bool TheMerchantsTale => IsInTerritory(1315);

	/// <summary>
	///
	/// </summary>
	public static bool SildihnSubterrane => IsInTerritory(1069);

	/// <summary>
	///
	/// </summary>
	public static bool MountRokkon => IsInTerritory(1137);

	/// <summary>
	///
	/// </summary>
	public static bool AloaloIsland => IsInTerritory(1176);

	/// <summary>
	///
	/// </summary>
	public static bool InVariantDungeon
	{
		get
		{
			if (!TheMerchantsTaleAdvanced && !TheMerchantsTale && !AloaloIsland && !MountRokkon)
			{
				return SildihnSubterrane;
			}
			return true;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInEurekaFieldOp
	{
		get
		{
			TerritoryInfo? territory = Territory;
			if (territory == null)
			{
				return false;
			}
			return territory.ContentType == TerritoryContentType.Eureka;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInDeepDungeons
	{
		get
		{
			TerritoryInfo? territory = Territory;
			if (territory == null)
			{
				return false;
			}
			return territory.ContentType == TerritoryContentType.DeepDungeons;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInPilgrimsTraverse
	{
		get
		{
			if (!IsInTerritory(1281) && !IsInTerritory(1282) && !IsInTerritory(1283) && !IsInTerritory(1284) && !IsInTerritory(1285) && !IsInTerritory(1286) && !IsInTerritory(1287) && !IsInTerritory(1288) && !IsInTerritory(1289))
			{
				return IsInTerritory(1290);
			}
			return true;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInPalaceOfTheDead
	{
		get
		{
			if (!IsInTerritory(561) && !IsInTerritory(562) && !IsInTerritory(563) && !IsInTerritory(564) && !IsInTerritory(565) && !IsInTerritory(593) && !IsInTerritory(594) && !IsInTerritory(595) && !IsInTerritory(596) && !IsInTerritory(597) && !IsInTerritory(598) && !IsInTerritory(599) && !IsInTerritory(600) && !IsInTerritory(601) && !IsInTerritory(602) && !IsInTerritory(603) && !IsInTerritory(604) && !IsInTerritory(605) && !IsInTerritory(606))
			{
				return IsInTerritory(607);
			}
			return true;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsInTheFinalVerse
	{
		get
		{
			if (!IsInTerritory(1311))
			{
				return IsInTerritory(1333);
			}
			return true;
		}
	}

	/// <summary>
	/// Determines if the current content is a Monster Hunter duty
	/// </summary>
	public static bool IsInMonsterHunterDuty
	{
		get
		{
			if (!RathalosNormal && !RathalosEX && !ArkveldNormal)
			{
				return ArkveldEX;
			}
			return true;
		}
	}

	/// <summary>
	///
	/// </summary>
	public static bool RathalosNormal => IsInTerritory(761);

	/// <summary>
	///
	/// </summary>
	public static bool RathalosEX => IsInTerritory(762);

	/// <summary>
	///
	/// </summary>
	public static bool ArkveldNormal => IsInTerritory(1300);

	/// <summary>
	///
	/// </summary>
	public static bool ArkveldEX => IsInTerritory(1306);

	/// <summary>
	///
	/// </summary>
	public static bool Orbonne => IsInTerritory(826);

	/// <summary>
	///
	/// </summary>
	public static bool Emanation => IsInTerritory(719);

	/// <summary>
	///
	/// </summary>
	public static bool EmanationEX => IsInTerritory(720);

	public static Job Job => Player.Job;

	public static JobRole Role
	{
		get
		{
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0021: Unknown result type (might be due to invalid IL or missing references)
			//IL_002d: Unknown result type (might be due to invalid IL or missing references)
			if (CurrentRotation is BlueMageRotation)
			{
				return BlueMageRotation.Role;
			}
			ClassJob row = Service.GetSheet<ClassJob>().GetRow((uint)Job);
			if (row.RowId == 0)
			{
				return JobRole.None;
			}
			return row.GetJobRole();
		}
	}

	public static float JobRange
	{
		get
		{
			float result = 25f;
			if (!Player.Available)
			{
				return result;
			}
			JobRole role = Role;
			if (role - 1 <= JobRole.Tank)
			{
				result = 3f;
			}
			return result;
		}
	}

	/// <summary>
	/// Returns the current animation lock remaining time (seconds).
	/// </summary>
	public static float AnimationLock => Player.AnimationLock;

	/// <summary>
	/// Time until the next ability relative to the next GCD window.
	/// Non-negative (clamped to 0).
	/// </summary>
	public static float NextAbilityToNextGCD => Math.Max(0f, DefaultGCDRemain - AnimationLock);

	/// <summary>
	/// Returns the total duration of the default GCD (seconds). Clamped to non-negative.
	/// </summary>
	public static float DefaultGCDTotal => Math.Max(0f, ActionManagerHelper.GetDefaultRecastTime());

	/// <summary>
	/// Returns the remaining time for the default GCD by subtracting the elapsed time from the total recast time.
	/// Clamped to non-negative.
	/// </summary>
	public static float DefaultGCDRemain => Math.Max(0f, DefaultGCDTotal - DefaultGCDElapsed);

	/// <summary>
	/// Returns the elapsed time since the start of the default GCD. Clamped to non-negative.
	/// </summary>
	public static float DefaultGCDElapsed => Math.Max(0f, ActionManagerHelper.GetDefaultRecastTimeElapsed());

	/// <summary>
	/// Calculates the action ahead time based on the default GCD total and configured multiplier.
	/// Result is clamped to non-negative.
	/// </summary>
	public static float CalculatedActionAhead => Math.Max(0f, DefaultGCDTotal * Service.Config.Action6Head);

	public unsafe static bool HasCompanion
	{
		get
		{
			BattleChara* battleChara = Player.BattleChara;
			if (battleChara == null)
			{
				return false;
			}
			CharacterManager* ptr = CharacterManager.Instance();
			if (ptr == null)
			{
				return false;
			}
			return ((CharacterManager)ptr).LookupBuddyByOwnerObject(battleChara) != (BattleChara*)IntPtr.Zero;
		}
	}

	public static Dictionary<ulong, float> RefinedHP
	{
		get
		{
			long tickCount = Environment.TickCount64;
			if (_refinedHpCacheTick != long.MinValue && tickCount - _refinedHpCacheTick < 15)
			{
				return _refinedHpCache;
			}
			Dictionary<ulong, float> dictionary = new Dictionary<ulong, float>();
			foreach (IBattleChara partyMember in PartyMembers)
			{
				try
				{
					if (partyMember != null && ((IGameObject)partyMember).GameObjectId != 0L)
					{
						dictionary[((IGameObject)partyMember).GameObjectId] = GetPartyMemberHPRatio(partyMember);
					}
				}
				catch (AccessViolationException ex)
				{
					PluginLog.Error("AccessViolationException in RefinedHP: " + ex.Message);
				}
			}
			_refinedHpCache = dictionary;
			_refinedHpCacheTick = tickCount;
			return dictionary;
		}
	}

	public static float PartyMembersMinHP
	{
		get
		{
			ComputePartyHpStats(out var minHp, out var _, out var _, out var _, out var _);
			return minHp;
		}
	}

	public static float PartyMembersAverHP
	{
		get
		{
			ComputePartyHpStats(out var _, out var avgHp, out var _, out var _, out var _);
			return avgHp;
		}
	}

	public static float PartyMembersDifferHP
	{
		get
		{
			ComputePartyHpStats(out var _, out var _, out var stdDevHp, out var _, out var _);
			return stdDevHp;
		}
	}

	public static float LowestPartyMembersAverHP
	{
		get
		{
			ComputePartyHpStats(out var _, out var _, out var _, out var lowestAvgHp, out var _);
			return lowestAvgHp;
		}
	}

	public static float LowestPartyMembersDifferHP
	{
		get
		{
			ComputePartyHpStats(out var _, out var _, out var _, out var _, out var lowestStdDevHp);
			return lowestStdDevHp;
		}
	}

	public static IEnumerable<float> PartyMembersHP
	{
		get
		{
			List<float> list = new List<float>();
			foreach (IBattleChara partyMember in PartyMembers)
			{
				try
				{
					if (partyMember != null && ((IGameObject)partyMember).GameObjectId != 0L)
					{
						float partyMemberHPRatio = GetPartyMemberHPRatio(partyMember);
						if (partyMemberHPRatio > 0f)
						{
							list.Add(partyMemberHPRatio);
						}
					}
				}
				catch (AccessViolationException ex)
				{
					PluginLog.Error("AccessViolationException in PartyMembersHP: " + ex.Message);
				}
			}
			foreach (float item in list)
			{
				yield return item;
			}
		}
	}

	public static bool HPNotFull => PartyMembersMinHP < 1f;

	public static uint CurrentMp
	{
		get
		{
			if (Player.Object == null)
			{
				return MPGain;
			}
			return Math.Min(10000u, ((ICharacter)Player.Object).CurrentMp + MPGain);
		}
	}

	internal static RotationSolver.Basic.Data.CombatRole? BluRole
	{
		get
		{
			if (!(CurrentRotation is BlueMageRotation))
			{
				return null;
			}
			return BlueMageRotation.BlueId;
		}
	}

	public static float DPSTaken
	{
		get
		{
			try
			{
				List<DamageRec> list = new List<DamageRec>();
				foreach (DamageRec damage in _damages)
				{
					if (DateTime.Now - damage.ReceiveTime < TimeSpan.FromMilliseconds(5L))
					{
						list.Add(damage);
					}
				}
				if (list.Count == 0)
				{
					return 0f;
				}
				float num = 0f;
				for (int i = 0; i < list.Count; i++)
				{
					num += list[i].Ratio;
				}
				DateTime receiveTime = list[0].ReceiveTime;
				return num / (float)(list[list.Count - 1].ReceiveTime - receiveTime + TimeSpan.FromMilliseconds(2.5)).TotalSeconds;
			}
			catch
			{
				return 0f;
			}
		}
	}

	public static ActionRec[] RecordActions
	{
		get
		{
			ActionRec[] array = new ActionRec[_actions.Count];
			int num = _actions.Count - 1;
			foreach (ActionRec action in _actions)
			{
				array[num--] = action;
			}
			return array;
		}
	}

	public static TimeSpan TimeSinceLastAction => DateTime.Now - _timeLastActionUsed;

	public static ActionID LastAction { get; private set; }

	public static ActionID LastGCD { get; private set; }

	public static ActionID LastAbility { get; private set; }

	internal static DateTime KnockbackFinished { get; set; }

	internal static DateTime KnockbackStart { get; set; }

	public static bool HasHostilesInRange => NumberOfHostilesInRange > 0;

	public static bool HasHostilesInMaxRange => NumberOfHostilesInMaxRange > 0;

	public static int NumberOfHostilesInRange
	{
		get
		{
			float jobRange = JobRange;
			List<IBattleChara> allHostileTargets = AllHostileTargets;
			int num = 0;
			int i = 0;
			for (int count = allHostileTargets.Count; i < count; i++)
			{
				if (allHostileTargets[i].DistanceToPlayer() < jobRange)
				{
					num++;
				}
			}
			return num;
		}
	}

	public static int NumberOfHostilesInMaxRange
	{
		get
		{
			List<IBattleChara> allHostileTargets = AllHostileTargets;
			int num = 0;
			int i = 0;
			for (int count = allHostileTargets.Count; i < count; i++)
			{
				if (allHostileTargets[i].DistanceToPlayer() < 25f)
				{
					num++;
				}
			}
			return num;
		}
	}

	public static int NumberOfAllHostilesInRange => NumberOfHostilesInRange;

	public static int NumberOfAllHostilesInMaxRange => NumberOfHostilesInMaxRange;

	public static bool IsHostileCastingAOE
	{
		get
		{
			if (InCombat)
			{
				if (!IsCastingAreaVfx())
				{
					if (AllHostileTargets != null)
					{
						return IsAnyHostileCastingArea();
					}
					return false;
				}
				return true;
			}
			return false;
		}
	}

	public static bool IsHostileCastingToTank
	{
		get
		{
			if (InCombat)
			{
				if (!IsCastingTankVfx())
				{
					if (AllHostileTargets != null)
					{
						return IsAnyHostileCastingTank();
					}
					return false;
				}
				return true;
			}
			return false;
		}
	}

	public static bool IsHostileCastingStop
	{
		get
		{
			if (InCombat && (bool)Service.Config.CastingStop && AllHostileTargets != null)
			{
				return IsAnyHostileStop();
			}
			return false;
		}
	}

	public static bool AreHostilesCastingKnockback
	{
		get
		{
			List<IBattleChara> allHostileTargets = AllHostileTargets;
			int i = 0;
			for (int count = allHostileTargets.Count; i < count; i++)
			{
				IBattleChara val = allHostileTargets[i];
				try
				{
					if (IsHostileCastingKnockback(val))
					{
						return true;
					}
				}
				catch (AccessViolationException ex)
				{
					PluginLog.Warning($"AccessViolation when checking knockback for obj {((val != null) ? new ulong?(((IGameObject)val).GameObjectId) : ((ulong?)null))}: {ex.Message}");
				}
			}
			return false;
		}
	}

	public static bool BMREnabled
	{
		get
		{
			long tickCount = Environment.TickCount64;
			if (_bmrEnabledCacheTick != long.MinValue && tickCount - _bmrEnabledCacheTick < 1000)
			{
				return _bmrEnabledCache;
			}
			string value = "BossModReborn";
			IEnumerable<IExposedPlugin> installedPlugins = Svc.PluginInterface.InstalledPlugins;
			bool flag = false;
			foreach (IExposedPlugin item in installedPlugins)
			{
				if ((item.Name.Equals(value, StringComparison.OrdinalIgnoreCase) || item.InternalName.Equals(value, StringComparison.OrdinalIgnoreCase)) && item.IsLoaded)
				{
					flag = true;
					break;
				}
			}
			_bmrEnabledCache = flag;
			_bmrEnabledCacheTick = tickCount;
			return flag;
		}
	}

	public static bool AutoPvpSeriesGrindEnabled
	{
		get
		{
			long tickCount = Environment.TickCount64;
			if (_autoPvpSeriesGrindCacheTick != long.MinValue && tickCount - _autoPvpSeriesGrindCacheTick < 1000)
			{
				return _autoPvpSeriesGrindCache;
			}
			bool flag = false;
			foreach (IExposedPlugin installedPlugin in Svc.PluginInterface.InstalledPlugins)
			{
				if ((installedPlugin.Name.Equals("Auto PVP Series Grind", StringComparison.OrdinalIgnoreCase) || installedPlugin.InternalName.Equals("AutoPvpSeriesGrind", StringComparison.OrdinalIgnoreCase)) && installedPlugin.IsLoaded)
				{
					flag = true;
					break;
				}
			}
			_autoPvpSeriesGrindCache = flag;
			_autoPvpSeriesGrindCacheTick = tickCount;
			return flag;
		}
	}

	public static bool PvPAutomationBlocked
	{
		get
		{
			if (IsPvP)
			{
				return AutoPvpSeriesGrindEnabled;
			}
			return false;
		}
	}

	public static bool BMRHasActiveModule { get; set; }

	public static string? BMRActiveModuleName { get; set; }

	public static float BMRNextRaidwideIn { get; set; }

	public static float BMRNextTankbusterIn { get; set; }

	public static float BMRNextKnockbackIn { get; set; }

	public static float BMRNextDowntimeIn { get; set; }

	public static float BMRNextDowntimeEndIn { get; set; }

	public static float BMRNextVulnerableIn { get; set; }

	public static float BMRNextVulnerableEndIn { get; set; }

	public static float BMRNextDamageIn { get; set; }

	public static PredictedDamageType BMRNextDamageType { get; set; }

	public static float BMRSpecialModeIn { get; set; }

	public static SpecialMode BMRSpecialModeType { get; set; }

	/// <summary>
	/// True if BossMod's boss module AI hints are requesting the current cast be cancelled.
	/// </summary>
	public static bool BMRForceCancelCast { get; set; }

	/// <summary>
	/// True if BossMod's AI controller is requesting the current cast be cancelled.
	/// </summary>
	public static bool BMRForceCancelCastAI { get; set; }

	/// <summary>
	/// True if BossMod is moving.
	/// </summary>
	public static bool BMRIsMoving { get; set; }

	public static float BMRDebugTimelineRaidwide { get; set; }

	public static float BMRDebugTimelineTankbuster { get; set; }

	public static float BMRDebugHintsRaidwide { get; set; }

	public static float BMRDebugHintsTankbuster { get; set; }

	public static float BMRDebugGenericDamageIn { get; set; }

	public static int BMRDebugGenericDamageType { get; set; }

	public static bool BMRDebugTimelineRwFunc { get; set; }

	public static bool BMRDebugTimelineTbFunc { get; set; }

	public static bool BMRDebugHintsRwFunc { get; set; }

	public static bool BMRDebugHintsTbFunc { get; set; }

	public static string? BMRDebugTimelineWalk { get; set; }

	/// <summary>
	/// Delegate wired up by BossModUpdater to the <c>Hints.IsPositionSafe</c> IPC endpoint.
	/// When null, BossModReborn is not available and all positions are considered safe.
	/// </summary>
	public static Func<Vector3, bool>? BMRIsPositionSafe { get; set; }

	/// <summary>
	/// Delegate wired up by BossModUpdater to the <c>Hints.IsDashSafe</c> IPC endpoint.
	/// When null, BossModReborn is not available and all dashes are considered safe.
	/// </summary>
	public static Func<Vector3, Vector3, bool>? BMRIsDashSafe { get; set; }

	/// <summary>
	/// Delegate wired up by BossModUpdater to the <c>Hints.IsFixedDashSafe</c> IPC endpoint.
	/// When null, BossModReborn is not available and all fixed dashes are considered safe.
	/// </summary>
	public static Func<Vector3, Vector3, bool>? BMRIsFixedDashSafe { get; set; }

	/// <summary>
	/// The most recently polled set of upcoming planned actions from BossMod's Cooldown Planner,
	/// wired up by BMRPlanUpdater. Empty when no plan is active or BossModReborn is unavailable.
	/// </summary>
	public static List<BMRPlannedAction> BMRPlannedActions { get; set; }

	public static bool IsInDutyReplay()
	{
		if (!PlayerAvailable())
		{
			return false;
		}
		return Svc.Condition[(ConditionFlag)86];
	}

	/// <summary>
	/// The affinity of a specific Beastmaster pet, or <see cref="F:RotationSolver.Basic.Rotations.Basic.BeastmasterAffinity.None" /> when the pet is unknown.
	/// </summary>
	public static BeastmasterAffinity AffinityOf(BeastmasterPet pet)
	{
		if ((int)pet <= 0 || (int)pet >= PetAffinities.Length)
		{
			return BeastmasterAffinity.None;
		}
		return PetAffinities[(uint)pet];
	}

	public static int PlayerSyncedLevel()
	{
		if (Player.IsLevelSynced)
		{
			return Player.SyncedLevel;
		}
		if (PlayerCurrentLevel < PlayerMaxLevel)
		{
			return PlayerCurrentLevel;
		}
		return PlayerMaxLevel;
	}

	public static bool IsActivated()
	{
		if (Player.Available && (State || IsManual || (bool)Service.Config.TeachingMode))
		{
			return !PvPAutomationBlocked;
		}
		return false;
	}

	public static bool IsActivatedIPC()
	{
		if (Player.Available && (State || IsManual))
		{
			return !PvPAutomationBlocked;
		}
		return false;
	}

	public static bool PlayerAvailable()
	{
		if (Player.Available)
		{
			return Player.Object != null;
		}
		return false;
	}

	public static bool IsOnStaging()
	{
		try
		{
			IDalamudVersionInfo dalamudVersion = Svc.PluginInterface.GetDalamudVersion();
			if (dalamudVersion.BetaTrack != null && dalamudVersion.BetaTrack.Equals("release", StringComparison.CurrentCultureIgnoreCase))
			{
				DalamudStagingEnabled = false;
				return false;
			}
			DalamudStagingEnabled = true;
			return true;
		}
		catch (Exception e)
		{
			e.Log("Probably CN or something");
			DalamudStagingEnabled = false;
			return false;
		}
	}

	public static bool AutoFaceTargetOnActionSetting()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		return Svc.GameConfig.UiControl.GetBool(((object)(UiControlOption)24/*cast due to constrained. prefix*/).ToString());
	}

	public static uint MoveModeSetting()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		return Svc.GameConfig.UiControl.GetUInt(((object)(UiControlOption)115/*cast due to constrained. prefix*/).ToString());
	}

	internal static void AddCommandAction(IAction act, double time)
	{
		int num = -1;
		for (int i = 0; i < NextActs.Count; i++)
		{
			if (NextActs[i].Act.ID == act.ID)
			{
				num = i;
				break;
			}
		}
		NextAct nextAct = new NextAct(act, DateTime.Now.AddSeconds(time));
		if (num < 0)
		{
			NextActs.Add(nextAct);
		}
		else
		{
			NextActs[num] = nextAct;
		}
		NextActs.Sort((NextAct a, NextAct b) => a.DeadTime.CompareTo(b.DeadTime));
	}

	internal static void SetSpecialTypeWithDuration(SpecialCommandType value, double duration)
	{
		_specialType = value;
		if (value == SpecialCommandType.EndSpecial)
		{
			SpecialDurationOverride = null;
			_specialStateStartTime = DateTime.MinValue;
		}
		else
		{
			SpecialDurationOverride = duration;
			_specialStateStartTime = DateTime.Now;
		}
		OnSpecialTypeChanged?.Invoke(value);
	}

	public static bool IsInTerritory(ushort territoryId)
	{
		return TerritoryID == territoryId;
	}

	public static bool CanRaise()
	{
		if (IsPvP)
		{
			return false;
		}
		if ((bool)Service.Config.UsePhoenixDown && PhoenixDownItem.HasIt)
		{
			return true;
		}
		if ((Role == JobRole.Healer || Job == Job.SMN) && PlayerSyncedLevel() >= 12)
		{
			return true;
		}
		if (Job == Job.RDM && PlayerSyncedLevel() >= 64)
		{
			return true;
		}
		if (DutyRotation.ChemistLevel >= 3)
		{
			return true;
		}
		if (DutyRotation.WhiteMageLevel >= 4)
		{
			return true;
		}
		if (StatusHelper.PlayerHasStatus(false, StatusID.VariantRaiseSet))
		{
			return true;
		}
		return false;
	}

	/// <summary>
	/// This quest is needed to do the quests that give Job Stones.
	/// </summary>
	public unsafe static bool SylphManagementFinished()
	{
		if (((UIState)UIState.Instance()).IsUnlockLinkUnlockedOrQuestCompleted(66049u, (byte)0, true))
		{
			return true;
		}
		return false;
	}

	/// <summary>
	/// Returns true if the current class is a base class (pre-jobstone), otherwise false.
	/// </summary>
	public static bool BaseClass()
	{
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		if (Svc.Objects.LocalPlayer == null)
		{
			return false;
		}
		uint rowId = ((ICharacter)Svc.Objects.LocalPlayer).ClassJob.RowId;
		if ((rowId < 1 || rowId > 7) && rowId != 26)
		{
			return rowId == 29;
		}
		return true;
	}

	/// <summary>
	/// Calculates the total GCD time for a given number of GCDs and an optional offset.
	/// </summary>
	/// <param name="gcdCount">The number of GCDs.</param>
	/// <param name="offset">The optional offset.</param>
	/// <returns>The total GCD time.</returns>
	public static float GCDTime(uint gcdCount = 0u, float offset = 0f)
	{
		return DefaultGCDTotal * (float)gcdCount + offset;
	}

	public static bool HasPet()
	{
		return Svc.Buddies.PetBuddy != null;
	}

	public unsafe static BattleChara* GetCompanion()
	{
		BattleChara* battleChara = Player.BattleChara;
		if (battleChara == null)
		{
			return null;
		}
		CharacterManager* ptr = CharacterManager.Instance();
		if (ptr != null)
		{
			return ((CharacterManager)ptr).LookupBuddyByOwnerObject(battleChara);
		}
		return null;
	}

	/// <summary>
	/// Gets the players pet
	/// </summary>
	/// <returns>IBattleChara? pet</returns>
	public static IBattleChara? GetPet()
	{
		IBuddyMember petBuddy = Svc.Buddies.PetBuddy;
		IGameObject obj = ((petBuddy != null) ? petBuddy.GameObject : null);
		return (IBattleChara?)(object)((obj is IBattleChara) ? obj : null);
	}

	/// <summary>
	/// The distance from <paramref name="battleChara" /> to the player's pet
	/// </summary>
	/// <param name="battleChara"></param>
	/// <returns></returns>
	public static float DistanceToPet(IBattleChara battleChara)
	{
		if (battleChara == null)
		{
			return float.MaxValue;
		}
		IBattleChara pet = GetPet();
		if (pet == null)
		{
			return float.MaxValue;
		}
		return Vector3.Distance(((IGameObject)pet).Position, ((IGameObject)battleChara).Position) - ((IGameObject)battleChara).HitboxRadius;
	}

	private static float GetPartyMemberHPRatio(IBattleChara member)
	{
		ArgumentNullException.ThrowIfNull(member, "member");
		if (((ICharacter)member).MaxHp == 0)
		{
			return 0f;
		}
		ulong gameObjectId = ((IGameObject)member).GameObjectId;
		if (!InEffectTime || !HealHP.TryGetValue(gameObjectId, out var value))
		{
			_lastHp[gameObjectId] = ((ICharacter)member).CurrentHp;
			return (float)((ICharacter)member).CurrentHp / (float)((ICharacter)member).MaxHp;
		}
		uint currentHp = ((ICharacter)member).CurrentHp;
		if (currentHp != 0)
		{
			_lastHp.TryGetValue(gameObjectId, out var value2);
			if (currentHp - value2 >= value)
			{
				HealHP.Remove(gameObjectId);
				_lastHp[gameObjectId] = currentHp;
				return (float)currentHp / (float)((ICharacter)member).MaxHp;
			}
			return Math.Min(1f, (float)(value + currentHp) / (float)((ICharacter)member).MaxHp);
		}
		return (float)currentHp / (float)((ICharacter)member).MaxHp;
	}

	private static void ComputePartyHpStats(out float minHp, out float avgHp, out float stdDevHp, out float lowestAvgHp, out float lowestStdDevHp)
	{
		long tickCount = Environment.TickCount64;
		if (_partyHpStatsCacheTick != long.MinValue && tickCount - _partyHpStatsCacheTick < 15)
		{
			minHp = _minHpCache;
			avgHp = _avgHpCache;
			stdDevHp = _stdDevHpCache;
			lowestAvgHp = _lowestAvgHpCache;
			lowestStdDevHp = _lowestStdDevHpCache;
			return;
		}
		int num = 0;
		foreach (IBattleChara partyMember in PartyMembers)
		{
			if (((IGameObject)partyMember).GameObjectId == 0L || num >= _hpBuffer.Length)
			{
				continue;
			}
			try
			{
				float partyMemberHPRatio = GetPartyMemberHPRatio(partyMember);
				if (partyMemberHPRatio > 0f)
				{
					_hpBuffer[num++] = partyMemberHPRatio;
				}
			}
			catch (AccessViolationException ex)
			{
				PluginLog.Error("AccessViolationException in Party HP computation: " + ex.Message);
			}
		}
		if (num == 0)
		{
			minHp = (avgHp = (stdDevHp = (lowestAvgHp = (lowestStdDevHp = 0f))));
			_minHpCache = (_avgHpCache = (_stdDevHpCache = (_lowestAvgHpCache = (_lowestStdDevHpCache = 0f))));
			_partyHpStatsCacheTick = tickCount;
			return;
		}
		if (num > 4)
		{
			Array.Sort(_hpBuffer, 0, num);
		}
		float num2 = 0f;
		float num3 = 0f;
		float num4 = float.MaxValue;
		for (int i = 0; i < num; i++)
		{
			num2 += _hpBuffer[i];
			if (i < 4)
			{
				num3 += _hpBuffer[i];
			}
			if (_hpBuffer[i] < num4)
			{
				num4 = _hpBuffer[i];
			}
		}
		float num5 = num2 / (float)num;
		float num6 = num3 / (float)((num > 4) ? 4 : num);
		float num7 = 0f;
		float num8 = 0f;
		for (int j = 0; j < num; j++)
		{
			float num9 = _hpBuffer[j] - num5;
			num7 += num9 * num9;
			if (j < 4)
			{
				float num10 = _hpBuffer[j] - num6;
				num8 += num10 * num10;
			}
		}
		minHp = num4;
		avgHp = num5;
		stdDevHp = (float)Math.Sqrt(num7 / (float)num);
		lowestAvgHp = num6;
		lowestStdDevHp = (float)Math.Sqrt(num8 / (float)((num > 4) ? 4 : num));
		_minHpCache = minHp;
		_avgHpCache = avgHp;
		_stdDevHpCache = stdDevHp;
		_lowestAvgHpCache = lowestAvgHp;
		_lowestStdDevHpCache = lowestStdDevHp;
		_partyHpStatsCacheTick = tickCount;
	}

	internal static void AddActionRec(Action act)
	{
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		ActionID rowId = (ActionID)act.RowId;
		switch (act.GetActionCate())
		{
		default:
			return;
		case ActionCate.Spell:
		case ActionCate.Weaponskill:
			LastAction = (LastGCD = rowId);
			break;
		case ActionCate.Ability:
			LastAction = (LastAbility = rowId);
			break;
		}
		if (_actions.Count >= 48)
		{
			_actions.Dequeue();
		}
		_timeLastActionUsed = DateTime.Now;
		_actions.Enqueue(new ActionRec(_timeLastActionUsed, act));
	}

	internal static void ResetAllRecords()
	{
		LastAction = ActionID.None;
		LastGCD = ActionID.None;
		LastAbility = ActionID.None;
		_avgTTK = 0f;
		_avgTTKCacheTick = long.MinValue;
		_partyHpStatsCacheTick = long.MinValue;
		_timeLastActionUsed = DateTime.Now;
		_actions.Clear();
		AttackedTargets.Clear();
		VfxNewData result;
		while (VfxDataQueue.TryDequeue(out result))
		{
		}
		AllHostileTargets.Clear();
		AllianceMembers.Clear();
		PartyMembers.Clear();
		AllTargets.Clear();
		TargetsByRange.Clear();
	}

	internal static void AddDamageRec(float damageRatio)
	{
		if (_damages.Count >= 48)
		{
			_damages.Dequeue();
		}
		_damages.Enqueue(new DamageRec(DateTime.Now, damageRatio));
	}

	public static int NumberOfHostilesInRangeOf(float range)
	{
		List<IBattleChara> allHostileTargets = AllHostileTargets;
		int num = 0;
		int i = 0;
		for (int count = allHostileTargets.Count; i < count; i++)
		{
			if (allHostileTargets[i].DistanceToPlayer() < range)
			{
				num++;
			}
		}
		return num;
	}

	public static int NumberOfPartyMembersInRangeOf(float range)
	{
		List<IBattleChara> partyMembers = PartyMembers;
		int num = 0;
		int i = 0;
		for (int count = partyMembers.Count; i < count; i++)
		{
			if (partyMembers[i].DistanceToPlayer() < range)
			{
				num++;
			}
		}
		return num;
	}

	/// <summary>
	/// Determines whether any currently casting hostile action is classified as magical.
	/// </summary>
	/// <returns>
	/// True if at least one hostile target is casting an action whose <c>AttackType.RowId == 5</c> (interpreted as magical); otherwise false.
	/// </returns>
	/// <remarks>
	/// Scans all hostile entities with a non-zero <c>CastActionId</c>, looks up the action row, and inspects the attack type.
	/// Returns early on the first confirmed magical cast.
	/// If the action sheet cannot be loaded or no valid casts exist, returns false.
	/// </remarks>
	public static bool IsMagicalDamageIncoming()
	{
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		List<IBattleChara> allHostileTargets = AllHostileTargets;
		if (allHostileTargets == null)
		{
			return false;
		}
		ExcelSheet<Action> sheet = Service.GetSheet<Action>();
		if (sheet == null)
		{
			return false;
		}
		int i = 0;
		for (int count = allHostileTargets.Count; i < count; i++)
		{
			IBattleChara val = allHostileTargets[i];
			if (val == null)
			{
				continue;
			}
			try
			{
				if (val.CastActionId != 0)
				{
					Action row = sheet.GetRow(val.CastActionId);
					if (row.RowId != 0 && row.AttackType.RowId == 5)
					{
						return true;
					}
				}
			}
			catch (AccessViolationException ex)
			{
				PluginLog.Warning($"AccessViolation in IsMagicalDamageIncoming for obj {((val != null) ? new ulong?(((IGameObject)val).GameObjectId) : ((ulong?)null))}: {ex.Message}");
			}
		}
		return false;
	}

	/// <summary>
	/// Determines whether any currently casting hostile action is classified as physical.
	/// </summary>
	/// <returns>
	/// True if at least one hostile target is casting an action whose <c>AttackType.RowId == 7</c> (interpreted as physical); otherwise false.
	/// </returns>
	/// <remarks>
	/// Scans all hostile entities with a non-zero <c>CastActionId</c>, looks up the action row, and inspects the attack type.
	/// Returns early on the first confirmed magical cast.
	/// If the action sheet cannot be loaded or no valid casts exist, returns false.
	/// </remarks>
	public static bool IsPhysicalDamageIncoming()
	{
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		List<IBattleChara> allHostileTargets = AllHostileTargets;
		if (allHostileTargets == null)
		{
			return false;
		}
		ExcelSheet<Action> sheet = Service.GetSheet<Action>();
		if (sheet == null)
		{
			return false;
		}
		int i = 0;
		for (int count = allHostileTargets.Count; i < count; i++)
		{
			IBattleChara val = allHostileTargets[i];
			if (val == null)
			{
				continue;
			}
			try
			{
				if (val.CastActionId != 0)
				{
					Action row = sheet.GetRow(val.CastActionId);
					if (row.RowId != 0 && row.AttackType.RowId == 7)
					{
						return true;
					}
				}
			}
			catch (AccessViolationException ex)
			{
				PluginLog.Warning($"AccessViolation in IsPhysicalDamageIncoming for obj {((val != null) ? new ulong?(((IGameObject)val).GameObjectId) : ((ulong?)null))}: {ex.Message}");
			}
		}
		return false;
	}

	/// <summary>
	/// True if any hostile is currently casting action 46553 or 46554.
	/// </summary>
	public static bool IsExtremeCastingSpecialIndicator()
	{
		if (IsInM10S)
		{
			List<IBattleChara> allHostileTargets = AllHostileTargets;
			if (allHostileTargets == null)
			{
				return false;
			}
			int i = 0;
			for (int count = allHostileTargets.Count; i < count; i++)
			{
				IBattleChara val = allHostileTargets[i];
				if (val == null)
				{
					continue;
				}
				try
				{
					if (val.CastActionId == 46553 || val.CastActionId == 46554)
					{
						return true;
					}
				}
				catch (AccessViolationException ex)
				{
					PluginLog.Warning($"AccessViolation in IsHostileCastingSpecialIndicator for obj {((val != null) ? new ulong?(((IGameObject)val).GameObjectId) : ((ulong?)null))}: {ex.Message}");
				}
			}
		}
		return false;
	}

	/// <summary>
	/// True if any hostile is currently casting action 46553 or 46554.
	/// </summary>
	public static bool IsTyrantCastingSpecialIndicator()
	{
		if (IsInM11S)
		{
			List<IBattleChara> allHostileTargets = AllHostileTargets;
			if (allHostileTargets == null)
			{
				return false;
			}
			int i = 0;
			for (int count = allHostileTargets.Count; i < count; i++)
			{
				IBattleChara val = allHostileTargets[i];
				if (val == null)
				{
					continue;
				}
				try
				{
					if (val.CastActionId == 46117)
					{
						return true;
					}
				}
				catch (AccessViolationException ex)
				{
					PluginLog.Warning($"AccessViolation in IsTyrantCastingSpecialIndicator for obj {((val != null) ? new ulong?(((IGameObject)val).GameObjectId) : ((ulong?)null))}: {ex.Message}");
				}
			}
		}
		return false;
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsTyrantCastingSpecialIndicator2()
	{
		if (!IsInM11S)
		{
			_hasCastScythe = false;
			_hasCastAxe = false;
			_wasCastingCharyb = false;
			_tyrantShouldStopHealing = false;
			return false;
		}
		if (CombatTimeRaw == 0f)
		{
			_hasCastScythe = false;
			_hasCastAxe = false;
			_wasCastingCharyb = false;
			_tyrantShouldStopHealing = false;
			return false;
		}
		List<IBattleChara> allHostileTargets = AllHostileTargets;
		if (allHostileTargets == null)
		{
			return false;
		}
		bool flag = false;
		int i = 0;
		for (int count = allHostileTargets.Count; i < count; i++)
		{
			IBattleChara val = allHostileTargets[i];
			if (val == null)
			{
				continue;
			}
			try
			{
				if (!val.IsCasting)
				{
					flag = false;
					continue;
				}
				switch (val.CastActionId)
				{
				case 46115u:
					_hasCastScythe = true;
					break;
				case 46114u:
					_hasCastAxe = true;
					break;
				case 46117u:
					flag = true;
					_wasCastingCharyb = true;
					break;
				}
			}
			catch (AccessViolationException ex)
			{
				PluginLog.Warning($"AccessViolation in IsTyrantCastingSpecialIndicator for obj {((val != null) ? new ulong?(((IGameObject)val).GameObjectId) : ((ulong?)null))}: {ex.Message}");
			}
		}
		if (_hasCastScythe && _hasCastAxe)
		{
			_tyrantShouldStopHealing = true;
		}
		if (_wasCastingCharyb && !flag)
		{
			_hasCastScythe = false;
			_hasCastAxe = false;
			_wasCastingCharyb = false;
			_tyrantShouldStopHealing = false;
		}
		return _tyrantShouldStopHealing;
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsAgriasCastingSpecialIndicator()
	{
		if (!Orbonne)
		{
			return false;
		}
		List<IBattleChara> allHostileTargets = AllHostileTargets;
		if (allHostileTargets == null)
		{
			return false;
		}
		int i = 0;
		for (int count = allHostileTargets.Count; i < count; i++)
		{
			IBattleChara val = allHostileTargets[i];
			if (val == null)
			{
				continue;
			}
			try
			{
				if (!val.IsCasting || val.CastActionId != 14423)
				{
					continue;
				}
				float num = val.TotalCastTime - val.CurrentCastTime;
				if (!(num <= 2.5f))
				{
					continue;
				}
				if ((bool)Service.Config.InDebug)
				{
					PluginLog.Debug($"Agrias cast detected on obj {((IGameObject)val).GameObjectId} - remaining: {num:F3}s, GCD remain: {DefaultGCDRemain:F3}s");
				}
				return true;
			}
			catch (AccessViolationException ex)
			{
				PluginLog.Warning($"AccessViolation in IsHostileCastingSpecialIndicator for obj {((val != null) ? new ulong?(((IGameObject)val).GameObjectId) : ((ulong?)null))}: {ex.Message}");
			}
		}
		return false;
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsLichCastingSpecialIndicator()
	{
		if (!IsInQuestBattle)
		{
			return false;
		}
		List<IBattleChara> allHostileTargets = AllHostileTargets;
		if (allHostileTargets == null)
		{
			return false;
		}
		int i = 0;
		for (int count = allHostileTargets.Count; i < count; i++)
		{
			IBattleChara val = allHostileTargets[i];
			if (val == null)
			{
				continue;
			}
			try
			{
				if (!val.IsCasting)
				{
					continue;
				}
				uint castActionId = val.CastActionId;
				float num = val.TotalCastTime - val.CurrentCastTime;
				if ((castActionId != 46419 && castActionId != 46427) || !(num <= 3f))
				{
					continue;
				}
				if ((bool)Service.Config.InDebug)
				{
					PluginLog.Debug("Lich Cast Detected");
				}
				return true;
			}
			catch (AccessViolationException ex)
			{
				PluginLog.Warning($"AccessViolation in IsHostileCastingSpecialIndicator for obj {((val != null) ? new ulong?(((IGameObject)val).GameObjectId) : ((ulong?)null))}: {ex.Message}");
			}
		}
		return false;
	}

	/// <summary>
	///
	/// </summary>
	public static bool IsLakshmiCastingSpecialIndicator()
	{
		if (!EmanationEX && !Emanation)
		{
			return false;
		}
		List<IBattleChara> allHostileTargets = AllHostileTargets;
		if (allHostileTargets == null)
		{
			return false;
		}
		int i = 0;
		for (int count = allHostileTargets.Count; i < count; i++)
		{
			IBattleChara val = allHostileTargets[i];
			if (val == null)
			{
				continue;
			}
			try
			{
				if (!val.IsCasting)
				{
					continue;
				}
				uint castActionId = val.CastActionId;
				if ((EmanationEX && ((val.HasStatus(false, StatusID.Chanchala_1410) && castActionId != 8519 && castActionId != 8521 && castActionId != 8522 && castActionId != 8523 && castActionId != 8539 && castActionId != 8543) || (!val.HasStatus(false, StatusID.Chanchala_1410) && castActionId != 8519 && castActionId != 8521 && castActionId != 8522 && castActionId != 8523))) || (Emanation && castActionId != 9349))
				{
					continue;
				}
				float num = val.TotalCastTime - val.CurrentCastTime;
				if (!(num <= 3f))
				{
					continue;
				}
				if ((bool)Service.Config.InDebug)
				{
					PluginLog.Debug($"Lakshmi cast detected on obj {((IGameObject)val).GameObjectId} - remaining: {num:F3}s, GCD remain: {DefaultGCDRemain:F3}s");
				}
				return true;
			}
			catch (AccessViolationException ex)
			{
				PluginLog.Warning($"AccessViolation in IsHostileCastingSpecialIndicator for obj {((val != null) ? new ulong?(((IGameObject)val).GameObjectId) : ((ulong?)null))}: {ex.Message}");
			}
		}
		return false;
	}

	private static bool IsAnyHostileCastingArea()
	{
		if (AllHostileTargets == null)
		{
			return false;
		}
		for (int i = 0; i < AllHostileTargets.Count; i++)
		{
			if (IsHostileCastingArea(AllHostileTargets[i]))
			{
				return true;
			}
		}
		return false;
	}

	private static bool IsAnyHostileCastingTank()
	{
		if (AllHostileTargets == null)
		{
			return false;
		}
		for (int i = 0; i < AllHostileTargets.Count; i++)
		{
			if (IsHostileCastingTank(AllHostileTargets[i]))
			{
				return true;
			}
		}
		return false;
	}

	private static bool IsAnyHostileStop()
	{
		if (AllHostileTargets == null)
		{
			return false;
		}
		for (int i = 0; i < AllHostileTargets.Count; i++)
		{
			if (IsHostileStop(AllHostileTargets[i]))
			{
				return true;
			}
		}
		return false;
	}

	public static bool IsHostileStop(IBattleChara h)
	{
		return IsHostileCastingStopBase(h, (Action act) =>
		{
			if (act.RowId == 0)
			{
				return false;
			}
			foreach (uint item in OtherConfiguration.HostileCastingStop)
			{
				if (item == act.RowId)
				{
					return true;
				}
			}
			return false;
		});
	}

	public static bool IsHostileCastingStopBase(IBattleChara h, Func<Action, bool> check)
	{
		//IL_0085: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		if (h == null || check == null)
		{
			return false;
		}
		try
		{
			if (((IGameObject)h).GameObjectId == 0L)
			{
				return false;
			}
			if (!h.IsCasting)
			{
				return false;
			}
			if (h.IsCastInterruptible)
			{
				return false;
			}
			if (h.TotalCastTime - h.CurrentCastTime > (Service.Config.CastingStopCalculate ? 100f : Service.Config.CastingStopTime))
			{
				return false;
			}
			ExcelSheet<Action> sheet = Service.GetSheet<Action>();
			if (sheet == null)
			{
				return false;
			}
			Action row = sheet.GetRow(h.CastActionId);
			if (row.RowId == 0)
			{
				return false;
			}
			return check(row);
		}
		catch (AccessViolationException ex)
		{
			PluginLog.Warning($"AccessViolation in IsHostileCastingStopBase for obj {((h != null) ? new ulong?(((IGameObject)h).GameObjectId) : ((ulong?)null))}: {ex.Message}");
			return false;
		}
	}

	public static bool IsCastingVfx(ConcurrentQueue<VfxNewData> vfxData, Func<VfxNewData, bool> isVfx)
	{
		if (vfxData == null || vfxData.IsEmpty)
		{
			return false;
		}
		foreach (VfxNewData vfxDatum in vfxData)
		{
			if (isVfx(vfxDatum))
			{
				return true;
			}
		}
		return false;
	}

	public static bool IsCastingMultiHit()
	{
		return IsCastingVfx(VfxDataQueue, (VfxNewData s) =>
		{
			if (!Player.Available || Player.Object == null)
			{
				return false;
			}
			if (string.IsNullOrEmpty(s.Path))
			{
				return false;
			}
			foreach (string multiHitSharedPath in MultiHitSharedPaths)
			{
				if (s.Path.StartsWith(multiHitSharedPath, PathCmp))
				{
					return true;
				}
			}
			return false;
		});
	}

	public static bool IsCastingTankVfx()
	{
		using (_tankbusterLock.EnterScope())
		{
			TankbusterTargets.Clear();
			if (!Player.Available || Player.Object == null)
			{
				return false;
			}
			if (VfxDataQueue == null || VfxDataQueue.IsEmpty)
			{
				return false;
			}
			bool result = false;
			bool flag = TargetFilter.PlayerJobCategory(JobRole.Tank);
			foreach (VfxNewData item in VfxDataQueue)
			{
				try
				{
					if (string.IsNullOrEmpty(item.Path))
					{
						continue;
					}
					foreach (string tankbusterPath in TankbusterPaths)
					{
						if (!item.Path.StartsWith(tankbusterPath, PathCmp))
						{
							continue;
						}
						bool flag2 = item.ObjectId == ((IGameObject)Player.Object).GameObjectId;
						if (!flag | flag2)
						{
							if ((bool)Service.Config.InDebug)
							{
								PluginLog.Debug($"Tank lock-on VFX triggered: {item.Path}, ObjectId: {item.ObjectId}");
							}
							IGameObject val = Svc.Objects.SearchById(item.ObjectId);
							IBattleChara val2 = (IBattleChara)(object)((val is IBattleChara) ? val : null);
							if (val2 != null && val2.IsParty() && !((IGameObject)val2).IsDead && !TankbusterTargets.Contains(val2))
							{
								TankbusterTargets.Add(val2);
							}
							result = true;
						}
					}
				}
				catch (AccessViolationException ex)
				{
					PluginLog.Warning("AccessViolation in IsCastingTankVfx while scanning VFX: " + ex.Message);
				}
			}
			return result;
		}
	}

	public static bool IsCastingAreaVfx()
	{
		return IsCastingVfx(VfxDataQueue, (VfxNewData s) =>
		{
			if (!Player.Available || Player.Object == null)
			{
				return false;
			}
			if (string.IsNullOrEmpty(s.Path))
			{
				return false;
			}
			foreach (string multiHitSharedPath in MultiHitSharedPaths)
			{
				if (s.Path.StartsWith(multiHitSharedPath, PathCmp))
				{
					return true;
				}
			}
			foreach (string sharedDamagePath in SharedDamagePaths)
			{
				if (s.Path.StartsWith(sharedDamagePath, PathCmp))
				{
					return true;
				}
			}
			foreach (string spreadDamagePath in SpreadDamagePaths)
			{
				if (s.Path.StartsWith(spreadDamagePath, PathCmp))
				{
					return true;
				}
			}
			return false;
		});
	}

	public static bool IsHostileCastingTank(IBattleChara h)
	{
		if (h != null)
		{
			return IsHostileCastingBase(h, (Action act) =>
			{
				foreach (uint item in OtherConfiguration.HostileCastingTank)
				{
					if (item == act.RowId)
					{
						return true;
					}
				}
				return h.CastTargetObjectId == ((IGameObject)h).TargetObjectId;
			});
		}
		return false;
	}

	public static bool IsHostileCastingArea(IBattleChara h)
	{
		return IsHostileCastingBase(h, (Action act) =>
		{
			foreach (uint item in OtherConfiguration.HostileCastingArea)
			{
				if (item == act.RowId)
				{
					return true;
				}
			}
			return false;
		});
	}

	public static bool IsHostileCastingKnockback(IBattleChara h)
	{
		return IsHostileCastingBase(h, (Action act) =>
		{
			if (act.RowId == 0)
			{
				return false;
			}
			foreach (uint item in OtherConfiguration.HostileCastingKnockback)
			{
				if (item == act.RowId)
				{
					return true;
				}
			}
			return false;
		});
	}

	public unsafe static bool IsHostileCastingBase(IBattleChara h, Func<Action, bool> check)
	{
		//IL_00b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		if (h == null || check == null)
		{
			return false;
		}
		if (h.Struct() == null)
		{
			return false;
		}
		try
		{
			if (((IGameObject)h).GameObjectId == 0L)
			{
				return false;
			}
			if (!((IGameObject)(object)h).IsEnemy())
			{
				return false;
			}
			if (!h.IsCasting)
			{
				return false;
			}
			if (h.IsCastInterruptible)
			{
				return false;
			}
			float num = h.TotalCastTime - h.CurrentCastTime - DefaultGCDTotal;
			if (!(h.TotalCastTime > DefaultGCDTotal) || !(num > 0f) || !(num < GCDTime(1u)))
			{
				return false;
			}
			ExcelSheet<Action> sheet = Service.GetSheet<Action>();
			if (sheet == null)
			{
				PluginLog.Error("IsHostileCastingBase: Action sheet is null.");
				return false;
			}
			Action row = sheet.GetRow(h.CastActionId);
			if (row.RowId == 0)
			{
				PluginLog.Error("IsHostileCastingBase: Action is not initialized.");
				return false;
			}
			return check(row);
		}
		catch (AccessViolationException ex)
		{
			PluginLog.Warning($"AccessViolation in IsHostileCastingBase for obj {((h != null) ? new ulong?(((IGameObject)h).GameObjectId) : ((ulong?)null))}: {ex.Message}");
			return false;
		}
	}

	/// <summary>
	/// Returns the currently active planned action (if any) matching the given adjusted action id,
	/// i.e. one whose activation window has started (ActivationIn &lt;= 0) and not yet ended
	/// (WindowEndIn &gt; 0). Only entries resolved to a concrete game action (ActionType == 1) are considered.
	/// </summary>
	public static BMRPlannedAction? GetActivePlannedAction(uint actionId)
	{
		List<BMRPlannedAction> bMRPlannedActions = BMRPlannedActions;
		for (int i = 0; i < bMRPlannedActions.Count; i++)
		{
			BMRPlannedAction value = bMRPlannedActions[i];
			if (value.ActionId == actionId && value.ActivationIn <= 0f && value.WindowEndIn > 0f)
			{
				PluginLog.Information($"GetActivePlannedAction: Found active planned action {value.ActionId} with ActivationIn {value.ActivationIn} and WindowEndIn {value.WindowEndIn}");
				return value;
			}
		}
		return null;
	}

	/// <summary>
	/// Returns true if the destination is safe to move to, or if BossModReborn IPC is unavailable.
	/// </summary>
	public static bool IsMovementDestinationSafe(Vector3 destination)
	{
		if (BMRIsPositionSafe == null)
		{
			return true;
		}
		try
		{
			return BMRIsPositionSafe(destination);
		}
		catch
		{
			return true;
		}
	}

	/// <summary>
	/// Returns true if the dash from <paramref name="from" /> to <paramref name="to" /> is safe,
	/// or if BossModReborn IPC is unavailable.
	/// </summary>
	public static bool IsDashSafe(Vector3 from, Vector3 to)
	{
		if (BMRIsDashSafe == null)
		{
			return true;
		}
		try
		{
			return BMRIsDashSafe(from, to);
		}
		catch
		{
			return true;
		}
	}

	/// <summary>
	/// Returns true if a fixed-distance dash (game-determined destination) from <paramref name="from" /> to
	/// <paramref name="to" /> is safe, or if BossModReborn IPC is unavailable.
	/// For FixedDistanceMoveForward, FixedDistanceMoveBackward
	/// </summary>
	public static bool IsFixedDashSafe(Vector3 from, Vector3 to)
	{
		if (BMRIsFixedDashSafe == null)
		{
			return true;
		}
		try
		{
			return BMRIsFixedDashSafe(from, to);
		}
		catch
		{
			return true;
		}
	}

	public static void ResetBmrData()
	{
		BMRHasActiveModule = false;
		BMRActiveModuleName = null;
		BMRNextRaidwideIn = float.MaxValue;
		BMRNextTankbusterIn = float.MaxValue;
		BMRNextKnockbackIn = float.MaxValue;
		BMRNextDowntimeIn = float.MaxValue;
		BMRNextDowntimeEndIn = float.MaxValue;
		BMRNextVulnerableIn = float.MaxValue;
		BMRNextVulnerableEndIn = float.MaxValue;
		BMRNextDamageIn = float.MaxValue;
		BMRNextDamageType = PredictedDamageType.None;
		BMRSpecialModeIn = float.MaxValue;
		BMRSpecialModeType = SpecialMode.Normal;
		BMRForceCancelCast = false;
		BMRForceCancelCastAI = false;
		BMRIsMoving = false;
		BMRDebugTimelineRaidwide = float.MaxValue;
		BMRDebugTimelineTankbuster = float.MaxValue;
		BMRDebugHintsRaidwide = float.MaxValue;
		BMRDebugHintsTankbuster = float.MaxValue;
		BMRDebugGenericDamageIn = float.MaxValue;
		BMRDebugGenericDamageType = 0;
		BMRDebugTimelineRwFunc = false;
		BMRDebugTimelineTbFunc = false;
		BMRDebugHintsRwFunc = false;
		BMRDebugHintsTbFunc = false;
		BMRDebugTimelineWalk = null;
		BMRIsPositionSafe = null;
		BMRIsDashSafe = null;
		BMRIsFixedDashSafe = null;
	}

	/// <summary>
	/// Clears any cached Cooldown Planner data (called when the feature is disabled or BMR becomes unavailable).
	/// </summary>
	public static void ResetBmrPlanData()
	{
		BMRPlannedActions = new List<BMRPlannedAction>();
	}

	static DataCenter()
	{
		int num = 1;
		List<uint> list = new List<uint>(num);
		CollectionsMarshal.SetCount(list, num);
		CollectionsMarshal.AsSpan(list)[0] = 9214u;
		RestrictedDotNameIds = list;
		num = 2;
		List<uint> list2 = new List<uint>(num);
		CollectionsMarshal.SetCount(list2, num);
		Span<uint> span = CollectionsMarshal.AsSpan(list2);
		span[0] = 14301u;
		span[1] = 14499u;
		RestrictedActionNameIds = list2;
		VfxDataQueue = new ConcurrentQueue<VfxNewData>();
		TankbusterTargets = new List<IBattleChara>();
		_tankbusterLock = new Lock();
		RecordedHP = new Queue<(DateTime, Dictionary<ulong, float>)>(241);
		SystemWarnings = new Dictionary<string, DateTime>();
		HoldingRestore = false;
		EffectTime = DateTime.Now;
		EffectEndTime = DateTime.Now;
		AttackedTargetsCount = 48;
		AttackedTargets = new Queue<(ulong, DateTime)>(AttackedTargetsCount);
		Macros = new Queue<MacroItem>();
		HealHP = new Dictionary<ulong, uint>();
		ApplyStatus = new Dictionary<ulong, uint>();
		AutoStatus = AutoStatus.None;
		CommandStatus = AutoStatus.None;
		NextActs = new List<NextAct>();
		BluSlots = new uint[24];
		DutyActions = new uint[5];
		_specialStateStartTime = DateTime.MinValue;
		SpecialDurationOverride = null;
		_specialType = SpecialCommandType.EndSpecial;
		State = false;
		IsManual = false;
		IsAutoDuty = false;
		IsHenched = false;
		IsPvPStateEnabled = false;
		IsTargetOnly = false;
		InCombat = false;
		DrawingActions = false;
		_notInCombatDelay = new RandomDelay(() => Service.Config.NotInCombatDelay);
		_startRaidTime = DateTime.MinValue;
		_cachedJobRange = -1f;
		_cachedTargetCount = 0;
		_lastTargetFrame = -1;
		_avgTTK = 0f;
		_avgTTKCacheTick = long.MinValue;
		_allianceTerritoryIds = new ushort[18]
		{
			151, 174, 372, 508, 556, 627, 734, 776, 826, 882,
			917, 966, 1054, 1118, 1178, 1248, 1304, 1368
		};
		PhoenixDownItem = new BaseItem(4570u);
		_refinedHpCache = new Dictionary<ulong, float>();
		_refinedHpCacheTick = long.MinValue;
		_lastHp = new Dictionary<ulong, uint>();
		_hpBuffer = new float[8];
		_partyHpStatsCacheTick = long.MinValue;
		_actions = new Queue<ActionRec>(48);
		_damages = new Queue<DamageRec>(48);
		_timeLastActionUsed = DateTime.Now;
		LastAction = ActionID.None;
		LastGCD = ActionID.None;
		LastAbility = ActionID.None;
		KnockbackFinished = DateTime.MinValue;
		KnockbackStart = DateTime.MinValue;
		TankbusterPaths = new <>z__ReadOnlyArray<string>(new string[12]
		{
			"vfx/lockon/eff/tank_lockon", "vfx/lockon/eff/tank_laser", "vfx/lockon/eff/sharelaser2tank5sec_c0k1", "vfx/lockon/eff/sharelaser2tank8sec_c0p", "vfx/lockon/eff/x6fe_fan100_50_0t1", "vfx/lockon/eff/m0676trg_tw_d0t1p", "vfx/lockon/eff/m0676trg_tw_s6_d0t1p", "vfx/lockon/eff/z6r2b3_8sec_lockon_c0a1", "vfx/lockon/eff/m0742trg_b1t1", "vfx/lockon/eff/x6r9_tank_lockonae",
			"vfx/lockon/eff/z6r2b3_8sec_lockon_c0a1", "vfx/lockon/eff/m0926trg_t0a1"
		}).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
		MultiHitSharedPaths = new <>z__ReadOnlyArray<string>(new string[7] { "vfx/lockon/eff/com_share4a1", "vfx/lockon/eff/com_share5a1", "vfx/lockon/eff/com_share6m7s_1v", "vfx/lockon/eff/com_share8s_0v", "vfx/lockon/eff/share_laser_5s_c0w", "vfx/lockon/eff/share_laser_8s_c0g", "vfx/lockon/eff/m0922trg_t2w" }).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
		SharedDamagePaths = new <>z__ReadOnlyArray<string>(new string[17]
		{
			"vfx/lockon/eff/coshare", "vfx/lockon/eff/share_laser", "vfx/lockon/eff/com_share", "vfx/lockon/eff/share_10s_6m_0w", "vfx/lockon/eff/share_12s_6m_t1", "vfx/lockon/eff/share_14s_6m_t1", "vfx/lockon/eff/com_trg01_0c", "vfx/lockon/eff/com_trg02_0c", "vfx/lockon/eff/com_trg01_0c", "vfx/lockon/eff/x6r9_loc01_t0a1",
			"vfx/lockon/eff/x6r9_loc02_t0a1", "vfx/lockon/eff/m0982trg_g0c", "vfx/lockon/eff/m0906_share4_7s0k2", "vfx/lockon/eff/x6fd_share_4m_5s_c0v", "vfx/lockon/eff/bahamut_kakyu_target_t01i", "vfx/monster/gimmick2/eff/z3o7_b1_g06c0t", "vfx/monster/gimmick4/eff/z5r1_b4_g09c0c"
		}).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
		SpreadDamagePaths = new <>z__ReadOnlyArray<string>(new string[4] { "vfx/lockon/eff/x6r9_loc01_t0a1", "vfx/lockon/eff/x6r9_loc02_t0a1", "vfx/lockon/eff/x6fd_loc04m_5s1v", "vfx/lockon/eff/m0922tar_a0w" }).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
		PathCmp = StringComparison.OrdinalIgnoreCase;
		_bmrEnabledCacheTick = long.MinValue;
		_autoPvpSeriesGrindCacheTick = long.MinValue;
		BMRNextRaidwideIn = float.MaxValue;
		BMRNextTankbusterIn = float.MaxValue;
		BMRNextKnockbackIn = float.MaxValue;
		BMRNextDowntimeIn = float.MaxValue;
		BMRNextDowntimeEndIn = float.MaxValue;
		BMRNextVulnerableIn = float.MaxValue;
		BMRNextVulnerableEndIn = float.MaxValue;
		BMRNextDamageIn = float.MaxValue;
		BMRNextDamageType = PredictedDamageType.None;
		BMRSpecialModeIn = float.MaxValue;
		BMRSpecialModeType = SpecialMode.Normal;
		BMRDebugTimelineRaidwide = float.MaxValue;
		BMRDebugTimelineTankbuster = float.MaxValue;
		BMRDebugHintsRaidwide = float.MaxValue;
		BMRDebugHintsTankbuster = float.MaxValue;
		BMRDebugGenericDamageIn = float.MaxValue;
		BMRPlannedActions = new List<BMRPlannedAction>();
	}
}
