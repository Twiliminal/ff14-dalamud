using System.Runtime.InteropServices;
using System.Text;
using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D11;
using SharpDX.Direct3D;

// Run only in an isolated build prefix. No DLL overrides in the game's prefix.
try { Run(args); return 0; }
catch (Exception error) { Console.Error.WriteLine(error); return 1; }

static void Run(string[] args)
{
    if (args.Length != 2 || !Path.IsPathFullyQualified(args[1])) throw new ArgumentException("Pictomancy.dll and local WindowsDesktop D3DCompiler_47_cor3.dll");
    using var asm = ModuleDefinition.ReadModule(args[0]);
    var stage = asm.GetType("Pictomancy.DXDraw.Stroke").Methods.Single(m => m.IsConstructor && !m.IsStatic);
    var src = stage.Body.Instructions.Select(i => i.Operand).OfType<string>()
        .Distinct().Single(s => s.Contains("lineadj") && s.Contains("TriangleStream"));
    var entries = stage.Body.Instructions.Select(i => i.Operand).OfType<string>()
        .Where(s => s.EndsWith("_5_0")).ToArray();
    if (!entries.SequenceEqual(new[] {"vs_5_0","gs_5_0","ps_5_0"})) throw new InvalidDataException("Unexpected profiles");
    var compiler = NativeLibrary.Load(args[1]);
    NativeLibrary.SetDllImportResolver(typeof(ShaderBytecode).Assembly, (name, _, _) =>
        name.Equals("d3dcompiler_47.dll", StringComparison.OrdinalIgnoreCase) ? compiler : IntPtr.Zero);
    foreach (var profile in entries) {
        string entry = profile[..2];
        using var shader = ShaderBytecode.Compile(src, entry, profile);
        byte[] code = shader.Bytecode;
        if (shader.HasErrors || !code.AsSpan().StartsWith("DXBC"u8)) throw new InvalidDataException(shader.Message);
        File.WriteAllBytes(entry + ".cso", code);
        File.WriteAllText(entry + ".source", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(src))));
        Console.WriteLine($"{profile} {code.Length} bytes {Convert.ToHexStringLower(SHA256.HashData(code))}");
    }
    using var device = new Device(DriverType.Hardware, DeviceCreationFlags.None);
    using var vs = new VertexShader(device, File.ReadAllBytes("vs.cso"));
    using var gs = new GeometryShader(device, File.ReadAllBytes("gs.cso"));
    using var ps = new PixelShader(device, File.ReadAllBytes("ps.cso"));
    device.ImmediateContext.VertexShader.Set(vs);
    device.ImmediateContext.GeometryShader.Set(gs);
    device.ImmediateContext.PixelShader.Set(ps);
    device.ImmediateContext.ClearState();
    Console.WriteLine($"D3D11 creation and binding passed ({device.FeatureLevel})");
}
