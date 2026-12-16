using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Common.Math;
using SharpDX;
using SharpDX.Direct3D11;

namespace Pictomancy.DXDraw;

internal class DXRenderer : IDisposable
{
	private enum ProjectionType
	{
		Default,
		Fan,
		Tri,
		Image
	}

	private readonly DepthStencilState _clipZoneDSS;

	private readonly DepthStencilState _shapeDSS;

	private readonly List<(int Count, ProjectionType Type)> _projectedRuns = new List<(int, ProjectionType)>();

	private UIMask mask;

	public RenderContext RenderContext { get; init; } = new RenderContext();

	internal RenderTarget? RenderTarget { get; private set; }

	public TriFill TriFill { get; init; }

	public FanFill? FanFill { get; init; }

	public ProjectedFanFill? ProjectedFanFill { get; init; }

	public ProjectedTriFill? ProjectedTriFill { get; init; }

	public Stroke? Stroke { get; init; }

	public Sphere? Sphere { get; init; }

	public Image? Image { get; init; }

	public Sprite? Sprite { get; init; }

	public FullScreenPass FSP { get; init; }

	public ClipZone ClipZone { get; init; }

	public Matrix ViewProj { get; private set; }

	public SharpDX.Vector2 ViewportSize { get; private set; }

	public System.Numerics.Vector2 ProjScale { get; private set; } = System.Numerics.Vector2.One;

	public System.Numerics.Vector3 CameraPos { get; private set; } = System.Numerics.Vector3.Zero;

	public bool FanDegraded => FanFill == null;

	public bool StrokeDegraded => Stroke == null;

	public DXRenderer(PctOptions options)
	{
		try
		{
			FanFill = new FanFill(RenderContext, options.MaxFans);
		}
		catch (Exception)
		{
			PctService.Log.Error("[Pictomancy] Failed to compile fan shader; starting in degraded mode.", Array.Empty<object>());
		}
		try
		{
			ProjectedFanFill = new ProjectedFanFill(RenderContext, options.MaxFans);
		}
		catch (Exception ex2)
		{
			PctService.Log.Error(ex2, "[Pictomancy] Failed to compile projected fan shader; projection-mode fans will fall back to flat draw.", Array.Empty<object>());
		}
		try
		{
			ProjectedTriFill = new ProjectedTriFill(RenderContext, Math.Max(1, options.MaxTriangleVertices / 3));
		}
		catch (Exception ex3)
		{
			PctService.Log.Error(ex3, "[Pictomancy] Failed to compile projected triangle shader; projection-mode triangles will fall back to flat draw.", Array.Empty<object>());
		}
		try
		{
			Stroke = new Stroke(RenderContext, options.MaxStrokeSegments);
		}
		catch (Exception ex4)
		{
			PctService.Log.Error(ex4, "[Pictomancy] Failed to compile stroke shader; starting in degraded mode.", Array.Empty<object>());
		}
		try
		{
			Sphere = new Sphere(RenderContext, options.MaxSpheres);
		}
		catch (Exception ex5)
		{
			PctService.Log.Error(ex5, "[Pictomancy] Failed to compile sphere shader; sphere draws will be skipped.", Array.Empty<object>());
		}
		try
		{
			Image = new Image(RenderContext, options.MaxImages);
		}
		catch (Exception ex6)
		{
			PctService.Log.Error(ex6, "[Pictomancy] Failed to compile image shader; image draws will be skipped.", Array.Empty<object>());
		}
		try
		{
			Sprite = new Sprite(RenderContext, options.MaxSprites);
		}
		catch (Exception ex7)
		{
			PctService.Log.Error(ex7, "[Pictomancy] Failed to compile sprite shader; sprite draws will be skipped.", Array.Empty<object>());
		}
		TriFill = new TriFill(RenderContext, options.MaxTriangleVertices + (FanDegraded ? (options.MaxFans * 360) : 0));
		FSP = new FullScreenPass(RenderContext);
		ClipZone = new ClipZone(RenderContext, options.MaxClipZones);
		DepthStencilStateDescription description = DepthStencilStateDescription.Default();
		description.IsDepthEnabled = false;
		description.DepthWriteMask = DepthWriteMask.Zero;
		description.IsStencilEnabled = true;
		description.StencilReadMask = byte.MaxValue;
		description.StencilWriteMask = byte.MaxValue;
		description.FrontFace = new DepthStencilOperationDescription
		{
			FailOperation = StencilOperation.Keep,
			DepthFailOperation = StencilOperation.Keep,
			PassOperation = StencilOperation.Replace,
			Comparison = Comparison.Always
		};
		description.BackFace = description.FrontFace;
		_clipZoneDSS = new DepthStencilState(RenderContext.Device, description);
		DepthStencilStateDescription description2 = DepthStencilStateDescription.Default();
		description2.IsDepthEnabled = false;
		description2.DepthWriteMask = DepthWriteMask.Zero;
		description2.IsStencilEnabled = true;
		description2.StencilReadMask = byte.MaxValue;
		description2.StencilWriteMask = 0;
		description2.FrontFace = new DepthStencilOperationDescription
		{
			FailOperation = StencilOperation.Keep,
			DepthFailOperation = StencilOperation.Keep,
			PassOperation = StencilOperation.Keep,
			Comparison = Comparison.Equal
		};
		description2.BackFace = description2.FrontFace;
		_shapeDSS = new DepthStencilState(RenderContext.Device, description2);
	}

	public void Dispose()
	{
		RenderTarget?.Dispose();
		TriFill.Dispose();
		FanFill?.Dispose();
		ProjectedFanFill?.Dispose();
		ProjectedTriFill?.Dispose();
		Stroke?.Dispose();
		Sphere?.Dispose();
		Image?.Dispose();
		Sprite?.Dispose();
		ClipZone.Dispose();
		FSP.Dispose();
		_clipZoneDSS.Dispose();
		_shapeDSS.Dispose();
		RenderContext.Dispose();
	}

	internal unsafe void BeginFrame(UIMask mask)
	{
		//IL_0074: Unknown result type (might be due to invalid IL or missing references)
		//IL_0079: Unknown result type (might be due to invalid IL or missing references)
		//IL_007c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_0096: Unknown result type (might be due to invalid IL or missing references)
		this.mask = mask;
		RenderContext.BeginFrame();
		Device* ptr = Device.Instance();
		ViewportSize = new SharpDX.Vector2(((Device)ptr).Width, ((Device)ptr).Height);
		ViewProj = (Matrix)((Control)Control.Instance()).ViewProjectionMatrix;
		Camera* activeCamera = ((CameraManager)(&((Control)Control.Instance()).CameraManager)).GetActiveCamera();
		Camera* ptr2 = ((activeCamera != null) ? ((Camera)(&((Camera)activeCamera).SceneCamera)).RenderCamera : null);
		if (ptr2 != null)
		{
			Matrix4x4 projectionMatrix = ((Camera)ptr2).ProjectionMatrix;
			ProjScale = new System.Numerics.Vector2(projectionMatrix.M11, projectionMatrix.M22);
			CameraPos = Vector3.op_Implicit(((Camera)ptr2).Origin);
		}
		bool flag = mask == UIMask.BackbufferAlpha;
		FSP.UpdateConstants(RenderContext, new FullScreenPass.Constants
		{
			MaxAlpha = PctService.Hints.MaxAlphaFraction,
			UseMask = (flag ? 1f : 0f)
		});
		if (RenderTarget == null || RenderTarget.Size != ViewportSize)
		{
			RenderTarget?.Dispose();
			RenderTarget = new RenderTarget(RenderContext, (int)ViewportSize.X, (int)ViewportSize.Y, PctService.Hints.AlphaBlendMode);
		}
		RenderTarget.Bind(RenderContext);
	}

	internal unsafe RenderTarget EndFrame(ShaderResourceView? sceneDepthSRV, SharpDX.Vector2 sceneDepthUvScale, ShaderResourceView? sceneInfoSRV, ShaderResourceView? sceneNormalSRV)
	{
		//IL_019f: Unknown result type (might be due to invalid IL or missing references)
		System.Numerics.Vector2 vector = new System.Numerics.Vector2(ViewportSize.X, ViewportSize.Y);
		System.Numerics.Vector2 pixelToUv = new System.Numerics.Vector2(sceneDepthUvScale.X, sceneDepthUvScale.Y) / vector;
		TriFill.UpdateConstants(new TriFill.Constants
		{
			ViewProj = ViewProj,
			PixelToUv = pixelToUv
		});
		FanFill?.UpdateConstants(new FanFill.Constants
		{
			ViewProj = ViewProj,
			PixelToUv = pixelToUv
		});
		Stroke?.UpdateConstants(new Stroke.Constants
		{
			ViewProj = ViewProj,
			RenderTargetSize = vector,
			PixelToUv = pixelToUv
		});
		Sprite? sprite = Sprite;
		if (sprite != null && sprite.HasPending)
		{
			Sprite.UpdateConstants(new Sprite.Constants
			{
				ViewProj = ViewProj,
				RenderTargetSize = vector,
				PixelToUv = pixelToUv
			});
		}
		ProjectedFanFill? projectedFanFill = ProjectedFanFill;
		if (projectedFanFill == null || !projectedFanFill.HasPending)
		{
			ProjectedTriFill? projectedTriFill = ProjectedTriFill;
			if (projectedTriFill == null || !projectedTriFill.HasPending)
			{
				Sphere? sphere = Sphere;
				if (sphere == null || !sphere.HasPending)
				{
					Image? image = Image;
					if (image == null || !image.HasPending)
					{
						goto IL_0308;
					}
				}
			}
		}
		Matrix viewProj = ViewProj;
		viewProj.Invert();
		Camera* activeCamera = ((CameraManager)(&((Control)Control.Instance()).CameraManager)).GetActiveCamera();
		Camera* ptr = ((activeCamera != null) ? ((Camera)(&((Camera)activeCamera).SceneCamera)).RenderCamera : null);
		if (ptr != null)
		{
			_ = *ptr;
		}
		ProjectedFanFill? projectedFanFill2 = ProjectedFanFill;
		if (projectedFanFill2 != null && projectedFanFill2.HasPending)
		{
			ProjectedFanFill.UpdateConstants(new ProjectedFanFill.Constants
			{
				ViewProj = ViewProj,
				InvViewProj = viewProj,
				RenderTargetSize = vector,
				PixelToUv = pixelToUv,
				CameraPos = CameraPos
			});
		}
		ProjectedTriFill? projectedTriFill2 = ProjectedTriFill;
		if (projectedTriFill2 != null && projectedTriFill2.HasPending)
		{
			ProjectedTriFill.UpdateConstants(new ProjectedTriFill.Constants
			{
				ViewProj = ViewProj,
				InvViewProj = viewProj,
				RenderTargetSize = vector,
				PixelToUv = pixelToUv,
				CameraPos = CameraPos
			});
		}
		Sphere? sphere2 = Sphere;
		if (sphere2 != null && sphere2.HasPending)
		{
			Sphere.UpdateConstants(new Sphere.Constants
			{
				ViewProj = ViewProj,
				InvViewProj = viewProj,
				RenderTargetSize = vector,
				PixelToUv = pixelToUv,
				CameraPos = CameraPos
			});
		}
		Image? image2 = Image;
		if (image2 != null && image2.HasPending)
		{
			Image.UpdateConstants(new Image.Constants
			{
				ViewProj = ViewProj,
				InvViewProj = viewProj,
				RenderTargetSize = vector,
				PixelToUv = pixelToUv
			});
		}
		goto IL_0308;
		IL_0308:
		if (!TriFill.HasPending)
		{
			FanFill? fanFill = FanFill;
			if (fanFill == null || !fanFill.HasPending)
			{
				ProjectedFanFill? projectedFanFill3 = ProjectedFanFill;
				if (projectedFanFill3 == null || !projectedFanFill3.HasPending)
				{
					ProjectedTriFill? projectedTriFill3 = ProjectedTriFill;
					if (projectedTriFill3 == null || !projectedTriFill3.HasPending)
					{
						Stroke? stroke = Stroke;
						if (stroke == null || !stroke.HasPending)
						{
							Sphere? sphere3 = Sphere;
							if (sphere3 == null || !sphere3.HasPending)
							{
								Image? image3 = Image;
								if (image3 == null || !image3.HasPending)
								{
									Sprite? sprite2 = Sprite;
									if (sprite2 == null || !sprite2.HasPending)
									{
										goto IL_04d5;
									}
								}
							}
						}
					}
				}
			}
		}
		if (sceneDepthSRV != null)
		{
			RenderContext.Context.OutputMerger.SetTargets(RenderTarget.ClipStencilDSV);
			RenderContext.Context.ClearDepthStencilView(RenderTarget.ClipStencilDSV, DepthStencilClearFlags.Stencil, 0f, 0);
			if (ClipZone.HasPending)
			{
				ClipZone.UpdateConstants(new ClipZone.Constants
				{
					ViewportSize = vector
				});
				RenderContext.Context.OutputMerger.SetDepthStencilState(_clipZoneDSS, 1);
				ClipZone.Flush();
			}
			RenderContext.Context.OutputMerger.SetTargets(RenderTarget.ClipStencilDSV, RenderTarget.BaseRTV);
			RenderContext.Context.OutputMerger.SetDepthStencilState(_shapeDSS);
			RenderContext.Context.PixelShader.SetShaderResource(0, sceneDepthSRV);
			RenderContext.Context.PixelShader.SetShaderResource(1, sceneInfoSRV);
			RenderContext.Context.PixelShader.SetShaderResource(2, sceneNormalSRV);
		}
		goto IL_04d5;
		IL_04d5:
		FlushProjectedInOrder();
		TriFill.Flush();
		FanFill?.Flush();
		Sphere?.Flush();
		Image?.FlushFlat(CameraPos);
		Sprite?.Flush(CameraPos);
		Stroke?.Flush();
		Device* ptr2 = Device.Instance();
		if (ptr2 != null && ((Device)ptr2).SwapChain != null && ((SwapChain)((Device)ptr2).SwapChain).BackBuffer != null && ((Texture)((SwapChain)((Device)ptr2).SwapChain).BackBuffer).D3D11Texture2D != null)
		{
			void* d3D11Texture2D = ((Texture)((SwapChain)((Device)ptr2).SwapChain).BackBuffer).D3D11Texture2D;
			Marshal.AddRef((nint)d3D11Texture2D);
			using Texture2D backBuffer = new Texture2D((nint)d3D11Texture2D);
			RenderTarget.ExecuteFSP(RenderContext, backBuffer, FSP);
		}
		else
		{
			PctService.Log.Warning("[Pictomancy] DXRenderer.EndFrame: Device or BackBuffer is null; skipping combined pass.", Array.Empty<object>());
		}
		RenderContext.Execute();
		return RenderTarget;
	}

	public void DrawText(System.Numerics.Vector2 position, string text)
	{
		throw new NotImplementedException("try again later");
	}

	private void FlushProjectedInOrder()
	{
		ProjectedFanFill?.EndBuilder();
		ProjectedTriFill?.EndBuilder();
		Image?.EndProjectedBuilder();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (var projectedRun in _projectedRuns)
		{
			var (num4, _) = projectedRun;
			switch (projectedRun.Type)
			{
			case ProjectionType.Fan:
				ProjectedFanFill.FlushRange(num, num4);
				num += num4;
				break;
			case ProjectionType.Tri:
				ProjectedTriFill.FlushRange(num2, num4);
				num2 += num4;
				break;
			case ProjectionType.Image:
				Image.FlushProjectedRange(num3, num4);
				num3 += num4;
				break;
			}
		}
		_projectedRuns.Clear();
	}

	private void AppendProjectedRun(ProjectionType type)
	{
		(int, ProjectionType) tuple = _projectedRuns.ElementAtOrDefault(_projectedRuns.Count - 1);
		if (tuple.Item2 == type)
		{
			List<(int Count, ProjectionType Type)> projectedRuns = _projectedRuns;
			projectedRuns[projectedRuns.Count - 1] = (tuple.Item1 + 1, type);
		}
		else
		{
			_projectedRuns.Add((1, type));
		}
	}

	public void DrawTriangle(System.Numerics.Vector3 a, System.Numerics.Vector3 b, System.Numerics.Vector3 c, uint colorA, uint colorB, uint colorC, System.Numerics.Vector3 aaMask, PctDxParams p)
	{
		if (p.ProjectionHeight > 0f && ProjectedTriFill != null)
		{
			ProjectedTriFill.Add(a, b, c, colorA, colorB, colorC, aaMask, p);
			AppendProjectedRun(ProjectionType.Tri);
		}
		else
		{
			TriFill.Add(a, b, c, colorA, colorB, colorC, p);
		}
	}

	public void AddClipZone(System.Numerics.Vector2 min, System.Numerics.Vector2 max)
	{
		ClipZone.Add(min, max);
	}

	private void DrawTriangleFan(System.Numerics.Vector3 center, float innerRadius, float outerRadius, float minAngle, float maxAngle, uint innerColor, uint outerColor, uint numSegments, PctDxParams p)
	{
		float num = maxAngle - minAngle;
		if (numSegments == 0)
		{
			numSegments = (uint)(MathF.Abs(num) * 8f);
		}
		float num2 = num / (float)numSegments;
		System.Numerics.Vector3 vector = default;
		for (int i = 0; i <= numSegments; i++)
		{
			float x = (float)Math.PI / 2f + minAngle + (float)i * num2;
			System.Numerics.Vector3 vector2 = new System.Numerics.Vector3(MathF.Cos(x), 0f, MathF.Sin(x));
			if (i > 0)
			{
				if (innerRadius > 0f)
				{
					DrawTriangle(center + innerRadius * vector, center + outerRadius * vector, center + outerRadius * vector2, innerColor, outerColor, outerColor, System.Numerics.Vector3.Zero, p);
					DrawTriangle(center + outerRadius * vector2, center + innerRadius * vector2, center + innerRadius * vector, outerColor, innerColor, innerColor, System.Numerics.Vector3.Zero, p);
				}
				else
				{
					DrawTriangle(center, center + outerRadius * vector, center + outerRadius * vector2, innerColor, outerColor, outerColor, System.Numerics.Vector3.Zero, p);
				}
			}
			vector = vector2;
		}
	}

	public void DrawFan(System.Numerics.Vector3 center, float innerRadius, float outerRadius, float minAngle, float maxAngle, uint innerColor, uint outerColor, uint numSegments, PctDxParams p)
	{
		bool flag = p.ProjectionHeight > 0f;
		if (flag && ProjectedFanFill != null && numSegments == 0)
		{
			ProjectedFanFill.Add(center, innerRadius, outerRadius, minAngle, maxAngle, innerColor, outerColor, p);
			AppendProjectedRun(ProjectionType.Fan);
		}
		else if (!flag && !FanDegraded && numSegments == 0)
		{
			FanFill.Add(center, innerRadius, outerRadius, minAngle, maxAngle, innerColor, outerColor, p);
		}
		else
		{
			DrawTriangleFan(center, innerRadius, outerRadius, minAngle, maxAngle, innerColor, outerColor, numSegments, p);
		}
	}

	public void DrawStroke(IEnumerable<System.Numerics.Vector3> world, float thickness, uint color, bool closed, PctDxParams p)
	{
		Stroke?.Add(world.ToArray(), thickness, color, closed, p);
	}

	public void DrawSphere(System.Numerics.Vector3 center, float radius, uint color, PctDxParams p)
	{
		Sphere?.Add(center, radius, color, p);
	}

	public void DrawImage(nint nativePtr, System.Numerics.Vector3 center, System.Numerics.Vector3 right, System.Numerics.Vector3 down, PctDxParams p)
	{
		if (Image != null)
		{
			Image.Add(nativePtr, center, right, down, p);
			if (p.ProjectionHeight > 0f)
			{
				AppendProjectedRun(ProjectionType.Image);
			}
		}
	}

	public void DrawSprite(nint nativePtr, System.Numerics.Vector3 worldPosition, System.Numerics.Vector2 screenSize, System.Numerics.Vector2 offset, PctDxParams p)
	{
		Sprite?.Add(nativePtr, worldPosition, screenSize, offset, p);
	}

	public void DrawBillboard(nint nativePtr, System.Numerics.Vector3 worldPosition, System.Numerics.Vector2 worldSize, PctDxParams p)
	{
		if (Sprite != null)
		{
			float num = worldPosition.X * ViewProj.M14 + worldPosition.Y * ViewProj.M24 + worldPosition.Z * ViewProj.M34 + ViewProj.M44;
			if (!(num <= 0f))
			{
				System.Numerics.Vector2 vector = new System.Numerics.Vector2(ProjScale.X * ViewportSize.X, ProjScale.Y * ViewportSize.Y) * 0.5f / num;
				Sprite.Add(nativePtr, worldPosition, worldSize * vector, System.Numerics.Vector2.Zero, p);
			}
		}
	}

	private unsafe static Matrix ReadMatrix(nint address)
	{
		float* ptr = (float*)address;
		Matrix result = default;
		for (int i = 0; i < 16; i++)
		{
			result[i] = *(ptr++);
		}
		return result;
	}

	internal static int AlignTo16<T>() where T : unmanaged
	{
		return (Unsafe.SizeOf<T>() + 15) & -16;
	}
}
