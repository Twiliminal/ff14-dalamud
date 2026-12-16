using System;
using SharpDX;
using SharpDX.DXGI;
using SharpDX.Direct3D11;

namespace Pictomancy.DXDraw;

internal class RenderTarget : IDisposable
{
	private readonly Texture2D _baseRT;

	private readonly RenderTargetView _baseRTV;

	private readonly ShaderResourceView _baseSRV;

	private readonly Texture2D _processedRT;

	private readonly RenderTargetView _processedRTV;

	private readonly ShaderResourceView _processedSRV;

	private Texture2D? _backBufferCopy;

	private ShaderResourceView? _backBufferSRV;

	private readonly Texture2D _clipStencil;

	private readonly DepthStencilView _clipStencilDSV;

	private readonly BlendState _defaultBlendState;

	public Vector2 Size { get; private set; }

	public uint Width => (uint)Size.X;

	public uint Height => (uint)Size.Y;

	internal DepthStencilView ClipStencilDSV => _clipStencilDSV;

	internal RenderTargetView BaseRTV => _baseRTV;

	public nint ImguiHandle => _processedSRV.NativePointer;

	public PctTexture Texture => new PctTexture(ImguiHandle, Width, Height);

	public Texture2D ProcessedTexture => _processedRT;

	public ShaderResourceView ProcessedSRV => _processedSRV;

	public RenderTarget(RenderContext ctx, int width, int height, AlphaBlendMode blendMode)
	{
		Size = new Vector2(width, height);
		Texture2DDescription description = new Texture2DDescription
		{
			Width = width,
			Height = height,
			MipLevels = 1,
			ArraySize = 1,
			Format = Format.B8G8R8A8_UNorm,
			SampleDescription = new SampleDescription(1, 0),
			Usage = ResourceUsage.Default,
			BindFlags = (BindFlags.ShaderResource | BindFlags.RenderTarget),
			CpuAccessFlags = CpuAccessFlags.None,
			OptionFlags = ResourceOptionFlags.None
		};
		_baseRT = new Texture2D(ctx.Device, description);
		_baseRTV = new RenderTargetView(ctx.Device, _baseRT);
		_baseSRV = new ShaderResourceView(ctx.Device, _baseRT);
		_processedRT = new Texture2D(ctx.Device, description);
		_processedRTV = new RenderTargetView(ctx.Device, _processedRT);
		_processedSRV = new ShaderResourceView(ctx.Device, _processedRT);
		Texture2DDescription description2 = new Texture2DDescription
		{
			Width = width,
			Height = height,
			MipLevels = 1,
			ArraySize = 1,
			Format = Format.R24G8_Typeless,
			SampleDescription = new SampleDescription(1, 0),
			Usage = ResourceUsage.Default,
			BindFlags = BindFlags.DepthStencil,
			CpuAccessFlags = CpuAccessFlags.None,
			OptionFlags = ResourceOptionFlags.None
		};
		_clipStencil = new Texture2D(ctx.Device, description2);
		DepthStencilViewDescription description3 = new DepthStencilViewDescription
		{
			Format = Format.D24_UNorm_S8_UInt,
			Dimension = DepthStencilViewDimension.Texture2D
		};
		description3.Texture2D.MipSlice = 0;
		_clipStencilDSV = new DepthStencilView(ctx.Device, _clipStencil, description3);
		BlendStateDescription description4 = BlendStateDescription.Default();
		if (blendMode != AlphaBlendMode.None)
		{
			description4.RenderTarget[0].IsBlendEnabled = true;
			description4.RenderTarget[0].SourceBlend = BlendOption.SourceAlpha;
			description4.RenderTarget[0].DestinationBlend = BlendOption.InverseSourceAlpha;
			description4.RenderTarget[0].BlendOperation = BlendOperation.Add;
			description4.RenderTarget[0].SourceAlphaBlend = BlendOption.One;
			description4.RenderTarget[0].DestinationAlphaBlend = BlendOption.InverseSourceAlpha;
			switch (blendMode)
			{
			case AlphaBlendMode.Add:
				description4.RenderTarget[0].AlphaBlendOperation = BlendOperation.Add;
				break;
			case AlphaBlendMode.Max:
				description4.RenderTarget[0].AlphaBlendOperation = BlendOperation.Maximum;
				break;
			}
			description4.RenderTarget[0].RenderTargetWriteMask = ColorWriteMaskFlags.All;
		}
		_defaultBlendState = new BlendState(ctx.Device, description4);
	}

	public void Bind(RenderContext ctx)
	{
		ctx.Context.ClearRenderTargetView(_baseRTV, default);
		ctx.Context.Rasterizer.SetViewport(0f, 0f, Size.X, Size.Y);
		ctx.Context.OutputMerger.SetBlendState(_defaultBlendState);
		ctx.Context.OutputMerger.SetTargets(_baseRTV);
	}

	public void ExecuteFSP(RenderContext ctx, Texture2D backBuffer, FullScreenPass fsp)
	{
		ValidateBackBufferResources(ctx.Device, backBuffer.Description);
		ctx.Context.CopyResource(backBuffer, _backBufferCopy);
		using BlendState blendStateRef = new BlendState(ctx.Device, BlendStateDescription.Default());
		ctx.Context.OutputMerger.SetBlendState(blendStateRef);
		ctx.Context.ClearRenderTargetView(_processedRTV, default);
		ctx.Context.OutputMerger.SetTargets(_processedRTV);
		fsp.Draw(ctx, _baseSRV, _backBufferSRV);
	}

	private void ValidateBackBufferResources(SharpDX.Direct3D11.Device device, Texture2DDescription backBufferDesc)
	{
		if (_backBufferCopy == null || _backBufferCopy.Description.Width != backBufferDesc.Width || _backBufferCopy.Description.Height != backBufferDesc.Height)
		{
			_backBufferCopy?.Dispose();
			_backBufferSRV?.Dispose();
			Texture2DDescription description = backBufferDesc;
			description.BindFlags = BindFlags.ShaderResource;
			description.Format = description.Format.ToUNorm();
			_backBufferCopy = new Texture2D(device, description);
			_backBufferSRV = new ShaderResourceView(device, _backBufferCopy);
		}
	}

	public void Dispose()
	{
		_baseRT.Dispose();
		_baseRTV.Dispose();
		_baseSRV.Dispose();
		_processedRT?.Dispose();
		_processedRTV?.Dispose();
		_processedSRV?.Dispose();
		_clipStencil.Dispose();
		_clipStencilDSV.Dispose();
		_backBufferCopy?.Dispose();
		_backBufferSRV?.Dispose();
		_defaultBlendState.Dispose();
	}
}
