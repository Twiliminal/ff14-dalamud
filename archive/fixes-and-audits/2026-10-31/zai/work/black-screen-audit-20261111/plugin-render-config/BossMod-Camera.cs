using System;
using System.Collections.Generic;
using System.Numerics;
using BossMod.Interfaces;
using Dalamud.Plugin;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Common.Math;
using Pictomancy;

namespace BossMod;

public sealed class Camera(IDalamudPluginInterface dalamud) : ICamera, IDisposable
{
	private record struct Line(Vector3 Start, Vector3 End, uint Color, float Thickness = 1f);

	private record struct Cone(Vector3 Center, float Radius, Angle Direction, Angle HalfAngle, uint Color, float Thickness = 1f);

	private record struct Circle(Vector3 Center, float Radius, uint Color, float Thickness = 1f);

	public Vector3 Origin;

	public Matrix4x4 View;

	public Matrix4x4 Proj;

	public Matrix4x4 ViewProj;

	public Vector4 NearPlane;

	public float CameraAltitude;

	public Vector2 ViewportSize;

	private readonly List<Line> _lines = new List<Line>();

	private readonly List<Cone> _cones = new List<Cone>();

	private readonly List<Circle> _circles = new List<Circle>();

	private readonly PctDxParams OutlineParams = new PctDxParams
	{
		OccludedAlpha = 0.1f,
		OcclusionTolerance = 0.5f
	};

	private readonly PctContext picto = PctService.Initialize(dalamud);

	public float CameraAzimuth { get; private set; }

	public unsafe void Update()
	{
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		Camera* activeCamera = ((CameraManager)CameraManager.Instance()).GetActiveCamera();
		Camera* ptr = ((activeCamera != null) ? ((Camera)(&((Camera)activeCamera).SceneCamera)).RenderCamera : null);
		if (ptr == null)
		{
			return;
		}
		Origin = Vector3.op_Implicit(((Camera)ptr).Origin);
		View = Matrix4x4.op_Implicit(((Camera)ptr).ViewMatrix);
		View.M44 = 1f;
		Proj = Matrix4x4.op_Implicit(((Camera)ptr).ProjectionMatrix);
		ViewProj = View * Proj;
		NearPlane = new Vector4(View.M13, View.M23, View.M33, View.M43 + ((Camera)ptr).NearPlane);
		CameraAzimuth = MathF.Atan2(View.M13, View.M33);
		CameraAltitude = MathF.Asin(View.M23);
		Device* ptr2 = Device.Instance();
		ViewportSize = new Vector2(((Device)ptr2).Width, ((Device)ptr2).Height);
		using PctDrawList pctDrawList = PctService.Draw();
		if (pctDrawList == null)
		{
			return;
		}
		foreach (Line line in _lines)
		{
			pctDrawList.AddLine(line.Start, line.End, 0f, line.Color, line.Thickness, OutlineParams);
		}
		foreach (Cone cone in _cones)
		{
			pctDrawList.AddFan(cone.Center, 0f, cone.Radius, (-cone.Direction - cone.HalfAngle).Rad, (-cone.Direction + cone.HalfAngle).Rad, cone.Color, 0u, cone.Thickness, OutlineParams);
		}
		foreach (Circle circle in _circles)
		{
			pctDrawList.AddCircle(circle.Center, circle.Radius, circle.Color, 0u, circle.Thickness, OutlineParams);
		}
		_lines.Clear();
		_cones.Clear();
		_circles.Clear();
	}

	public void DrawWorldLine(Vector3 start, Vector3 end, uint color, float thickness = 1f)
	{
		float x = end.X;
		float z = end.Z;
		float x2 = start.X;
		float z2 = start.Z;
		if (x == x2 && z == z2 && end.Y != start.Y)
		{
			Service.PluginLog.Warning($"Line {start} -> {end} is purely vertical, pictomancy doesn't like this", Array.Empty<object>());
		}
		_lines.Add(new Line(start, end, color, thickness));
	}

	public void DrawWorldCone(Vector3 center, float radius, Angle direction, Angle halfWidth, uint color, float thickness = 1f)
	{
		_cones.Add(new Cone(center, radius, direction, halfWidth, color, thickness));
	}

	public void DrawWorldCircle(Vector3 center, float radius, uint color, float thickness = 1f)
	{
		_circles.Add(new Circle(center, radius, color, thickness));
	}

	public void DrawWorldSphere(Vector3 center, float radius, uint color, float thickness = 1f)
	{
		int num = CurveApprox.CalculateCircleSegments(radius, 360.Degrees(), 1f / 90f);
		Vector3 end = center + new Vector3(0f, 0f, radius);
		Vector3 end2 = center + new Vector3(0f, radius, 0f);
		Vector3 end3 = center + new Vector3(radius, 0f, 0f);
		for (int i = 1; i <= num; i++)
		{
			WDir wDir = ((float)i * 360f / (float)num).Degrees().ToDirection();
			Vector3 vector = center + radius * new Vector3(wDir.X, 0f, wDir.Z);
			Vector3 vector2 = center + radius * new Vector3(0f, wDir.Z, wDir.X);
			Vector3 vector3 = center + radius * new Vector3(wDir.Z, wDir.X, 0f);
			DrawWorldLine(vector, end, color, thickness);
			DrawWorldLine(vector2, end2, color, thickness);
			DrawWorldLine(vector3, end3, color, thickness);
			end = vector;
			end2 = vector2;
			end3 = vector3;
		}
	}

	public void Dispose()
	{
		picto.Dispose();
	}
}
