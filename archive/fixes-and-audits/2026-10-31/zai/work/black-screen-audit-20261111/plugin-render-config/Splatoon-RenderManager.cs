using System;
using System.Collections.Generic;
using System.Numerics;
using ECommons;
using ECommons.Logging;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Common.Math;
using Splatoon.RenderEngines.DirectX11;
using Splatoon.RenderEngines.ImGuiLegacy;
using Splatoon.Structures;

namespace Splatoon.RenderEngines;

public class RenderManager : IDisposable
{
	internal DirectX11Renderer DirectX11Renderer;

	internal ImGuiLegacyRenderer ImGuiLegacyRenderer;

	private unsafe uint* FrameCounter = &((Framework)Framework.Instance()).FrameCounter;

	private uint NearPlaneFrame;

	public unsafe Vector4? NearPlane
	{
		get
		{
			if (NearPlaneFrame != *FrameCounter)
			{
				try
				{
					field = GetNearPlane();
				}
				catch (Exception e)
				{
					string text = e.ToStringFull();
					if (EzThrottler.Throttle(text, 10000))
					{
						PluginLog.Error(text);
					}
				}
				NearPlaneFrame = *FrameCounter;
			}
			return field;
		}
	}

	private unsafe RenderManager()
	{
		DirectX11Renderer = new DirectX11Renderer();
		ImGuiLegacyRenderer = new ImGuiLegacyRenderer();
	}

	internal void ReloadEngine(RenderEngineKind kind)
	{
		if (kind == RenderEngineKind.DirectX11)
		{
			try
			{
				DirectX11Renderer?.Dispose();
			}
			catch (Exception e)
			{
				e.Log();
			}
			DirectX11Renderer = new DirectX11Renderer();
		}
		if (kind == RenderEngineKind.ImGui_Legacy)
		{
			try
			{
				ImGuiLegacyRenderer?.Dispose();
			}
			catch (Exception e2)
			{
				e2.Log();
			}
			ImGuiLegacyRenderer = new ImGuiLegacyRenderer();
		}
	}

	internal RenderEngine GetRenderer()
	{
		if (Splatoon.P.Config.RenderEngineKind == RenderEngineKind.DirectX11 && DirectX11Renderer.Enabled && DirectX11Renderer.LoadError == null)
		{
			return DirectX11Renderer;
		}
		return ImGuiLegacyRenderer;
	}

	internal RenderEngine GetRenderer(Element element)
	{
		if (element.RenderEngineKind == RenderEngineKind.Unspecified)
		{
			return GetRenderer();
		}
		if (element.RenderEngineKind == RenderEngineKind.DirectX11 && DirectX11Renderer.Enabled && DirectX11Renderer.LoadError == null)
		{
			return DirectX11Renderer;
		}
		return ImGuiLegacyRenderer;
	}

	internal void ClearDisplayObjects()
	{
		DirectX11Renderer.DisplayObjects.Clear();
		ImGuiLegacyRenderer.DisplayObjects.Clear();
	}

	internal void StoreDisplayObjects()
	{
		DirectX11Renderer.StoreDisplayObjects();
		ImGuiLegacyRenderer.StoreDisplayObjects();
	}

	internal void RestoreDisplayObjects()
	{
		DirectX11Renderer.RestoreDisplayObjects();
		ImGuiLegacyRenderer.RestoreDisplayObjects();
	}

	internal List<DisplayObject> GetUnifiedDisplayObjects()
	{
		List<DisplayObject> list = new List<DisplayObject>();
		foreach (DisplayObject displayObject in DirectX11Renderer.DisplayObjects)
		{
			displayObject.RenderEngineKind = RenderEngineKind.DirectX11;
			list.Add(displayObject);
		}
		foreach (DisplayObject displayObject2 in ImGuiLegacyRenderer.DisplayObjects)
		{
			displayObject2.RenderEngineKind = RenderEngineKind.ImGui_Legacy;
			list.Add(displayObject2);
		}
		return list;
	}

	internal void InjectDisplayObjects(List<DisplayObject> displayObjects)
	{
		foreach (DisplayObject displayObject in displayObjects)
		{
			if (displayObject.RenderEngineKind == RenderEngineKind.DirectX11)
			{
				DirectX11Renderer.DisplayObjects.Add(displayObject);
			}
			if (displayObject.RenderEngineKind == RenderEngineKind.ImGui_Legacy)
			{
				ImGuiLegacyRenderer.DisplayObjects.Add(displayObject);
			}
		}
	}

	internal void DrawCommonSettings(RenderEngineKind kind)
	{
		if (kind == RenderEngineKind.DirectX11)
		{
			DirectX11Renderer.DrawSettings();
		}
		if (kind == RenderEngineKind.ImGui_Legacy)
		{
			ImGuiLegacyRenderer.DrawSettings();
		}
	}

	private unsafe Vector4? GetNearPlane()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		Matrix4x4 matrix4x = Matrix4x4.op_Implicit(((Control)Control.Instance()).ViewProjectionMatrix);
		Camera* activeCamera = ((CameraManager)(&((Control)Control.Instance()).CameraManager)).GetActiveCamera();
		Camera* ptr = ((activeCamera != null) ? ((Camera)(&((Camera)activeCamera).SceneCamera)).RenderCamera : null);
		if (ptr == null)
		{
			return null;
		}
		if (!Matrix4x4.Invert(Matrix4x4.op_Implicit(((Camera)ptr).ProjectionMatrix), out var result))
		{
			return null;
		}
		Matrix4x4 matrix4x2 = matrix4x * result;
		return new Vector4(matrix4x2.M13, matrix4x2.M23, matrix4x2.M33, matrix4x2.M43 + ((Camera)ptr).NearPlane);
	}

	public void Dispose()
	{
		DirectX11Renderer.Dispose();
		ImGuiLegacyRenderer.Dispose();
	}
}
