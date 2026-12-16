using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Hooking;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using ECommons.Logging;
using ECommons.MathHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Network;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using Lumina.Excel.Sheets;
using WrathCombo.AutoRotation;
using WrathCombo.Combos;
using WrathCombo.Combos.PvE;
using WrathCombo.Core;
using WrathCombo.CustomComboNS;
using WrathCombo.CustomComboNS.Functions;
using WrathCombo.Extensions;
using WrathCombo.Native;
using WrathCombo.Services;

namespace WrathCombo.Data;

public static class ActionWatching
{
	public delegate void LastActionChangeDelegate();

	public delegate void ActionSendDelegate();

	private delegate void SendActionDelegate(ulong targetObjectId, ActionType actionType, uint actionId, ushort sequence, long a5, long a6, long a7, long a8, long a9);

	public enum ActionAttackType : uint
	{
		Unknown = 0u,
		Spell = 2u,
		Weaponskill = 3u,
		Ability = 4u
	}

	public record struct PendingHPChange(ulong gameObjectId, int value, bool positiveChange, uint globalSequence = 0u);

	[CompilerGenerated]
	private static class <>O
	{
		public static ConditionChangeDelegate <0>__ResetActions;

		public static CustomComboFunctions.OnCastInterruptedDelegate <1>__CancelPendingLastActionUpdate;

		public static CustomComboFunctions.OnGCDRollDelegate <2>__UpdateWeaves;
	}

	internal static readonly FrozenDictionary<uint, BNpcBase> BNPCSheet;

	internal static readonly FrozenDictionary<uint, Action> ActionSheet;

	internal static readonly FrozenDictionary<uint, Trait> TraitSheet;

	internal static readonly Dictionary<uint, long> ActionTimestamps;

	internal static readonly Dictionary<uint, long> LastSuccessfulUseTime;

	internal static readonly Dictionary<(uint, ulong), long> UsedOnDict;

	internal static readonly List<uint> WeaveActions;

	internal static readonly List<(uint ActionID, ActionType ActionType)> CombatActions;

	internal static readonly HashSet<uint> BossesBaseIds;

	internal static readonly List<PendingHPChange> PendingHPChanges;

	private static readonly Hook<Receive>? ReceiveActionEffectHook;

	private static readonly Hook<UseAction>? UseActionHook;

	private static readonly Hook<UseActionLocation>? UseActionLocHook;

	private static readonly Hook<SendActionDelegate>? SendActionHook;

	public static readonly Hook<IsActionOffCooldown> CanQueueAction;

	public static readonly Hook<HandleActorControlPacket> ActorControlPacketHook;

	public static readonly Hook<OnReceivePacket> OnRecievePacketHook;

	private static Task UpdateActionTask;

	private static CancellationTokenSource source;

	private static CancellationToken token;

	public static bool UpdatingActions;

	private static bool _tainted;

	private static bool _gcdRolling;

	private static uint _lastAction;

	[CompilerGenerated]
	private static int <LastActionUseCount>k__BackingField;

	[CompilerGenerated]
	private static int <LastActionType>k__BackingField;

	[CompilerGenerated]
	private static uint <LastWeaponskill>k__BackingField;

	[CompilerGenerated]
	private static uint <LastAbility>k__BackingField;

	[CompilerGenerated]
	private static uint <LastSpell>k__BackingField;

	[CompilerGenerated]
	private static DateTime <TimeLastActionUsed>k__BackingField;

	public static int NumberOfGcdsUsed => Enumerable.Count(CombatActions, ((uint ActionID, ActionType ActionType) x) =>
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Invalid comparison between Unknown and I4
		bool flag = (int)x.ActionType == 1;
		if (flag)
		{
			ActionAttackType actionAttackType = x.ActionID.ActionAttackType();
			bool flag2 = actionAttackType - 2 <= (ActionAttackType)1u;
			flag = flag2;
		}
		return flag;
	});

	public static uint LastAction
	{
		get
		{
			return _lastAction;
		}
		set
		{
			if (_lastAction != value)
			{
				OnLastActionChange?.Invoke();
				_lastAction = value;
			}
		}
	}

	public static int LastActionUseCount
	{
		[CompilerGenerated]
		get
		{
			return <LastActionUseCount>k__BackingField;
		}
		[CompilerGenerated]
		set
		{
			<LastActionUseCount>k__BackingField = value;
		}
	}

	public static int LastActionType
	{
		[CompilerGenerated]
		get
		{
			return <LastActionType>k__BackingField;
		}
		[CompilerGenerated]
		set
		{
			<LastActionType>k__BackingField = value;
		}
	}

	public static uint LastWeaponskill
	{
		[CompilerGenerated]
		get
		{
			return <LastWeaponskill>k__BackingField;
		}
		[CompilerGenerated]
		set
		{
			<LastWeaponskill>k__BackingField = value;
		}
	}

	public static uint LastAbility
	{
		[CompilerGenerated]
		get
		{
			return <LastAbility>k__BackingField;
		}
		[CompilerGenerated]
		set
		{
			<LastAbility>k__BackingField = value;
		}
	}

	public static uint LastSpell
	{
		[CompilerGenerated]
		get
		{
			return <LastSpell>k__BackingField;
		}
		[CompilerGenerated]
		set
		{
			<LastSpell>k__BackingField = value;
		}
	}

	public static TimeSpan TimeSinceLastAction => DateTime.Now - TimeLastActionUsed;

	public static DateTime TimeLastActionUsed
	{
		[CompilerGenerated]
		get
		{
			return <TimeLastActionUsed>k__BackingField;
		}
		[CompilerGenerated]
		set
		{
			<TimeLastActionUsed>k__BackingField = value;
		}
	}

	public static event LastActionChangeDelegate? OnLastActionChange;

	public static event ActionSendDelegate? OnActionSend;

	unsafe static ActionWatching()
	{
		//IL_0199: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a4: Expected Obj, but got Unknown
		//IL_01ee: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f9: Expected Obj, but got Unknown
		//IL_021b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0226: Expected Obj, but got Unknown
		//IL_0248: Unknown result type (might be due to invalid IL or missing references)
		//IL_0253: Expected Obj, but got Unknown
		//IL_0275: Unknown result type (might be due to invalid IL or missing references)
		//IL_0280: Expected Obj, but got Unknown
		//IL_02a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ad: Expected Obj, but got Unknown
		BNPCSheet = ((IEnumerable<BNpcBase>)Svc.Data.GetExcelSheet<BNpcBase>((Nullable)null, (string)null)).ToFrozenDictionary((BNpcBase i) => i.RowId);
		ActionSheet = ((IEnumerable<Action>)Svc.Data.GetExcelSheet<Action>((Nullable)null, (string)null)).ToFrozenDictionary((Action i) => i.RowId);
		TraitSheet = ((IEnumerable<Trait>)Svc.Data.GetExcelSheet<Trait>((Nullable)null, (string)null)).ToFrozenDictionary((Trait i) => i.RowId);
		ActionTimestamps = new Dictionary<uint, long>();
		LastSuccessfulUseTime = new Dictionary<uint, long>();
		UsedOnDict = new Dictionary<(uint, ulong), long>();
		WeaveActions = new List<uint>();
		CombatActions = new List<(uint, ActionType)>();
		HashSet<uint> hashSet = new HashSet<uint>();
		foreach (uint item in from charaSheet in ((IEnumerable<BNpcBase>)Svc.Data.GetExcelSheet<BNpcBase>((Nullable)null, (string)null)).Where((BNpcBase charaSheet) =>
			{
				byte rank = charaSheet.Rank;
				return (rank == 2 || rank == 6) ? true : false;
			})
			select charaSheet.RowId)
		{
			hashSet.Add(item);
		}
		BossesBaseIds = hashSet;
		PendingHPChanges = new List<PendingHPChange>();
		UpdateActionTask = null;
		source = new CancellationTokenSource();
		_lastAction = 0u;
		<LastActionUseCount>k__BackingField = 0;
		<LastActionType>k__BackingField = 0;
		<LastWeaponskill>k__BackingField = 0u;
		<LastAbility>k__BackingField = 0u;
		<LastSpell>k__BackingField = 0u;
		<TimeLastActionUsed>k__BackingField = DateTime.Now;
		if (ReceiveActionEffectHook == null)
		{
			ReceiveActionEffectHook = Svc.Hook.HookFromAddress<Receive>(Addresses.Receive.Value, (Receive)ReceiveActionEffectDetour, (HookBackend)0);
		}
		if (SendActionHook == null)
		{
			SendActionHook = Svc.Hook.HookFromSignature<SendActionDelegate>("48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 ?? ?? ?? ?? 48 8B E9 41 0F B7 D9", (SendActionDelegate)SendActionDetour, (HookBackend)0);
		}
		if (UseActionHook == null)
		{
			UseActionHook = Svc.Hook.HookFromAddress<UseAction>(Addresses.UseAction.Value, (UseAction)UseActionDetour, (HookBackend)0);
		}
		if (UseActionLocHook == null)
		{
			UseActionLocHook = Svc.Hook.HookFromAddress<UseActionLocation>(Addresses.UseActionLocation.Value, (UseActionLocation)UseActionLocationDetour, (HookBackend)0);
		}
		if (CanQueueAction == null)
		{
			CanQueueAction = Svc.Hook.HookFromAddress<IsActionOffCooldown>(Addresses.IsActionOffCooldown.Value, (IsActionOffCooldown)CanQueueActionDetour, (HookBackend)0);
		}
		if (ActorControlPacketHook == null)
		{
			ActorControlPacketHook = Svc.Hook.HookFromAddress<HandleActorControlPacket>(Addresses.HandleActorControlPacket.Value, (HandleActorControlPacket)ActorControlDetour, (HookBackend)0);
		}
		if (OnRecievePacketHook == null)
		{
			OnRecievePacketHook = Svc.Hook.HookFromAddress<OnReceivePacket>((nint)((PacketDispatcherVirtualTable)PacketDispatcher.StaticVirtualTablePointer).OnReceivePacket, (OnReceivePacket)OnReceivePacketDetour, (HookBackend)0);
		}
		CustomComboFunctions.OnCastInterrupted += CancelPendingLastActionUpdate;
		CustomComboFunctions.OnGCDRoll += UpdateWeaves;
	}

	private static void UpdateWeaves(bool rolling)
	{
		if (!rolling)
		{
			WeaveActions.Clear();
		}
		_gcdRolling = rolling;
	}

	private unsafe static void OnReceivePacketDetour(PacketDispatcher* thisPtr, uint targetId, nint packet)
	{
		OnRecievePacketHook.Original.Invoke(thisPtr, targetId, packet);
		ushort opCode = *(ushort*)(packet + 2);
		IGameObject val = GameObjectExtensions.GetObject(targetId);
		OpCodeConfig codes = Service.Configuration.OpCodes;
		if (codes == null || !(codes.GameVersion == ((Framework)Framework.Instance()).GameVersionString))
		{
			return;
		}
		string text = "";
		try
		{
			text = Service.Configuration.OpCodesBackup.First((FFXIVOPCodes x) => x.Version == codes.RetailVersion).Lists.ServerZoneIpcType.First((ServerZoneIpcType x) => x.Opcode == opCode).Name;
		}
		catch
		{
		}
		if (!string.IsNullOrEmpty(text))
		{
			Svc.Log.Verbose($"[OpCodeVerboseAf] Found {text} on {((val != null) ? val.Name : null)}", Array.Empty<object>());
		}
		if (text == "UpdateHpMpTp")
		{
			uint num = *(uint*)(packet + 16);
			ushort value = *(ushort*)(packet + 20);
			Svc.Log.Verbose($"[OpCode] Natty Regen on {((val != null) ? val.Name : null)} with new health {num} and MP {value}", Array.Empty<object>());
			SimpleTargetState.UpdateNaturalRegenTick(targetId, num);
		}
		if ((text == "EffectResult" || text == "EffectResultBasic") ? true : false)
		{
			uint newHealth = *(uint*)(packet + 28);
			uint globalSequence = *(uint*)(packet + 20);
			_ = *(uint*)(packet + 16);
			Svc.Log.Verbose($"[OpCode] Effect Resolved on {((val != null) ? val.Name : null)} with GS {globalSequence}.", Array.Empty<object>());
			PendingHPChanges.RemoveAll((PendingHPChange x) => x.globalSequence == globalSequence);
			SimpleTargetState.UpdateNaturalRegenTick(targetId, newHealth);
		}
		if (!(text == "Effect"))
		{
			return;
		}
		uint globalSequence2 = *(uint*)(packet + 28);
		Svc.Framework.RunOnTick<int>((Func<int>)(() => PendingHPChanges.RemoveAll((PendingHPChange x) => x.globalSequence == globalSequence2)), TimeSpan.FromSeconds(1.5), 0, default(CancellationToken));
	}

	private static void ActorControlDetour(uint entityId, uint category, uint arg1, uint arg2, uint arg3, uint arg4, uint arg5, uint arg6, uint arg7, uint arg8, GameObjectId targetId, bool isRecorded)
	{
		//IL_00ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_0138: Unknown result type (might be due to invalid IL or missing references)
		//IL_014e: Unknown result type (might be due to invalid IL or missing references)
		Svc.Log.Verbose($"[ActorControl] {entityId} {category} {arg1} {arg2} {arg3} {arg4} {arg5} {arg6} {arg7} {arg8} {targetId.Id} {isRecorded}", Array.Empty<object>());
		ActorControlPacketHook.Original.Invoke(entityId, category, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, targetId, isRecorded);
		if (category == 20 && OccultCrescent.StatusIsElementalWeakness(arg1))
		{
			OccultCrescent.CacheWeakness(targetId.Id.GetObject(), arg1);
		}
		if (category == 1541)
		{
			SimpleTargetState.UpdatePeriodicHealthChange(entityId, arg2, damage: true);
		}
		if (category == 1540)
		{
			SimpleTargetState.UpdatePeriodicHealthChange(entityId, arg2, damage: false);
		}
		if (category == 4 && arg1 == 0)
		{
			SimpleTargetState.RemoveDueToDroppedCombat(entityId);
		}
	}

	private unsafe static bool UseActionLocationDetour(ActionManager* thisPtr, ActionType actionType, uint actionId, ulong targetId, Vector3* location, uint extraParam, byte a7)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		return UseActionLocHook.Original.Invoke(thisPtr, actionType, actionId, targetId, location, extraParam, a7);
	}

	public static void Enable()
	{
		//IL_0085: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0090: Expected Obj, but got Unknown
		ReceiveActionEffectHook?.Enable();
		SendActionHook?.Enable();
		UseActionHook?.Enable();
		UseActionLocHook?.Enable();
		CanQueueAction?.Enable();
		ActorControlPacketHook?.Enable();
		OnRecievePacketHook?.Enable();
		ICondition condition = Svc.Condition;
		ConditionChangeDelegate val = <>O.<0>__ResetActions;
		if (val == null)
		{
			ConditionChangeDelegate val2 = ResetActions;
			<>O.<0>__ResetActions = val2;
			val = val2;
		}
		condition.ConditionChange += val;
	}

	public static void Dispose()
	{
		Disable();
		ReceiveActionEffectHook?.Dispose();
		SendActionHook?.Dispose();
		UseActionHook?.Dispose();
		UseActionLocHook?.Dispose();
		CanQueueAction?.Dispose();
		ActorControlPacketHook?.Dispose();
		OnRecievePacketHook?.Dispose();
		CustomComboFunctions.OnCastInterrupted -= CancelPendingLastActionUpdate;
		CustomComboFunctions.OnGCDRoll -= UpdateWeaves;
	}

	private unsafe static void ReceiveActionEffectDetour(uint casterEntityId, Character* casterPtr, Vector3* targetPos, Header* header, TargetEffects* effects, GameObjectId* targetEntityIds)
	{
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_0532: Unknown result type (might be due to invalid IL or missing references)
		//IL_0534: Invalid comparison between Unknown and I4
		//IL_054e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0550: Invalid comparison between Unknown and I4
		//IL_0553: Unknown result type (might be due to invalid IL or missing references)
		ReceiveActionEffectHook.Original.Invoke(casterEntityId, casterPtr, targetPos, header, effects, targetEntityIds);
		try
		{
			DateTime now = DateTime.Now;
			uint actionId = ((Header)header).ActionId;
			ActionType val = (ActionType)((Header)header).ActionType;
			long tickCount = Environment.TickCount64;
			_ = ((IGameObject)CustomComboFunctions.LocalPlayer).GameObjectId;
			Dictionary<ulong, WrathPartyMember> dictionary = CustomComboFunctions.GetPartyMembers().ToDictionary((WrathPartyMember x) => x.GameObjectId);
			int numTargets = ((Header)header).NumTargets;
			List<(ulong, ActionEffects)> list = new List<(ulong, ActionEffects)>(numTargets);
			for (int num = 0; num < numTargets; num++)
			{
				list.Add((GameObjectId.op_Implicit(targetEntityIds[num]), ((ActionEffects*)effects)[num]));
			}
			ICDTracker iCDTracker = default;
			foreach (var (num2, actionEffects) in list)
			{
				foreach (ActionEffect item2 in actionEffects)
				{
					ActionEffectType type = item2.Type;
					ushort effValue = item2.Value;
					ulong effObjectId = (item2.AtSource ? casterEntityId : num2);
					IGameObject? val2 = ((IEnumerable<IGameObject>)Svc.Objects).FirstOrDefault((IGameObject x) => x.GameObjectId == effObjectId);
					uint? dataId = ((val2 != null) ? new uint?(val2.BaseId) : ((uint?)null));
					if (type - 3 <= ActionEffectType.Miss)
					{
						if (dictionary.TryGetValue(num2, out var member))
						{
							member.CurrentHP = (uint)((type == ActionEffectType.Damage) ? Math.Min(((ICharacter)member.BattleChara).MaxHp, member.CurrentHP - item2.DamageHealValue) : Math.Min(((ICharacter)member.BattleChara).MaxHp, member.CurrentHP + item2.DamageHealValue));
							member.HPUpdatePending = true;
							Svc.Framework.RunOnTick<bool>((Func<bool>)(() => member.HPUpdatePending = false), TimeSpan.FromSeconds(1.5), 0, default(CancellationToken));
						}
						OpCodeConfig opCodes = Service.Configuration.OpCodes;
						if (opCodes != null && opCodes.GameVersion == ((Framework)Framework.Instance()).GameVersionString)
						{
							PendingHPChanges.Add(new PendingHPChange(effObjectId, item2.DamageHealValue, type == ActionEffectType.Heal, ((Header)header).GlobalSequence));
						}
					}
					if (type - 10 <= ActionEffectType.Miss)
					{
						if (dictionary.TryGetValue(effObjectId, out var member2))
						{
							member2.CurrentMP = ((type == ActionEffectType.MpLoss) ? Math.Min(((ICharacter)member2.BattleChara).MaxMp, member2.CurrentMP - effValue) : Math.Min(((ICharacter)member2.BattleChara).MaxMp, member2.CurrentMP + effValue));
							member2.MPUpdatePending = true;
							Svc.Framework.RunOnTick<bool>((Func<bool>)(() => member2.MPUpdatePending = false), TimeSpan.FromSeconds(1.5), 0, default(CancellationToken));
						}
					}
					if (type == ActionEffectType.ApplyStatusEffectSource && dictionary.TryGetValue(effObjectId, out var value))
					{
						value.BuffsGainedAt[effValue] = tickCount;
					}
					if (type == ActionEffectType.ApplyStatusEffectTarget)
					{
						if (GenericHelpers.TryGetFirst<ICDTracker>((IEnumerable<ICDTracker>)ICDTracker.Trackers, (Func<ICDTracker, bool>)((ICDTracker x) => x.StatusID == effValue && x.GameObjectId == effObjectId), ref iCDTracker))
						{
							if (dataId.HasValue)
							{
								dataId.GetValueOrDefault();
								if (Service.Configuration.StatusBlacklist.Any(((ushort Status, uint BaseId) x) => x.Status == effValue && x.BaseId == dataId))
								{
									(ushort, uint) item = Service.Configuration.StatusBlacklist.First(((ushort Status, uint BaseId) x) => x.Status == effValue && x.BaseId == dataId);
									Service.Configuration.StatusBlacklist.Remove(item);
									Service.Configuration.Save();
								}
							}
							iCDTracker.ICDClearedTime = now + TimeSpan.FromSeconds(60L);
							iCDTracker.TimesApplied++;
						}
						else
						{
							ICDTracker.Trackers.Add(new ICDTracker(effValue, effObjectId, TimeSpan.FromSeconds(60L)));
						}
					}
					if (type == ActionEffectType.FullResistStatus && !ICDTracker.Trackers.Any((ICDTracker x) => x.StatusID == effValue && x.GameObjectId == effObjectId) && dataId.HasValue)
					{
						uint valueOrDefault = dataId.GetValueOrDefault();
						Service.Configuration.StatusBlacklist.Add((effValue, valueOrDefault));
						Service.Configuration.Save();
					}
				}
			}
			if (casterEntityId == ((IGameObject)Player.Object).EntityId && (((int)val == 1 && ActionSheet.TryGetValue(actionId, out var value2) && value2.TargetArea) || (int)val == 2))
			{
				UpdateLastUsedAction(actionId, val, 0uL, 0);
			}
		}
		catch (Exception ex)
		{
			Svc.Log.Error(ex, "ReceiveActionEffectDetour", Array.Empty<object>());
		}
	}

	private static void UpdateLastUsedAction(uint actionId, ActionType actionType, ulong targetObjectId, int castTime)
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Invalid comparison between Unknown and I4
		//IL_0079: Unknown result type (might be due to invalid IL or missing references)
		//IL_0095: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Invalid comparison between Unknown and I4
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_00be: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		if ((int)actionType == 1)
		{
			LastAction = actionId;
		}
		TimeLastActionUsed = DateTime.Now;
		long tickCount = Environment.TickCount64;
		(uint, ActionType) tuple = CombatActions.LastOrDefault();
		if (CombatActions.Count == 0 || actionId != tuple.Item1 || actionType != tuple.Item2)
		{
			LastActionUseCount = 1;
		}
		else
		{
			LastActionUseCount++;
		}
		CombatActions.Add((actionId, actionType));
		LastSuccessfulUseTime[actionId] = tickCount;
		if ((int)actionType == 1 && ActionSheet.TryGetValue(actionId, out var value))
		{
			ActionCategory value2 = value.ActionCategory.Value;
			switch (value2.RowId)
			{
			case 2u:
				LastSpell = actionId;
				break;
			case 3u:
				LastWeaponskill = actionId;
				break;
			case 4u:
				LastAbility = actionId;
				break;
			}
			if (_gcdRolling)
			{
				WeaveActions.Add(actionId);
			}
			ActionTimestamps[actionId] = tickCount;
			UsedOnDict[(actionId, targetObjectId)] = tickCount;
			if (value.Unknown4 != 1 && castTime > 0)
			{
				AutoRotationController.HealThrottle = Environment.TickCount64 + 1000;
			}
		}
		if (castTime == 0)
		{
			WrathOpener.CurrentOpener?.ProgressOpener(actionId);
		}
		if (Service.Configuration.EnabledOutputLog)
		{
			OutputLog();
		}
		if (AutoRotationController.AutorotRaidwiding && AutoRotationController.RaidwideActions.Any(((uint Action, bool MultiHitOnly) x) => x.Action == actionId))
		{
			AutoRotationController.BlacklistedRaidwides.Add(actionId);
			if (actionId != 24290)
			{
				AutoRotationController.AutorotRaidwides++;
			}
		}
		UpdatingActions = false;
	}

	private unsafe static void SendActionDetour(ulong targetObjectId, ActionType actionType, uint actionId, ushort sequence, long a5, long a6, long a7, long a8, long a9)
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0059: Invalid comparison between Unknown and I4
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_0079: Invalid comparison between Unknown and I4
		//IL_014c: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ab: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if (((ICallGateProvider)WrathCombo.P.IPC.OnActionUsedProvider).SubscriptionCount > 0)
			{
				WrathCombo.P.IPC.OnActionUsedProvider.SendMessage(actionType, actionId);
			}
			if ((int)actionType == 2)
			{
				WrathOpener.CurrentOpener?.ProgressOpener(actionId, item: true);
			}
			if ((int)actionType == 1)
			{
				OnActionSend?.Invoke();
				if (!CustomComboFunctions.InCombat())
				{
					CombatActions.Clear();
					WeaveActions.Clear();
				}
				int castTime = ActionManager.GetAdjustedCastTime(actionType, actionId, true, (CastTimeProc*)null);
				token = source.Token;
				UpdatingActions = true;
				UpdateActionTask = Svc.Framework.RunOnTick((Action)(() =>
				{
					//IL_0007: Unknown result type (might be due to invalid IL or missing references)
					UpdateLastUsedAction(actionId, actionType, targetObjectId, Math.Max(castTime - 480, 0));
				}), TimeSpan.FromMilliseconds(Math.Max(castTime - 480, 0)), 0, token);
				if (castTime > 0)
				{
					TimeLastActionUsed = DateTime.Now;
					WrathOpener.CurrentOpener?.ProgressOpener(actionId);
				}
			}
			SendActionHook.Original(targetObjectId, actionType, actionId, sequence, a5, a6, a7, a8, a9);
			CustomComboFunctions.OverrideTarget = null;
			AutoRotationController.AutorotHealTarget = null;
			Service.ActionReplacer.EnableActionReplacingIfRequired();
		}
		catch (Exception ex)
		{
			Service.ActionReplacer.EnableActionReplacingIfRequired();
			Svc.Log.Error(ex, "SendActionDetour", Array.Empty<object>());
			SendActionHook.Original(targetObjectId, actionType, actionId, sequence, a5, a6, a7, a8, a9);
		}
	}

	public unsafe static bool CanQueueCS(uint actionId)
	{
		return CanQueueActionDetour(ActionManager.Instance(), (ActionType)1, actionId);
	}

	private unsafe static bool CanQueueActionDetour(ActionManager* actionManager, ActionType actionType, uint actionID)
	{
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		float num = (Service.Configuration.QueueAdjust ? Service.Configuration.QueueAdjustThreshold : 0.5f);
		float? num2 = GetRemainingActionRecast(actionManager, actionType, actionID);
		if (num2.HasValue)
		{
			float valueOrDefault = num2.GetValueOrDefault();
			return valueOrDefault <= num;
		}
		return false;
		unsafe static float? GetRemainingActionRecast(ActionManager* ptr, ActionType val, uint num3)
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			//IL_0009: Expected I4, but got Unknown
			//IL_0021: Unknown result type (might be due to invalid IL or missing references)
			//IL_005f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0061: Invalid comparison between Unknown and I4
			//IL_0067: Unknown result type (might be due to invalid IL or missing references)
			RecastDetail* recastGroupDetail = ((ActionManager)ptr).GetRecastGroupDetail(((ActionManager)ptr).GetRecastGroup((int)val, num3));
			if (recastGroupDetail == null)
			{
				return null;
			}
			RecastDetail* recastGroupDetail2 = ((ActionManager)ptr).GetRecastGroupDetail(((ActionManager)ptr).GetAdditionalRecastGroup(val, num3));
			float num4 = ((recastGroupDetail2 != null && ((RecastDetail)recastGroupDetail2).IsActive) ? (((RecastDetail)recastGroupDetail2).Total - ((RecastDetail)recastGroupDetail2).Elapsed) : 0f);
			if (!((RecastDetail)recastGroupDetail).IsActive)
			{
				return num4;
			}
			int num5 = (((int)val != 1) ? 1 : ActionManager.GetMaxCharges(num3, Number.op_Implicit(Player.MaxLevel)));
			float num6 = ((RecastDetail)recastGroupDetail).Total / (float)num5 - ((RecastDetail)recastGroupDetail).Elapsed;
			return (num6 > num4) ? num6 : num4;
		}
	}

	public static void OutputLog()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Invalid comparison between Unknown and I4
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Invalid comparison between Unknown and I4
		(uint, ActionType) tuple = CombatActions.LastOrDefault();
		ActionType item = tuple.Item2;
		string text;
		if ((int)item == 1)
		{
			text = tuple.Item1.ActionName();
		}
		else
		{
			text = (((int)item != 2) ? "Unknown" : tuple.Item1.ItemName());
		}
		string value = text;
		DuoLog.Information($"You just used: [{value}] x {LastActionUseCount}");
	}

	private static void CancelPendingLastActionUpdate(uint interruptedAction)
	{
		source.Cancel();
		source = new CancellationTokenSource();
		UpdatingActions = false;
	}

	private unsafe static bool UseActionDetour(ActionManager* actionManager, ActionType actionType, uint actionId, ulong targetId, uint extraParam, UseActionMode mode, uint comboRouteId, bool* outOptAreaTargeted)
	{
		//IL_0794: Unknown result type (might be due to invalid IL or missing references)
		//IL_079e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Invalid comparison between Unknown and I4
		//IL_0749: Unknown result type (might be due to invalid IL or missing references)
		//IL_0753: Unknown result type (might be due to invalid IL or missing references)
		//IL_0184: Unknown result type (might be due to invalid IL or missing references)
		//IL_0187: Invalid comparison between Unknown and I4
		//IL_01dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_033a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0344: Unknown result type (might be due to invalid IL or missing references)
		//IL_03e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0460: Unknown result type (might be due to invalid IL or missing references)
		//IL_0463: Invalid comparison between Unknown and I4
		//IL_053a: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ea: Unknown result type (might be due to invalid IL or missing references)
		//IL_0592: Unknown result type (might be due to invalid IL or missing references)
		//IL_06ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_0709: Unknown result type (might be due to invalid IL or missing references)
		//IL_06d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_06e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_072b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0730: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			if ((int)actionType == 1)
			{
				CustomAction customAction = default;
				if (GenericHelpers.TryGetFirst<CustomAction>(WrathCombo.P.CustomActions.Manager.Actions, (Func<CustomAction, bool>)((CustomAction x) => x.Id == ((ActionManager)actionManager).GetAdjustedActionId(actionId)), ref customAction) && customAction.OnClick != null)
				{
					customAction.OnClick();
					return false;
				}
				uint adjustedActionId = ((ActionManager)actionManager).GetAdjustedActionId(actionId);
				uint adjustedActionId2 = ((ActionManager)actionManager).GetAdjustedActionId(((ActionManager)actionManager).QueuedActionId);
				if (CustomComboFunctions.IsEnabled(Preset.NIN_Anti_Rabbit))
				{
					if (NIN.MudraSigns.Contains(adjustedActionId) && NIN.InMudra && NIN.MudraToBase(LastAction) == NIN.MudraToBase(adjustedActionId))
					{
						return false;
					}
					bool flag = (adjustedActionId2 != 0 && adjustedActionId2 != 2260 && !NIN.MudraSigns.Contains(adjustedActionId2) && !NIN.NormalJutsus.Contains(adjustedActionId2) && !NIN.TCJJutsus.Contains(adjustedActionId2)) || adjustedActionId2 == LastAction;
					bool flag2 = !NIN.MudraUsed(adjustedActionId) && (NIN.MudraSigns.Contains(adjustedActionId) || NIN.NormalJutsus.Contains(adjustedActionId) || NIN.TCJJutsus.Contains(adjustedActionId));
					if (NIN.InMudra && (flag || !flag2))
					{
						((ActionManager)actionManager).QueuedActionId = 0u;
						return false;
					}
				}
				if (adjustedActionId >= 1000000)
				{
					if (adjustedActionId != 1000004)
					{
						Svc.Toasts.ShowError("This is a custom action, it does nothing on its own.");
					}
					return false;
				}
				bool flag3 = ((int)mode == 1 || AutoRotationController.AutorotRaidwiding) && actionId < 1000000 && adjustedActionId < 1000000;
				Svc.Log.Debug($"[EnabledDisable] Disabled for queue: {flag3} {mode} {actionId.ActionName()} {adjustedActionId.ActionName()}", Array.Empty<object>());
				if (flag3)
				{
					Service.ActionReplacer.DisableActionReplacingIfRequired();
				}
				uint actionId2 = actionId;
				ulong num = targetId;
				ulong targetObjectId = targetId;
				bool flag4 = CheckForChangedTarget(actionId2, ref targetObjectId, out var _);
				if (flag4)
				{
					IGameObject val = targetObjectId.GetObject();
					targetId = ((val != null && val.IsTargetable && (!ObjectFunctions.IsHostile(val) || !val.IsDead)) ? targetObjectId : num);
				}
				if (!((IEnumerable<IGameObject>)Svc.Objects).Any((IGameObject x) => x.GameObjectId == ((GameObjectId)(&((ActionManager)actionManager).QueuedTargetId)).Id))
				{
					Unsafe.Write(&((ActionManager)actionManager).QueuedTargetId, GameObjectId.op_Implicit(0uL));
				}
				if (((GameObjectId)(&((ActionManager)actionManager).QueuedTargetId)).Id != 0L)
				{
					targetId = ((GameObjectId)(&((ActionManager)actionManager).QueuedTargetId)).Id;
				}
				bool flag5 = adjustedActionId < 1000000 && ActionSheet.TryGetValue(adjustedActionId, out var value) && value.TargetArea;
				if (flag5 & flag3)
				{
					Service.ActionReplacer.EnableActionReplacingIfRequired();
				}
				IGameObject val2 = targetId.GetObject();
				if (val2 == null && targetId != 3758096384u)
				{
					Service.ActionReplacer.EnableActionReplacingIfRequired();
					return UseActionHook.Original.Invoke(actionManager, actionType, actionId, targetId, extraParam, mode, comboRouteId, outOptAreaTargeted);
				}
				if (flag4 && !flag5 && !ActionManager.CanUseActionOnTarget(adjustedActionId, ObjectFunctions.Struct(val2)))
				{
					targetId = num;
				}
				if ((flag5 & flag4) || AutoRotationController.WouldLikeToGroundTarget)
				{
					Vector3 vector = Player.Position;
					Vector3? nearestGroundPoint;
					if (CustomComboFunctions.IsOverGround(val2) && Vector3.Distance(Player.Position, val2.Position) <= adjustedActionId.ActionRange())
					{
						vector = val2.Position;
					}
					else if (CustomComboFunctions.TryGetNearestGroundPointWithinRange(val2, out nearestGroundPoint, adjustedActionId.ActionRange()) && nearestGroundPoint.HasValue)
					{
						vector = nearestGroundPoint.Value;
					}
					if (CustomComboFunctions.ActionReady(adjustedActionId))
					{
						bool result = ((ActionManager)ActionManager.Instance()).UseActionLocation(actionType, adjustedActionId, 3758096384uL, &vector, 0u, (byte)0);
						Service.ActionReplacer.EnableActionReplacingIfRequired();
						return result;
					}
				}
				if (Service.Configuration.OverwriteQueue && ((ActionManager)actionManager).QueuedActionId != 0 && CanQueueCS(adjustedActionId))
				{
					((ActionManager)actionManager).QueuedActionId = (Service.ActionReplacer.ActionReplacingEnabled ? actionId : adjustedActionId);
				}
				bool flag6 = CanQueueCS(adjustedActionId) && CustomComboFunctions.RemainingGCD > 0f && (int)mode != 2;
				if (flag6 & flag4)
				{
					IPluginLog log = Svc.Log;
					DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(50, 1);
					defaultInterpolatedStringHandler.AppendLiteral("[QueuedTargetUpdate] Updating queued target ID to ");
					IGameObject val3 = Svc.Objects.SearchById(targetObjectId);
					defaultInterpolatedStringHandler.AppendFormatted<SeString>((val3 != null) ? val3.Name : null);
					log.Verbose(defaultInterpolatedStringHandler.ToStringAndClear(), Array.Empty<object>());
					if (((GameObjectId)(&((ActionManager)actionManager).QueuedTargetId)).Id == 0L || Service.Configuration.OverwriteQueue)
					{
						Unsafe.Write(&((ActionManager)actionManager).QueuedTargetId, GameObjectId.op_Implicit(targetObjectId));
					}
				}
				IPluginLog log2 = Svc.Log;
				DefaultInterpolatedStringHandler defaultInterpolatedStringHandler2 = new DefaultInterpolatedStringHandler(35, 5);
				defaultInterpolatedStringHandler2.AppendLiteral("[QueuedTargetUpdate] A:");
				defaultInterpolatedStringHandler2.AppendFormatted(((ActionManager)actionManager).QueuedActionId.ActionName());
				defaultInterpolatedStringHandler2.AppendLiteral(" Q:");
				IGameObject val4 = Svc.Objects.SearchById(GameObjectId.op_Implicit(((ActionManager)actionManager).QueuedTargetId));
				defaultInterpolatedStringHandler2.AppendFormatted<SeString>((val4 != null) ? val4.Name : null);
				defaultInterpolatedStringHandler2.AppendLiteral(" T:");
				IGameObject val5 = Svc.Objects.SearchById(targetId);
				defaultInterpolatedStringHandler2.AppendFormatted<SeString>((val5 != null) ? val5.Name : null);
				defaultInterpolatedStringHandler2.AppendLiteral(" M:");
				defaultInterpolatedStringHandler2.AppendFormatted<UseActionMode>(mode);
				defaultInterpolatedStringHandler2.AppendLiteral(" W:");
				defaultInterpolatedStringHandler2.AppendFormatted(flag6);
				log2.Verbose(defaultInterpolatedStringHandler2.ToStringAndClear(), Array.Empty<object>());
				IPluginLog log3 = Svc.Log;
				DefaultInterpolatedStringHandler defaultInterpolatedStringHandler3 = new DefaultInterpolatedStringHandler(54, 7);
				defaultInterpolatedStringHandler3.AppendLiteral("[FinalUse] Target changed is ");
				defaultInterpolatedStringHandler3.AppendFormatted(flag4);
				defaultInterpolatedStringHandler3.AppendLiteral(". Using ");
				defaultInterpolatedStringHandler3.AppendFormatted(actionId.ActionName());
				defaultInterpolatedStringHandler3.AppendLiteral(" (");
				defaultInterpolatedStringHandler3.AppendFormatted(actionId);
				defaultInterpolatedStringHandler3.AppendLiteral(") -> ");
				defaultInterpolatedStringHandler3.AppendFormatted(adjustedActionId.ActionName());
				defaultInterpolatedStringHandler3.AppendLiteral(" (");
				defaultInterpolatedStringHandler3.AppendFormatted(adjustedActionId);
				defaultInterpolatedStringHandler3.AppendLiteral(") on ");
				object value2;
				if (!flag4)
				{
					IGameObject? val6 = num.GetObject();
					value2 = ((val6 != null) ? val6.Name : null);
				}
				else
				{
					IGameObject? val7 = targetId.GetObject();
					value2 = ((val7 != null) ? val7.Name : null);
				}
				defaultInterpolatedStringHandler3.AppendFormatted<SeString>((SeString)value2);
				defaultInterpolatedStringHandler3.AppendLiteral(" (");
				defaultInterpolatedStringHandler3.AppendFormatted(flag4 ? targetId : num, "X");
				defaultInterpolatedStringHandler3.AppendLiteral(")");
				log3.Verbose(defaultInterpolatedStringHandler3.ToStringAndClear(), Array.Empty<object>());
				bool result2 = (flag4 ? UseActionHook.Original.Invoke(actionManager, actionType, actionId, targetId, extraParam, mode, comboRouteId, outOptAreaTargeted) : UseActionHook.Original.Invoke(actionManager, actionType, actionId, num, extraParam, mode, comboRouteId, outOptAreaTargeted));
				Service.ActionReplacer.EnableActionReplacingIfRequired();
				if (flag4 & flag5)
				{
					Unsafe.Write(&((ActionManager)ActionManager.Instance()).AreaTargetingExecuteAtObject, GameObjectId.op_Implicit(targetId));
				}
				return result2;
			}
			return UseActionHook.Original.Invoke(actionManager, actionType, actionId, targetId, extraParam, mode, comboRouteId, outOptAreaTargeted);
		}
		catch (Exception ex)
		{
			Svc.Log.Error(ex, "UseActionDetour", Array.Empty<object>());
			Service.ActionReplacer.EnableActionReplacingIfRequired();
			return UseActionHook.Original.Invoke(actionManager, actionType, actionId, targetId, extraParam, mode, comboRouteId, outOptAreaTargeted);
		}
	}

	public static bool CheckForChangedTarget(uint actionId, ref ulong targetObjectId, out uint replacedWith)
	{
		replacedWith = actionId;
		if (!WrathCombo.P.ActionRetargeting.TryGetTargetFor(actionId, out IGameObject target, out replacedWith) || target == null)
		{
			return false;
		}
		if (actionId == OccultCrescent.Revive || actionId == OccultCrescent.OccultRaise)
		{
			target = SimpleTarget.Stack.AllyToRaise;
			if (target == null)
			{
				return false;
			}
		}
		targetObjectId = target.GameObjectId;
		return true;
	}

	private static void ResetActions(ConditionFlag flag, bool value)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0003: Invalid comparison between Unknown and I4
		if ((int)flag == 26 && !value)
		{
			CombatActions.Clear();
			WeaveActions.Clear();
			ActionTimestamps.Clear();
			LastAbility = 0u;
			LastAction = 0u;
			LastWeaponskill = 0u;
			LastSpell = 0u;
			UsedOnDict.Clear();
		}
	}

	public static void Disable()
	{
		//IL_007f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Expected Obj, but got Unknown
		ReceiveActionEffectHook.Disable();
		SendActionHook?.Disable();
		UseActionHook?.Disable();
		UseActionLocHook?.Disable();
		CanQueueAction?.Disable();
		ActorControlPacketHook?.Disable();
		OnRecievePacketHook?.Disable();
		ICondition condition = Svc.Condition;
		ConditionChangeDelegate val = <>O.<0>__ResetActions;
		if (val == null)
		{
			ConditionChangeDelegate val2 = ResetActions;
			<>O.<0>__ResetActions = val2;
			val = val2;
		}
		condition.ConditionChange -= val;
	}

	[Obsolete("Use CustomComboFunctions.GetActionName instead. This method will be removed in a future update.")]
	public static string GetActionName(uint id)
	{
		return CustomComboFunctions.GetActionName(id);
	}

	public unsafe static bool OutOfRange(uint actionId, IGameObject source, IGameObject target)
	{
		return ActionManager.GetActionInRangeOrLoS(actionId, ObjectFunctions.Struct(source), ObjectFunctions.Struct(target)) == 566;
	}

	public static ActionAttackType GetAttackType(uint actionId)
	{
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		if (!ActionSheet.TryGetValue(actionId, out var value))
		{
			return ActionAttackType.Unknown;
		}
		if (!Enum.IsDefined(typeof(ActionAttackType), value.ActionCategory.RowId))
		{
			return ActionAttackType.Unknown;
		}
		return (ActionAttackType)value.ActionCategory.RowId;
	}
}
