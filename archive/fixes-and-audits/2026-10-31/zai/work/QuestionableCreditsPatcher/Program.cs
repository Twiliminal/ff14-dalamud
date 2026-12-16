using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 2) throw new ArgumentException("Usage: patcher original-Questionable.dll output-Questionable.dll");
const string expected = "3a9de82e2a0e85966fbd84c73d2e2d4c7993314c31fde6ee07088620738238bf";
var input = Path.GetFullPath(args[0]);
var output = Path.GetFullPath(args[1]);
if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Output must not overwrite the original input");
string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant();
if (Hash(input) != expected) throw new InvalidOperationException("Input fingerprint does not match the audited Questionable 15.756.3.2402");
var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(input)!);
var dalamudHome = Environment.GetEnvironmentVariable("DALAMUD_HOME");
if (!string.IsNullOrWhiteSpace(dalamudHome)) resolver.AddSearchDirectory(dalamudHome);
var parameters = new ReaderParameters { InMemory = true, ReadingMode = ReadingMode.Immediate, ReadSymbols = true,
    SymbolReaderProvider = new DefaultSymbolReaderProvider(false), AssemblyResolver = resolver };
using var original = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { AssemblyResolver = resolver });
using var patched = AssemblyDefinition.ReadAssembly(input, parameters);
if (patched.Name.HasPublicKey) throw new InvalidOperationException("Refusing to rewrite a signed assembly");
var originalShape = Shape(original.MainModule);
var originalBodies = AllMethods(original.MainModule).ToDictionary(m => m.FullName, Body);
const string controllerName = "Questionable.Controller.GameUi.CreditsController";
var controller = patched.MainModule.GetType(controllerName) ?? throw new InvalidOperationException("CreditsController type missing");
var names = new[] { "CreditScrollPostSetup", "CreditPostSetup", "CreditPlayerPostSetup" };
var handlers = names.Select(n => controller.Methods.Single(m => m.Name == n)).ToArray();
foreach (var handler in handlers)
{
    if (!handler.IsPrivate || handler.IsStatic || handler.ReturnType.MetadataType != MetadataType.Void ||
        handler.Parameters.Count != 2 || handler.Parameters[0].ParameterType.FullName != "Dalamud.Game.Addon.Lifecycle.AddonEvent" ||
        handler.Parameters[1].ParameterType.FullName != "Dalamud.Game.Addon.Lifecycle.AddonArgTypes.AddonArgs")
        throw new InvalidOperationException("Unexpected handler signature: " + handler.FullName);
    if (handler.Body.ExceptionHandlers.Count != 0) throw new InvalidOperationException("Unexpected handler exception region");
    var calls = handler.Body.Instructions.Where(i => i.Operand is MethodReference).Select(i => (MethodReference)i.Operand).ToArray();
    var isPlayer = handler.Name == "CreditPlayerPostSetup";
    var nativeName = isPlayer ? "Close" : "FireCallbackInt";
    if (calls.Count(c => c.DeclaringType.FullName == "FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase" && c.Name == nativeName) != 1 ||
        calls.Any(c => c.DeclaringType.FullName == "FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase" && c.Name != nativeName))
        throw new InvalidOperationException("Unexpected native handler call shape: " + handler.FullName);
    if (isPlayer ? !handler.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldc_I4_1) :
        !handler.Body.Instructions.Any(i => (i.OpCode == OpCodes.Ldc_I4_S && (sbyte)i.Operand == -2) ||
            (i.OpCode == OpCodes.Ldc_I4 && (int)i.Operand == -2)))
        throw new InvalidOperationException("Unexpected native callback argument: " + handler.FullName);
    handler.Body.Instructions.Clear();
    handler.Body.Variables.Clear();
    handler.Body.ExceptionHandlers.Clear();
    handler.Body.InitLocals = false;
    handler.Body.MaxStackSize = 0;
    handler.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
    handler.DebugInformation.SequencePoints.Clear();
    handler.DebugInformation.Scope = null;
    handler.DebugInformation.CustomDebugInformations.Clear();
}
var hasSymbols = patched.MainModule.HasSymbols;
Directory.CreateDirectory(Path.GetDirectoryName(output)!);
patched.Write(output, new WriterParameters { WriteSymbols = hasSymbols,
    SymbolWriterProvider = hasSymbols ? new EmbeddedPortablePdbWriterProvider() : null });
using var verified = AssemblyDefinition.ReadAssembly(output, new ReaderParameters { ReadSymbols = hasSymbols,
    SymbolReaderProvider = new DefaultSymbolReaderProvider(false), AssemblyResolver = resolver });
if (Shape(verified.MainModule) != originalShape) throw new InvalidOperationException("Assembly surface changed");
var after = AllMethods(verified.MainModule).ToDictionary(m => m.FullName, Body);
if (!originalBodies.Keys.Order().SequenceEqual(after.Keys.Order())) throw new InvalidOperationException("Method set changed");
var changed = originalBodies.Keys.Where(k => originalBodies[k] != after[k]).ToArray();
var expectedChanges = handlers.Select(m => m.FullName).Order().ToArray();
if (!changed.Order().SequenceEqual(expectedChanges)) throw new InvalidOperationException("Unexpected changed methods: " + string.Join(", ", changed));
foreach (var name in names)
{
    var method = verified.MainModule.GetType(controllerName).Methods.Single(m => m.Name == name);
    if (method.Body.Instructions.Count != 1 || method.Body.Instructions[0].OpCode != OpCodes.Ret ||
        method.Body.Variables.Count != 0 || method.Body.ExceptionHandlers.Count != 0 || method.DebugInformation.SequencePoints.Count != 0)
        throw new InvalidOperationException($"Serialized handler still has work: {name}; instructions={method.Body.Instructions.Count}, first={method.Body.Instructions[0].OpCode}, locals={method.Body.Variables.Count}, handlers={method.Body.ExceptionHandlers.Count}, sequence={method.DebugInformation.SequencePoints.Count}");
}
Console.WriteLine(JsonSerializer.Serialize(new { local_fix = "credits-postsetup-native-close-mitigation-20261102",
    input_sha256 = expected, output_sha256 = Hash(output), total_methods = originalBodies.Count,
    changed_methods = changed, public_surface_fields_types_references_preserved = true,
    constructor_dispose_and_other_method_bodies_preserved = true, native_calls_in_target_handlers = 0,
    symbols_before = hasSymbols, symbols_after = verified.MainModule.HasSymbols,
    in_game_verified = false, root_cause_proven = false }, new JsonSerializerOptions { WriteIndented = true }));

static IEnumerable<MethodDefinition> AllMethods(ModuleDefinition module) => module.GetTypes().SelectMany(t => t.Methods);
static string Shape(ModuleDefinition module) => string.Join("\n", new[]
{
    module.Assembly.Name.FullName, module.Architecture.ToString(), module.Kind.ToString(), module.RuntimeVersion,
    string.Join("\n", module.AssemblyReferences.Select(r => r.FullName)),
    string.Join("\n", module.GetTypes().Select(t => t.FullName + ":" + t.Attributes + ":" + t.BaseType + ":" + string.Join(",", t.Interfaces.Select(i => i.InterfaceType.FullName)))),
    string.Join("\n", module.GetTypes().SelectMany(t => t.Fields).Select(f => f.FullName + ":" + f.Attributes + ":" + f.Offset)),
    string.Join("\n", AllMethods(module).Select(m => m.FullName + ":" + m.Attributes + ":" + m.ImplAttributes + ":" + m.CallingConvention)),
    string.Join("\n", module.GetTypes().SelectMany(t => t.Properties).Select(p => p.FullName + ":" + p.Attributes)),
    string.Join("\n", module.GetTypes().SelectMany(t => t.Events).Select(e => e.FullName + ":" + e.Attributes)),
});
static string Body(MethodDefinition method)
{
    if (!method.HasBody) return "no body";
    var instructions = method.Body.Instructions;
    string Operand(object? o) => o switch
    {
        null => "", Instruction i => "@" + instructions.IndexOf(i),
        Instruction[] a => string.Join(",", a.Select(instructions.IndexOf)),
        VariableDefinition v => "local:" + v.Index, ParameterDefinition p => "arg:" + p.Index,
        float f => f.ToString("R", CultureInfo.InvariantCulture), double d => d.ToString("R", CultureInfo.InvariantCulture),
        _ => o.ToString() ?? "",
    };
    return string.Join("\n", instructions.Select(i => i.OpCode.Name + " " + Operand(i.Operand))) +
        string.Join("\n", method.Body.Variables.Select(v => v.VariableType.FullName)) +
        string.Join("\n", method.Body.ExceptionHandlers.Select(h => $"{h.HandlerType}:{instructions.IndexOf(h.TryStart)}:{instructions.IndexOf(h.TryEnd)}:{instructions.IndexOf(h.HandlerStart)}:{instructions.IndexOf(h.HandlerEnd)}:{h.CatchType}")) +
        ":InitLocals=" + method.Body.InitLocals;
}
