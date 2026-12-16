using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Pictomancy.DXDraw;
using Pictomancy.ImGuiDraw;

namespace Pictomancy;

public class PctDrawList : IDisposable
{
	internal readonly ImDrawListPtr _drawList;

	internal readonly List<Vector3> _path;

	private readonly List<(Vector3 worldPos, uint color, string text, float scale)> _textQueue = new List<(Vector3, uint, string, float)>();

	private readonly List<(Vector3 worldPos, float radiusPixels, uint color, uint numSegments)> _dotQueue = new List<(Vector3, float, uint, uint)>();

	internal readonly DXRenderer _renderer;

	internal readonly SceneDepth _sceneDepth;

	internal readonly SceneInfo _sceneInfo;

	internal readonly SceneNormal _sceneNormal;

	internal readonly AutoDraw _autodraw;

	internal readonly PctOverlayNode? _overlayNode;

	internal readonly ImGuiRenderer _fallbackRenderer;

	internal readonly bool isMyWindow;

	private PctTexture? _texture;

	internal bool Finalized => _texture.HasValue;

	public PctDxParams DefaultParams { get; }

	internal PctDrawList(Nullable drawlist, DXRenderer renderer, SceneDepth sceneDepth, SceneInfo sceneInfo, SceneNormal sceneNormal, AutoDraw autoDraw, UIMask mask, PctOverlayNode? overlayNode = null, PctDxParams? defaultParams = null)
	{
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d2: Unknown result type (might be due to invalid IL or missing references)
		//IL_0158: Unknown result type (might be due to invalid IL or missing references)
		DefaultParams = defaultParams ?? new PctDxParams();
		if (drawlist.HasValue)
		{
			_drawList = drawlist.Value;
		}
		else
		{
			_drawList = ImGui.GetBackgroundDrawList();
			ImGuiHelpers.ForceNextWindowMainViewport();
			ImGui.PushStyleVar((ImGuiStyleVar)1, Vector2.Zero);
			ImGuiHelpers.SetNextWindowPosRelativeMainViewport(Vector2.Zero, (ImGuiCond)0, default(Vector2));
			ImGuiViewportPtr mainViewport = ImGuiHelpers.MainViewport;
			ImGui.SetNextWindowSize(mainViewport.Size);
			if (ImGui.Begin(ImU8String.op_Implicit("PctWindow#" + PctService.PluginInterface.InternalName), (ImGuiWindowFlags)856969))
			{
				CImGui.igBringWindowToDisplayBack(CImGui.igGetCurrentWindow());
				_drawList = ImGui.GetWindowDrawList();
				isMyWindow = true;
			}
			ImGui.PopStyleVar();
		}
		_path = new List<Vector3>();
		_renderer = renderer;
		_sceneDepth = sceneDepth;
		_sceneInfo = sceneInfo;
		_sceneNormal = sceneNormal;
		_autodraw = autoDraw;
		_overlayNode = overlayNode;
		_texture = null;
		_renderer.BeginFrame(mask);
		_sceneDepth.Update();
		_sceneInfo.Update();
		_sceneNormal.Update();
		_fallbackRenderer = new ImGuiRenderer(_drawList);
	}

	public PctTexture DrawToTexture()
	{
		if (!_texture.HasValue)
		{
			RenderTarget renderTarget = _renderer.EndFrame(_sceneDepth.SRV, _sceneDepth.UvScale, _sceneInfo.SRV, _sceneNormal.SRV);
			_texture = renderTarget.Texture;
		}
		return _texture.Value;
	}

	public void Dispose()
	{
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_007c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0080: Unknown result type (might be due to invalid IL or missing references)
		//IL_0085: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_009c: Unknown result type (might be due to invalid IL or missing references)
		//IL_011d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0122: Unknown result type (might be due to invalid IL or missing references)
		//IL_019e: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ce: Unknown result type (might be due to invalid IL or missing references)
		if (PctService.DrawList == this)
		{
			PctService.DrawList = null;
		}
		PctTexture pctTexture = DrawToTexture();
		AutoDraw autodraw = _autodraw;
		if (autodraw != AutoDraw.ImGuiOverlay)
		{
			if (autodraw != AutoDraw.NativeOverlay)
			{
				goto IL_00ba;
			}
			if (_overlayNode != null)
			{
				_overlayNode.IsVisible = true;
				_overlayNode.UpdateTexture(_renderer.RenderTarget?.ProcessedTexture, _renderer.RenderTarget?.ProcessedSRV);
				goto IL_00cc;
			}
		}
		ImDrawListPtr drawList = _drawList;
		ImTextureID textureId = pctTexture.TextureId;
		ImGuiViewportPtr mainViewport = ImGuiHelpers.MainViewport;
		Vector2 pos = mainViewport.Pos;
		mainViewport = ImGuiHelpers.MainViewport;
		drawList.AddImage(textureId, pos, mainViewport.Pos + pctTexture.Size);
		goto IL_00ba;
		IL_00cc:
		if (_autodraw != AutoDraw.None)
		{
			Vector2 vector2 = default;
			foreach (var (vector, num, num2, num3) in _dotQueue)
			{
				if (PctService.GameGui.WorldToScreen(vector, ref vector2))
				{
					drawList = _drawList;
					drawList.AddCircleFilled(vector2, num, num2, (int)num3);
				}
			}
			Vector2 vector4 = default;
			foreach (var (vector3, num4, text, windowFontScale) in _textQueue)
			{
				if (PctService.GameGui.WorldToScreen(vector3, ref vector4))
				{
					ImGui.SetWindowFontScale(windowFontScale);
					Vector2 vector5 = vector4 - ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f) / 2f;
					drawList = _drawList;
					drawList.AddText(vector5, num4, ImU8String.op_Implicit(text));
					ImGui.SetWindowFontScale(1f);
				}
			}
		}
		_dotQueue.Clear();
		_textQueue.Clear();
		if (isMyWindow)
		{
			ImGui.End();
		}
		return;
		IL_00ba:
		PctOverlayNode? overlayNode = _overlayNode;
		if (overlayNode != null)
		{
			overlayNode.IsVisible = false;
		}
		goto IL_00cc;
	}

	public void AddText(Vector3 position, uint color, string text, float scale = 1f)
	{
		_textQueue.Add((position, color, text, scale));
	}

	public void AddDot(Vector3 position, float radiusPixels, uint color, uint numSegments = 0u)
	{
		_dotQueue.Add((position, radiusPixels, color, numSegments));
	}

	public void AddClipZone(Rectangle rectangle)
	{
		_renderer.AddClipZone(new Vector2(rectangle.Left, rectangle.Top), new Vector2(rectangle.Right, rectangle.Bottom));
	}

	public void AddClipZone(Vector2 min, Vector2 max)
	{
		_renderer.AddClipZone(min, max);
	}

	public void PathLineTo(Vector3 point)
	{
		_path.Add(point);
	}

	public void PathArcTo(Vector3 point, float radius, float startAngle, float stopAngle, uint numSegments = 0u)
	{
		float num = stopAngle - startAngle;
		if (numSegments == 0)
		{
			numSegments = (uint)(MathF.Abs(num) * 16f);
		}
		float num2 = num / (float)numSegments;
		for (int i = 0; i <= numSegments; i++)
		{
			float x = (float)Math.PI / 2f + startAngle + (float)i * num2;
			Vector3 vector = new Vector3(MathF.Cos(x), 0f, MathF.Sin(x));
			_path.Add(point + radius * vector);
		}
	}

	public void PathStroke(uint color, PctStrokeFlags flags = PctStrokeFlags.None, float thickness = 2f, PctDxParams? p = null)
	{
		bool flag = (flags & PctStrokeFlags.Closed) > PctStrokeFlags.None;
		if (flag && _path.Count >= 3 && _path[0].Equals(_path[_path.Count - 1]))
		{
			_path.RemoveAt(_path.Count - 1);
		}
		if (_renderer.StrokeDegraded)
		{
			_fallbackRenderer.DrawStroke(_path, thickness, color, flag);
		}
		else
		{
			_renderer.DrawStroke(_path, thickness, color, flag, p ?? DefaultParams);
		}
		_path.Clear();
	}

	public void AddTriangleFilled(Vector3 a, Vector3 b, Vector3 c, uint color, PctDxParams? p = null, Vector3? aaMask = null)
	{
		AddTriangleFilled(a, b, c, color, color, color, p, aaMask);
	}

	public void AddTriangleFilled(Vector3 a, Vector3 b, Vector3 c, uint colorA, uint colorB, uint colorC, PctDxParams? p = null, Vector3? aaMask = null)
	{
		_renderer.DrawTriangle(a, b, c, colorA, colorB, colorC, aaMask ?? Vector3.Zero, p ?? DefaultParams);
	}

	public void AddLine(Vector3 start, Vector3 stop, float halfWidth, uint color, float thickness = 2f, PctDxParams? p = null)
	{
		Vector3 vector = stop - start;
		Vector3 vector2 = halfWidth * Vector3.Normalize(Vector3.Cross(vector, Vector3.UnitY));
		AddQuad(start - vector2, stop - vector2, stop + vector2, start + vector2, color, thickness, p);
	}

	public void AddLineFilled(Vector3 start, Vector3 stop, float halfWidth, uint color, uint? outerColor = null, PctDxParams? p = null)
	{
		Vector3 vector = stop - start;
		Vector3 vector2 = halfWidth * Vector3.Normalize(Vector3.Cross(vector, Vector3.UnitY));
		AddQuadFilled(start - vector2, stop - vector2, stop + vector2, start + vector2, color, outerColor ?? color, outerColor ?? color, color, p);
	}

	public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint color, float thickness = 2f, PctDxParams? p = null)
	{
		PathLineTo(a);
		PathLineTo(b);
		PathLineTo(c);
		PathLineTo(d);
		PathStroke(color, PctStrokeFlags.Closed, thickness, p);
	}

	public void AddQuadFilled(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint color, PctDxParams? p = null)
	{
		AddQuadFilled(a, b, c, d, color, color, color, color, p);
	}

	public void AddQuadFilled(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint colorA, uint colorB, uint colorC, uint colorD, PctDxParams? p = null)
	{
		AddTriangleFilled(a, b, c, colorA, colorB, colorC, p, new Vector3(1f, 0f, 1f));
		AddTriangleFilled(a, c, d, colorA, colorC, colorD, p, new Vector3(1f, 1f, 0f));
	}

	public void AddCircle(Vector3 origin, float radius, uint color, uint numSegments = 0u, float thickness = 2f, PctDxParams? p = null)
	{
		PathArcTo(origin, radius, 0f, (float)Math.PI * 2f, numSegments);
		PathStroke(color, PctStrokeFlags.Closed, thickness, p);
	}

	public void AddCircleFilled(Vector3 origin, float radius, uint color, uint? outerColor = null, uint numSegments = 0u, PctDxParams? p = null)
	{
		AddFanFilled(origin, 0f, radius, 0f, (float)Math.PI * 2f, color, outerColor, numSegments, p);
	}

	public void AddArc(Vector3 origin, float radius, float minAngle, float maxAngle, uint color, uint numSegments = 0u, float thickness = 2f, PctDxParams? p = null)
	{
		PathArcTo(origin, radius, minAngle, maxAngle, numSegments);
		PathStroke(color, PctStrokeFlags.None, thickness, p);
	}

	public void AddArcFilled(Vector3 origin, float radius, float minAngle, float maxAngle, uint color, uint? outerColor = null, uint numSegments = 0u, PctDxParams? p = null)
	{
		AddFanFilled(origin, 0f, radius, minAngle, maxAngle, color, outerColor, numSegments, p);
	}

	public void AddConeFilled(Vector3 origin, float radius, float rotation, float angle, uint color, uint? outerColor = null, uint numSegments = 0u, PctDxParams? p = null)
	{
		float num = angle / 2f;
		AddFanFilled(origin, 0f, radius, rotation - num, rotation + num, color, outerColor, numSegments, p);
	}

	public void AddFan(Vector3 origin, float innerRadius, float outerRadius, float minAngle, float maxAngle, uint color, uint numSegments = 0u, float thickness = 2f, PctDxParams? p = null)
	{
		bool flag = (double)(maxAngle - minAngle) >= 6.283184482025146;
		PathArcTo(origin, outerRadius, minAngle, maxAngle, numSegments);
		if (innerRadius > 0f)
		{
			if (flag)
			{
				PathStroke(color, PctStrokeFlags.Closed, thickness, p);
			}
			PathArcTo(origin, innerRadius, maxAngle, minAngle, numSegments);
		}
		else if (!flag)
		{
			PathLineTo(origin);
		}
		PathStroke(color, PctStrokeFlags.Closed, thickness, p);
	}

	public void AddFanFilled(Vector3 origin, float innerRadius, float outerRadius, float minAngle, float maxAngle, uint color, uint? outerColor = null, uint numSegments = 0u, PctDxParams? p = null)
	{
		_renderer.DrawFan(origin, innerRadius, outerRadius, minAngle, maxAngle, color, outerColor ?? color, numSegments, p ?? DefaultParams);
	}

	public void AddSphere(Vector3 origin, float radius, uint color, PctDxParams? p = null)
	{
		_renderer.DrawSphere(origin, radius, color, p ?? DefaultParams);
	}

	public void AddImage(IDalamudTextureWrap textureWrap, Vector3 center, Vector3 right, Vector3 down, PctDxParams? p = null)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		AddImage(textureWrap.Handle, center, right, down, p);
	}

	public void AddImage(ImTextureID textureId, Vector3 center, Vector3 right, Vector3 down, PctDxParams? p = null)
	{
		AddImage((nint)textureId.Handle, center, right, down, p);
	}

	public void AddImage(nint nativePtr, Vector3 center, Vector3 right, Vector3 down, PctDxParams? p = null)
	{
		_renderer.DrawImage(nativePtr, center, right, down, p ?? DefaultParams);
	}

	public void AddSprite(IDalamudTextureWrap textureWrap, Vector3 worldPosition, Vector2 screenSize, Vector2 offset = default(Vector2), PctDxParams? p = null)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		AddSprite(textureWrap.Handle, worldPosition, screenSize, offset, p);
	}

	public void AddSprite(ImTextureID textureId, Vector3 worldPosition, Vector2 screenSize, Vector2 offset = default(Vector2), PctDxParams? p = null)
	{
		AddSprite((nint)textureId.Handle, worldPosition, screenSize, offset, p);
	}

	public void AddSprite(nint nativePtr, Vector3 worldPosition, Vector2 screenSize, Vector2 offset = default(Vector2), PctDxParams? p = null)
	{
		_renderer.DrawSprite(nativePtr, worldPosition, screenSize, offset, p ?? DefaultParams);
	}

	public void AddBillboard(IDalamudTextureWrap textureWrap, Vector3 worldPosition, Vector2 worldSize, PctDxParams? p = null)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		AddBillboard(textureWrap.Handle, worldPosition, worldSize, p);
	}

	public void AddBillboard(ImTextureID textureId, Vector3 worldPosition, Vector2 worldSize, PctDxParams? p = null)
	{
		AddBillboard((nint)textureId.Handle, worldPosition, worldSize, p);
	}

	public void AddBillboard(nint nativePtr, Vector3 worldPosition, Vector2 worldSize, PctDxParams? p = null)
	{
		_renderer.DrawBillboard(nativePtr, worldPosition, worldSize, p ?? DefaultParams);
	}
}
