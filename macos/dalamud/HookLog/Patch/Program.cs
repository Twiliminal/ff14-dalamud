using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;

const string inputHash = "e6124d76109f3645dcc45537ee6295dd60fd6648602deea37cc70c0c62677d73";
const string helperName = "Dalamud.Support.HookLogAddress";
const string describe = "System.String Dalamud.Utility.Util::DescribeAddress(System.IntPtr)";
if (args.Length != 2)
{
    Console.Error.WriteLine("Pass the CharacterEntry Dalamud.dll and a new output path.");
    return 2;
}

var input = File.ReadAllBytes(args[0]);
if (Convert.ToHexStringLower(SHA256.HashData(input)) != inputHash || File.Exists(args[1]))
{
    Console.Error.WriteLine("Expected CN 15.0.4.0 CharacterEntry and a fresh destination.");
    return 2;
}
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0]))!);
resolver.AddSearchDirectory(Environment.GetEnvironmentVariable("DALAMUD_HOME")!);
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
ModuleDefinition Read(byte[] data) => ModuleDefinition.ReadModule(new MemoryStream(data),
    new ReaderParameters { AssemblyResolver = resolver, InMemory = true });
using var module = Read(input);
if (module.Assembly.Name.HasPublicKey || module.Assembly.Name.Version != new Version(15, 0, 4, 0))
    throw new InvalidDataException("Unsupported DLL.");
var before = Snapshot(module);
var hookManager = module.GetType("Dalamud.Hooking.Internal.HookManager");
var unhooker = module.GetType("Dalamud.Hooking.Internal.Unhooker");
var register = hookManager.Methods.Single(m => m.Name == "RegisterUnhooker" && m.Parameters.Count == 3);
var unhook = unhooker.Methods.Single(m => m.Name == "Unhook");

// These verbose log arguments are evaluated even with verbose logging off.
// Avoid walking the process module list inside the shared lock on Wine.
var type = new TypeDefinition("Dalamud.Support", "HookLogAddress",
    TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed, module.TypeSystem.Object);
module.Types.Add(type);
var format = new MethodDefinition("Format", MethodAttributes.Assembly | MethodAttributes.Static,
    module.TypeSystem.String);
format.Parameters.Add(new ParameterDefinition(module.TypeSystem.IntPtr));
type.Methods.Add(format);
var stringFormat = new MethodReference("Format", module.TypeSystem.String, module.TypeSystem.String);
stringFormat.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
stringFormat.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
var il = format.Body.GetILProcessor();
il.Emit(OpCodes.Ldstr, "0x{0:X}");
il.Emit(OpCodes.Ldarg_0);
il.Emit(OpCodes.Box, module.TypeSystem.IntPtr);
il.Emit(OpCodes.Call, stringFormat);
il.Emit(OpCodes.Ret);

foreach (var (method, prefix) in new[] { (register, "Registering hook at "), (unhook, "Reverting hook at ") })
{
    var ins = method.Body.Instructions;
    var call = ins.Single(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference mr && mr.FullName == describe);
    var prior = ins.Take(ins.IndexOf(call));
    if (!prior.Any(i => i.OpCode == OpCodes.Ldstr && Equals(i.Operand, prefix)) ||
        !ins.Skip(ins.IndexOf(call) + 1).Any(i => i.Operand is MethodReference { Name: "Verbose" }))
        throw new InvalidDataException("Unexpected logging sequence in " + method.FullName);
    call.Operand = format;
}

using var output = new MemoryStream();
module.Write(output, new WriterParameters { DeterministicMvid = true });
var data = output.ToArray();
using var check = Read(data);
var after = Snapshot(check);
if (!after.Keys.Except(before.Keys).SequenceEqual([format.FullName]) ||
    !after.Keys.Intersect(before.Keys).Where(key => after[key] != before[key]).ToHashSet()
        .SetEquals([register.FullName, unhook.FullName]) ||
    before.Keys.Except(after.Keys).Any() ||
    !module.AssemblyReferences.Select(x => x.FullName).SequenceEqual(check.AssemblyReferences.Select(x => x.FullName)) ||
    !Resources(module).SequenceEqual(Resources(check)) || Signature(check.GetType(helperName).Methods.Single()) != Signature(format))
    throw new InvalidDataException("Unexpected changes outside the two log arguments.");

foreach (var original in new[] { register, unhook })
{
    var method = check.GetType(original.DeclaringType.FullName).Methods.Single(m => m.FullName == original.FullName);
    var call = method.Body.Instructions.Single(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference mr && mr.FullName == format.FullName);
    call.Operand = check.GetType("Dalamud.Utility.Util").Methods.Single(m => m.FullName == describe);
    if (Signature(method) != before[method.FullName])
        throw new InvalidDataException("Unexpected changes in " + method.FullName);
}
using (var file = File.Open(args[1], FileMode.CreateNew, FileAccess.Write)) file.Write(data);
Console.WriteLine($"Verified {before.Count} methods, replaced two log arguments, MVID {check.Mvid}");
return 0;

static IEnumerable<(string, string)> Resources(ModuleDefinition m) => m.Resources.OfType<EmbeddedResource>()
    .Select(r => (r.Name, Convert.ToHexString(SHA256.HashData(r.GetResourceData()))));
static Dictionary<string, string> Snapshot(ModuleDefinition m) => m.GetTypes().SelectMany(t => t.Methods)
    .ToDictionary(method => method.FullName, Signature);
static string Signature(MethodDefinition method)
{
    if (!method.HasBody) return "no-body";
    var body = method.Body;
    var ins = body.Instructions;
    string Arg(object? value) => value switch
    {
        Instruction target => "@" + ins.IndexOf(target),
        Instruction[] targets => string.Join(",", targets.Select(ins.IndexOf)),
        VariableDefinition variable => "v" + variable.Index,
        ParameterDefinition parameter => "a" + parameter.Index,
        _ => value?.ToString() ?? ""
    };
    return string.Join("\n", ins.Select(i => i.OpCode.Name + " " + Arg(i.Operand))) +
        string.Join("|", body.Variables.Select(v => v.VariableType.FullName)) +
        string.Join("|", body.ExceptionHandlers.Select(e =>
            $"{e.HandlerType}:{Arg(e.TryStart)}:{Arg(e.TryEnd)}:{Arg(e.HandlerStart)}:{Arg(e.HandlerEnd)}:{Arg(e.FilterStart)}:{e.CatchType}"));
}
