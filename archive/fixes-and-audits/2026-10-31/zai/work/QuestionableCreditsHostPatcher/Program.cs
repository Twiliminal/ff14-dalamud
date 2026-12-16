using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 4) throw new ArgumentException("Usage: patcher original-Questionable.dll QuestionableCreditsGuard.dll original-plugin-directory output-directory");
const string expected = "3a9de82e2a0e85966fbd84c73d2e2d4c7993314c31fde6ee07088620738238bf";
const string guardName = "QuestionableCreditsGuard";
var input = Path.GetFullPath(args[0]);
var companionPath = Path.GetFullPath(args[1]);
var referenceDirectory = Path.GetFullPath(args[2]);
if (!Directory.Exists(referenceDirectory)) throw new InvalidOperationException("Original plugin reference directory is missing");
var depsPath = Path.Combine(referenceDirectory, "Questionable.deps.json");
var hasInputDeps = File.Exists(depsPath);
var outputDirectory = Path.GetFullPath(args[3]);
var output = Path.Combine(outputDirectory, "Questionable.dll");
var outputDeps = Path.Combine(outputDirectory, "Questionable.deps.json");
if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase) || string.Equals(depsPath, outputDeps, StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Output must not overwrite an original input");
string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
if (Hash(input) != expected) throw new InvalidOperationException("Input is not the audited original Questionable 15.756.3.2402; do not use the temporary three-RET mitigation");
var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(input)!);
resolver.AddSearchDirectory(referenceDirectory);
resolver.AddSearchDirectory(Path.GetDirectoryName(companionPath)!);
var dalamudHome = Environment.GetEnvironmentVariable("DALAMUD_HOME");
if (!string.IsNullOrWhiteSpace(dalamudHome)) resolver.AddSearchDirectory(dalamudHome);
var reader = new ReaderParameters { AssemblyResolver = resolver, InMemory = true, ReadingMode = ReadingMode.Immediate,
    ReadSymbols = true, SymbolReaderProvider = new DefaultSymbolReaderProvider(false) };
using var original = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { AssemblyResolver = resolver });
using var patched = AssemblyDefinition.ReadAssembly(input, reader);
using var companion = AssemblyDefinition.ReadAssembly(companionPath);
if (patched.Name.HasPublicKey) throw new InvalidOperationException("Refusing to modify a signed assembly");
if (companion.Name.Name != guardName || companion.Name.Version != new Version(0, 1, 0, 0))
    throw new InvalidOperationException("Unexpected companion name or ABI");
var module = patched.MainModule;
const string mainName = "Questionable.QuestionablePlugin";
var main = module.GetType(mainName) ?? throw new InvalidOperationException("Questionable main type is missing");
if (main.Fields.Any(f => f.Name == "_creditsGuard") || module.AssemblyReferences.Any(a => a.Name == guardName))
    throw new InvalidOperationException("Host is already patched");
var constructor = main.Methods.Single(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 18 &&
    m.Parameters[0].ParameterType.FullName == "Dalamud.Plugin.IDalamudPluginInterface");
var dispose = main.Methods.Single(m => m.Name == "DisposeAsync" && m.Parameters.Count == 0 &&
    m.ReturnType.FullName == "System.Threading.Tasks.ValueTask");
if (constructor.Body.ExceptionHandlers.Count != 0 || dispose.Body.ExceptionHandlers.Count != 0)
    throw new InvalidOperationException("Unexpected constructor/disposal wrapper shape");
var constructorReturn = constructor.Body.Instructions.Single(i => i.OpCode == OpCodes.Ret);
var disposeReturn = dispose.Body.Instructions.Single(i => i.OpCode == OpCodes.Ret);
if (disposeReturn.Previous?.Operand is not MethodReference getTask || getTask.Name != "get_Task" ||
    getTask.DeclaringType.FullName != "System.Runtime.CompilerServices.AsyncValueTaskMethodBuilder")
    throw new InvalidOperationException("Expected original asynchronous ValueTask disposal wrapper");
var entry = companion.MainModule.GetType(guardName + ".HostEntry") ?? throw new InvalidOperationException("HostEntry missing");
var attachDefinition = entry.Methods.Single(m => m.Name == "Attach");
var detachDefinition = entry.Methods.Single(m => m.Name == "DetachAfter");
if (!attachDefinition.IsStatic || attachDefinition.ReturnType.FullName != "System.IDisposable" || attachDefinition.Parameters.Count != 1 ||
    attachDefinition.Parameters[0].ParameterType.FullName != "Dalamud.Plugin.IDalamudPluginInterface" ||
    !detachDefinition.IsStatic || detachDefinition.ReturnType.FullName != "System.Threading.Tasks.ValueTask" || detachDefinition.Parameters.Count != 2 ||
    detachDefinition.Parameters[0].ParameterType.FullName != "System.Threading.Tasks.ValueTask" || detachDefinition.Parameters[1].ParameterType.FullName != "System.IDisposable")
    throw new InvalidOperationException("Unexpected companion entry ABI");
var hostDalamud = module.AssemblyReferences.Single(a => a.Name == "Dalamud");
var attach = module.ImportReference(attachDefinition);
// The host was compiled against API15.0.3.5 and Dalamud shares the current API15
// assembly at runtime. Keep its existing parameter scope rather than importing a
// duplicate API15.0.3.8 assembly reference from the newly built companion.
attach.Parameters[0].ParameterType = constructor.Parameters[0].ParameterType;
foreach (var redundant in module.AssemblyReferences.Where(a => a.Name == "Dalamud" && !ReferenceEquals(a, hostDalamud)).ToArray())
    module.AssemblyReferences.Remove(redundant);
var detach = module.ImportReference(detachDefinition);
var field = new FieldDefinition("_creditsGuard", FieldAttributes.Private, module.ImportReference(attach.ReturnType));
main.Fields.Add(field);
var ctorIl = constructor.Body.GetILProcessor();
foreach (var instruction in new[] { ctorIl.Create(OpCodes.Ldarg_0), ctorIl.Create(OpCodes.Ldarg_1),
    ctorIl.Create(OpCodes.Call, attach), ctorIl.Create(OpCodes.Stfld, field) }) ctorIl.InsertBefore(constructorReturn, instruction);
// Preserve the original disposal ValueTask already on the stack. DetachAfter awaits
// it in try/finally, so the guard stays active until QST's async services finish.
var disposeIl = dispose.Body.GetILProcessor();
foreach (var instruction in new[] { disposeIl.Create(OpCodes.Ldarg_0), disposeIl.Create(OpCodes.Ldfld, field),
    disposeIl.Create(OpCodes.Ldarg_0), disposeIl.Create(OpCodes.Ldnull), disposeIl.Create(OpCodes.Stfld, field),
    disposeIl.Create(OpCodes.Call, detach) }) disposeIl.InsertBefore(disposeReturn, instruction);
foreach (var method in new[] { constructor, dispose })
{
    method.DebugInformation.SequencePoints.Clear();
    method.DebugInformation.Scope = null;
    method.DebugInformation.CustomDebugInformations.Clear();
}
Directory.CreateDirectory(outputDirectory);
var symbols = module.HasSymbols;
patched.Write(output, new WriterParameters { WriteSymbols = symbols,
    SymbolWriterProvider = symbols ? new EmbeddedPortablePdbWriterProvider() : null });
using var verified = AssemblyDefinition.ReadAssembly(output, new ReaderParameters { AssemblyResolver = resolver,
    ReadSymbols = symbols, SymbolReaderProvider = new DefaultSymbolReaderProvider(false) });
var before = AllMethods(original.MainModule).ToDictionary(m => m.FullName, Body);
var after = AllMethods(verified.MainModule).ToDictionary(m => m.FullName, Body);
if (!before.Keys.Order().SequenceEqual(after.Keys.Order())) throw new InvalidOperationException("Host method set changed");
var changed = before.Keys.Where(k => before[k] != after[k]).ToArray();
if (!changed.Order().SequenceEqual(new[] { constructor.FullName, dispose.FullName }.Order()))
    throw new InvalidOperationException("Unexpected host method changes: " + string.Join(", ", changed));
if (Shape(original.MainModule) != Shape(verified.MainModule))
{
    File.WriteAllText(Path.Combine(outputDirectory, "shape-before.txt"), Shape(original.MainModule));
    File.WriteAllText(Path.Combine(outputDirectory, "shape-after.txt"), Shape(verified.MainModule));
    throw new InvalidOperationException("Unintended host fields/types/signatures/references changed");
}
var verifyMain = verified.MainModule.GetType(mainName);
if (verifyMain.Fields.Count(f => f.Name == "_creditsGuard" && f.IsPrivate && f.FieldType.FullName == "System.IDisposable") != 1 ||
    verified.MainModule.AssemblyReferences.Count(r => r.Name == guardName && r.Version == new Version(0, 1, 0, 0)) != 1)
    throw new InvalidOperationException("Expected exactly one companion field/reference");
foreach (var (methodName, entryName) in new[] { (".ctor", "Attach"), ("DisposeAsync", "DetachAfter") })
{
    var method = verifyMain.Methods.Single(m => m.Name == methodName);
    if (method.Body.Instructions.Count(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference m &&
        m.DeclaringType.FullName == guardName + ".HostEntry" && m.Name == entryName) != 1)
        throw new InvalidOperationException("Bootstrap call verification failed: " + entryName);
}
var creditsBefore = original.MainModule.GetType("Questionable.Controller.GameUi.CreditsController");
var creditsAfter = verified.MainModule.GetType(creditsBefore.FullName);
foreach (var method in creditsBefore.Methods)
    if (Body(method) != Body(creditsAfter.Methods.Single(m => m.FullName == method.FullName)))
        throw new InvalidOperationException("Original credits behavior was not preserved");
if (hasInputDeps)
{
    var depsOriginal = JsonNode.Parse(File.ReadAllText(depsPath))!.AsObject();
    var deps = JsonNode.Parse(depsOriginal.ToJsonString())!.AsObject();
    var targetName = deps["runtimeTarget"]!["name"]!.GetValue<string>();
    var targets = deps["targets"]![targetName]!.AsObject();
    var hostKey = targets.Select(p => p.Key).Single(k => k.StartsWith("Questionable/", StringComparison.Ordinal));
    var dependencies = targets[hostKey]!["dependencies"]!.AsObject();
    if (dependencies.ContainsKey(guardName) || targets.ContainsKey(guardName + "/0.1.0") || deps["libraries"]!.AsObject().ContainsKey(guardName + "/0.1.0"))
        throw new InvalidOperationException("Dependency manifest is already patched");
    dependencies[guardName] = "0.1.0";
    targets[guardName + "/0.1.0"] = new JsonObject { ["runtime"] = new JsonObject
        { [guardName + ".dll"] = new JsonObject { ["assemblyVersion"] = "0.1.0.0", ["fileVersion"] = "0.1.0.0" } } };
    deps["libraries"]![guardName + "/0.1.0"] = new JsonObject { ["type"] = "project", ["serviceable"] = false, ["sha512"] = "" };
    var revert = JsonNode.Parse(deps.ToJsonString())!;
    revert["targets"]![targetName]![hostKey]!["dependencies"]!.AsObject().Remove(guardName);
    revert["targets"]![targetName]!.AsObject().Remove(guardName + "/0.1.0");
    revert["libraries"]!.AsObject().Remove(guardName + "/0.1.0");
    if (!JsonNode.DeepEquals(revert, depsOriginal)) throw new InvalidOperationException("Unintended dependency changes");
    File.WriteAllText(outputDeps, deps.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
}
else if (File.Exists(outputDeps)) throw new InvalidOperationException("Output directory contains a stale host dependency manifest");
var outputCompanion = Path.Combine(outputDirectory, guardName + ".dll");
if (!string.Equals(outputCompanion, companionPath, StringComparison.OrdinalIgnoreCase)) File.Copy(companionPath, outputCompanion, true);
var companionDeps = Path.ChangeExtension(companionPath, ".deps.json");
var outputCompanionDeps = Path.Combine(outputDirectory, guardName + ".deps.json");
if (File.Exists(companionDeps) && !string.Equals(companionDeps, outputCompanionDeps, StringComparison.OrdinalIgnoreCase))
    File.Copy(companionDeps, outputCompanionDeps, true);
Console.WriteLine(JsonSerializer.Serialize(new { local_fix = "credits-native-update-null-guard-20261102",
    original_host_sha256 = expected, patched_host_sha256 = Hash(output), companion_sha256 = Hash(outputCompanion),
    host_deps_sha256 = hasInputDeps ? Hash(outputDeps) : null, total_host_methods = before.Count, changed_host_methods = changed,
    original_credits_controller_bytecode_restored = true, other_host_methods_fields_types_signatures_references_preserved = true,
    added_host_fields = new[] { "System.IDisposable _creditsGuard" }, added_host_assembly_references = new[] { guardName + ", Version=0.1.0.0" },
    symbols_before = symbols, symbols_after = verified.MainModule.HasSymbols,
    deps_changes = hasInputDeps ? "only companion runtime dependency/project entry" : "original host had no deps.json; preserve its verified loose-DLL probing model", native_game_executable_modified = false,
    runtime_guard_verified = false, in_game_verified = false }, new JsonSerializerOptions { WriteIndented = true }));

static IEnumerable<MethodDefinition> AllMethods(ModuleDefinition module) => module.GetTypes().SelectMany(t => t.Methods);
static string Shape(ModuleDefinition module) => string.Join("\n", new[]
{
    module.Assembly.Name.FullName, module.Architecture.ToString(), module.Kind.ToString(), module.RuntimeVersion,
    string.Join("\n", module.AssemblyReferences.Where(r => r.Name != "QuestionableCreditsGuard").Select(r => r.FullName)),
    string.Join("\n", module.GetTypes().Select(t => t.FullName + ":" + t.Attributes + ":" + t.BaseType)),
    string.Join("\n", module.GetTypes().SelectMany(t => t.Fields).Where(f => !(f.DeclaringType.FullName == "Questionable.QuestionablePlugin" && f.Name == "_creditsGuard")).Select(f => f.FullName + ":" + f.Attributes + ":" + f.Offset)),
    string.Join("\n", AllMethods(module).Select(m => m.FullName + ":" + m.Attributes + ":" + m.ImplAttributes)),
    string.Join("\n", module.GetTypes().SelectMany(t => t.Properties).Select(p => p.FullName + ":" + p.Attributes)),
    string.Join("\n", module.GetTypes().SelectMany(t => t.Events).Select(e => e.FullName + ":" + e.Attributes)),
});
static string Body(MethodDefinition method)
{
    if (!method.HasBody) return "no body";
    var instructions = method.Body.Instructions;
    string Operand(object? operand) => operand switch
    {
        null => "", Instruction i => "@" + instructions.IndexOf(i),
        Instruction[] a => string.Join(",", a.Select(instructions.IndexOf)), VariableDefinition v => "local:" + v.Index,
        ParameterDefinition p => "arg:" + p.Index, float f => f.ToString("R", CultureInfo.InvariantCulture),
        double d => d.ToString("R", CultureInfo.InvariantCulture), _ => operand.ToString() ?? "",
    };
    return string.Join("\n", instructions.Select(i => i.OpCode.Name + " " + Operand(i.Operand))) +
        string.Join("\n", method.Body.Variables.Select(v => v.VariableType.FullName)) +
        string.Join("\n", method.Body.ExceptionHandlers.Select(h => $"{h.HandlerType}:{instructions.IndexOf(h.TryStart)}:{instructions.IndexOf(h.TryEnd)}:{instructions.IndexOf(h.HandlerStart)}:{instructions.IndexOf(h.HandlerEnd)}:{h.CatchType}")) +
        ":InitLocals=" + method.Body.InitLocals;
}
