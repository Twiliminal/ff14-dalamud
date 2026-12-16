using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length != 3) throw new ArgumentException("Usage: patcher original-BossMod.Autorotation.dll original-BossMod.dll output.dll");
if (new[] { args[0], args[1] }.Any(p => Path.GetFullPath(p) == Path.GetFullPath(args[2])))
    throw new InvalidOperationException("Output must be separate from both original input assemblies");
string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant();
const string expected = "eba43854a718ec5dba0d994eb4a1fdadffe1ae601f73a8d9b2c1045113ccaa90";
const string coreExpected = "9e475cae562e80edb6982c9b54f8ab8c90e997a202226b156d5e5f08a9a13b97";
if (Hash(args[0]) != expected || Hash(args[1]) != coreExpected)
    throw new InvalidOperationException("Input fingerprint does not match the audited BossMod 7.5.7.5 pair");
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0]))!);
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1]))!);
if (Environment.GetEnvironmentVariable("DALAMUD_HOME") is { Length: > 0 } dalamudHome) resolver.AddSearchDirectory(dalamudHome);
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
using var original = AssemblyDefinition.ReadAssembly(args[0], new ReaderParameters { AssemblyResolver = resolver });
using var patched = AssemblyDefinition.ReadAssembly(args[0], new ReaderParameters
{
    AssemblyResolver = resolver, InMemory = true, ReadSymbols = true, SymbolReaderProvider = new DefaultSymbolReaderProvider(true)
});
using var core = AssemblyDefinition.ReadAssembly(args[1], new ReaderParameters { AssemblyResolver = resolver });
if (patched.Name.HasPublicKey) throw new InvalidOperationException("Refusing to rewrite signed assembly");
MovementPatch.Apply(patched.MainModule, core.MainModule);
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[2]))!);
patched.Write(args[2], new WriterParameters { WriteSymbols = true, SymbolWriterProvider = new EmbeddedPortablePdbWriterProvider() });
using var verified = AssemblyDefinition.ReadAssembly(args[2], new ReaderParameters { AssemblyResolver = resolver, ReadSymbols = true, SymbolReaderProvider = new DefaultSymbolReaderProvider(true) });
var before = AllMethods(original.MainModule).ToDictionary(m => m.FullName, Fingerprint);
var after = AllMethods(verified.MainModule).ToDictionary(m => m.FullName, Fingerprint);
if (!before.Keys.Order().SequenceEqual(after.Keys.Order())) throw new InvalidOperationException("Method set changed");
var changed = before.Keys.Where(k => before[k] != after[k]).ToArray();
if (changed.Length != 1 || !changed[0].Contains(MovementPatch.TypeName + "::Execute("))
    throw new InvalidOperationException("Unexpected method changes: " + string.Join(", ", changed));
Console.WriteLine(JsonSerializer.Serialize(new { input_sha256 = expected, core_sha256 = coreExpected,
    output_sha256 = Hash(args[2]), changed_methods = changed, total_methods = before.Count,
    symbols_preserved = verified.MainModule.HasSymbols,
    gameplay_verified = false }, new JsonSerializerOptions { WriteIndented = true }));

static IEnumerable<MethodDefinition> AllMethods(ModuleDefinition m) => m.GetTypes().SelectMany(t => t.Methods);
static string Fingerprint(MethodDefinition m)
{
    if (!m.HasBody) return "no body";
    var ins = m.Body.Instructions;
    string Operand(object? o) => o switch
    {
        null => "", Instruction i => "@" + ins.IndexOf(i),
        Instruction[] a => string.Join(",", a.Select(ins.IndexOf)),
        VariableDefinition v => "local:" + v.Index, ParameterDefinition p => "arg:" + p.Index,
        float f => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        _ => o.ToString() ?? "",
    };
    return string.Join("\n", ins.Select(i => i.OpCode.Name + " " + Operand(i.Operand))) +
        string.Join("\n", m.Body.Variables.Select(v => v.VariableType.FullName)) +
        string.Join("\n", m.Body.ExceptionHandlers.Select(h => $"{h.HandlerType}:{ins.IndexOf(h.TryStart)}:{ins.IndexOf(h.TryEnd)}:{ins.IndexOf(h.HandlerStart)}:{ins.IndexOf(h.HandlerEnd)}:{h.CatchType}"));
}
