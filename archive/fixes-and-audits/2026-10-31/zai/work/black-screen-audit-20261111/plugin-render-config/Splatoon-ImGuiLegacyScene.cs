using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Utility;
using ECommons;
using ECommons.DalamudServices;
using ECommons.DalamudServices.Legacy;
using ECommons.ImGuiMethods;
using Splatoon.Structures;
using Splatoon.Utility;

namespace Splatoon.RenderEngines.ImGuiLegacy;

internal class ImGuiLegacyScene : IDisposable
{
	internal readonly ImGuiLegacyRenderer ImGuiLegacyRenderer;

	private int uid;

	internal double CamAngleX;

	internal float CamAngleY;

	internal float CamZoom = 1.5f;

	internal int CurrentLineSegments;

	public ImGuiLegacyScene(ImGuiLegacyRenderer imGuiLegacyRenderer)
	{
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Expected Obj, but got Unknown
		ImGuiLegacyRenderer = imGuiLegacyRenderer;
		Svc.PluginInterface.UiBuilder.Draw += Draw;
		Svc.Framework.Update += Update;
	}

	private void Update(object _)
	{
		if (IClientStateExtensions.get_LocalPlayer(Svc.ClientState) != null)
		{
			CamAngleX = (double)Camera.GetAngleX() + Math.PI;
			if (CamAngleX > Math.PI)
			{
				CamAngleX -= Math.PI * 2.0;
			}
			CamAngleY = Camera.GetAngleY();
			CamZoom = Math.Min(Camera.GetZoom(), 20f);
			CurrentLineSegments = (int)((3f + -0.108108f * (CamZoom - 1.5f)) * (float)Splatoon.P.Config.lineSegments);
		}
	}

	private void Draw()
	{
		//IL_0102: Unknown result type (might be due to invalid IL or missing references)
		//IL_0107: Unknown result type (might be due to invalid IL or missing references)
		//IL_011e: Unknown result type (might be due to invalid IL or missing references)
		if (ImGuiLegacyRenderer.DisplayObjects.Count == 0)
		{
			return;
		}
		uid = 0;
		try
		{
			if (Svc.Condition[(ConditionFlag)35] || Svc.Condition[(ConditionFlag)78])
			{
				return;
			}
			if (Splatoon.P.Config.segments > 1000 || Splatoon.P.Config.segments < 4)
			{
				Splatoon.P.Config.segments = 100;
				Splatoon.P.Log("Your smoothness setting was unsafe. It was reset to 100.");
			}
			if (Splatoon.P.Config.lineSegments > 50 || Splatoon.P.Config.lineSegments < 4)
			{
				Splatoon.P.Config.lineSegments = 20;
				Splatoon.P.Log("Your line segment setting was unsafe. It was reset to 20.");
			}
			try
			{
				ImGuiHelpers.ForceNextWindowMainViewport();
				ImGui.PushStyleVar((ImGuiStyleVar)1, Vector2.Zero);
				ImGuiHelpers.SetNextWindowPosRelativeMainViewport(Vector2.Zero, (ImGuiCond)0, default(Vector2));
				ImGuiViewportPtr mainViewport = ImGuiHelpers.MainViewport;
				ImGui.SetNextWindowSize(mainViewport.Size);
				ImGui.Begin(ImU8String.op_Implicit("Splatoon Legacy Renderer Scene"), (ImGuiWindowFlags)856969);
				if (Splatoon.P.Config.SplatoonLowerZ)
				{
					CImGui.igBringWindowToDisplayBack(CImGui.igGetCurrentWindow());
				}
				if (Splatoon.P.Config.RenderableZones.Count == 0 || !Splatoon.P.Config.RenderableZonesValid)
				{
					Draw();
				}
				else
				{
					foreach (WrappedRect renderableZone in Splatoon.P.Config.RenderableZones)
					{
						ImGui.PushClipRect(new Vector2(renderableZone.Rect.X, renderableZone.Rect.Y), new Vector2(renderableZone.Rect.Right, renderableZone.Rect.Bottom), false);
						Draw();
						ImGui.PopClipRect();
					}
				}
				ImGui.End();
				ImGui.PopStyleVar();
			}
			catch (Exception e)
			{
				Splatoon.P.Log("Splatoon exception: please report it to developer", tochat: true);
				Splatoon.P.Log(e.ToStringFull(), tochat: true);
			}
		}
		catch (Exception e2)
		{
			Splatoon.P.Log("Caught exception: " + e2.ToStringFull(), tochat: true);
		}
		void Draw()
		{
			foreach (DisplayObject displayObject in ImGuiLegacyRenderer.DisplayObjects)
			{
				if (displayObject is ImGuiLegacyDisplayObjects.DisplayObjectCircle e3)
				{
					DrawRingWorld(e3);
				}
				else if (displayObject is ImGuiLegacyDisplayObjects.DisplayObjectDot e4)
				{
					DrawPoint(e4);
				}
				else if (displayObject is ImGuiLegacyDisplayObjects.DisplayObjectText e5)
				{
					DrawTextWorld(e5);
				}
				else if (displayObject is ImGuiLegacyDisplayObjects.DisplayObjectLine e6)
				{
					DrawLineWorld(e6);
				}
				else if (displayObject is ImGuiLegacyDisplayObjects.DisplayObjectRect e7)
				{
					DrawRectWorld(e7);
				}
				else if (displayObject is ImGuiLegacyDisplayObjects.DisplayObjectDonut elementDonut)
				{
					DrawDonutWorld(elementDonut);
				}
				else if (displayObject is ImGuiLegacyDisplayObjects.DisplayObjectCone e8)
				{
					DrawConeWorld(e8);
				}
			}
		}
	}

	internal Vector3 TranslateToScreen(double x, double y, double z)
	{
		Utils.WorldToScreen(new Vector3((float)x, (float)y, (float)z), out var screenPos);
		return new Vector3(screenPos.X, screenPos.Y, (float)z);
	}

	private void DrawDonutWorld(ImGuiLegacyDisplayObjects.DisplayObjectDonut elementDonut)
	{
		//IL_0147: Unknown result type (might be due to invalid IL or missing references)
		//IL_014c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0166: Unknown result type (might be due to invalid IL or missing references)
		//IL_016b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0185: Unknown result type (might be due to invalid IL or missing references)
		//IL_018a: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e7: Unknown result type (might be due to invalid IL or missing references)
		float num = elementDonut.radius + elementDonut.donut;
		Vector3 vector = TranslateToScreen((double)elementDonut.x + (double)elementDonut.radius * Math.Sin(0.0), elementDonut.z, (double)elementDonut.y + (double)elementDonut.radius * Math.Cos(0.0));
		Vector3 vector2 = TranslateToScreen((double)elementDonut.x + (double)num * Math.Sin(0.0), elementDonut.z, (double)elementDonut.y + (double)num * Math.Cos(0.0));
		for (int i = 0; i <= 47; i++)
		{
			Vector3 vector3 = TranslateToScreen((double)elementDonut.x + (double)elementDonut.radius * Math.Sin(Math.PI / 24.0 * (double)(i + 1)), elementDonut.z, (double)elementDonut.y + (double)elementDonut.radius * Math.Cos(Math.PI / 24.0 * (double)(i + 1)));
			Vector3 vector4 = TranslateToScreen((double)elementDonut.x + (double)num * Math.Sin(Math.PI / 24.0 * (double)(i + 1)), elementDonut.z, (double)elementDonut.y + (double)num * Math.Cos(Math.PI / 24.0 * (double)(i + 1)));
			ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathLineTo(new Vector2(vector.X, vector.Y));
			windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathLineTo(new Vector2(vector3.X, vector3.Y));
			windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathLineTo(new Vector2(vector4.X, vector4.Y));
			windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathLineTo(new Vector2(vector2.X, vector2.Y));
			windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathLineTo(new Vector2(vector.X, vector.Y));
			windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathFillConvex(Utils.TransformAlpha(elementDonut.color, elementDonut.intensity));
			vector = vector3;
			vector2 = vector4;
		}
	}

	private void DrawLineWorld(ImGuiLegacyDisplayObjects.DisplayObjectLine e)
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		(Vector2?, Vector2?) adjustedLine = GetAdjustedLine(new Vector3(e.ax, e.ay, e.az), new Vector3(e.bx, e.by, e.bz));
		if (adjustedLine.Item1.HasValue)
		{
			ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathLineTo(new Vector2(adjustedLine.Item1.Value.X, adjustedLine.Item1.Value.Y));
			windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathLineTo(new Vector2(adjustedLine.Item2.Value.X, adjustedLine.Item2.Value.Y));
			windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathStroke(e.color, (ImDrawFlags)0, e.thickness);
		}
	}

	private (Vector2? posA, Vector2? posB) GetAdjustedLine(Vector3 pointA, Vector3 pointB)
	{
		if (!Utils.WorldToScreen(new Vector3(pointA.X, pointA.Z, pointA.Y), out var screenPos) && !Splatoon.P.DisableLineFix)
		{
			Vector2? lineClosestToVisiblePoint = GetLineClosestToVisiblePoint(pointA, (pointB - pointA) / CurrentLineSegments, 0, CurrentLineSegments);
			if (!lineClosestToVisiblePoint.HasValue)
			{
				return (posA: null, posB: null);
			}
			screenPos = lineClosestToVisiblePoint.Value;
		}
		if (!Utils.WorldToScreen(new Vector3(pointB.X, pointB.Z, pointB.Y), out var screenPos2) && !Splatoon.P.DisableLineFix)
		{
			Vector2? lineClosestToVisiblePoint2 = GetLineClosestToVisiblePoint(pointB, (pointA - pointB) / CurrentLineSegments, 0, CurrentLineSegments);
			if (!lineClosestToVisiblePoint2.HasValue)
			{
				return (posA: null, posB: null);
			}
			screenPos2 = lineClosestToVisiblePoint2.Value;
		}
		return (posA: screenPos, posB: screenPos2);
	}

	private void DrawRectWorld(ImGuiLegacyDisplayObjects.DisplayObjectRect e)
	{
		//IL_018d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0192: Unknown result type (might be due to invalid IL or missing references)
		(Vector2?, Vector2?) adjustedLine = GetAdjustedLine(new Vector3(e.l1.ax, e.l1.ay, e.l1.az), new Vector3(e.l1.bx, e.l1.by, e.l1.bz));
		(Vector2?, Vector2?) adjustedLine2;
		if (adjustedLine.Item1.HasValue)
		{
			adjustedLine2 = GetAdjustedLine(new Vector3(e.l2.ax, e.l2.ay, e.l2.az), new Vector3(e.l2.bx, e.l2.by, e.l2.bz));
			if (adjustedLine2.Item1.HasValue)
			{
				goto IL_018d;
			}
		}
		adjustedLine = GetAdjustedLine(new Vector3(e.l1.ax, e.l1.ay, e.l1.az), new Vector3(e.l2.ax, e.l2.ay, e.l2.az));
		if (adjustedLine.Item1.HasValue)
		{
			adjustedLine2 = GetAdjustedLine(new Vector3(e.l1.bx, e.l1.by, e.l1.bz), new Vector3(e.l2.bx, e.l2.by, e.l2.bz));
			if (!adjustedLine2.Item1.HasValue)
			{
				return;
			}
			goto IL_018d;
		}
		return;
		IL_018d:
		ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
		windowDrawList.AddQuadFilled(new Vector2(adjustedLine.Item1.Value.X, adjustedLine.Item1.Value.Y), new Vector2(adjustedLine.Item2.Value.X, adjustedLine.Item2.Value.Y), new Vector2(adjustedLine2.Item2.Value.X, adjustedLine2.Item2.Value.Y), new Vector2(adjustedLine2.Item1.Value.X, adjustedLine2.Item1.Value.Y), e.l1.color);
	}

	private Vector2? GetLineClosestToVisiblePoint(Vector3 currentPos, Vector3 targetPos, float eps)
	{
		if (!Utils.WorldToScreen(targetPos, out var screenPos))
		{
			return null;
		}
		while (true)
		{
			Vector3 vector = (currentPos + targetPos) / 2f;
			if (Utils.WorldToScreen(vector, out var screenPos2))
			{
				if ((screenPos - screenPos2).Length() < eps)
				{
					break;
				}
				targetPos = vector;
				screenPos = screenPos2;
			}
			else
			{
				currentPos = vector;
			}
		}
		return screenPos;
	}

	private Vector2? GetLineClosestToVisiblePoint(Vector3 currentPos, Vector3 delta, int curSegment, int numSegments)
	{
		if (curSegment > numSegments)
		{
			return null;
		}
		Vector3 vector = currentPos + delta;
		if (Utils.WorldToScreen(new Vector3(vector.X, vector.Z, vector.Y), out var screenPos))
		{
			Vector2? lineClosestToVisiblePoint = GetLineClosestToVisiblePoint(currentPos, (vector - currentPos) / Splatoon.P.Config.lineSegments, 0, Splatoon.P.Config.lineSegments);
			return lineClosestToVisiblePoint.HasValue ? lineClosestToVisiblePoint.Value : screenPos;
		}
		return GetLineClosestToVisiblePoint(vector, delta, ++curSegment, numSegments);
	}

	public void DrawTextWorld(ImGuiLegacyDisplayObjects.DisplayObjectText e)
	{
		if (Utils.WorldToScreen(new Vector3(e.x, e.z, e.y), out var screenPos))
		{
			Utils.DrawText(e.fscale, e.text, e.fgcolor, e.bgcolor, ref uid, screenPos);
		}
	}

	public void DrawRingWorld(ImGuiLegacyDisplayObjects.DisplayObjectCircle e)
	{
		//IL_0150: Unknown result type (might be due to invalid IL or missing references)
		//IL_0155: Unknown result type (might be due to invalid IL or missing references)
		//IL_0190: Unknown result type (might be due to invalid IL or missing references)
		//IL_0195: Unknown result type (might be due to invalid IL or missing references)
		//IL_017b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0180: Unknown result type (might be due to invalid IL or missing references)
		int num = Splatoon.P.Config.segments / 2;
		Utils.WorldToScreen(new Vector3(e.x + e.radius * (float)Math.Sin(CamAngleX), e.z, e.y + e.radius * (float)Math.Cos(CamAngleX)), out var screenPos);
		bool flag = false;
		Vector2?[] array = new Vector2?[Splatoon.P.Config.segments];
		for (int i = 0; i < Splatoon.P.Config.segments; i++)
		{
			flag = Utils.WorldToScreen(new Vector3(e.x + e.radius * (float)Math.Sin(Math.PI / (double)num * (double)i), e.z, e.y + e.radius * (float)Math.Cos(Math.PI / (double)num * (double)i)), out var screenPos2) | flag;
			if (screenPos2.Y > screenPos.Y || Splatoon.P.Config.NoCircleFix)
			{
				array[i] = new Vector2(screenPos2.X, screenPos2.Y);
			}
		}
		if (!flag)
		{
			return;
		}
		Vector2?[] array2 = array;
		ImDrawListPtr windowDrawList;
		for (int j = 0; j < array2.Length; j++)
		{
			Vector2? vector = array2[j];
			if (vector.HasValue)
			{
				windowDrawList = ImGui.GetWindowDrawList();
				windowDrawList.PathLineTo(vector.Value);
			}
		}
		if (e.filled)
		{
			windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathFillConvex(e.color);
		}
		else
		{
			windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.PathStroke(e.color, (ImDrawFlags)1, e.thickness);
		}
	}

	public void DrawConeWorld(ImGuiLegacyDisplayObjects.DisplayObjectCone e)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
		float z = e.z;
		float y = e.y;
		e.y = z;
		e.z = y;
		Utils.WorldToScreen(new Vector3(e.x, e.y, e.z), out var screenPos);
		windowDrawList.PathLineTo(screenPos);
		Utils.WorldToScreen(new Vector3(e.x + e.radius * MathF.Cos(e.startRad), e.y, e.z + e.radius * MathF.Sin(e.startRad)), out screenPos);
		windowDrawList.PathLineTo(screenPos);
		for (float num = e.startRad; num < e.endRad; num += (float)Math.PI / 2f)
		{
			float num2 = MathF.Min(e.endRad - num, (float)Math.PI / 2f);
			float num3 = 1.3f * (1f - MathF.Cos(num2 / 2f)) / MathF.Sin(num2 / 2f);
			Vector3 worldPos = new Vector3(e.x + e.radius * (MathF.Cos(num) - num3 * MathF.Sin(num)), e.y, e.z + e.radius * (MathF.Sin(num) + num3 * MathF.Cos(num)));
			Vector3 worldPos2 = new Vector3(e.x + e.radius * (MathF.Cos(num + num2) + num3 * MathF.Sin(num + num2)), e.y, e.z + e.radius * (MathF.Sin(num + num2) - num3 * MathF.Cos(num + num2)));
			Vector3 worldPos3 = new Vector3(e.x + e.radius * MathF.Cos(num + num2), e.y, e.z + e.radius * MathF.Sin(num + num2));
			Utils.WorldToScreen(worldPos, out var screenPos2);
			Utils.WorldToScreen(worldPos2, out var screenPos3);
			Utils.WorldToScreen(worldPos3, out screenPos);
			windowDrawList.PathBezierCubicCurveTo(screenPos2, screenPos3, screenPos);
		}
		if (e.filled)
		{
			windowDrawList.PathFillConvex(e.color);
		}
		else
		{
			windowDrawList.PathStroke(e.color, (ImDrawFlags)1);
		}
	}

	public void DrawPoint(ImGuiLegacyDisplayObjects.DisplayObjectDot e)
	{
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		if (Utils.WorldToScreen(new Vector3(e.x, e.z, e.y), out var screenPos))
		{
			ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.AddCircleFilled(new Vector2(screenPos.X, screenPos.Y), e.thickness, ImGui.GetColorU32(e.color), 100);
		}
	}

	public void Dispose()
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Expected Obj, but got Unknown
		Svc.PluginInterface.UiBuilder.Draw -= Draw;
		Svc.Framework.Update -= Update;
	}
}
