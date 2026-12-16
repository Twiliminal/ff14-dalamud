using System.Security.Cryptography;
using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length < 3 || args[0] is not ("--generic-only" or "--cn-client"))
    throw new ArgumentException("Usage: Patcher --generic-only INPUT OUTPUT | --cn-client INPUT OUTPUT ECOMMONS DALAMUD");
var fixture = args[0] == "--generic-only";
if (!fixture && args.Length != 5) throw new ArgumentException("ECommons.dll and Dalamud.dll are required.");
var input = Path.GetFullPath(args[1]);
var output = Path.GetFullPath(args[2]);
if (input == output) throw new ArgumentException("Write to a new output; never patch the live file in place.");
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(input)!);
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
foreach (var dependency in args.Skip(3)) resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(dependency))!);
using var asm = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { InMemory = true, ReadSymbols = false, AssemblyResolver = resolver });
var module = asm.MainModule;
if (asm.Name.HasPublicKey) throw new InvalidOperationException("Refusing to alter a signed assembly.");
if (!fixture && (asm.Name.Name != "RotationSolver" || asm.Name.Version.ToString() != "7.5.6.11"))
    throw new InvalidOperationException("This patch is reviewed only for RotationSolver 7.5.6.11.");
var before = Fingerprints(module);
var referencesBefore = module.AssemblyReferences.Select(r => r.FullName).Order().ToArray();
var enumsBefore = EnumValues(module);
var extension = module.GetType("RotationSolver.Data.EnumExtensions") ?? throw new InvalidOperationException("EnumExtensions not found.");
var generic = extension.Methods.Single(m => m.Name == "GetDescription" && m.HasGenericParameters && m.Parameters.Count == 1);
var localized = extension.Methods.Single(m => m.Name == "GetDescription" && !m.HasGenericParameters && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.Enum");
if (generic.GenericParameters.Count != 1 || !generic.GenericParameters[0].Constraints.Any(c => c.ConstraintType.FullName == "System.Enum"))
    throw new InvalidOperationException("Unexpected generic enum constraint.");
if (generic.Body.Instructions.Any(i => i.Operand is MethodReference m && m.FullName == localized.FullName))
    throw new InvalidOperationException("Already patched.");
Replace(generic, il => {
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Box, generic.GenericParameters[0]);
    il.Emit(OpCodes.Call, localized);
    il.Emit(OpCodes.Ret);
});
var changed = new HashSet<string> { generic.FullName };
if (!fixture)
{
    using var commons = AssemblyDefinition.ReadAssembly(args[3]);
    using var dalamud = AssemblyDefinition.ReadAssembly(args[4]);
    var svcGetter = commons.MainModule.GetType("ECommons.DalamudServices.Svc").Methods.Single(m => m.Name == "get_ClientState" && m.Parameters.Count == 0);
    var languageGetter = dalamud.MainModule.GetType(svcGetter.ReturnType.FullName).Methods.Single(m => m.Name == "get_ClientLanguage" && m.Parameters.Count == 0);
    // Read the enum value from the actual host; do not silently assume its ABI.
    var languageEnum = dalamud.MainModule.GetType(languageGetter.ReturnType.FullName)
        ?? throw new InvalidOperationException("Host ClientLanguage enum not found.");
    var chinese = languageEnum.Fields.Single(f => f.Name == "ChineseSimplified");
    if (!chinese.HasConstant || Convert.ToInt32(chinese.Constant) != 4) throw new InvalidOperationException("Unexpected host Chinese language value.");
    // Reuse the plugin's existing references. Importing the host method directly
    // can introduce a second Dalamud assembly version into this API-compatible plugin.
    var knownMethods = Types(module.Types).SelectMany(t => t.Methods).Cast<MethodReference>()
        .Concat(module.GetMemberReferences().OfType<MethodReference>()).ToArray();
    var svcReference = knownMethods.FirstOrDefault(m => m.FullName == svcGetter.FullName)
        ?? module.ImportReference(svcGetter);
    var languageReference = knownMethods.FirstOrDefault(m => m.FullName == languageGetter.FullName);
    if (languageReference == null)
    {
        var enumReference = module.GetTypeReferences().FirstOrDefault(t => t.FullName == languageGetter.ReturnType.FullName)
            ?? new TypeReference(languageEnum.Namespace, languageEnum.Name, module, svcReference.ReturnType.Scope, true);
        languageReference = new MethodReference(languageGetter.Name, enumReference, svcReference.ReturnType) { HasThis = true };
    }
    var cn = module.GetType("RotationSolver.UI.RotationConfigWindow").Methods.Single(m => m.Name == "get_CNLanguageClient");
    Replace(cn, il => {
        il.Emit(OpCodes.Call, svcReference);
        il.Emit(OpCodes.Callvirt, languageReference);
        il.Emit(OpCodes.Ldc_I4_4);
        il.Emit(OpCodes.Ceq);
        il.Emit(OpCodes.Ret);
    });
    changed.Add(cn.FullName);
}
Directory.CreateDirectory(Path.GetDirectoryName(output)!);
asm.Write(output, new WriterParameters { WriteSymbols = false });
using var check = AssemblyDefinition.ReadAssembly(output);
var after = Fingerprints(check.MainModule);
if (before.Count != after.Count || !before.Keys.ToHashSet().SetEquals(after.Keys))
    throw new InvalidOperationException("Unexpected type/method inventory change.");
var actualChanged = before.Keys.Where(k => before[k] != after[k]).ToHashSet();
if (!changed.SetEquals(actualChanged)) throw new InvalidOperationException("Unexpected changes: " + string.Join(", ", actualChanged));
if (check.Name.FullName != asm.Name.FullName) throw new InvalidOperationException("Assembly identity changed.");
if (!referencesBefore.SequenceEqual(check.MainModule.AssemblyReferences.Select(r => r.FullName).Order()))
    throw new InvalidOperationException("Unexpected dependency change. Added: " + string.Join("; ", check.MainModule.AssemblyReferences.Select(r => r.FullName).Except(referencesBefore))
        + " Removed: " + string.Join("; ", referencesBefore.Except(check.MainModule.AssemblyReferences.Select(r => r.FullName))));
if (!enumsBefore.SequenceEqual(EnumValues(check.MainModule))) throw new InvalidOperationException("Enum values changed.");
Console.WriteLine(JsonSerializer.Serialize(new {
    input, output, assembly = check.Name.FullName,
    inputSha256 = Hash(input), outputSha256 = Hash(output),
    changedMethods = actualChanged.Order().ToArray(), methodsChecked = before.Count
}, new JsonSerializerOptions { WriteIndented = true }));

static void Replace(MethodDefinition method, Action<ILProcessor> write)
{
    method.Body = new MethodBody(method) { InitLocals = false, MaxStackSize = 2 };
    method.DebugInformation.SequencePoints.Clear();
    method.DebugInformation.Scope = null;
    write(method.Body.GetILProcessor());
}
static string Hash(string p) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(p)));
static IEnumerable<TypeDefinition> Types(IEnumerable<TypeDefinition> types) => types.SelectMany(t => new[] { t }.Concat(Types(t.NestedTypes)));
static string[] EnumValues(ModuleDefinition m) => Types(m.Types).Where(t => t.IsEnum)
    .SelectMany(t => t.Fields.Where(f => f.HasConstant).Select(f => f.FullName + "=" + f.Constant)).Order().ToArray();
static Dictionary<string,string> Fingerprints(ModuleDefinition m) => Types(m.Types).SelectMany(t => t.Methods).ToDictionary(
    x => x.FullName,
    x => !x.HasBody ? "NO BODY" : string.Join("\n", x.Body.Instructions.Select(i => i.OpCode + " " + Operand(i.Operand)))
        + "\nLOCALS " + string.Join(",", x.Body.Variables.Select(v => v.VariableType.FullName))
        + "\nHANDLERS " + string.Join(",", x.Body.ExceptionHandlers.Select(h => $"{h.HandlerType}:{h.CatchType}:{h.TryStart?.Offset}:{h.TryEnd?.Offset}:{h.HandlerStart?.Offset}:{h.HandlerEnd?.Offset}")));
static string Operand(object? o) => o switch {
    Instruction i => $"IL_{i.Offset:x4}",
    Instruction[] many => string.Join(",", many.Select(i => $"IL_{i.Offset:x4}")),
    MemberReference r => r.FullName,
    null => "",
    _ => o.ToString() ?? ""
};
