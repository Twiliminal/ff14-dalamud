using System;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using SharpDX;
using SharpDX.Direct3D11;

namespace Pictomancy.DXDraw;

internal class SceneInfo : IDisposable
{
	private nint _cachedSrvPtr;

	private ShaderResourceView? _srv;

	public RenderContext RenderContext { get; init; } = new RenderContext();

	internal ShaderResourceView? SRV => _srv;

	public Vector2 UvScale { get; private set; } = new Vector2(1f, 1f);

	public void Dispose()
	{
		DropSrv();
		RenderContext.Dispose();
	}

	private void DropSrv()
	{
		if (_srv != null)
		{
			_srv.NativePointer = IntPtr.Zero;
			_srv.Dispose();
			_srv = null;
		}
		_cachedSrvPtr = IntPtr.Zero;
	}

	internal unsafe void Update()
	{
		RenderTargetManager* ptr = RenderTargetManager.Instance();
		if (ptr == null)
		{
			return;
		}
		Texture* value = ((RenderTargetManager)ptr).GBuffers[3].Value;
		if (value == null || ((Texture)value).D3D11ShaderResourceView == null)
		{
			DropSrv();
			PctService.Log.Warning("[Pictomancy] SceneInfo.Update: source unavailable.", Array.Empty<object>());
			return;
		}
		nint d3D11ShaderResourceView = (nint)((Texture)value).D3D11ShaderResourceView;
		if (d3D11ShaderResourceView != _cachedSrvPtr)
		{
			DropSrv();
			_cachedSrvPtr = d3D11ShaderResourceView;
			_srv = new ShaderResourceView(d3D11ShaderResourceView);
		}
		UvScale = new Vector2((((Texture)value).AllocatedWidth != 0) ? ((float)((Texture)value).ActualWidth / (float)((Texture)value).AllocatedWidth) : 1f, (((Texture)value).AllocatedHeight != 0) ? ((float)((Texture)value).ActualHeight / (float)((Texture)value).AllocatedHeight) : 1f);
	}
}
