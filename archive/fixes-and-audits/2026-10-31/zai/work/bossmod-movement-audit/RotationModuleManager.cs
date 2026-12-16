using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BossMod.AI;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace BossMod.Autorotation;

public sealed class RotationModuleManager : IDisposable
{
	public readonly record struct ActiveModule(int DataIndex, RotationModuleDefinition Definition, RotationModule Module);

	public readonly record struct LineOfSightFix(ulong TargetID, WPos Origin, WPos Destination);

	public readonly List<Preset> Presets = new List<Preset>();

	public readonly AutorotationConfig Config = Service.Config.Get<AutorotationConfig>();

	public readonly RotationDatabase Database;

	public readonly BossModuleManager Bossmods;

	public int PlayerSlot;

	public readonly AIHints Hints;

	private readonly PartyRolesConfig _prc = Service.Config.Get<PartyRolesConfig>();

	private readonly EventSubscriptions _subscriptions;

	private List<(int index, ActiveModule module)>? _activeModules;

	public static readonly Preset ForceDisable = new Preset("");

	private readonly AIConfig _aiConfig = Service.Config.Get<AIConfig>();

	public volatile float LastRasterizeMs;

	public volatile float LastPathfindMs;

	public static readonly uint[] TransformationStatuses = new uint[13]
	{
		1534u, 2760u, 2379u, 565u, 439u, 1546u, 3502u, 1284u, 404u, 4235u,
		4376u, 4586u, 4708u
	};

	public PlanExecution? Planner { get; private set; }

	public IEnumerable<ActiveModule> ActiveModulesFlat => _activeModules?.Select(((int index, ActiveModule module) m) => m.module) ?? Array.Empty<ActiveModule>();

	private bool WantsLoSFix => ActiveModulesFlat.Any((ActiveModule m) => m.Module.WantsLoSFix);

	private Preset? PresetMultibox => Database.Presets.DefaultPresets.FirstOrDefault((Preset p) => p.Name == "VBM Multibox");

	public bool IsForceDisabled
	{
		get
		{
			if (Presets.Count == 1)
			{
				return Presets[0] == ForceDisable;
			}
			return false;
		}
	}

	public string PresetNames
	{
		get
		{
			if (Presets.Count <= 0)
			{
				return "<n/a>";
			}
			return string.Join(", ", Presets.Select((Preset p) => p.Name));
		}
	}

	public WorldState WorldState => Bossmods.WorldState;

	public ulong PlayerInstanceId => WorldState.Party.Members[PlayerSlot].InstanceId;

	public Actor? Player => WorldState.Party[PlayerSlot];

	public DateTime CombatStart { get; private set; }

	public (DateTime Time, ActorCastEvent? Data) LastCast { get; private set; }

	public LineOfSightFix? LoSFix { get; private set; }

	public IEnumerable<Type> DuplicateModules => from m in ActiveModulesFlat
		group m by m.Module.GetType() into p
		where p.Skip(1).Any()
		select p.Key;

	public static bool IsTransformStatus(ActorStatus st)
	{
		return TransformationStatuses.Contains(st.ID);
	}

	public RotationModuleManager(RotationDatabase db, BossModuleManager bmm, AIHints hints, int playerSlot = 0)
	{
		Database = db;
		Bossmods = bmm;
		PlayerSlot = playerSlot;
		Hints = hints;
		_subscriptions = new EventSubscriptions(WorldState.Actors.Added.Subscribe((Actor a) =>
		{
			DirtyActiveModules(PlayerInstanceId == a.InstanceID);
		}), WorldState.Actors.Removed.Subscribe((Actor a) =>
		{
			DirtyActiveModules(PlayerInstanceId == a.InstanceID);
		}), WorldState.Actors.ClassChanged.Subscribe((Actor a) =>
		{
			DirtyActiveModules(PlayerInstanceId == a.InstanceID);
		}), WorldState.Actors.InCombatChanged.Subscribe(OnCombatChanged), WorldState.Actors.IsDeadChanged.Subscribe(OnDeadChanged), WorldState.Actors.CastEvent.Subscribe(OnCastEvent), WorldState.Actors.StatusGain.Subscribe((Actor a, int idx) =>
		{
			DirtyActiveModules(PlayerInstanceId == a.InstanceID && IsTransformStatus(a.Statuses[idx]));
		}), WorldState.Actors.StatusLose.Subscribe((Actor a, int idx) =>
		{
			DirtyActiveModules(PlayerInstanceId == a.InstanceID && IsTransformStatus(a.Statuses[idx]));
		}), WorldState.Party.Modified.Subscribe((PartyState.OpModify op) =>
		{
			DirtyActiveModules(op.Slot == PlayerSlot);
		}), WorldState.Client.ActionRequested.Subscribe(OnActionRequested), WorldState.Client.CountdownChanged.Subscribe(OnCountdownChanged), WorldState.Client.ActionFailedLoS.Subscribe(OnLoSFailed), Database.Presets.PresetModified.Subscribe(OnPresetModified), WorldState.IsPvPAreaChanged.Subscribe((WorldState.OpPvPArea a) =>
		{
			DirtyActiveModules(condition: true);
		}), RotationModuleRegistry.Modified.Subscribe(() =>
		{
			Clear();
			DirtyActiveModules(condition: true);
		}), _aiConfig.Modified.Subscribe(() =>
		{
			DirtyActiveModules(condition: true);
		}));
	}

	public void Dispose()
	{
		_subscriptions.Dispose();
	}

	public void Update(float estimatedAnimLockDelay, bool isMoving, bool dutyRecorder)
	{
		Plan plan = CalculateExpectedPlan();
		if (Planner?.Module != Bossmods.ActiveModule || Planner?.Plan != plan)
		{
			Service.Log($"[RMM] Changing active plan: '{Planner?.Plan?.Guid}' -> '{plan?.Guid}'");
			Planner = ((Bossmods.ActiveModule != null) ? new PlanExecution(Bossmods.ActiveModule, plan) : null);
			DirtyActiveModules(Presets.Count == 0);
		}
		if (_activeModules == null)
		{
			Preset presetMultibox = PresetMultibox;
			if ((object)presetMultibox != null)
			{
				Presets.Remove(presetMultibox);
				if (_aiConfig.Enabled && !Presets.Contains(ForceDisable))
				{
					Presets.Add(presetMultibox);
				}
			}
			if (_activeModules == null)
			{
				ref List<(int index, ActiveModule module)>? activeModules = ref _activeModules;
				List<(int index, ActiveModule module)>? list;
				if (Presets.Count > 0)
				{
					list = Presets.SelectMany((Preset p, int i) => RebuildActiveModules(p.Modules, i)).ToList();
				}
				else
				{
					list = ((Planner?.Plan != null) ? RebuildActiveModules(Planner.Plan.Modules, 0) : new List<(int, ActiveModule)>());
				}
				activeModules = list;
			}
		}
		_activeModules?.SortBy(((int index, ActiveModule module) m) => m.module.Definition.Order);
		if (dutyRecorder)
		{
			return;
		}
		if (Hints.ForcedTarget == null && Presets.Count == 0)
		{
			StrategyValueTrack strategyValueTrack = Planner?.ActiveForcedTarget(WorldState, PlayerSlot);
			if (strategyValueTrack != null)
			{
				Hints.ForcedTarget = ((strategyValueTrack.Target != StrategyTarget.Automatic) ? ResolveTargetOverride(strategyValueTrack.Target, strategyValueTrack.TargetParam) : (ResolveTargetOverride(StrategyTarget.EnemyWithHighestPriority, 0) ?? Bossmods.ActiveModule?.GetDefaultTarget(PlayerSlot)));
			}
		}
		Actor primaryTarget = Hints.ForcedTarget ?? WorldState.Actors.Find(Player?.TargetID ?? 0);
		foreach (var item3 in _activeModules ?? new List<(int, ActiveModule)>())
		{
			int item = item3.index;
			ActiveModule item2 = item3.module;
			StrategyValues strategy = Presets.BoundSafeAt(item)?.ActiveStrategyOverrides(item2.DataIndex) ?? (Planner ?? throw new InvalidOperationException("Both preset and plan are null, but there are active modules")).ActiveStrategyOverrides(item2.DataIndex, WorldState, PlayerSlot);
			item2.Module.Execute(strategy, ref primaryTarget, estimatedAnimLockDelay, isMoving);
		}
	}

	public Actor? ResolveTargetOverride(StrategyTarget strategy, int param)
	{
		object result;
		switch (strategy)
		{
		case StrategyTarget.Self:
			return Player;
		case StrategyTarget.PartyByAssignment:
		{
			int[] array = _prc.SlotsPerAssignment(WorldState.Party);
			return (param < array.Length) ? WorldState.Party[array[param]] : null;
		}
		case StrategyTarget.PartyWithLowestHP:
			return FilteredPartyMembers((StrategyPartyFiltering)param).MinBy((Actor a) => a.HPMP.CurHP);
		case StrategyTarget.EnemyWithHighestPriority:
			return Hints.PriorityTargets.MaxBy(RateEnemy((StrategyEnemySelection)param))?.Actor;
		case StrategyTarget.EnemyByOID:
			if (Player != null)
			{
				uint num = (uint)param;
				if (num != 0)
				{
					result = Hints.PotentialTargets.Where((AIHints.Enemy e) => e.Actor.OID == num).MinBy((AIHints.Enemy e) => (e.Actor.Position - Player.Position).LengthSq())?.Actor;
					goto IL_0117;
				}
			}
			result = null;
			goto IL_0117;
		default:
			{
				return null;
			}
			IL_0117:
			return (Actor?)result;
		}
	}

	public IEnumerable<Actor> ResolvePartyMembers(StrategyTarget strategy, int param)
	{
		switch (strategy)
		{
		case StrategyTarget.Self:
		case StrategyTarget.PartyByAssignment:
		case StrategyTarget.PartyWithLowestHP:
		{
			Actor actor = ResolveTargetOverride(strategy, param);
			IEnumerable<Actor> result;
			if (actor == null)
			{
				IEnumerable<Actor> enumerable = Array.Empty<Actor>();
				result = enumerable;
			}
			else
			{
				IEnumerable<Actor> enumerable = new <>z__ReadOnlySingleElementList<Actor>(actor);
				result = enumerable;
			}
			return result;
		}
		case StrategyTarget.PartyByFilter:
			return FilteredPartyMembers((StrategyPartyFiltering)param);
		case StrategyTarget.Automatic:
			return WorldState.Party.WithoutSlot();
		default:
			return Array.Empty<Actor>();
		}
	}

	public WPos ResolveTargetLocation(StrategyTarget strategy, int param, float off1, float off2)
	{
		switch (strategy)
		{
		case StrategyTarget.PointAbsolute:
			return new WPos(off1, off2);
		case StrategyTarget.PointWaymark:
		{
			Vector3? vector = WorldState.Waymarks[(Waymark)param];
			return vector.HasValue ? (new WPos(vector.Value.XZ()) + off1 * off2.Degrees().ToDirection()) : default(WPos);
		}
		case StrategyTarget.Automatic:
		case StrategyTarget.PointCenter:
			return (Bossmods.ActiveModule?.Center + off1 * off2.Degrees().ToDirection()) ?? Player?.Position ?? default(WPos);
		default:
			return (ResolveTargetOverride(strategy, param)?.Position + off1 * off2.Degrees().ToDirection()) ?? Player?.Position ?? default(WPos);
		}
	}

	public override string ToString()
	{
		return string.Join(", ", ActiveModulesFlat.Select((ActiveModule m) => m.Module.GetType().Name));
	}

	public void Activate(Preset p, bool exclusive = false)
	{
		bool condition = Presets.Remove(ForceDisable);
		if (exclusive)
		{
			Presets.Clear();
		}
		if (!Presets.Contains(p))
		{
			Presets.Add(p);
			condition = true;
		}
		DirtyActiveModules(condition);
	}

	public void Deactivate(Preset p)
	{
		if (Presets.Remove(p))
		{
			DirtyActiveModules(condition: true);
		}
	}

	public void Toggle(Preset p, bool exclusive = false)
	{
		if (!Presets.Remove(p))
		{
			if (exclusive)
			{
				Presets.Clear();
			}
			Presets.Add(p);
		}
		if (p != ForceDisable)
		{
			Presets.Remove(ForceDisable);
		}
		DirtyActiveModules(condition: true);
	}

	public void Clear()
	{
		Presets.Clear();
		DirtyActiveModules(condition: true);
	}

	public void SetForceDisabled()
	{
		Presets.Clear();
		Presets.Add(ForceDisable);
		DirtyActiveModules(condition: true);
	}

	private IEnumerable<Actor> FilteredPartyMembers(StrategyPartyFiltering filter)
	{
		BitMask bitMask = new BitMask(ulong.MaxValue);
		BitMask bitMask2 = bitMask;
		if (!filter.HasFlag(StrategyPartyFiltering.IncludeSelf))
		{
			bitMask2.Clear(PlayerSlot);
		}
		if (filter.HasFlag(StrategyPartyFiltering.ExcludeNoPredictedDamage))
		{
			BitMask bitMask3 = Hints.PredictedDamage.Aggregate(default, (BitMask s, AIHints.DamagePrediction p) => s | p.Players);
			bitMask2 &= bitMask3;
		}
		if (bitMask2.None())
		{
			return Array.Empty<Actor>();
		}
		IEnumerable<Actor> enumerable = ((bitMask2 != bitMask) ? WorldState.Party.WithSlot().IncludedInMask(bitMask2).Actors() : WorldState.Party.WithoutSlot());
		if ((filter & (StrategyPartyFiltering.ExcludeTanks | StrategyPartyFiltering.ExcludeHealers | StrategyPartyFiltering.ExcludeMelee | StrategyPartyFiltering.ExcludeRanged)) != 0)
		{
			enumerable = enumerable.Where((Actor p) => p.Role switch
			{
				Role.Tank => !filter.HasFlag(StrategyPartyFiltering.ExcludeTanks), 
				Role.Healer => !filter.HasFlag(StrategyPartyFiltering.ExcludeHealers), 
				Role.Melee => !filter.HasFlag(StrategyPartyFiltering.ExcludeMelee), 
				Role.Ranged => !filter.HasFlag(StrategyPartyFiltering.ExcludeRanged), 
				_ => true, 
			});
		}
		return enumerable;
	}

	private Func<AIHints.Enemy, float> RateEnemy(StrategyEnemySelection criterion)
	{
		return criterion switch
		{
			StrategyEnemySelection.Closest => (Player != null) ? ((Func<AIHints.Enemy, float>)((AIHints.Enemy e) => 0f - Player.DistanceToHitbox(e.Actor))) : ((Func<AIHints.Enemy, float>)((AIHints.Enemy _) => 0f)), 
			StrategyEnemySelection.LowestCurHP => (AIHints.Enemy e) => 0L - (long)e.Actor.HPMP.CurHP, 
			StrategyEnemySelection.HighestCurHP => (AIHints.Enemy e) => e.Actor.HPMP.CurHP, 
			StrategyEnemySelection.LowestMaxHP => (AIHints.Enemy e) => 0L - (long)e.Actor.HPMP.MaxHP, 
			StrategyEnemySelection.HighestMaxHP => (AIHints.Enemy e) => e.Actor.HPMP.MaxHP, 
			_ => (AIHints.Enemy _) => 0f, 
		};
	}

	private Plan? CalculateExpectedPlan()
	{
		Actor player = Player;
		if (player == null || Bossmods.ActiveModule == null)
		{
			return null;
		}
		if (Bossmods.ActiveModule.StateMachine.ActiveState == null && !WorldState.Client.CountdownRemaining.HasValue)
		{
			return null;
		}
		PlanDatabase.PlanList plans = Database.Plans.GetPlans(Bossmods.ActiveModule.GetType(), player.Class);
		if (plans.SelectedIndex < 0)
		{
			return null;
		}
		return plans.Plans[plans.SelectedIndex];
	}

	private List<(int, ActiveModule)> RebuildActiveModules<T>(List<T> modules, int index) where T : IRotationModuleData
	{
		List<(int, ActiveModule)> list = new List<(int, ActiveModule)>();
		Actor player = Player;
		if (player != null)
		{
			bool flag = player.Statuses.Any(IsTransformStatus);
			for (int i = 0; i < modules.Count; i++)
			{
				RotationModuleDefinition definition = modules[i].Definition;
				if (definition.Classes[(int)player.Class] && player.Level >= definition.MinLevel && player.Level <= definition.MaxLevel && !(!definition.CanUseWhileRoleplaying & flag) && definition.PvP switch
				{
					PvPCompatibility.None => !WorldState.IsPvPArea, 
					PvPCompatibility.PvPOnly => WorldState.IsPvPArea, 
					_ => true, 
				})
				{
					list.Add((index, new ActiveModule(i, definition, modules[i].Builder(this, player))));
				}
			}
		}
		return list;
	}

	private void DirtyActiveModules(bool condition)
	{
		if (condition)
		{
			LastRasterizeMs = 0f;
			LastPathfindMs = 0f;
			_activeModules = null;
		}
	}

	private void OnCombatChanged(Actor actor)
	{
		if (PlayerInstanceId != actor.InstanceID)
		{
			return;
		}
		CombatStart = (actor.InCombat ? WorldState.CurrentTime : default(DateTime));
		if (!actor.InCombat && (IsForceDisabled ? Config.ClearForceDisableOnCombatEnd : Config.ClearPresetOnCombatEnd))
		{
			Service.Log("[RMM] Player exits combat => clear presets '" + PresetNames + "'");
			Clear();
		}
		else if (actor.InCombat && WorldState.Client.CountdownRemaining > Config.EarlyPullThreshold)
		{
			Service.Log("[RMM] Player ninja pulled => force-disabling from '" + PresetNames + "'");
			SetForceDisabled();
		}
		else
		{
			if (!actor.InCombat || WorldState.Client.CountdownRemaining.HasValue || !Config.PlannedPullSafety)
			{
				return;
			}
			List<BossModule> loadedModules = Bossmods.LoadedModules;
			if (loadedModules != null && loadedModules.Count == 1)
			{
				BossModule bossModule = loadedModules[0];
				if (Database.Plans.GetPlans(bossModule.GetType(), actor.Class).SelectedIndex >= 0 && WorldState.Party.WithoutSlot(includeDead: true).Count() > 1)
				{
					Service.Log("[RMM] Boss pulled without countdown => force-disabling from '" + PresetNames + "'");
					SetForceDisabled();
				}
			}
		}
	}

	private void OnDeadChanged(Actor actor)
	{
		if (PlayerInstanceId == actor.InstanceID && !Hints.ScriptedDeath && actor.IsDead && actor.InCombat && Config.ClearPresetOnDeath)
		{
			Service.Log("[RMM] Player died in combat => force-disabling from '" + PresetNames + "'");
			SetForceDisabled();
		}
	}

	private void OnCountdownChanged(ClientState.OpCountdownChange op)
	{
		if (!op.Value.HasValue)
		{
			Actor? player = Player;
			if (player == null || !player.InCombat)
			{
				Service.Log("[RMM] Countdown expired or aborted => clear presets '" + PresetNames + "'");
				Clear();
			}
		}
	}

	private void OnPresetModified(Preset? prev, Preset? curr)
	{
		bool num = prev != null && Presets.Any((Preset p) => p.Name == prev.Name);
		if (prev != null)
		{
			Deactivate(prev);
		}
		if (num && curr != null)
		{
			Activate(curr);
		}
	}

	private void OnActionRequested(ClientState.OpActionRequest op)
	{
		if (Service.IsDev)
		{
			Service.Log($"[RMM] Exec #{op.Request.SourceSequence} {op.Request.Action} @ {op.Request.TargetID:X} [{string.Join(" --- ", ActiveModulesFlat.Select((ActiveModule m) => m.Module.DescribeState()))}]");
		}
	}

	private void OnCastEvent(Actor actor, ActorCastEvent cast)
	{
		if (cast.SourceSequence != 0 && WorldState.Party.Members[PlayerSlot].InstanceId == actor.InstanceID)
		{
			LastCast = (Time: WorldState.CurrentTime, Data: cast);
			if (Service.IsDev)
			{
				Service.Log($"[RMM] Cast #{cast.SourceSequence} {cast.Action} @ {cast.MainTargetID:X} [{string.Join(" --- ", ActiveModulesFlat.Select((ActiveModule m) => m.Module.DescribeState()))}]");
			}
		}
		if (cast.Action.ID == 6276 && Config.ClearPresetOnLuring)
		{
			Service.Log("[RMM] Luring Trap triggered, force-disabling from '" + PresetNames + "'");
			SetForceDisabled();
		}
		if (actor.InstanceID == PlayerInstanceId)
		{
			LoSFix = null;
		}
	}

	private void OnLoSFailed(ClientState.OpActionFailedLoS op)
	{
		if (!WantsLoSFix)
		{
			LoSFix = null;
		}
		else
		{
			if (Hints.PathfindMapObstacles.Bitmap == null || LoSFix?.TargetID == op.TargetId)
			{
				return;
			}
			if (Player != null)
			{
				Actor actor = WorldState.Actors.Find(op.TargetId);
				if (actor != null)
				{
					WPos? value = FindLosDestination(Hints.PathfindMapObstacles, Hints.PathfindMapCenter, Player, actor, out string debug);
					if (Service.IsDev)
					{
						Service.Log($"[RMM] LoS failed for action {op.ActionId} on target {actor.Name}#{op.TargetId:X}, setting LoS destination to {value}");
						Service.Log("[RMM] " + debug);
					}
					LoSFix = (value.HasValue ? new LineOfSightFix?(new LineOfSightFix(op.TargetId, Player.Position, value.Value)) : ((LineOfSightFix?)null));
					return;
				}
			}
			LoSFix = null;
		}
	}

	private static WPos? FindLosDestination(Bitmap.Region obstacleRegion, WPos mapCenter, Actor player, Actor target, out string debug)
	{
		Bitmap map = obstacleRegion.Bitmap;
		int w = map.Width;
		int h = map.Height;
		if (w <= 0 || h <= 0)
		{
			debug = $"invalid-map-size={w}x{h}";
			return null;
		}
		float num = (float)(obstacleRegion.Rect.Left + obstacleRegion.Rect.Right) * 0.5f;
		float num2 = (float)(obstacleRegion.Rect.Top + obstacleRegion.Rect.Bottom) * 0.5f;
		float num3 = 1f / map.PixelSize;
		WDir wDir = (player.Position - mapCenter) * num3;
		int sx = (int)MathF.Round(num + wDir.X);
		int sy = (int)MathF.Round(num2 + wDir.Z);
		sx = Math.Clamp(sx, 0, w - 1);
		sy = Math.Clamp(sy, 0, h - 1);
		bool[] visited = new bool[w * h];
		Queue<(int x, int y)> q = new Queue<(int, int)>();
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		int num7 = 0;
		int num8 = 0;
		WPos wPos = obstacleRegion.CellCenterToWorld(mapCenter, sx, sy);
		bool value = HasLineOfSightFrom(wPos, player.PosRot.Y, target);
		bool value2 = obstacleRegion.HasObstacleMapLineOfSight(mapCenter, wPos, target.Position);
		if (!SeedFromNearestPassable(out var seededCount))
		{
			debug = $"seed-failed start=({sx},{sy}) start-passable={Passable(sx, sy)} start-ray={value} start-bitmap={value2}";
			return null;
		}
		while (q.Count > 0)
		{
			(int x, int y) tuple = q.Dequeue();
			int item = tuple.x;
			int item2 = tuple.y;
			num4++;
			WPos wPos2 = obstacleRegion.CellCenterToWorld(mapCenter, item, item2);
			bool flag = obstacleRegion.HasObstacleMapLineOfSight(mapCenter, wPos2, target.Position);
			bool flag2 = HasLineOfSightFrom(wPos2, player.PosRot.Y, target);
			if (!flag)
			{
				num5++;
			}
			if (!flag2)
			{
				num6++;
			}
			if ((item != sx || item2 != sy) & flag & flag2)
			{
				debug = $"ok-pass1 start=({sx},{sy}) seed1={seededCount} p1v={num4} p1b-rej={num5} p1r-rej={num6}";
				return obstacleRegion.CellCenterToWorld(mapCenter, item, item2);
			}
			Enqueue(item + 1, item2);
			Enqueue(item - 1, item2);
			Enqueue(item, item2 + 1);
			Enqueue(item, item2 - 1);
		}
		Array.Clear(visited, 0, visited.Length);
		q.Clear();
		if (!SeedFromNearestPassable(out var seededCount2))
		{
			debug = $"seed2-failed start=({sx},{sy}) pass1-visited={num4} b-reject={num5} r-reject={num6}";
			return null;
		}
		while (q.Count > 0)
		{
			(int x, int y) tuple2 = q.Dequeue();
			int item3 = tuple2.x;
			int item4 = tuple2.y;
			num7++;
			bool flag3 = HasLineOfSightFrom(obstacleRegion.CellCenterToWorld(mapCenter, item3, item4), player.PosRot.Y, target);
			if (!flag3)
			{
				num8++;
			}
			if ((item3 != sx || item4 != sy) & flag3)
			{
				debug = $"ok-pass2 start=({sx},{sy}) seed1={seededCount} p1v={num4} p1b-rej={num5} p1r-rej={num6} seed2={seededCount2} p2v={num7} p2r-rej={num8}";
				return obstacleRegion.CellCenterToWorld(mapCenter, item3, item4);
			}
			Enqueue(item3 + 1, item4);
			Enqueue(item3 - 1, item4);
			Enqueue(item3, item4 + 1);
			Enqueue(item3, item4 - 1);
		}
		debug = $"null start=({sx},{sy}) passable={Passable(sx, sy)} start-ray={value} start-bitmap={value2} seed1={seededCount} p1v={num4} p1b-rej={num5} p1r-rej={num6} seed2={seededCount2} p2v={num7} p2r-rej={num8}";
		return null;
		void Enqueue(int x, int y)
		{
			if (Passable(x, y))
			{
				ref bool reference = ref visited[y * w + x];
				if (!reference)
				{
					reference = true;
					q.Enqueue((x, y));
				}
			}
		}
		bool Passable(int x, int y)
		{
			if ((uint)x < (uint)w && (uint)y < (uint)h)
			{
				return !map[x, y];
			}
			return false;
		}
		bool SeedFromNearestPassable(out int reference)
		{
			reference = 0;
			Enqueue(sx, sy);
			if (q.Count > 0)
			{
				reference = q.Count;
				return true;
			}
			int num9 = Math.Max(w, h);
			for (int i = 1; i < num9; i++)
			{
				bool flag4 = false;
				int num10 = sx - i;
				int num11 = sx + i;
				int num12 = sy - i;
				int num13 = sy + i;
				for (int j = num10; j <= num11; j++)
				{
					int count = q.Count;
					Enqueue(j, num12);
					Enqueue(j, num13);
					flag4 |= q.Count != count;
				}
				for (int k = num12 + 1; k < num13; k++)
				{
					int count2 = q.Count;
					Enqueue(num10, k);
					Enqueue(num11, k);
					flag4 |= q.Count != count2;
				}
				if (flag4)
				{
					reference = q.Count;
					return true;
				}
			}
			return false;
		}
	}

	private static bool HasLineOfSightFrom(WPos from, float sourceY, Actor target)
	{
		Vector3 vector = from.ToVec3(sourceY + 2f);
		Vector3 vector2 = target.Position.ToVec3(target.PosRot.Y + 2f) - vector;
		float num = vector2.Length();
		if (num <= 0.001f)
		{
			return true;
		}
		Vector3 vector3 = vector2 / num;
		RaycastHit val = default;
		return !BGCollisionModule.RaycastMaterialFilter(vector, vector3, ref val, num);
	}
}
