using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ImGuiMethods;
using ECommons.Reflection;
using Pictomancy;
using Splatoon.Serializables;
using Splatoon.Structures;
using Splatoon.Utility;

namespace Splatoon.RenderEngines.DirectX11;

internal class DirectX11Scene : IDisposable
{
	private readonly TimeSpan ErrorLogFrequency = TimeSpan.FromSeconds(30L);

	private const int MINIMUM_CIRCLE_SEGMENTS = 24;

	private int uid;

	private DateTime lastErrorLogTime = DateTime.MinValue;

	private DirectX11Renderer DirectX11Renderer;

	public DirectX11Scene(DirectX11Renderer dx11renderer)
	{
		DirectX11Renderer = dx11renderer;
		Svc.PluginInterface.UiBuilder.Draw += Draw;
		PictoService.Initialize(Svc.PluginInterface);
	}

	public void Dispose()
	{
		Svc.PluginInterface.UiBuilder.Draw -= Draw;
		PictoService.Dispose();
	}

	private void Draw()
	{
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		if (!DirectX11Renderer.Enabled || DirectX11Renderer.DisplayObjects.Count == 0)
		{
			return;
		}
		uid = 0;
		ImGuiHelpers.ForceNextWindowMainViewport();
		ImGui.PushStyleVar((ImGuiStyleVar)1, Vector2.Zero);
		ImGuiHelpers.SetNextWindowPosRelativeMainViewport(Vector2.Zero, (ImGuiCond)0, default(Vector2));
		ImGuiViewportPtr mainViewport = ImGuiHelpers.MainViewport;
		ImGui.SetNextWindowSize(mainViewport.Size);
		ImGui.Begin(ImU8String.op_Implicit("Splatoon DirectX11 Scene"), (ImGuiWindowFlags)856969);
		try
		{
			PctTexture? texture = PictomancyDraw();
			if (Splatoon.P.Config.SplatoonLowerZ)
			{
				CImGui.igBringWindowToDisplayBack(CImGui.igGetCurrentWindow());
			}
			if (Splatoon.P.Config.RenderableZones.Count == 0 || !Splatoon.P.Config.RenderableZonesValid)
			{
				Draw(texture);
			}
			else
			{
				foreach (WrappedRect renderableZone in Splatoon.P.Config.RenderableZones)
				{
					ImGui.PushClipRect(new Vector2(renderableZone.Rect.X, renderableZone.Rect.Y), new Vector2(renderableZone.Rect.Right, renderableZone.Rect.Bottom), false);
					Draw(texture);
					ImGui.PopClipRect();
				}
			}
		}
		catch (Exception e)
		{
			DateTime now = DateTime.Now;
			if (now - lastErrorLogTime > ErrorLogFrequency)
			{
				lastErrorLogTime = now;
				Splatoon.P.Log("Splatoon exception: please report it to developer", tochat: true);
				Splatoon.P.Log(e.ToStringFull(), tochat: true);
			}
		}
		ImGui.End();
		ImGui.PopStyleVar();
		void Draw(PctTexture? pctTexture)
		{
			//IL_000c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0011: Unknown result type (might be due to invalid IL or missing references)
			//IL_001b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0020: Unknown result type (might be due to invalid IL or missing references)
			//IL_0025: Unknown result type (might be due to invalid IL or missing references)
			//IL_0032: Unknown result type (might be due to invalid IL or missing references)
			//IL_0037: Unknown result type (might be due to invalid IL or missing references)
			if (pctTexture.HasValue)
			{
				ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
				ImTextureID textureId = pctTexture.Value.TextureId;
				ImGuiViewportPtr mainViewport2 = ImGuiHelpers.MainViewport;
				Vector2 pos = mainViewport2.Pos;
				mainViewport2 = ImGuiHelpers.MainViewport;
				windowDrawList.AddImage(textureId, pos, mainViewport2.Pos + new Vector2((pctTexture?.Width).Value, (pctTexture?.Height).Value));
			}
			foreach (DisplayObject displayObject in DirectX11Renderer.DisplayObjects)
			{
				if (displayObject is DirectX11DisplayObjects.DisplayObjectDot e2)
				{
					DrawPoint(e2);
				}
				if (displayObject is DirectX11DisplayObjects.DisplayObjectText e3)
				{
					DrawTextWorld(e3);
				}
			}
		}
	}

	private PctTexture? PictomancyDraw()
	{
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		PctTexture? result = null;
		try
		{
			using PctDrawList pctDrawList = PictoService.Draw(hints: new PctDrawHints(drawInCutscene: false, drawWhenFaded: false, autoDraw: false, (byte)Splatoon.P.Config.MaxAlpha, Splatoon.P.Config.AlphaBlendMode, Splatoon.P.Config.AutoClipNativeUI), imguidrawlist: ImGui.GetWindowDrawList());
			if (pctDrawList == null)
			{
				return null;
			}
			foreach (DirectX11DisplayObjects.VfxDisplayObject displayObject in DirectX11Renderer.DisplayObjects)
			{
				if (displayObject is DirectX11DisplayObjects.DisplayObjectFan fan)
				{
					DrawFan(fan, pctDrawList);
				}
				else if (displayObject is DirectX11DisplayObjects.DisplayObjectLine line)
				{
					DrawLine(line, pctDrawList);
				}
			}
			foreach (WrappedRect clipZone in Splatoon.P.Config.ClipZones)
			{
				try
				{
					pctDrawList.Call("AddClipZone", new object[1] { clipZone.Rect });
				}
				catch (Exception e)
				{
					e.LogInternal();
				}
			}
			result = pctDrawList.DrawToTexture();
			return result;
		}
		catch (Exception ex)
		{
			DateTime now = DateTime.Now;
			if (now - lastErrorLogTime > ErrorLogFrequency)
			{
				if (!(ex is IndexOutOfRangeException))
				{
					throw;
				}
				lastErrorLogTime = now;
				Splatoon.P.Log("Splatoon exception: " + ex.Message + " Please adjust misconfigured presets causing excessive elements, or report it to developer if you believe this limit is too low.", tochat: true);
			}
		}
		return result;
	}

	public void DrawFan(DirectX11DisplayObjects.DisplayObjectFan fan, PctDrawList drawList)
	{
		if (fan.style.filled && (!Splatoon.P.Config.UseVfxRendering || !PictoService.VfxRenderer.AddFan(fan.id, fan.origin, fan.innerRadius, fan.outerRadius, fan.angleMin, fan.angleMax, fan.style.originFillColor.AlphaDXToVFX())))
		{
			drawList.AddFanFilled(fan.origin, fan.innerRadius, fan.outerRadius, fan.angleMin, fan.angleMax, fan.style.originFillColor, fan.style.endFillColor);
		}
		if (fan.style.IsStrokeVisible())
		{
			drawList.AddFan(fan.origin, fan.innerRadius, fan.outerRadius, fan.angleMin, fan.angleMax, fan.style.strokeColor, 0u, fan.style.strokeThickness);
		}
		if (fan.style.castFraction > 0f)
		{
			if (fan.style.animation.kind == CastAnimationKind.Pulse)
			{
				float num = (fan.style.animation.size + fan.outerRadius - fan.innerRadius) * (float)((DateTime.Now - DateTime.MinValue).TotalMilliseconds / 1000.0 % (double)fan.style.animation.frequency) / fan.style.animation.frequency;
				drawList.AddFanFilled(fan.origin, MathF.Max(fan.innerRadius, fan.innerRadius + num - fan.style.animation.size), MathF.Min(fan.outerRadius, fan.innerRadius + num), fan.angleMin, fan.angleMax, fan.style.animation.color & 0xFFFFFF, fan.style.animation.color);
			}
			else if (fan.style.animation.kind == CastAnimationKind.Fill)
			{
				float num2 = (fan.outerRadius - fan.innerRadius) * fan.style.castFraction;
				drawList.AddFanFilled(fan.origin, fan.innerRadius, fan.innerRadius + num2, fan.angleMin, fan.angleMax, fan.style.animation.color, fan.style.animation.color);
			}
		}
	}

	public void DrawLine(DirectX11DisplayObjects.DisplayObjectLine line, PctDrawList drawList)
	{
		if (line.radius == 0f)
		{
			drawList.PathLineTo(line.start);
			drawList.PathLineTo(line.stop);
			drawList.PathStroke(line.style.strokeColor, PctStrokeFlags.None, line.style.strokeThickness);
			float num = MathF.Max(1f, line.style.strokeThickness / 7f);
			if (line.startStyle == LineEnd.Arrow)
			{
				Vector3 vector = line.start + num * 0.4f * line.Direction;
				Vector3 vector2 = num * 0.3f * line.Perpendicular;
				drawList.PathLineTo(vector + vector2);
				drawList.PathLineTo(line.start);
				drawList.PathLineTo(vector - vector2);
				drawList.PathStroke(line.style.strokeColor, PctStrokeFlags.None, line.style.strokeThickness);
			}
			if (line.endStyle == LineEnd.Arrow)
			{
				Vector3 vector3 = line.stop - num * 0.4f * line.Direction;
				Vector3 vector4 = num * 0.3f * line.Perpendicular;
				drawList.PathLineTo(vector3 + vector4);
				drawList.PathLineTo(line.stop);
				drawList.PathLineTo(vector3 - vector4);
				drawList.PathStroke(line.style.strokeColor, PctStrokeFlags.None, line.style.strokeThickness);
			}
			return;
		}
		if (line.style.filled)
		{
			if (Splatoon.P.Config.UseVfxRendering)
			{
				PictoService.VfxRenderer.AddLine(line.id, line.start, line.stop, line.radius, line.style.originFillColor.AlphaDXToVFX());
			}
			else
			{
				drawList.AddLineFilled(line.start, line.stop, line.radius, line.style.originFillColor, line.style.endFillColor);
			}
		}
		if (line.style.IsStrokeVisible())
		{
			drawList.AddLine(line.start, line.stop, line.radius, line.style.strokeColor, line.style.strokeThickness);
		}
		if (line.style.castFraction > 0f)
		{
			if (line.style.animation.kind == CastAnimationKind.Pulse)
			{
				float num2 = (line.style.animation.size + line.Length) * (float)((DateTime.Now - DateTime.MinValue).TotalMilliseconds / 1000.0 % (double)line.style.animation.frequency) / line.style.animation.frequency;
				drawList.AddLineFilled(line.start + line.Direction * MathF.Max(0f, num2 - line.style.animation.size), line.start + line.Direction * MathF.Min(num2, line.Length), line.radius, line.style.animation.color & 0xFFFFFF, line.style.animation.color);
			}
			else if (line.style.animation.kind == CastAnimationKind.Fill)
			{
				float num3 = line.style.castFraction * line.Length;
				drawList.AddLineFilled(line.start, line.start + line.Direction * num3, line.radius, line.style.animation.color, line.style.animation.color);
			}
		}
	}

	public void DrawTextWorld(DirectX11DisplayObjects.DisplayObjectText e)
	{
		if (Utils.WorldToScreen(new Vector3(e.x, e.z, e.y), out var screenPos))
		{
			Utils.DrawText(e.fscale, e.text, e.fgcolor, e.bgcolor, ref uid, screenPos);
		}
	}

	public void DrawPoint(DirectX11DisplayObjects.DisplayObjectDot e)
	{
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		if (Utils.WorldToScreen(new Vector3(e.x, e.y, e.z), out var screenPos))
		{
			ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.AddCircleFilled(new Vector2(screenPos.X, screenPos.Y), e.thickness, ImGui.GetColorU32(e.color), 24);
		}
	}
}
