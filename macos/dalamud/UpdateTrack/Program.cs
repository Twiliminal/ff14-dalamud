using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length != 3) throw new ArgumentException("input-current-common output-common actual-core");
var input = Path.GetFullPath(args[0]); var output = Path.GetFullPath(args[1]);
const string expectedInput = "ea8c60c17e63679c316d66e1887f036c436b7335c2553d66d2884dce01b3e4e1";
if (input == output || Hash(input) != expectedInput) throw new InvalidOperationException("Only the audited installed Common v2 input is accepted");
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(input)!);
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
using var module = ModuleDefinition.ReadModule(input, new ReaderParameters { InMemory = true, AssemblyResolver = resolver });
using var baseline = ModuleDefinition.ReadModule(input);
var updater = module.GetType("XIVLauncher.Common.Dalamud.DalamudUpdater");
var settings = module.GetType("XIVLauncher.Common.Dalamud.DalamudSettings");
var state = updater.NestedTypes.Single(t => t.Name.StartsWith("<GetVersionInfo>"));
var moveNext = state.Methods.Single(m => m.Name == "MoveNext");
var settingsField = state.Fields.Single(f => f.Name == "settings");
const string releasePrefix = "https://aonyx.ffxiv.wang/Dalamud/Release/VersionInfo?track=release&bucket=";
const string canaryUrl = "https://aonyx.ffxiv.wang/Dalamud/Release/VersionInfo?track=canary";
var literal = moveNext.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldstr && Equals(i.Operand, releasePrefix));
var concat = literal.Next.Next.Next;
if (concat.Operand is not MethodReference concatMethod || concatMethod.FullName != "System.String System.String::Concat(System.String,System.String)")
    throw new InvalidOperationException("Unexpected public URL construction");
var isNull = module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
    .Select(i => i.Operand).OfType<MethodReference>().First(m => m.FullName == "System.Boolean System.String::IsNullOrEmpty(System.String)");
var equal = module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
    .Select(i => i.Operand).OfType<MethodReference>().First(m => m.FullName == "System.Boolean System.String::op_Equality(System.String,System.String)");
var helper = new MethodDefinition("PublicVersionInfoUrl", MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig, module.TypeSystem.String);
helper.Parameters.Add(new ParameterDefinition("prefix", ParameterAttributes.None, module.TypeSystem.String));
helper.Parameters.Add(new ParameterDefinition("bucket", ParameterAttributes.None, module.TypeSystem.String));
helper.Parameters.Add(new ParameterDefinition("settings", ParameterAttributes.None, settings));
updater.Methods.Add(helper);
var il = helper.Body.GetILProcessor();
var release = Instruction.Create(OpCodes.Ldarg_0);
il.Emit(OpCodes.Ldarg_2); il.Emit(OpCodes.Brfalse, release);
il.Emit(OpCodes.Ldarg_2); il.Emit(OpCodes.Callvirt, settings.Methods.Single(m => m.Name == "get_DalamudBetaKey"));
il.Emit(OpCodes.Call, isNull); il.Emit(OpCodes.Brfalse, release);
il.Emit(OpCodes.Ldarg_2); il.Emit(OpCodes.Callvirt, settings.Methods.Single(m => m.Name == "get_DalamudBetaKind"));
il.Emit(OpCodes.Ldstr, "canary"); il.Emit(OpCodes.Call, equal); il.Emit(OpCodes.Brfalse, release);
il.Emit(OpCodes.Ldstr, canaryUrl); il.Emit(OpCodes.Ret); il.Append(release); il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call, concatMethod); il.Emit(OpCodes.Ret);
// Only the initial public metadata URL changes. Original beta key checks, server
// authentication, response parsing, hash checking and version gates stay intact.
var processor = moveNext.Body.GetILProcessor();
processor.InsertBefore(concat, Instruction.Create(OpCodes.Ldarg_0));
processor.InsertBefore(concat, Instruction.Create(OpCodes.Ldfld, settingsField));
concat.Operand = helper;
Directory.CreateDirectory(Path.GetDirectoryName(output)!); module.Write(output);
using var after = ModuleDefinition.ReadModule(output);
var b = baseline.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName, Fingerprint);
var a = after.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName, Fingerprint);
var added = a.Keys.Except(b.Keys).ToArray(); var removed = b.Keys.Except(a.Keys).ToArray();
var changed = b.Keys.Intersect(a.Keys).Where(k => b[k] != a[k]).ToArray();
if (removed.Length != 0 || added.Length != 1 || added[0] != helper.FullName || changed.Length != 1 || changed[0] != moveNext.FullName)
    throw new InvalidOperationException("Unexpected method-set or IL changes");
var v3 = b.Keys.Where(k => k.Contains("MacV3Compatibility.VersionCheck::")).ToArray();
if (v3.Length == 0 || v3.Any(k => b[k] != a[k])) throw new InvalidOperationException("V3 helper changed");
var beforeResources = baseline.Resources.OfType<EmbeddedResource>().ToDictionary(r => r.Name, r => Convert.ToHexString(SHA256.HashData(r.GetResourceData())));
var afterResources = after.Resources.OfType<EmbeddedResource>().ToDictionary(r => r.Name, r => Convert.ToHexString(SHA256.HashData(r.GetResourceData())));
if (!beforeResources.OrderBy(kv => kv.Key).SequenceEqual(afterResources.OrderBy(kv => kv.Key))) throw new InvalidOperationException("Resources changed");
if (!baseline.AssemblyReferences.Select(r => r.FullName).SequenceEqual(after.AssemblyReferences.Select(r => r.FullName))) throw new InvalidOperationException("Assembly references changed");
using var core = ModuleDefinition.ReadModule(args[2]);
var canRunCalls = core.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody)
    .SelectMany(m => m.Body.Instructions.Where(i => i.Operand is MethodReference r && r.FullName.Contains("DalamudLauncher::CanRunDalamud")).Select(i => m.FullName)).ToArray();
var report = new { input_sha256 = Hash(input), output_sha256 = Hash(output), original_methods = b.Count, changed_original_methods = changed, added_methods = added,
    v3_helper_methods_unchanged = v3.Length, resources_preserved = true, assembly_references_preserved = true,
    actual_core_can_run_dalamud_call_sites = canRunCalls, private_beta_authentication_unchanged = true,
    supported_game_version_checks_unchanged = true, hash_checks_unchanged = true, config_modified = false, deployed = false };
Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
static string Fingerprint(MethodDefinition m)
{
    if (!m.HasBody) return "none";
    var ins = m.Body.Instructions;
    string Operand(object? o) => o switch { null => "", Instruction i => "@" + ins.IndexOf(i), Instruction[] v => string.Join(",", v.Select(ins.IndexOf)), VariableDefinition v => "v" + v.Index, ParameterDefinition p => "p" + p.Index, var v => v.ToString() ?? "" };
    return string.Join("\n", ins.Select(i => i.OpCode.Name + " " + Operand(i.Operand)))
        + string.Join("|", m.Body.Variables.Select(v => v.VariableType.FullName))
        + string.Join("|", m.Body.ExceptionHandlers.Select(e => $"{e.HandlerType}:{ins.IndexOf(e.TryStart)}:{ins.IndexOf(e.TryEnd)}:{ins.IndexOf(e.HandlerStart)}:{ins.IndexOf(e.HandlerEnd)}:{e.CatchType}"));
}
