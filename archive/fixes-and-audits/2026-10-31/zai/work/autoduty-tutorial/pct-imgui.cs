using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Common.Math;

namespace Pictomancy.ImGuiDraw;

internal class ImGuiRenderer
{
	private readonly ImDrawListPtr drawList;

	private readonly Matrix4x4 viewProj;

	private readonly Vector4 nearPlane;

	public unsafe ImGuiRenderer(ImDrawListPtr drawList)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		this.drawList = drawList;
		viewProj = Matrix4x4.op_Implicit(((Control)Control.Instance()).ViewProjectionMatrix);
		Camera* activeCamera = ((CameraManager)(&((Control)Control.Instance()).CameraManager)).GetActiveCamera();
		Camera* ptr = ((activeCamera != null) ? ((Camera)(&((Camera)activeCamera).SceneCamera)).RenderCamera : null);
		if (ptr != null && Matrix4x4.Invert(Matrix4x4.op_Implicit(((Camera)ptr).ProjectionMatrix), out var result))
		{
			Matrix4x4 matrix4x = viewProj * result;
			nearPlane = new Vector4(matrix4x.M13, matrix4x.M23, matrix4x.M33, matrix4x.M43 + ((Camera)ptr).NearPlane);
		}
	}

	public void DrawStroke(IEnumerable<Vector3> worldCoords, float thickness, uint color, bool closed = false)
	{
		IEnumerator<Vector3> enumerator = worldCoords.GetEnumerator();
		if (enumerator.MoveNext())
		{
			Vector3 current = enumerator.Current;
			Vector3 start = current;
			while (enumerator.MoveNext())
			{
				Vector3 current2 = enumerator.Current;
				DrawStroke(start, current2, thickness, color);
				start = current2;
			}
			if (closed)
			{
				DrawStroke(start, current, thickness, color);
			}
		}
	}

	public void DrawStroke(Vector3 start, Vector3 stop, float thickness, uint color)
	{
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0059: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		if (Utils.ClipLineToPlane(nearPlane, ref start, ref stop, out var _) != Utils.LineClipStatus.NotVisible)
		{
			ImDrawListPtr val = drawList;
			val.PathClear();
			val = drawList;
			val.PathLineTo(Utils.WorldToScreenOld(in viewProj, in start));
			val = drawList;
			val.PathLineTo(Utils.WorldToScreenOld(in viewProj, in stop));
			val = drawList;
			val.PathStroke(color, (ImDrawFlags)0, thickness);
		}
	}
}
