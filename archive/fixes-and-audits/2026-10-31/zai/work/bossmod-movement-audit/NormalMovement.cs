using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BossMod.Pathfinding;

namespace BossMod.Autorotation.MiscAI;

public sealed class NormalMovement(RotationModuleManager manager, Actor player) : RotationModule(manager, player)
{
	private enum SID : uint
	{
		ThinIce = 911u,
		Spinning = 2973u
	}

	public enum Track
	{
		Destination,
		Range,
		Cast,
		SpecialModes,
		ForbiddenZoneCushion,
		DelayMovement,
		SeparateDodgeDelay,
		DodgeDelayMovement
	}

	public enum DestinationStrategy
	{
		None,
		Pathfind,
		Explicit
	}

	public enum RangeStrategy
	{
		Any,
		MaxRange,
		GreedGCDExplicit,
		GreedLastMomentExplicit,
		GreedAutomatic
	}

	public enum CastStrategy
	{
		Leeway,
		Explicit,
		Greedy,
		FinishMove,
		DropMove,
		FinishInstants,
		DropInstants
	}

	public enum ForbiddenZoneCushionStrategy
	{
		None,
		Small,
		Medium,
		Large
	}

	public enum SpecialModesStrategy
	{
		Automatic,
		Ignore
	}

	public enum DelayMovementStrategy
	{
		None,
		Short,
		Long
	}

	public enum SeparateDodgeDelayStrategy
	{
		Disabled,
		Enabled
	}

	public const float GreedTolerance = 0.15f;

	private NavigationDecision.Context CtxActive = new NavigationDecision.Context();

	private NavigationDecision.Context CtxInactive = new NavigationDecision.Context();

	public const float MeleeRange = 3f;

	public const float CasterRange = 25f;

	private const float SpinningLookahead = 5.5f;

	private Task<NavigationDecision> _decisionTask = Task.FromResult<NavigationDecision>(default);

	private NavigationDecision _lastDecision;

	private DateTime? TimeToMove;

	private bool? _delayMovementIsDodge;

	public static RotationModuleDefinition Definition()
	{
		RotationModuleDefinition rotationModuleDefinition = new RotationModuleDefinition("自动移动", "根据寻路或显式坐标自动移动角色。", "AI", "veyn", RotationModuleQuality.Good, new BitMask(ulong.MaxValue), 1000, 1, RotationModuleOrder.Movement, null, CanUseWhileRoleplaying: true, PvPCompatibility.Any);
		rotationModuleDefinition.Define(Track.Destination).As<DestinationStrategy>("Destination", "目的地", 30f).AddOption(DestinationStrategy.None, "不自动移动")
			.AddOption(DestinationStrategy.Pathfind, "使用标准寻路寻找最佳位置")
			.AddOption(DestinationStrategy.Explicit, "移动到指定地点", 0f, 0f, ActionTargets.Area);
		rotationModuleDefinition.Define(Track.Range).As<RangeStrategy>("Range", "距离", 20f).AddOption(RangeStrategy.Any, "直接前往目的地")
			.AddOption(RangeStrategy.MaxRange, "停留在离目的地最近目标的最大有效攻击距离内", 0f, 0f, ActionTargets.Hostile)
			.AddOption(RangeStrategy.GreedGCDExplicit, "保持在有效攻击距离内直到最后一个 GCD；确保在计划条目结束前到达目的地", 0f, 0f, ActionTargets.Hostile)
			.AddOption(RangeStrategy.GreedLastMomentExplicit, "保持在有效攻击距离内直到最后可能时刻；确保在计划条目结束前到达目的地", 0f, 0f, ActionTargets.Hostile)
			.AddOption(RangeStrategy.GreedAutomatic, "尽可能久地保持在有效攻击距离内；尝试在机制判定前到达安全位置", 0f, 0f, ActionTargets.Hostile);
		rotationModuleDefinition.Define(Track.Cast).As<CastStrategy>("Cast", "读条", 10f).AddOption(CastStrategy.Leeway, "只要有足够时间到达安全位置，就继续滑步读条")
			.AddOption(CastStrategy.Explicit, "只要有足够时间在计划条目结束前到达目的地，就继续滑步读条")
			.AddOption(CastStrategy.Greedy, "不要停止读条，即使有被 AoE 擦到的风险")
			.AddOption(CastStrategy.FinishMove, "当前读条结束后立即开始移动，到达目的地前使用瞬发技能")
			.AddOption(CastStrategy.DropMove, "尽快开始移动，必要时打断读条，到达目的地前使用瞬发技能")
			.AddOption(CastStrategy.FinishInstants, "当前读条结束后不再使用任何读条技能")
			.AddOption(CastStrategy.DropInstants, "不读条，必要时打断当前读条");
		rotationModuleDefinition.Define(Track.SpecialModes).As<SpecialModesStrategy>("SpecialModes", "特殊", -1f).AddOption(SpecialModesStrategy.Automatic, "自动处理特殊条件（击退、热病等）")
			.AddOption(SpecialModesStrategy.Ignore, "忽略所有特殊条件（击退、热病等）");
		rotationModuleDefinition.Define(Track.ForbiddenZoneCushion).As<ForbiddenZoneCushionStrategy>("ForbiddenZoneCushion", "过度躲避", 25f).AddOption(ForbiddenZoneCushionStrategy.None, "寻路时不使用任何缓冲距离")
			.AddOption(ForbiddenZoneCushionStrategy.Small, "优先与禁区保持 0.5y 距离")
			.AddOption(ForbiddenZoneCushionStrategy.Medium, "优先与禁区保持 1.5y 距离")
			.AddOption(ForbiddenZoneCushionStrategy.Large, "优先与禁区保持 3y 距离");
		RotationModuleDefinition.ConfigRef<DelayMovementStrategy> configRef = rotationModuleDefinition.Define(Track.DelayMovement).As<DelayMovementStrategy>("DelayMovement", "延迟移动", 9f).AddOption(DelayMovementStrategy.None, "不延迟移动")
			.AddOption(DelayMovementStrategy.Short, "延迟移动 0.5 秒");
		configRef.AddOption(DelayMovementStrategy.Long, "延迟移动 1 秒");
		rotationModuleDefinition.Define(Track.SeparateDodgeDelay).As<SeparateDodgeDelayStrategy>("SeparateDodgeDelay", "单独设置躲避延迟", 8f, typeof(DefaultOffRenderer)).AddOption(SeparateDodgeDelayStrategy.Disabled, "禁用")
			.AddOption(SeparateDodgeDelayStrategy.Enabled, "启用");
		configRef = rotationModuleDefinition.Define(Track.DodgeDelayMovement).As<DelayMovementStrategy>("DodgeDelayMovement", "躲避延迟移动", 7f);
		configRef.AddOption(DelayMovementStrategy.None, "不延迟躲避移动").AddOption(DelayMovementStrategy.Short, "延迟躲避移动 0.5 秒").AddOption(DelayMovementStrategy.Long, "延迟躲避移动 1 秒")
			.VisibleWhen(Track.SeparateDodgeDelay, 1);
		return rotationModuleDefinition;
	}

	private static float DelaySeconds(DelayMovementStrategy strategy)
	{
		return strategy switch
		{
			DelayMovementStrategy.Short => 0.5f, 
			DelayMovementStrategy.Long => 1f, 
			_ => 0f, 
		};
	}

	private NavigationDecision GetDecision(float speed, float cushionSize)
	{
		if (_decisionTask.IsCompletedSuccessfully)
		{
			_lastDecision = _decisionTask.Result;
			Manager.LastRasterizeMs = (float)_lastDecision.RasterizeTime.TotalMilliseconds;
			Manager.LastPathfindMs = (float)_lastDecision.PathfindTime.TotalMilliseconds;
		}
		if (_decisionTask.IsCompleted)
		{
			AggregateException exception = _decisionTask.Exception;
			if (exception != null)
			{
				Service.Log($"exception during pathfind: {exception}");
			}
			NavigationDecision.Context ctxActive = CtxActive;
			NavigationDecision.Context ctxInactive = CtxInactive;
			CtxInactive = ctxActive;
			CtxActive = ctxInactive;
			_decisionTask = NavigationDecision.BuildAsync(CtxActive, World.CurrentTime, Hints, Player.Position, speed, World.Network.LastRTT, cushionSize);
		}
		return _lastDecision;
	}

	public override void Execute(StrategyValues strategy, ref Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving)
	{
		if (Hints.ForcedMovement.HasValue || World.Client.Flying)
		{
			return;
		}
		BossModule activeModule = Bossmods.ActiveModule;
		bool flag;
		if (activeModule != null)
		{
			BossModuleRegistry.Info info = activeModule.Info;
			if (info != null)
			{
				BossModuleInfo.Category category = info.Category;
				if (category == BossModuleInfo.Category.Dungeon || category == BossModuleInfo.Category.Variant)
				{
					StateMachine stateMachine = activeModule.StateMachine;
					if (stateMachine != null && stateMachine.ActivePhase != null)
					{
						flag = true;
						goto IL_0072;
					}
				}
			}
		}
		flag = false;
		goto IL_0072;
		IL_0072:
		if (flag && !activeModule.Arena.InBounds(Player.Position))
		{
			Hints.ForcedMovement = Player.DirectionTo(activeModule.Arena.Center).ToVec3();
			return;
		}
		StrategyValues.OptionRef optionRef = strategy.Option(Track.Cast);
		CastStrategy castStrategy = optionRef.As<CastStrategy>();
		if ((uint)(castStrategy - 5) <= 1u)
		{
			Hints.MaxCastTime = 0f;
			Hints.ForceCancelCast |= castStrategy == CastStrategy.DropInstants;
		}
		bool flag2 = strategy.Option(Track.SpecialModes).As<SpecialModesStrategy>() == SpecialModesStrategy.Automatic;
		if (flag2)
		{
			if (Player.PendingKnockbacks.Count > 0)
			{
				return;
			}
			if (Hints.ImminentSpecialMode.mode == AIHints.SpecialMode.Pyretic && Hints.ImminentSpecialMode.activation <= World.FutureTime(1f))
			{
				Hints.ForceCancelCast = true;
				return;
			}
			if (Hints.ImminentSpecialMode.mode == AIHints.SpecialMode.PyreticMove && Hints.ImminentSpecialMode.activation <= World.FutureTime(1f))
			{
				return;
			}
			if (Hints.ImminentSpecialMode.mode == AIHints.SpecialMode.Freezing && Hints.ImminentSpecialMode.activation <= World.FutureTime(0.5f) && Player.PosRot == Player.PrevPosRot)
			{
				Hints.WantJump = true;
			}
		}
		if (Hints.InteractWithTarget != null)
		{
			WPos targetPos = Hints.InteractWithTarget.Position;
			Hints.GoalZones.Add((WPos p) =>
			{
				float num19 = (p - targetPos).Length();
				return (num19 <= 2.09f) ? 101 : ((num19 <= 3.5f) ? 100 : 0);
			});
		}
		if (Hints.GoalZones.Count == 0)
		{
			Actor actor = primaryTarget;
			if (actor != null && !actor.IsAlly && !actor.IsDead && Player.Statuses.Any((ActorStatus s) => RotationModuleManager.TransformationStatuses.Contains(s.ID)))
			{
				Hints.GoalZones.Add(Hints.GoalSingleTarget(primaryTarget, Player, World.Actors, 3f));
			}
		}
		bool hasValue = Player.FindStatus(SID.Spinning).HasValue;
		if (hasValue)
		{
			Hints.AddForbiddenZone(ShapeDistance.Rect(Player.Position, Player.Rotation, 5.5f, 7.5f, 7.5f), World.FutureTime(2f), 0uL);
			Hints.AddForbiddenZone(ShapeDistance.Cone(Player.Position, 100f, Player.Rotation + 180.Degrees(), 45.Degrees()), DateTime.MaxValue, 0uL);
		}
		ActorStatus? actorStatus = Player.FindStatus(SID.ThinIce);
		if (actorStatus.HasValue)
		{
			float num = (float)(int)actorStatus.GetValueOrDefault().Extra * 0.1f;
			Hints.AddForbiddenZone(ShapeDistance.Donut(Player.Position, 1f, num - 1f), World.FutureTime(2f), 0uL);
		}
		foreach (AIHints.Enemy item3 in Hints.PotentialTargets.Where((AIHints.Enemy e) => e.Actor.TargetID == Player.InstanceID))
		{
			if (item3.CanMove)
			{
				WPos? desiredPosition = item3.DesiredPosition;
				if (desiredPosition.HasValue)
				{
					WPos valueOrDefault = desiredPosition.GetValueOrDefault();
					Hints.GoalZones.Add(Hints.PullTargetToLocation(item3.Actor, valueOrDefault, Player, GCD, 0.5f, item3.Priority >= 0));
				}
			}
			Angle? desiredRotation = item3.DesiredRotation;
			if (desiredRotation.HasValue)
			{
				Angle valueOrDefault2 = desiredRotation.GetValueOrDefault();
				(item3.Actor.Position - Player.Position).Length();
				WPos origin = item3.Actor.Position + valueOrDefault2.ToDirection() * item3.Actor.HitboxRadius;
				Func<WPos, float> sh = ShapeDistance.PrecisePosition(origin, new WDir(0f, 1f), Hints.PathfindMapBounds.MapResolution, Player.Position, 0.1f);
				Hints.GoalZones.Add((WPos p) => (sh(p) >= 0f) ? 10 : 0);
			}
		}
		float moveSpeed = World.Client.MoveSpeed;
		StrategyValues.OptionRef optionRef2 = strategy.Option(Track.Destination);
		DestinationStrategy destinationStrategy = optionRef2.As<DestinationStrategy>();
		float cushionSize = strategy.Option(Track.ForbiddenZoneCushion).As<ForbiddenZoneCushionStrategy>() switch
		{
			ForbiddenZoneCushionStrategy.Small => 0.5f, 
			ForbiddenZoneCushionStrategy.Medium => 1.5f, 
			ForbiddenZoneCushionStrategy.Large => 3f, 
			_ => 0f, 
		};
		float num2 = DelaySeconds(strategy.Option(Track.DelayMovement).As<DelayMovementStrategy>());
		bool flag3 = strategy.Option(Track.SeparateDodgeDelay).As<SeparateDodgeDelayStrategy>() == SeparateDodgeDelayStrategy.Enabled;
		float num3 = DelaySeconds(strategy.Option(Track.DodgeDelayMovement).As<DelayMovementStrategy>());
		NavigationDecision navigationDecision = default;
		bool flag4 = true;
		DateTime valueOrDefault3;
		switch (destinationStrategy)
		{
		case DestinationStrategy.Pathfind:
		{
			navigationDecision = GetDecision(moveSpeed, cushionSize);
			flag4 = false;
			bool flag5 = navigationDecision.LeewaySeconds < float.MaxValue;
			float num4;
			if (flag3)
			{
				num4 = (flag5 ? num3 : num2);
			}
			else
			{
				num4 = num2;
			}
			if (flag3 && _delayMovementIsDodge != flag5)
			{
				_delayMovementIsDodge = flag5;
				TimeToMove = ((num4 > 0f) ? new DateTime?(World.FutureTime(num4)) : ((DateTime?)null));
			}
			else if (num4 > 0f)
			{
				valueOrDefault3 = TimeToMove.GetValueOrDefault();
				if (!TimeToMove.HasValue)
				{
					valueOrDefault3 = World.FutureTime(num4);
					TimeToMove = valueOrDefault3;
				}
			}
			else
			{
				TimeToMove = null;
			}
			break;
		}
		case DestinationStrategy.Explicit:
			navigationDecision = new NavigationDecision
			{
				Destination = ResolveTargetLocation(in optionRef2.Value),
				TimeToGoal = optionRef2.Value.ExpireIn
			};
			break;
		}
		if (flag4)
		{
			_lastDecision = default;
			Manager.LastPathfindMs = 0f;
			Manager.LastRasterizeMs = 0f;
		}
		if (hasValue)
		{
			if (!Hints.SpinDirection.HasValue)
			{
				WPos? desiredPosition = navigationDecision.Destination;
				if (desiredPosition.HasValue)
				{
					WPos valueOrDefault4 = desiredPosition.GetValueOrDefault();
					Hints.SpinDirection = Player.DirectionTo(valueOrDefault4).ToAngle();
				}
			}
			return;
		}
		if (!navigationDecision.Destination.HasValue)
		{
			TimeToMove = null;
			_delayMovementIsDodge = null;
			return;
		}
		valueOrDefault3 = World.CurrentTime;
		DateTime? timeToMove = TimeToMove;
		if (valueOrDefault3 < timeToMove)
		{
			return;
		}
		StrategyValues.OptionRef optionRef3 = strategy.Option(Track.Range);
		RangeStrategy rangeStrategy = optionRef3.As<RangeStrategy>();
		if (rangeStrategy != RangeStrategy.Any && Player.InCombat)
		{
			Actor actor2 = ResolveTarget(in optionRef3.Value) ?? primaryTarget;
			if (actor2 != null)
			{
				Role role = Player.Role;
				flag = ((role == Role.Tank || role == Role.Melee) ? true : false);
				float num5 = (flag ? 3f : 25f);
				WDir wDir = navigationDecision.Destination.Value - actor2.Position;
				float num6 = Player.HitboxRadius + actor2.HitboxRadius + num5 - 0.15f;
				float num7 = wDir.Length();
				if (num7 > num6)
				{
					WPos wPos = actor2.Position + num6 / num7 * wDir;
					float num8 = (num7 - num6) / moveSpeed;
					switch (rangeStrategy)
					{
					case RangeStrategy.MaxRange:
						navigationDecision.Destination = wPos;
						navigationDecision.LeewaySeconds -= num8;
						break;
					case RangeStrategy.GreedGCDExplicit:
					case RangeStrategy.GreedLastMomentExplicit:
						navigationDecision.LeewaySeconds = optionRef2.Value.ExpireIn - num8;
						if (navigationDecision.LeewaySeconds > ((rangeStrategy == RangeStrategy.GreedGCDExplicit) ? GCD : 0f))
						{
							navigationDecision.Destination = wPos;
						}
						break;
					case RangeStrategy.GreedAutomatic:
					{
						int index = CtxInactive.Map.GridToIndex(CtxInactive.Map.WorldToGrid(wPos));
						int startNodeIndex = CtxInactive.ThetaStar.StartNodeIndex;
						if (navigationDecision.LeewaySeconds > 0f)
						{
							if (CtxInactive.Map.PixelMaxG.BoundSafeAt(index, 0f) >= CtxInactive.Map.PixelMaxG.BoundSafeAt(startNodeIndex, 0f))
							{
								navigationDecision.Destination = wPos;
							}
							else if (Player.DistanceToHitbox(primaryTarget) <= num6)
							{
								navigationDecision.Destination = Player.Position;
							}
						}
						break;
					}
					}
				}
			}
		}
		Map map = CtxInactive.Map;
		(int x, int y) tuple = map.WorldToGrid(Player.Position);
		int item = tuple.x;
		int item2 = tuple.y;
		int num9 = map.GridToIndex(item, item2);
		if (map.PixelMaxG[num9] >= 0f && map.PixelMaxG[num9] < map.MaxG)
		{
			int num10 = map.GridToIndex(item - 1, item2);
			int num11 = map.GridToIndex(item + 1, item2);
			int num12 = map.GridToIndex(item, item2 - 1);
			int num13 = map.GridToIndex(item, item2 + 1);
			if (map.PixelMaxG[num10] < 0f && map.PixelMaxG[num11] < 0f && map.PixelMaxG[num12] < 0f && map.PixelMaxG[num13] < 0f)
			{
				(int, int)[] array = new (int, int)[4]
				{
					(-1, -1),
					(-1, 1),
					(1, 1),
					(1, -1)
				};
				for (int num14 = 0; num14 < array.Length; num14++)
				{
					var (num15, num16) = array[num14];
					if (map.PixelMaxG[map.GridToIndex(item + num15, item2 + num16)] >= 0f)
					{
						Hints.ForcedMovement = new Vector3(num15, 0f, num16);
						return;
					}
				}
			}
		}
		WDir dir = navigationDecision.Destination.Value - Player.Position;
		float num17 = dir.LengthSq();
		if (num17 <= 0.01f)
		{
			Hints.ForcedMovement = null;
			return;
		}
		if (flag2 && Hints.ImminentSpecialMode.mode == AIHints.SpecialMode.Misdirection && Hints.ImminentSpecialMode.activation <= World.CurrentTime)
		{
			Angle angle = 30.Degrees();
			bool flag6 = World.Client.ForcedMovementDirection.AlmostEqual(Angle.FromDirection(dir), angle.Rad);
			if (flag6 && destinationStrategy == DestinationStrategy.Pathfind)
			{
				flag6 = CalculateUnobstructedPathLength(World.Client.ForcedMovementDirection) >= Math.Min(4f, num17);
			}
			Hints.ForcedMovement = (flag6 ? World.Client.ForcedMovementDirection.ToDirection().ToVec3() : default(Vector3));
		}
		else
		{
			flag = Player.CastInfo == null || Player.CastInfo.EventHappened;
			if (!flag)
			{
				bool flag7 = ((castStrategy == CastStrategy.DropMove || castStrategy == CastStrategy.DropInstants) ? true : false);
				flag = flag7;
			}
			bool flag8 = flag;
			Hints.ForcedMovement = (flag8 ? dir.ToVec3() : default(Vector3));
		}
		float val = castStrategy switch
		{
			CastStrategy.Leeway => navigationDecision.LeewaySeconds, 
			CastStrategy.Explicit => optionRef.Value.ExpireIn, 
			CastStrategy.Greedy => float.MaxValue, 
			_ => 0f, 
		};
		Hints.MaxCastTime = Math.Max(0f, Math.Min(Hints.MaxCastTime, val));
		Hints.ForceCancelCast |= castStrategy == CastStrategy.DropMove;
		if (castStrategy != CastStrategy.Leeway)
		{
			return;
		}
		ActorCastInfo castInfo = Player.CastInfo;
		if ((object)castInfo != null)
		{
			float num18 = Math.Max(0f, castInfo.RemainingTime - 0.5f);
			if (Hints.MaxCastTime < num18)
			{
				Hints.ForceCancelCast = true;
				Hints.ForcedMovement = dir.ToVec3();
			}
		}
	}

	private float CalculateUnobstructedPathLength(Angle dir)
	{
		(int, int) tuple = CtxInactive.Map.WorldToGrid(Player.Position);
		if (!CtxInactive.Map.InBounds(tuple.Item1, tuple.Item2))
		{
			return 0f;
		}
		(int, int) tuple2 = CtxInactive.Map.WorldToGrid(Player.Position + 100f * dir.ToDirection());
		float num = CtxInactive.Map.PixelMaxG[CtxInactive.Map.GridToIndex(tuple.Item1, tuple.Item2)];
		foreach (var item in CtxInactive.Map.EnumeratePixelsInLine(tuple.Item1, tuple.Item2, tuple2.Item1, tuple2.Item2))
		{
			if (!CtxInactive.Map.InBounds(item.x, item.y) || CtxInactive.Map.PixelMaxG[CtxInactive.Map.GridToIndex(item.x, item.y)] < num)
			{
				return (CtxInactive.Map.GridToWorld(item.x, item.y, 0.5f, 0.5f) - Player.Position).LengthSq();
			}
		}
		return float.MaxValue;
	}
}
