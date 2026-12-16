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

	private Context CtxActive = new Context();

	private Context CtxInactive = new Context();

	public const float MeleeRange = 3f;

	public const float CasterRange = 25f;

	private const float SpinningLookahead = 5.5f;

	private Task<NavigationDecision> _decisionTask = Task.FromResult<NavigationDecision>(default);

	private NavigationDecision _lastDecision;

	private DateTime? TimeToMove;

	private bool? _delayMovementIsDodge;

	public static RotationModuleDefinition Definition()
	{
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0090: Unknown result type (might be due to invalid IL or missing references)
		//IL_0095: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00da: Unknown result type (might be due to invalid IL or missing references)
		//IL_00df: Unknown result type (might be due to invalid IL or missing references)
		//IL_0100: Unknown result type (might be due to invalid IL or missing references)
		//IL_0105: Unknown result type (might be due to invalid IL or missing references)
		//IL_0126: Unknown result type (might be due to invalid IL or missing references)
		//IL_012b: Unknown result type (might be due to invalid IL or missing references)
		//IL_014c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0151: Unknown result type (might be due to invalid IL or missing references)
		//IL_0172: Unknown result type (might be due to invalid IL or missing references)
		//IL_0177: Unknown result type (might be due to invalid IL or missing references)
		//IL_0198: Unknown result type (might be due to invalid IL or missing references)
		//IL_019e: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01be: Unknown result type (might be due to invalid IL or missing references)
		//IL_01df: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0205: Unknown result type (might be due to invalid IL or missing references)
		//IL_020a: Unknown result type (might be due to invalid IL or missing references)
		//IL_022b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0230: Unknown result type (might be due to invalid IL or missing references)
		//IL_0251: Unknown result type (might be due to invalid IL or missing references)
		//IL_0256: Unknown result type (might be due to invalid IL or missing references)
		//IL_0277: Unknown result type (might be due to invalid IL or missing references)
		//IL_027c: Unknown result type (might be due to invalid IL or missing references)
		//IL_029d: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_02c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_02c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_02cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_030a: Unknown result type (might be due to invalid IL or missing references)
		//IL_030f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0330: Unknown result type (might be due to invalid IL or missing references)
		//IL_0336: Unknown result type (might be due to invalid IL or missing references)
		//IL_0338: Unknown result type (might be due to invalid IL or missing references)
		//IL_033d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0351: Unknown result type (might be due to invalid IL or missing references)
		//IL_0356: Unknown result type (might be due to invalid IL or missing references)
		//IL_0377: Unknown result type (might be due to invalid IL or missing references)
		//IL_037c: Unknown result type (might be due to invalid IL or missing references)
		//IL_039d: Unknown result type (might be due to invalid IL or missing references)
		//IL_03a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_03e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_03f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_03f6: Unknown result type (might be due to invalid IL or missing references)
		//IL_040a: Unknown result type (might be due to invalid IL or missing references)
		//IL_040f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0430: Unknown result type (might be due to invalid IL or missing references)
		//IL_0435: Unknown result type (might be due to invalid IL or missing references)
		//IL_0456: Unknown result type (might be due to invalid IL or missing references)
		//IL_045b: Unknown result type (might be due to invalid IL or missing references)
		//IL_047c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0482: Unknown result type (might be due to invalid IL or missing references)
		//IL_0484: Unknown result type (might be due to invalid IL or missing references)
		//IL_0489: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_04cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_04d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_04f2: Unknown result type (might be due to invalid IL or missing references)
		//IL_04f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_04fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_0513: Unknown result type (might be due to invalid IL or missing references)
		//IL_0518: Unknown result type (might be due to invalid IL or missing references)
		//IL_0539: Unknown result type (might be due to invalid IL or missing references)
		//IL_053e: Unknown result type (might be due to invalid IL or missing references)
		//IL_055f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0564: Unknown result type (might be due to invalid IL or missing references)
		//IL_0585: Unknown result type (might be due to invalid IL or missing references)
		//IL_058a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0590: Unknown result type (might be due to invalid IL or missing references)
		//IL_0597: Expected Obj, but got Unknown
		RotationModuleDefinition val = new RotationModuleDefinition("自动移动", "根据寻路或显式坐标自动移动角色。", "AI", "veyn", (RotationModuleQuality)3, new BitMask(ulong.MaxValue), 1000, 1, (RotationModuleOrder)3, (Type)null, true, (PvPCompatibility)2, false);
		DefineRef val2 = val.Define<Track>(Track.Destination);
		val2.As<DestinationStrategy>("Destination", "目的地", 30f, (Type)null).AddOption(DestinationStrategy.None, "不自动移动", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null).AddOption(DestinationStrategy.Pathfind, "使用标准寻路寻找最佳位置", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(DestinationStrategy.Explicit, "移动到指定地点", 0f, 0f, (ActionTargets)128, 1, int.MaxValue, 3000f, (string)null);
		DefineRef val3 = val.Define<Track>(Track.Range);
		val3.As<RangeStrategy>("Range", "距离", 20f, (Type)null).AddOption(RangeStrategy.Any, "直接前往目的地", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null).AddOption(RangeStrategy.MaxRange, "停留在离目的地最近目标的最大有效攻击距离内", 0f, 0f, (ActionTargets)8, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(RangeStrategy.GreedGCDExplicit, "保持在有效攻击距离内直到最后一个 GCD；确保在计划条目结束前到达目的地", 0f, 0f, (ActionTargets)8, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(RangeStrategy.GreedLastMomentExplicit, "保持在有效攻击距离内直到最后可能时刻；确保在计划条目结束前到达目的地", 0f, 0f, (ActionTargets)8, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(RangeStrategy.GreedAutomatic, "尽可能久地保持在有效攻击距离内；尝试在机制判定前到达安全位置", 0f, 0f, (ActionTargets)8, 1, int.MaxValue, 3000f, (string)null);
		DefineRef val4 = val.Define<Track>(Track.Cast);
		val4.As<CastStrategy>("Cast", "读条", 10f, (Type)null).AddOption(CastStrategy.Leeway, "只要有足够时间到达安全位置，就继续滑步读条", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null).AddOption(CastStrategy.Explicit, "只要有足够时间在计划条目结束前到达目的地，就继续滑步读条", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(CastStrategy.Greedy, "不要停止读条，即使有被 AoE 擦到的风险", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(CastStrategy.FinishMove, "当前读条结束后立即开始移动，到达目的地前使用瞬发技能", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(CastStrategy.DropMove, "尽快开始移动，必要时打断读条，到达目的地前使用瞬发技能", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(CastStrategy.FinishInstants, "当前读条结束后不再使用任何读条技能", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(CastStrategy.DropInstants, "不读条，必要时打断当前读条", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null);
		DefineRef val5 = val.Define<Track>(Track.SpecialModes);
		val5.As<SpecialModesStrategy>("SpecialModes", "特殊", -1f, (Type)null).AddOption(SpecialModesStrategy.Automatic, "自动处理特殊条件（击退、热病等）", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null).AddOption(SpecialModesStrategy.Ignore, "忽略所有特殊条件（击退、热病等）", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null);
		DefineRef val6 = val.Define<Track>(Track.ForbiddenZoneCushion);
		val6.As<ForbiddenZoneCushionStrategy>("ForbiddenZoneCushion", "过度躲避", 25f, (Type)null).AddOption(ForbiddenZoneCushionStrategy.None, "寻路时不使用任何缓冲距离", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null).AddOption(ForbiddenZoneCushionStrategy.Small, "优先与禁区保持 0.5y 距离", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(ForbiddenZoneCushionStrategy.Medium, "优先与禁区保持 1.5y 距离", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(ForbiddenZoneCushionStrategy.Large, "优先与禁区保持 3y 距离", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null);
		DefineRef val7 = val.Define<Track>(Track.DelayMovement);
		val7.As<DelayMovementStrategy>("DelayMovement", "延迟移动", 9f, (Type)null).AddOption(DelayMovementStrategy.None, "不延迟移动", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null).AddOption(DelayMovementStrategy.Short, "延迟移动 0.5 秒", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(DelayMovementStrategy.Long, "延迟移动 1 秒", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null);
		DefineRef val8 = val.Define<Track>(Track.SeparateDodgeDelay);
		val8.As<SeparateDodgeDelayStrategy>("SeparateDodgeDelay", "单独设置躲避延迟", 8f, typeof(DefaultOffRenderer)).AddOption(SeparateDodgeDelayStrategy.Disabled, "禁用", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null).AddOption(SeparateDodgeDelayStrategy.Enabled, "启用", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null);
		DefineRef val9 = val.Define<Track>(Track.DodgeDelayMovement);
		val9.As<DelayMovementStrategy>("DodgeDelayMovement", "躲避延迟移动", 7f, (Type)null).AddOption(DelayMovementStrategy.None, "不延迟躲避移动", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null).AddOption(DelayMovementStrategy.Short, "延迟躲避移动 0.5 秒", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.AddOption(DelayMovementStrategy.Long, "延迟躲避移动 1 秒", 0f, 0f, (ActionTargets)0, 1, int.MaxValue, 3000f, (string)null)
			.VisibleWhen<Track>(Track.SeparateDodgeDelay, 1);
		return val;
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
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0104: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e2: Unknown result type (might be due to invalid IL or missing references)
		if (_decisionTask.IsCompletedSuccessfully)
		{
			_lastDecision = _decisionTask.Result;
			base.Manager.LastRasterizeMs = (float)_lastDecision.RasterizeTime.TotalMilliseconds;
			base.Manager.LastPathfindMs = (float)_lastDecision.PathfindTime.TotalMilliseconds;
		}
		if (_decisionTask.IsCompleted)
		{
			AggregateException exception = _decisionTask.Exception;
			if (exception != null)
			{
				Service.Log($"exception during pathfind: {exception}", Array.Empty<object>());
			}
			Context ctxActive = CtxActive;
			Context ctxInactive = CtxInactive;
			CtxInactive = ctxActive;
			CtxActive = ctxInactive;
			_decisionTask = NavigationDecision.BuildAsync(CtxActive, ((RotationModule)this).World.CurrentTime, ((RotationModule)this).Hints, base.Player.Position, speed, ((RotationModule)this).World.Network.LastRTT, cushionSize);
		}
		return _lastDecision;
	}

	public override void Execute(StrategyValues strategy, ref Actor? primaryTarget, float estimatedAnimLockDelay, bool isMoving)
	{
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		//IL_0059: Invalid comparison between Unknown and I4
		//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0062: Invalid comparison between Unknown and I4
		//IL_00c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0139: Unknown result type (might be due to invalid IL or missing references)
		//IL_013e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0286: Unknown result type (might be due to invalid IL or missing references)
		//IL_028b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0173: Unknown result type (might be due to invalid IL or missing references)
		//IL_0179: Invalid comparison between Unknown and I4
		//IL_01c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c6: Invalid comparison between Unknown and I4
		//IL_038c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0397: Unknown result type (might be due to invalid IL or missing references)
		//IL_03d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_03e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_03f2: Unknown result type (might be due to invalid IL or missing references)
		//IL_03f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0201: Unknown result type (might be due to invalid IL or missing references)
		//IL_0207: Invalid comparison between Unknown and I4
		//IL_0439: Unknown result type (might be due to invalid IL or missing references)
		//IL_043e: Unknown result type (might be due to invalid IL or missing references)
		//IL_045c: Unknown result type (might be due to invalid IL or missing references)
		//IL_062c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0631: Unknown result type (might be due to invalid IL or missing references)
		//IL_063f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0644: Unknown result type (might be due to invalid IL or missing references)
		//IL_053e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0543: Unknown result type (might be due to invalid IL or missing references)
		//IL_0553: Unknown result type (might be due to invalid IL or missing references)
		//IL_055e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0563: Unknown result type (might be due to invalid IL or missing references)
		//IL_0568: Unknown result type (might be due to invalid IL or missing references)
		//IL_0579: Unknown result type (might be due to invalid IL or missing references)
		//IL_0580: Unknown result type (might be due to invalid IL or missing references)
		//IL_0591: Unknown result type (might be due to invalid IL or missing references)
		//IL_0596: Unknown result type (might be due to invalid IL or missing references)
		//IL_059b: Unknown result type (might be due to invalid IL or missing references)
		//IL_059f: Unknown result type (might be due to invalid IL or missing references)
		//IL_05ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_05c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_04de: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_04fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_069b: Unknown result type (might be due to invalid IL or missing references)
		//IL_06a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_06b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_06b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_06c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_06ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_06e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0703: Unknown result type (might be due to invalid IL or missing references)
		//IL_0708: Unknown result type (might be due to invalid IL or missing references)
		//IL_070d: Unknown result type (might be due to invalid IL or missing references)
		//IL_080a: Unknown result type (might be due to invalid IL or missing references)
		//IL_081a: Unknown result type (might be due to invalid IL or missing references)
		//IL_082b: Unknown result type (might be due to invalid IL or missing references)
		//IL_083c: Unknown result type (might be due to invalid IL or missing references)
		//IL_083e: Unknown result type (might be due to invalid IL or missing references)
		//IL_084d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0893: Unknown result type (might be due to invalid IL or missing references)
		//IL_08aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_08af: Unknown result type (might be due to invalid IL or missing references)
		//IL_08bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_08bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_08c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_08c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0940: Unknown result type (might be due to invalid IL or missing references)
		//IL_0945: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b96: Unknown result type (might be due to invalid IL or missing references)
		//IL_0dbb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0dc6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0dcb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0dd0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0e0a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0e10: Invalid comparison between Unknown and I4
		//IL_098c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0991: Unknown result type (might be due to invalid IL or missing references)
		//IL_0993: Unknown result type (might be due to invalid IL or missing references)
		//IL_0996: Invalid comparison between Unknown and I4
		//IL_099b: Unknown result type (might be due to invalid IL or missing references)
		//IL_099e: Invalid comparison between Unknown and I4
		//IL_0e3c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0e41: Unknown result type (might be due to invalid IL or missing references)
		//IL_0e53: Unknown result type (might be due to invalid IL or missing references)
		//IL_0e55: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ecc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ed1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0e83: Unknown result type (might be due to invalid IL or missing references)
		//IL_09cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_09d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_09d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_09de: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a12: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a1c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a1e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a23: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a28: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a54: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a74: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a88: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ad5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0af5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f8d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f9b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b45: Unknown result type (might be due to invalid IL or missing references)
		//IL_0aae: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b72: Unknown result type (might be due to invalid IL or missing references)
		if (((RotationModule)this).Hints.ForcedMovement.HasValue || ((RotationModule)this).World.Client.Flying)
		{
			return;
		}
		BossModule activeModule = ((RotationModule)this).Bossmods.ActiveModule;
		bool flag;
		if (activeModule != null)
		{
			Info info = activeModule.Info;
			if (info != null)
			{
				Category category = info.Category;
				if ((int)category == 1 || (int)category == 11)
				{
					StateMachine stateMachine = activeModule.StateMachine;
					if (stateMachine != null && stateMachine.ActivePhase != null)
					{
						flag = true;
						goto IL_008d;
					}
				}
			}
		}
		flag = false;
		goto IL_008d;
		IL_008d:
		WDir val;
		if (flag && !activeModule.Arena.InBounds(base.Player.Position))
		{
			AIHints hints = ((RotationModule)this).Hints;
			val = base.Player.DirectionTo(activeModule.Arena.Center);
			hints.ForcedMovement = val.ToVec3(0f);
			return;
		}
		OptionRef val2 = strategy.Option<Track>(Track.Cast);
		CastStrategy castStrategy = val2.As<CastStrategy>();
		if ((uint)(castStrategy - 5) <= 1u)
		{
			((RotationModule)this).Hints.MaxCastTime = 0f;
			AIHints hints2 = ((RotationModule)this).Hints;
			hints2.ForceCancelCast |= castStrategy == CastStrategy.DropInstants;
		}
		OptionRef val3 = strategy.Option<Track>(Track.SpecialModes);
		bool flag2 = val3.As<SpecialModesStrategy>() == SpecialModesStrategy.Automatic;
		if (flag2)
		{
			if (base.Player.PendingKnockbacks.Count > 0)
			{
				return;
			}
			if ((int)((RotationModule)this).Hints.ImminentSpecialMode.Item1 == 1 && ((RotationModule)this).Hints.ImminentSpecialMode.Item2 <= ((RotationModule)this).World.FutureTime(1f))
			{
				((RotationModule)this).Hints.ForceCancelCast = true;
				return;
			}
			if ((int)((RotationModule)this).Hints.ImminentSpecialMode.Item1 == 4 && ((RotationModule)this).Hints.ImminentSpecialMode.Item2 <= ((RotationModule)this).World.FutureTime(1f))
			{
				return;
			}
			if ((int)((RotationModule)this).Hints.ImminentSpecialMode.Item1 == 2 && ((RotationModule)this).Hints.ImminentSpecialMode.Item2 <= ((RotationModule)this).World.FutureTime(0.5f) && base.Player.PosRot == base.Player.PrevPosRot)
			{
				((RotationModule)this).Hints.WantJump = true;
			}
		}
		if (((RotationModule)this).Hints.InteractWithTarget != null)
		{
			WPos targetPos = ((RotationModule)this).Hints.InteractWithTarget.Position;
			((RotationModule)this).Hints.GoalZones.Add((WPos p) =>
			{
				//IL_0000: Unknown result type (might be due to invalid IL or missing references)
				//IL_0002: Unknown result type (might be due to invalid IL or missing references)
				//IL_0007: Unknown result type (might be due to invalid IL or missing references)
				//IL_000c: Unknown result type (might be due to invalid IL or missing references)
				WDir val16 = p - targetPos;
				float num20 = val16.Length();
				return (num20 <= 2.09f) ? 101 : ((num20 <= 3.5f) ? 100 : 0);
			});
		}
		if (((RotationModule)this).Hints.GoalZones.Count == 0)
		{
			Actor val4 = primaryTarget;
			if (val4 != null && !val4.IsAlly && !val4.IsDead && base.Player.Statuses.Any((ActorStatus s) => RotationModuleManager.TransformationStatuses.Contains(s.ID)))
			{
				((RotationModule)this).Hints.GoalZones.Add(((RotationModule)this).Hints.GoalSingleTarget(primaryTarget, base.Player, ((RotationModule)this).World.Actors, 3f, 1f));
			}
		}
		bool hasValue = base.Player.FindStatus<SID>(SID.Spinning, (DateTime?)null).HasValue;
		if (hasValue)
		{
			((RotationModule)this).Hints.AddForbiddenZone(ShapeDistance.Rect(base.Player.Position, base.Player.Rotation, 5.5f, 7.5f, 7.5f), ((RotationModule)this).World.FutureTime(2f), 0uL);
			((RotationModule)this).Hints.AddForbiddenZone(ShapeDistance.Cone(base.Player.Position, 100f, base.Player.Rotation + AngleExtensions.Degrees(180), AngleExtensions.Degrees(45)), DateTime.MaxValue, 0uL);
		}
		Nullable val5 = base.Player.FindStatus<SID>(SID.ThinIce, (DateTime?)null);
		if (val5.HasValue)
		{
			ActorStatus valueOrDefault = val5.GetValueOrDefault();
			float num = (float)(int)valueOrDefault.Extra * 0.1f;
			((RotationModule)this).Hints.AddForbiddenZone(ShapeDistance.Donut(base.Player.Position, 1f, num - 1f), ((RotationModule)this).World.FutureTime(2f), 0uL);
		}
		foreach (Enemy item3 in ((RotationModule)this).Hints.PotentialTargets.Where((Enemy e) => e.Actor.TargetID == base.Player.InstanceID))
		{
			if (item3.CanMove)
			{
				Nullable desiredPosition = item3.DesiredPosition;
				if (desiredPosition.HasValue)
				{
					WPos valueOrDefault2 = desiredPosition.GetValueOrDefault();
					((RotationModule)this).Hints.GoalZones.Add(((RotationModule)this).Hints.PullTargetToLocation(item3.Actor, valueOrDefault2, base.Player, ((RotationModule)this).GCD, 0.5f, item3.Priority >= 0));
				}
			}
			Nullable desiredRotation = item3.DesiredRotation;
			if (desiredRotation.HasValue)
			{
				Angle valueOrDefault3 = desiredRotation.GetValueOrDefault();
				val = item3.Actor.Position - base.Player.Position;
				val.Length();
				WPos val6 = item3.Actor.Position + valueOrDefault3.ToDirection() * item3.Actor.HitboxRadius;
				Func<WPos, float> sh = ShapeDistance.PrecisePosition(val6, new WDir(0f, 1f), ((RotationModule)this).Hints.PathfindMapBounds.MapResolution, base.Player.Position, 0.1f);
				((RotationModule)this).Hints.GoalZones.Add((WPos p) =>
				{
					//IL_0006: Unknown result type (might be due to invalid IL or missing references)
					return (sh(p) >= 0f) ? 10 : 0;
				});
			}
		}
		float moveSpeed = ((RotationModule)this).World.Client.MoveSpeed;
		OptionRef val7 = strategy.Option<Track>(Track.Destination);
		DestinationStrategy destinationStrategy = val7.As<DestinationStrategy>();
		val3 = strategy.Option<Track>(Track.ForbiddenZoneCushion);
		float cushionSize = val3.As<ForbiddenZoneCushionStrategy>() switch
		{
			ForbiddenZoneCushionStrategy.Small => 0.5f, 
			ForbiddenZoneCushionStrategy.Medium => 1.5f, 
			ForbiddenZoneCushionStrategy.Large => 3f, 
			_ => 0f, 
		};
		val3 = strategy.Option<Track>(Track.DelayMovement);
		float num2 = DelaySeconds(val3.As<DelayMovementStrategy>());
		val3 = strategy.Option<Track>(Track.SeparateDodgeDelay);
		bool flag3 = val3.As<SeparateDodgeDelayStrategy>() == SeparateDodgeDelayStrategy.Enabled;
		val3 = strategy.Option<Track>(Track.DodgeDelayMovement);
		float num3 = DelaySeconds(val3.As<DelayMovementStrategy>());
		NavigationDecision val8 = default;
		bool flag4 = true;
		DateTime valueOrDefault4;
		switch (destinationStrategy)
		{
		case DestinationStrategy.Pathfind:
		{
			val8 = GetDecision(moveSpeed, cushionSize);
			flag4 = false;
			bool flag5 = val8.LeewaySeconds < float.MaxValue;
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
				TimeToMove = ((num4 > 0f) ? new DateTime?(((RotationModule)this).World.FutureTime(num4)) : ((DateTime?)null));
			}
			else if (num4 > 0f)
			{
				valueOrDefault4 = TimeToMove.GetValueOrDefault();
				if (!TimeToMove.HasValue)
				{
					valueOrDefault4 = ((RotationModule)this).World.FutureTime(num4);
					TimeToMove = valueOrDefault4;
				}
			}
			else
			{
				TimeToMove = null;
			}
			break;
		}
		case DestinationStrategy.Explicit:
			val8 = new NavigationDecision
			{
				Destination = ((RotationModule)this).ResolveTargetLocation(ref val7.Value),
				TimeToGoal = ((StrategyValue)val7.Value).ExpireIn
			};
			break;
		}
		if (flag4)
		{
			_lastDecision = default;
			base.Manager.LastPathfindMs = 0f;
			base.Manager.LastRasterizeMs = 0f;
		}
		if (hasValue)
		{
			if (!((RotationModule)this).Hints.SpinDirection.HasValue)
			{
				Nullable desiredPosition = val8.Destination;
				if (desiredPosition.HasValue)
				{
					WPos valueOrDefault5 = desiredPosition.GetValueOrDefault();
					AIHints hints3 = ((RotationModule)this).Hints;
					val = base.Player.DirectionTo(valueOrDefault5);
					hints3.SpinDirection = val.ToAngle();
				}
			}
			return;
		}
		if (!val8.Destination.HasValue)
		{
			TimeToMove = null;
			_delayMovementIsDodge = null;
			return;
		}
		valueOrDefault4 = ((RotationModule)this).World.CurrentTime;
		DateTime? timeToMove = TimeToMove;
		if (valueOrDefault4 < timeToMove)
		{
			return;
		}
		OptionRef val9 = strategy.Option<Track>(Track.Range);
		RangeStrategy rangeStrategy = val9.As<RangeStrategy>();
		if (rangeStrategy != RangeStrategy.Any && base.Player.InCombat)
		{
			Actor val10 = ((RotationModule)this).ResolveTarget(ref val9.Value) ?? primaryTarget;
			if (val10 != null)
			{
				Role role = base.Player.Role;
				flag = (((int)role == 1 || (int)role == 3) ? true : false);
				float num5 = (flag ? 3f : 25f);
				WDir val11 = val8.Destination.Value - val10.Position;
				float num6 = base.Player.HitboxRadius + val10.HitboxRadius + num5 - 0.15f;
				float num7 = val11.Length();
				if (num7 > num6)
				{
					WPos val12 = val10.Position + num6 / num7 * val11;
					float num8 = (num7 - num6) / moveSpeed;
					switch (rangeStrategy)
					{
					case RangeStrategy.MaxRange:
						val8.Destination = val12;
						val8.LeewaySeconds -= num8;
						break;
					case RangeStrategy.GreedGCDExplicit:
					case RangeStrategy.GreedLastMomentExplicit:
						val8.LeewaySeconds = ((StrategyValue)val7.Value).ExpireIn - num8;
						if (val8.LeewaySeconds > ((rangeStrategy == RangeStrategy.GreedGCDExplicit) ? ((RotationModule)this).GCD : 0f))
						{
							val8.Destination = val12;
						}
						break;
					case RangeStrategy.GreedAutomatic:
					{
						int num9 = CtxInactive.Map.GridToIndex(CtxInactive.Map.WorldToGrid(val12));
						int startNodeIndex = CtxInactive.ThetaStar.StartNodeIndex;
						if (val8.LeewaySeconds > 0f)
						{
							if (Utils.BoundSafeAt<float>(CtxInactive.Map.PixelMaxG, num9, 0f) >= Utils.BoundSafeAt<float>(CtxInactive.Map.PixelMaxG, startNodeIndex, 0f))
							{
								val8.Destination = val12;
							}
							else if (base.Player.DistanceToHitbox(primaryTarget) <= num6)
							{
								val8.Destination = base.Player.Position;
							}
						}
						break;
					}
					}
				}
			}
		}
		Map map = CtxInactive.Map;
		(int, int) tuple = map.WorldToGrid(base.Player.Position);
		int item = tuple.Item1;
		int item2 = tuple.Item2;
		int num10 = map.GridToIndex(item, item2);
		if (map.Width >= 3 && map.Height >= 3 && item > 0 && item < map.Width - 1 && item2 > 0 && item2 < map.Height - 1 && map.PixelMaxG != null && map.PixelMaxG.LongLength >= (long)map.Width * (long)map.Height && map.PixelMaxG[num10] >= 0f && map.PixelMaxG[num10] < map.MaxG)
		{
			int num11 = map.GridToIndex(item - 1, item2);
			int num12 = map.GridToIndex(item + 1, item2);
			int num13 = map.GridToIndex(item, item2 - 1);
			int num14 = map.GridToIndex(item, item2 + 1);
			if (map.PixelMaxG[num11] < 0f && map.PixelMaxG[num12] < 0f && map.PixelMaxG[num13] < 0f && map.PixelMaxG[num14] < 0f)
			{
				(int, int)[] array = new (int, int)[4]
				{
					(-1, -1),
					(-1, 1),
					(1, 1),
					(1, -1)
				};
				for (int num15 = 0; num15 < array.Length; num15++)
				{
					var (num16, num17) = array[num15];
					if (map.PixelMaxG[map.GridToIndex(item + num16, item2 + num17)] >= 0f)
					{
						((RotationModule)this).Hints.ForcedMovement = new Vector3(num16, 0f, num17);
						return;
					}
				}
			}
		}
		WDir val13 = val8.Destination.Value - base.Player.Position;
		float num18 = val13.LengthSq();
		if (num18 <= 0.01f)
		{
			((RotationModule)this).Hints.ForcedMovement = null;
			return;
		}
		if (flag2 && (int)((RotationModule)this).Hints.ImminentSpecialMode.Item1 == 3 && ((RotationModule)this).Hints.ImminentSpecialMode.Item2 <= ((RotationModule)this).World.CurrentTime)
		{
			Angle val14 = AngleExtensions.Degrees(30);
			bool flag6 = ((RotationModule)this).World.Client.ForcedMovementDirection.AlmostEqual(Angle.FromDirection(val13), val14.Rad);
			if (flag6 && destinationStrategy == DestinationStrategy.Pathfind)
			{
				flag6 = CalculateUnobstructedPathLength(((RotationModule)this).World.Client.ForcedMovementDirection) >= Math.Min(4f, num18);
			}
			AIHints hints4 = ((RotationModule)this).Hints;
			Vector3 value;
			if (!flag6)
			{
				value = default;
			}
			else
			{
				val = ((RotationModule)this).World.Client.ForcedMovementDirection.ToDirection();
				value = val.ToVec3(0f);
			}
			hints4.ForcedMovement = value;
		}
		else
		{
			flag = base.Player.CastInfo == (ActorCastInfo)null || base.Player.CastInfo.EventHappened;
			if (!flag)
			{
				bool flag7 = ((castStrategy == CastStrategy.DropMove || castStrategy == CastStrategy.DropInstants) ? true : false);
				flag = flag7;
			}
			bool flag8 = flag;
			((RotationModule)this).Hints.ForcedMovement = (flag8 ? val13.ToVec3(0f) : default(Vector3));
		}
		float val15 = castStrategy switch
		{
			CastStrategy.Leeway => val8.LeewaySeconds, 
			CastStrategy.Explicit => ((StrategyValue)val2.Value).ExpireIn, 
			CastStrategy.Greedy => float.MaxValue, 
			_ => 0f, 
		};
		((RotationModule)this).Hints.MaxCastTime = Math.Max(0f, Math.Min(((RotationModule)this).Hints.MaxCastTime, val15));
		AIHints hints5 = ((RotationModule)this).Hints;
		hints5.ForceCancelCast |= castStrategy == CastStrategy.DropMove;
		if (castStrategy != CastStrategy.Leeway)
		{
			return;
		}
		ActorCastInfo castInfo = base.Player.CastInfo;
		if (castInfo != null)
		{
			float num19 = Math.Max(0f, castInfo.RemainingTime - 0.5f);
			if (((RotationModule)this).Hints.MaxCastTime < num19)
			{
				((RotationModule)this).Hints.ForceCancelCast = true;
				((RotationModule)this).Hints.ForcedMovement = val13.ToVec3(0f);
			}
		}
	}

	private float CalculateUnobstructedPathLength(Angle dir)
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_0067: Unknown result type (might be due to invalid IL or missing references)
		//IL_0150: Unknown result type (might be due to invalid IL or missing references)
		//IL_015b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0160: Unknown result type (might be due to invalid IL or missing references)
		//IL_0165: Unknown result type (might be due to invalid IL or missing references)
		(int, int) tuple = CtxInactive.Map.WorldToGrid(base.Player.Position);
		if (!CtxInactive.Map.InBounds(tuple.Item1, tuple.Item2))
		{
			return 0f;
		}
		(int, int) tuple2 = CtxInactive.Map.WorldToGrid(base.Player.Position + 100f * dir.ToDirection());
		float num = CtxInactive.Map.PixelMaxG[CtxInactive.Map.GridToIndex(tuple.Item1, tuple.Item2)];
		foreach (var item in CtxInactive.Map.EnumeratePixelsInLine(tuple.Item1, tuple.Item2, tuple2.Item1, tuple2.Item2))
		{
			if (!CtxInactive.Map.InBounds(item.Item1, item.Item2) || CtxInactive.Map.PixelMaxG[CtxInactive.Map.GridToIndex(item.Item1, item.Item2)] < num)
			{
				WDir val = CtxInactive.Map.GridToWorld(item.Item1, item.Item2, 0.5f, 0.5f) - base.Player.Position;
				return val.LengthSq();
			}
		}
		return float.MaxValue;
	}
}
