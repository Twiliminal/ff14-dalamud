using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace BossMod.Pathfinding;

public struct NavigationDecision
{
	public class Context
	{
		public List<float> ScratchG = new List<float>();

		public BitArray ScratchD = new BitArray(0);

		public Map Map = new Map();

		public ThetaStar ThetaStar = new ThetaStar();
	}

	public WPos? Destination;

	public WPos? NextWaypoint;

	public float LeewaySeconds;

	public float TimeToGoal;

	public TimeSpan RasterizeTime;

	public TimeSpan PathfindTime;

	public TimeSpan TotalTime;

	public const float CushionDepriority = 0.5f;

	public static float CushionFromRTT(float rtt)
	{
		return rtt + Service.Config.Get<AIHintsConfig>().AdditionalPathfindingCushion + 0.3f;
	}

	public static NavigationDecision Build(Context ctx, DateTime currentTime, AIHints hints, WPos playerPosition, float playerSpeed, float rtt, float spaceCushion)
	{
		DateTime now = DateTime.Now;
		hints.InitPathfindMap(ctx.Map);
		if (hints.ForbiddenZones.Count > 0)
		{
			RasterizeForbiddenZones(ctx.Map, hints.ForbiddenZones, currentTime, ctx.ScratchG, ctx.ScratchD, rtt, spaceCushion);
		}
		if (hints.GoalZones.Count > 0 && hints.GoalZonesEnabled)
		{
			RasterizeGoalZones(ctx.Map, hints.GoalZones, spaceCushion > 0f);
		}
		else if (spaceCushion > 0f)
		{
			AddCushion(ctx.Map);
		}
		DateTime now2 = DateTime.Now;
		ctx.ThetaStar.Start(ctx.Map, playerPosition, 1f / playerSpeed);
		int num = ctx.ThetaStar.Execute();
		ref ThetaStar.Node reference = ref ctx.ThetaStar.NodeByIndex(num);
		(WPos?, WPos?) firstWaypoints = GetFirstWaypoints(ctx.ThetaStar, ctx.Map, num, playerPosition);
		DateTime now3 = DateTime.Now;
		return new NavigationDecision
		{
			Destination = firstWaypoints.Item1,
			NextWaypoint = firstWaypoints.Item2,
			LeewaySeconds = reference.PathLeeway,
			TimeToGoal = reference.GScore,
			PathfindTime = now3 - now2,
			RasterizeTime = now2 - now,
			TotalTime = now3 - now
		};
	}

	public static Task<NavigationDecision> BuildAsync(Context ctx, DateTime currentTime, AIHints hints, WPos playerPos, float playerSpeed, float rtt, float spaceCushion)
	{
		AIHints aIHints = new AIHints();
		aIHints.PathfindMapBounds = hints.PathfindMapBounds;
		aIHints.PathfindMapCenter = hints.PathfindMapCenter;
		aIHints.PathfindMapObstacles = hints.PathfindMapObstacles;
		AIHints aIHints2 = aIHints;
		AIHints.TempObstaclesList tempObstaclesList = new AIHints.TempObstaclesList();
		foreach (Sdf temporaryObstacle in hints.TemporaryObstacles)
		{
			tempObstaclesList.Add(temporaryObstacle);
		}
		aIHints2.TemporaryObstacles = tempObstaclesList;
		aIHints.Portals = hints.Portals.ToList();
		aIHints.ForbiddenZones = hints.ForbiddenZones.ToList();
		aIHints.GoalZones = hints.GoalZones.ToList();
		aIHints.GoalZonesEnabled = hints.GoalZonesEnabled;
		AIHints hintsCopy = aIHints;
		return Task.Run(() => Build(ctx, currentTime, hintsCopy, playerPos, playerSpeed, rtt, spaceCushion));
	}

	public static void RasterizeForbiddenZones(Map map, List<(Sdf distance, DateTime activation, ulong source)> zones, DateTime current, List<float> gScratch, BitArray dScratch, float rtt, float cushion)
	{
		List<(Sdf, float)> list = new List<(Sdf, float)>(zones.Count);
		DateTime dateTime = default;
		DateTime min = current;
		DateTime max = current.AddSeconds(120.0);
		float num = 0f;
		foreach (var zone in zones)
		{
			DateTime dateTime2 = zone.activation.Clamp(min, max);
			if (dateTime2 > dateTime)
			{
				num = ActivationToG(dateTime2, current, rtt);
				dateTime = dateTime2.AddSeconds(0.5);
			}
			list.Add((zone.distance, num));
		}
		map.MaxG = num;
		int num2 = (map.Width + 1) * (map.Height + 1);
		if (gScratch.Count != num2)
		{
			gScratch.Clear();
			gScratch.AddRange(Enumerable.Repeat(0f, num2));
		}
		dScratch.Length = num2;
		foreach (var item in list)
		{
			var (sdf, g) = item;
			RasterizeForbiddenZone(map, in sdf, g, gScratch.AsSpan(), dScratch, cushion);
		}
		int num3 = map.Width * map.Height;
		float num4 = map.PixelMaxG.Take(num3).Max();
		if (!(num4 < float.MaxValue))
		{
			return;
		}
		for (int i = 0; i < num3; i++)
		{
			if (map.PixelMaxG[i] == num4)
			{
				map.PixelMaxG[i] = float.MaxValue;
				map.PixelPriority[i] = 0f;
			}
		}
	}

	public static void RasterizeForbiddenZone(Map map, in Sdf sdf, float g, Span<float> gScratch, BitArray dScratch, float cushion)
	{
		gScratch.Fill(float.MinValue);
		dScratch.SetAll(value: false);
		bool flag = !sdf.IsContinuous;
		WDir wDir = map.LocalZDivRes * map.Resolution * map.Resolution;
		WDir wDir2 = wDir.OrthoL();
		WPos wPos = map.Center - map.Width / 2 * wDir2 - map.Height / 2 * wDir;
		for (int i = 0; i <= map.Height; i++)
		{
			for (int j = 0; j <= map.Width; j++)
			{
				int num = i * (map.Width + 1) + j;
				if (gScratch[num] != float.MinValue)
				{
					continue;
				}
				WPos p = wPos + j * wDir2 + i * wDir;
				if (flag)
				{
					gScratch[num] = (sdf.CheckIndexed(p, num) ? g : float.MaxValue);
					continue;
				}
				float num2 = sdf.Distance(p);
				if (!float.IsFinite(num2))
				{
					throw new InvalidOperationException("Misbehaving distance function");
				}
				int num3 = map.Width - j;
				if (num2 >= cushion)
				{
					int val = (int)((num2 - cushion) / map.Resolution);
					gScratch.Slice(num, Math.Min(val, num3) + 1).Fill(float.MaxValue);
				}
				else if (cushion > 0f && num2 >= 0f)
				{
					dScratch[num] = true;
					gScratch[num] = float.MaxValue;
				}
				else
				{
					int val = (int)MathF.Ceiling((0f - num2) / map.Resolution);
					gScratch.Slice(num, Math.Min(val, num3 + 1)).Fill(g);
				}
			}
		}
		for (int k = 0; k < map.Height; k++)
		{
			for (int l = 0; l < map.Width; l++)
			{
				int num4 = k * (map.Width + 1) + l;
				int num5 = k * map.Width + l;
				if (!(map.PixelMaxG[num5] < float.MaxValue))
				{
					if ((map.PixelMaxG[num5] = Math.Min(Math.Min(gScratch[num4], gScratch[num4 + 1]), Math.Min(gScratch[num4 + map.Width + 1], gScratch[num4 + map.Width + 2]))) < float.MaxValue)
					{
						map.PixelPriority[num5] = float.MinValue;
					}
					if (dScratch[num4] || dScratch[num4 + 1] || dScratch[num4 + map.Width + 1] || dScratch[num4 + map.Width + 2])
					{
						map.PixelAvoid[num5] = true;
					}
				}
			}
		}
	}

	public static void RasterizeGoalZones(Map map, List<Func<WPos, float>> goals, bool cushion)
	{
		WDir wDir = map.LocalZDivRes * map.Resolution * map.Resolution;
		WDir wDir2 = wDir.OrthoL();
		WPos cy = map.Center - map.Width / 2 * wDir2 - map.Height / 2 * wDir;
		int num = 0;
		for (int i = 0; i < map.Height; i++)
		{
			WPos cx = cy;
			float val = goals.Sum((Func<WPos, float> g) => g(cx));
			for (int num2 = 0; num2 < map.Width; num2++)
			{
				cx += wDir2;
				float num3 = goals.Sum((Func<WPos, float> g) => g(cx));
				map.PixelPriority[num++] = Math.Min(val, num3);
				val = num3;
			}
			cy += wDir;
		}
		float val2 = goals.Sum((Func<WPos, float> g) => g(cy));
		num -= map.Width;
		int num4 = 0;
		while (num4 < map.Width)
		{
			cy += wDir2;
			float num5 = goals.Sum((Func<WPos, float> g) => g(cy));
			float val3 = Math.Min(val2, num5);
			int num6 = num;
			int num7 = map.Height;
			while (num7 > 0)
			{
				float num8 = map.PixelPriority[num6];
				if (map.PixelMaxG[num6] == float.MaxValue)
				{
					float val4 = (map.PixelPriority[num6] = Math.Min(num8, val3));
					map.MaxPriority = Math.Max(map.MaxPriority, val4);
				}
				else
				{
					map.PixelPriority[num6] = float.MinValue;
				}
				val3 = num8;
				num7--;
				num6 -= map.Width;
			}
			val2 = num5;
			num4++;
			num++;
		}
		if (cushion)
		{
			AddCushion(map);
		}
	}

	public static void RasterizeForbiddenZonesOld(Map map, List<(Sdf distance, DateTime activation, ulong source)> zones, DateTime current, List<float> gScratch, BitArray dScratch, float rtt, float cushion)
	{
		(Sdf, float)[] array = new (Sdf, float)[zones.Count];
		DateTime dateTime = default;
		DateTime min = current;
		DateTime max = current.AddSeconds(120.0);
		float num = 0f;
		for (int i = 0; i < array.Length; i++)
		{
			DateTime dateTime2 = zones[i].activation.Clamp(min, max);
			if (dateTime2 > dateTime)
			{
				num = ActivationToG(dateTime2, current, rtt);
				dateTime = dateTime2.AddSeconds(0.5);
			}
			array[i] = (zones[i].distance, num);
		}
		map.MaxG = num;
		if (gScratch.Count != map.PixelMaxG.Length)
		{
			gScratch.Clear();
			gScratch.AddRange(Enumerable.Repeat(0f, map.PixelMaxG.Length));
		}
		dScratch.Length = map.PixelMaxG.Length;
		int num2 = 0;
		WDir wDir = map.LocalZDivRes * map.Resolution * map.Resolution;
		WDir wDir2 = wDir.OrthoL();
		WPos wPos = map.Center - map.Width / 2 * wDir2 - map.Height / 2 * wDir;
		int num3 = 0;
		for (int j = 0; j < map.Height; j++)
		{
			WPos p = wPos;
			(float G, bool D) tuple = CalculateMaxG(array, p, cushion);
			float val = tuple.G;
			bool flag = tuple.D;
			for (int k = 0; k < map.Width; k++)
			{
				p += wDir2;
				(float G, bool D) tuple2 = CalculateMaxG(array, p, cushion);
				float item = tuple2.G;
				bool item2 = tuple2.D;
				dScratch[num3] = flag | item2;
				gScratch[num3++] = Math.Min(val, item);
				flag = item2;
				val = item;
			}
			wPos += wDir;
		}
		(float G, bool D) tuple3 = CalculateMaxG(array, wPos, cushion);
		float val2 = tuple3.G;
		bool flag2 = tuple3.D;
		num3 -= map.Width;
		int num4 = 0;
		while (num4 < map.Width)
		{
			wPos += wDir2;
			(float G, bool D) tuple4 = CalculateMaxG(array, wPos, cushion);
			float item3 = tuple4.G;
			bool item4 = tuple4.D;
			bool flag3 = flag2 | item4;
			float val3 = Math.Min(val2, item3);
			int num5 = num3;
			int num6 = map.Height;
			while (num6 > 0)
			{
				float num7 = gScratch[num5];
				bool flag4 = dScratch[num5];
				if ((map.PixelMaxG[num5] = Math.Min(Math.Min(num7, val3), map.PixelMaxG[num5])) != float.MaxValue)
				{
					map.PixelPriority[num5] = float.MinValue;
					num2++;
				}
				else if (flag3 | flag4)
				{
					map.PixelAvoid[num5] = true;
				}
				flag3 = flag4;
				val3 = num7;
				num6--;
				num5 -= map.Width;
			}
			flag2 = item4;
			val2 = item3;
			num4++;
			num3++;
		}
		if (num2 != map.Width * map.Height)
		{
			return;
		}
		float num8 = 0f;
		for (num3 = 0; num3 < num2; num3++)
		{
			num8 = Math.Max(num8, map.PixelMaxG[num3]);
		}
		for (num3 = 0; num3 < num2; num3++)
		{
			if (map.PixelMaxG[num3] == num8)
			{
				map.PixelMaxG[num3] = float.MaxValue;
				map.PixelPriority[num3] = 0f;
			}
		}
	}

	private static (float G, bool D) CalculateMaxG(Span<(Sdf d, float g)> zones, WPos p, float cushion)
	{
		float item = float.MaxValue;
		bool item2 = false;
		Span<(Sdf, float)> span = zones;
		for (int i = 0; i < span.Length; i++)
		{
			ref(Sdf, float) reference = ref span[i];
			float num = reference.Item1.Distance(p);
			if (num < 0f)
			{
				item = reference.Item2;
				break;
			}
			if (num < cushion)
			{
				item2 = true;
			}
		}
		return (G: item, D: item2);
	}

	public static void AddCushion(Map map)
	{
		float num = float.MinValue;
		for (int i = 0; i < map.Width * map.Height; i++)
		{
			if (map.PixelPriority[i] >= 0f && map.PixelAvoid[i])
			{
				map.PixelPriority[i] -= 0.5f;
			}
			num = Math.Max(map.PixelPriority[i], num);
		}
		map.MaxPriority = num;
	}

	private static float ActivationToG(DateTime activation, DateTime current, float rtt)
	{
		return MathF.Max(0f, (float)(activation - current).TotalSeconds - CushionFromRTT(rtt));
	}

	public static (WPos? first, WPos? second) GetFirstWaypoints(ThetaStar pf, Map map, int cell, WPos startingPos)
	{
		ref ThetaStar.Node reference = ref pf.NodeByIndex(cell);
		if (reference.GScore == 0f && reference.PathMinG == float.MaxValue)
		{
			return (first: null, second: null);
		}
		int index = cell;
		while (true)
		{
			ref ThetaStar.Node reference2 = ref pf.NodeByIndex(cell);
			if (pf.NodeByIndex(reference2.ParentIndex).GScore == 0f)
			{
				break;
			}
			index = cell;
			cell = reference2.ParentIndex;
		}
		(int, int) tuple = map.IndexToGrid(cell);
		Vector2 frac = map.WorldToGridFrac(startingPos);
		(int, int) tuple2 = map.FracToGrid(frac);
		WPos value = map.GridToWorld(tuple.Item1, tuple.Item2, (tuple.Item1 == tuple2.Item1) ? (frac.X - (float)tuple2.Item1) : 0.5f, (tuple.Item2 == tuple2.Item2) ? (frac.Y - (float)tuple2.Item2) : 0.5f);
		return new ValueTuple<WPos?, WPos?>(item2: pf.CellCenter(index), item1: value);
	}
}
