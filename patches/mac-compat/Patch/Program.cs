using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using static Mono.Cecil.Cil.Instruction;
using static Mono.Cecil.Cil.OpCodes;

try { Run(args); return 0; }
catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }

static void Run(string[] args)
{
    if (args.Length is not (2 or 3))
        throw new ArgumentException("Original DLL, new output path, optional stroke compilation directory");
    var src = Path.GetFullPath(args[0]);
    var dest = Path.GetFullPath(args[1]);
    if (File.Exists(dest)) throw new IOException("Use a new output path");
    using var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(Path.GetDirectoryName(src)!);
    resolver.AddSearchDirectory(Environment.GetEnvironmentVariable("DALAMUD_HOME")!);
    resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
    var bytes = File.ReadAllBytes(src);
    using var asm = ModuleDefinition.ReadModule(new MemoryStream(bytes), new ReaderParameters { AssemblyResolver = resolver });
    if (asm.Assembly.Name.HasPublicKey) throw new InvalidDataException("Signed library");
    var before = Methods(asm);
    MethodDefinition edit = Hash(bytes) switch
    {
        "f9a530e572a72ebe375769b35ae7080abc618becf12fd255f533757d93664a8c" when args.Length == 2 => Glamour(asm),
        "1cc749feb64ff060296b7823d4f9df56c86722a7bd206daafa28b12966474285" or
        "1d96884a9efdd3b82bc2134750e0ebd807bb55f50723c1a4df056a5817ad9e22" when args.Length == 3 => Stroke(asm, args[2]),
        _ => throw new InvalidDataException("Unknown input build")
    };
    using var stream = new MemoryStream();
    asm.Write(stream, new WriterParameters { DeterministicMvid = true });
    stream.Position = 0;
    using var read = ModuleDefinition.ReadModule(stream);
    var after = Methods(read);
    if (before.Keys.Except(after.Keys).Any() || after.Keys.Except(before.Keys).Any() ||
        !after.Where(p => p.Value != before[p.Key]).Select(p => p.Key).SequenceEqual([edit.FullName]))
        throw new InvalidDataException("Unexpected method changes");
    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
    File.WriteAllBytes(dest, stream.ToArray());
    Console.WriteLine($"{asm.Assembly.Name.Name} {asm.Assembly.Name.Version} {edit.Name}: {before.Count-1} unchanged; {read.Mvid}");
}

static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
static Dictionary<string,string> Methods(ModuleDefinition m) =>
    m.GetTypes().SelectMany(t => t.Methods).ToDictionary(f => f.FullName, f =>
    {
        if (!f.HasBody) return "";
        var code = f.Body.Instructions;
        string A(object? o) => o switch { Instruction i => "@" + code.IndexOf(i),
            Instruction[] a => string.Join(",", a.Select(A)), _ => o?.ToString() ?? "" };
        return string.Join("|", code.Select(i => i.OpCode.Name + " " + A(i.Operand))) +
          string.Join("|", f.Body.ExceptionHandlers.Select(h => $"{h.HandlerType}/{A(h.TryStart)}/{A(h.TryEnd)}/{A(h.HandlerStart)}/{A(h.HandlerEnd)}/{A(h.FilterStart)}/{h.CatchType}"));
    });

static MethodDefinition Glamour(ModuleDefinition asm)
{
    // Retain the standard addon formatting. Only handle unsupported client cultures.
    var method = asm.GetType("clib.Extensions.ContentFinderConditionExtensions")
        .Methods.Single(m => m.Name == "get_NameFormatted" && m.IsStatic && m.Parameters.Count == 1);
    var body = method.Body;
    var getName = (MethodReference)body.Instructions.Single(i => i.Operand is MethodReference { Name: "get_Name" }).Operand;
    var text = body.Variables.Single(v => v.VariableType.FullName == getName.ReturnType.FullName);
    var extract = new MethodReference("ExtractText", asm.TypeSystem.String, getName.ReturnType) { HasThis = true };
    var result = new VariableDefinition(asm.TypeSystem.String);
    body.Variables.Add(result);
    var ret = body.Instructions.Single(i => i.OpCode == Ret);
    if (ret != body.Instructions.Last() || body.HasExceptionHandlers) throw new InvalidDataException();
    ret.OpCode = Stloc;
    ret.Operand = result;
    var end = Create(Ldloc, result);
    var handler = Create(Pop);
    var il = body.GetILProcessor();
    foreach (var op in new[] { Create(Leave, end), handler, Create(Ldarga, method.Parameters[0]),
        Create(Call, getName), Create(Stloc, text), Create(Ldloca, text), Create(Call, extract),
        Create(Stloc, result), Create(Leave, end), end, Create(Ret) }) il.Append(op);
    body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Catch) {
        TryStart = body.Instructions.First(), TryEnd = handler, HandlerStart = handler, HandlerEnd = end,
        CatchType = asm.ImportReference(typeof(CultureNotFoundException))
    });
    return method;
}

static MethodDefinition Stroke(ModuleDefinition asm, string dir)
{
    var method = asm.GetType("Pictomancy.DXDraw.Stroke").Methods.Single(m => m.IsConstructor && !m.IsStatic);
    var body = method.Body;
    var hlsl = body.Instructions.Select(i => i.Operand).OfType<string>().Distinct()
        .Single(s => s.Contains("lineadj") && s.Contains("TriangleStream"));
    var hash = Hash(Encoding.UTF8.GetBytes(hlsl));
    var calls = body.Instructions.Where(i => i.OpCode == Call &&
        i.Operand is MethodReference { Name: "Compile", DeclaringType.FullName: "SharpDX.D3DCompiler.ShaderBytecode" }).ToArray();
    if (calls.Length != 3 || hash != "a58f4a5cd2d200b4b9f3235672795bfd8a451dbd9cdc6052cacd79af245dd70d")
        throw new InvalidDataException("Unexpected stroke shader");
    var expected = new Dictionary<string,string> {
        ["vs"] = "61f77076f8ffa060f3652565e3f17380247e313dc34d2d770923d43dd2e98ed7",
        ["gs"] = "8a2f5a97572e83b51541ca466e2436937c8c0a17580a24530eefb0503be6a729",
        ["ps"] = "b89c3415ed3fff722bb54748944bdfb62dc43769ac76dcaac3331571d77f9072"
    };
    var il = body.GetILProcessor();
    foreach (var call in calls)
    {
        var compile = (MethodReference)call.Operand;
        var entry = body.Instructions[body.Instructions.IndexOf(call)-7];
        if (compile.Parameters.Count != 8 || entry.Operand is not string kind ||
            (string)entry.Next.Operand != kind + "_5_0" || !expected.Remove(kind, out var digest))
            throw new InvalidDataException("Unexpected shader entry");
        var blob = File.ReadAllBytes(Path.Combine(dir, kind+".cso"));
        if (Hash(blob) != digest || File.ReadAllText(Path.Combine(dir, kind+".source")) != hash)
            throw new InvalidDataException("Shader and source do not match");
        var ctor = compile.DeclaringType.Resolve().Methods.Single(m => m.IsConstructor && m.Parameters.Count == 1 &&
            m.Parameters[0].ParameterType.FullName == "System.Byte[]");
        var result = compile.ReturnType.Resolve().Methods.Single(m => m.IsConstructor && m.Parameters.Count == 3);
        var ok = result.Parameters[1].ParameterType.Resolve().Fields.Single(f => f.IsStatic && f.Name == "Ok");
        // The compiler shares the HLSL string on the evaluation stack using dup.
        // Consume exactly the same arguments, then construct the normal SharpDX result.
        for (var n = 0; n < compile.Parameters.Count; n++) il.InsertBefore(call, Create(Pop));
        foreach (var op in new[] { Create(Ldstr, Convert.ToBase64String(blob)),
            Create(Call, asm.ImportReference(typeof(Convert).GetMethod(nameof(Convert.FromBase64String),[typeof(string)])!)),
            Create(Newobj, asm.ImportReference(ctor)), Create(Ldsfld, asm.ImportReference(ok)), Create(Ldstr, "DXBC") })
            il.InsertBefore(call, op);
        call.OpCode = Newobj;
        call.Operand = asm.ImportReference(result);
    }
    return method;
}
