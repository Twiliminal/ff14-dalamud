using System;
using System.Collections.Generic;
using System.Numerics;

namespace BossMod.Pathfinding;

public class Map
{
	public float[] PixelMaxG = Array.Empty<float>();

	public float[] PixelPriority = Array.Empty<float>();

	public bool[] PixelAvoid = Array.Empty<bool>();

	public Dictionary<int, List<int>> Portals = new Dictionary<int, List<int>>();

	public float MaxG;

	public float MaxPriority;

	public int MinX;

	public int MinY;

	public int MaxX;

	public int MaxY;

	public float Resolution { get; private set; }

	public int Width { get; private set; }

	public int Height { get; private set; }

	public WPos Center { get; private set; }

	public Angle Rotation { get; private set; }

	public WDir LocalZDivRes { get; private set; }

	public Map()
	{
	}

	public Map(float resolution, WPos center, float worldHalfWidth, float worldHalfHeight, Angle rotation = default(Angle))
	{
		Init(resolution, center, worldHalfWidth, worldHalfHeight, rotation);
	}

	public void Init(float resolution, WPos center, float worldHalfWidth, float worldHalfHeight, Angle rotation = default(Angle))
	{
		Resolution = resolution;
		Width = 2 * (int)MathF.Ceiling(worldHalfWidth / resolution);
		Height = 2 * (int)MathF.Ceiling(worldHalfHeight / resolution);
		int num = Width * Height;
		if (PixelMaxG.Length < num)
		{
			PixelMaxG = new float[num];
		}
		Array.Fill(PixelMaxG, float.MaxValue, 0, num);
		if (PixelPriority.Length < num)
		{
			PixelPriority = new float[num];
		}
		else
		{
			Array.Fill(PixelPriority, 0f, 0, num);
		}
		if (PixelAvoid.Length < num)
		{
			PixelAvoid = new bool[num];
		}
		else
		{
			Array.Fill(PixelAvoid, value: false, 0, num);
		}
		Center = center;
		Rotation = rotation;
		LocalZDivRes = rotation.ToDirection() / Resolution;
		MaxG = 0f;
		MaxPriority = 0f;
		MinX = (MinY = 0);
		MaxX = Width - 1;
		MaxY = Height - 1;
	}

	public void Init(Map source, WPos center)
	{
		Resolution = source.Resolution;
		Width = source.Width;
		Height = source.Height;
		int num = Width * Height;
		if (PixelMaxG.Length < num)
		{
			PixelMaxG = new float[num];
		}
		Array.Copy(source.PixelMaxG, PixelMaxG, num);
		if (PixelPriority.Length < num)
		{
			PixelPriority = new float[num];
		}
		Array.Copy(source.PixelPriority, PixelPriority, num);
		if (PixelAvoid.Length < num)
		{
			PixelAvoid = new bool[num];
		}
		Array.Copy(source.PixelAvoid, PixelAvoid, num);
		Center = center;
		Rotation = source.Rotation;
		LocalZDivRes = source.LocalZDivRes;
		MaxG = source.MaxG;
		MaxPriority = source.MaxPriority;
		MinX = source.MinX;
		MinY = source.MinY;
		MaxX = source.MaxX;
		MaxY = source.MaxY;
	}

	public Vector2 WorldToGridFrac(WPos world)
	{
		WDir wDir = world - Center;
		float num = wDir.Dot(LocalZDivRes.OrthoL());
		float num2 = wDir.Dot(LocalZDivRes);
		return new Vector2((float)(Width / 2) + num, (float)(Height / 2) + num2);
	}

	public int GridToIndex(int x, int y)
	{
		return y * Width + x;
	}

	public int GridToIndex((int x, int y) p)
	{
		return GridToIndex(p.x, p.y);
	}

	public (int x, int y) IndexToGrid(int index)
	{
		return (x: index % Width, y: index / Width);
	}

	public (int x, int y) FracToGrid(Vector2 frac)
	{
		return (x: (int)MathF.Floor(frac.X), y: (int)MathF.Floor(frac.Y));
	}

	public (int x, int y) WorldToGrid(WPos world)
	{
		return FracToGrid(WorldToGridFrac(world));
	}

	public (int x, int y) ClampToGrid((int x, int y) pos)
	{
		return (x: Math.Clamp(pos.x, 0, Width - 1), y: Math.Clamp(pos.y, 0, Height - 1));
	}

	public bool InBounds(int x, int y)
	{
		if (x >= 0 && x < Width && y >= 0)
		{
			return y < Height;
		}
		return false;
	}

	public WPos GridToWorld(int gx, int gy, float fx, float fy)
	{
		float num = Resolution * Resolution;
		float num2 = ((float)(gx - Width / 2) + fx) * num;
		float num3 = ((float)(gy - Height / 2) + fy) * num;
		return Center + num2 * LocalZDivRes.OrthoL() + num3 * LocalZDivRes;
	}

	public void BlockPixelsInside(Sdf shape, float maxG)
	{
		MaxG = MathF.Max(MaxG, maxG);
		foreach (var (num, num2, p) in EnumeratePixels())
		{
			if (shape.Check(p))
			{
				ref float reference = ref PixelMaxG[num2 * Width + num];
				reference = MathF.Min(reference, maxG);
			}
		}
	}

	public void AddPortal(WPos from, float radius, WPos to)
	{
		int key = GridToIndex(WorldToGrid(from));
		int item = GridToIndex(WorldToGrid(to));
		Portals.TryAdd(key, new List<int>());
		Portals[key].Add(item);
	}

	public IEnumerable<(int x, int y, WPos center)> EnumeratePixels()
	{
		float num = Resolution * Resolution;
		WDir dx = LocalZDivRes.OrthoL() * num;
		WDir dy = LocalZDivRes * num;
		WPos cy = Center + ((float)(-Width / 2) + 0.5f) * dx + ((float)(-Height / 2) + 0.5f) * dy;
		for (int y = 0; y < Height; y++)
		{
			WPos cx = cy;
			int x = 0;
			while (x < Width)
			{
				yield return (x: x, y: y, center: cx);
				cx += dx;
				int num2 = x + 1;
				x = num2;
			}
			cy += dy;
		}
	}

	public IEnumerable<(int iCell, int x, int y, WPos point)> EnumerateGrid()
	{
		WDir dy = LocalZDivRes * Resolution * Resolution;
		WDir dx = dy.OrthoL();
		WPos cy = Center - Width / 2 * dx - Height / 2 * dy;
		for (int y = 0; y <= Height; y++)
		{
			for (int x = 0; x <= Width; x++)
			{
				yield return (iCell: y * (Width + 1) + x, x: x, y: y, point: cy + x * dx + y * dy);
			}
		}
	}

	public IEnumerable<(int x, int y)> EnumeratePixelsInLine(int x1, int y1, int x2, int y2)
	{
		int dx = x2 - x1;
		int dy = y2 - y1;
		int sx = ((dx > 0) ? 1 : (-1));
		int sy = ((dy > 0) ? 1 : (-1));
		dx = Math.Abs(dx);
		dy = Math.Abs(dy);
		int err;
		if (dx >= dy)
		{
			err = 2 * dy - dx;
			do
			{
				x1 += sx;
				yield return (x: x1, y: y1);
				if (err > 0)
				{
					y1 += sy;
					yield return (x: x1, y: y1);
					err -= 2 * dx;
				}
				err += 2 * dy;
			}
			while (x1 != x2);
			yield break;
		}
		err = 2 * dx - dy;
		do
		{
			y1 += sy;
			yield return (x: x1, y: y1);
			if (err > 0)
			{
				x1 += sx;
				yield return (x: x1, y: y1);
				err -= 2 * dy;
			}
			err += 2 * dx;
		}
		while (y1 != y2);
	}
}
