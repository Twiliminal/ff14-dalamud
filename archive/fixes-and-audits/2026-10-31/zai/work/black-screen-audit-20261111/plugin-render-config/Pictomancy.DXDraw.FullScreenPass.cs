using System;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;

namespace Pictomancy.DXDraw;

internal class FullScreenPass : IDisposable
{
	public struct Constants
	{
		public float MaxAlpha;

		public float UseMask;
	}

	private readonly SharpDX.Direct3D11.Buffer _constantBuffer;

	private readonly VertexShader _vs;

	private readonly PixelShader _ps;

	public FullScreenPass(RenderContext ctx)
	{
		CompilationResult compilationResult = ShaderBytecode.Compile("cbuffer Constants : register(b0)\n{\n    float maxAlpha;\n    float useMask;\n};\n\nTexture2D<float4> inputTexture : register(t0);\nTexture2D<float4> maskTexture  : register(t1);\n\nSamplerState TextureSampler\n{\n    Filter = MIN_MAG_MIP_POINT;\n    AddressU = CLAMP;\n    AddressV = CLAMP;\n};\n\nstruct VSOutput\n{\n    float4 pos : SV_POSITION;\n    float2 uv: TEXCOORD;\n};\n\nVSOutput vs(uint id : SV_VertexID)\n{\n    VSOutput output;\n\tfloat2 uv = float2((id << 1) & 2, id & 2);\n\toutput.pos = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);\n    output.uv = uv;\n    return output;\n}\n\nfloat4 ps(VSOutput input) : SV_Target\n{\n    float4 color = inputTexture.Sample(TextureSampler, input.uv);\n    if (color.a > 0)\n    {\n        color.rgb /= color.a;\n    }\n\n    float maskAlpha = 1.0;\n    if (useMask > 0.5)\n    {\n        float4 mask = maskTexture.Sample(TextureSampler, input.uv);\n        // Apply mask alpha squared.\n        // (I don't think this is mathematically correct but it looks better)\n        maskAlpha = 1 - mask.a;\n        maskAlpha *= maskAlpha;\n    }\n    color.a = min(color.a, maxAlpha) * maskAlpha;\n    return color;\n}", "vs", "vs_5_0");
		PctService.Log.Debug("FSP VS compile: " + compilationResult.Message, Array.Empty<object>());
		_vs = new VertexShader(ctx.Device, compilationResult.Bytecode);
		CompilationResult compilationResult2 = ShaderBytecode.Compile("cbuffer Constants : register(b0)\n{\n    float maxAlpha;\n    float useMask;\n};\n\nTexture2D<float4> inputTexture : register(t0);\nTexture2D<float4> maskTexture  : register(t1);\n\nSamplerState TextureSampler\n{\n    Filter = MIN_MAG_MIP_POINT;\n    AddressU = CLAMP;\n    AddressV = CLAMP;\n};\n\nstruct VSOutput\n{\n    float4 pos : SV_POSITION;\n    float2 uv: TEXCOORD;\n};\n\nVSOutput vs(uint id : SV_VertexID)\n{\n    VSOutput output;\n\tfloat2 uv = float2((id << 1) & 2, id & 2);\n\toutput.pos = float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);\n    output.uv = uv;\n    return output;\n}\n\nfloat4 ps(VSOutput input) : SV_Target\n{\n    float4 color = inputTexture.Sample(TextureSampler, input.uv);\n    if (color.a > 0)\n    {\n        color.rgb /= color.a;\n    }\n\n    float maskAlpha = 1.0;\n    if (useMask > 0.5)\n    {\n        float4 mask = maskTexture.Sample(TextureSampler, input.uv);\n        // Apply mask alpha squared.\n        // (I don't think this is mathematically correct but it looks better)\n        maskAlpha = 1 - mask.a;\n        maskAlpha *= maskAlpha;\n    }\n    color.a = min(color.a, maxAlpha) * maskAlpha;\n    return color;\n}", "ps", "ps_5_0");
		PctService.Log.Debug("FSP PS compile: " + compilationResult2.Message, Array.Empty<object>());
		_ps = new PixelShader(ctx.Device, compilationResult2.Bytecode);
		_constantBuffer = new SharpDX.Direct3D11.Buffer(ctx.Device, 16, ResourceUsage.Default, BindFlags.ConstantBuffer, CpuAccessFlags.None, ResourceOptionFlags.None, 0);
	}

	public void Dispose()
	{
		_constantBuffer.Dispose();
		_vs.Dispose();
		_ps.Dispose();
	}

	public void UpdateConstants(RenderContext ctx, Constants consts)
	{
		ctx.Context.UpdateSubresource(ref consts, _constantBuffer);
	}

	public void Bind(RenderContext ctx)
	{
		ctx.Context.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleList;
		ctx.Context.VertexShader.Set(_vs);
		ctx.Context.PixelShader.Set(_ps);
		ctx.Context.PixelShader.SetConstantBuffer(0, _constantBuffer);
		ctx.Context.GeometryShader.Set(null);
	}

	public void Draw(RenderContext ctx, ShaderResourceView baseSRV, ShaderResourceView maskSRV)
	{
		ctx.Context.PixelShader.SetShaderResource(0, baseSRV);
		ctx.Context.PixelShader.SetShaderResource(1, maskSRV);
		Bind(ctx);
		ctx.Context.Draw(3, 0);
		ctx.Context.PixelShader.SetShaderResource(0, null);
		ctx.Context.PixelShader.SetShaderResource(1, null);
	}
}
