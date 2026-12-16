using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length != 4) throw new ArgumentException("baseline76f originalc7 candidate report");
var input = Path.GetFullPath(args[0]); var originalPath = Path.GetFullPath(args[1]);
var output = Path.GetFullPath(args[2]);
if (input == output || originalPath == output) throw new InvalidOperationException("Separate candidate required");
if (Hash(input) != "76f06f95ba7baf9b2bf07e3a4103bb9bdbaa3b00cde84690c0cb927eb381bdea"
    || Hash(originalPath) != "c7a350dfc6b6380444ea6f4a33868d77b49ec96ed0598ed90a8cf47cbf14348f")
    throw new InvalidOperationException("Only the audited Core baselines are accepted");
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(input)!);
resolver.AddSearchDirectory(Path.Combine(Path.GetDirectoryName(input)!, "../dependencies"));
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
using var module = ModuleDefinition.ReadModule(input, new ReaderParameters { InMemory = true, AssemblyResolver = resolver });
using var baseline = ModuleDefinition.ReadModule(input);
using var original = ModuleDefinition.ReadModule(originalPath);
var program = module.GetType("XIVLauncher.Core.Program");
var main = program.Methods.Single(m => m.Name == "Main");
var apply = program.Methods.Single(m => m.Name == "ApplyWindowVisibilityRequests");
var window = program.Fields.Single(f => f.Name == "window");
var consume = main.Body.Instructions.Single(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference r && r.FullName == apply.FullName);
var anchor = consume.Next;
if (anchor.OpCode != OpCodes.Ldc_I4_0 || consume.Previous.OpCode != OpCodes.Brfalse
    || consume.Previous.Previous.Operand is not MethodReference exists || exists.Name != "get_Exists"
    || consume.Previous.Previous.Previous.OpCode != OpCodes.Ldsfld
    || !Equals(consume.Previous.Previous.Previous.Operand, window))
    throw new InvalidOperationException("Expected post-PumpEvents/alive-check/visibility-consume anchor");
var pump = main.Body.Instructions.Single(i => i.Operand is MethodReference r && r.Name == "PumpEvents");
var sleep = pump.Previous.Previous;
if (sleep.Operand is not MethodReference sleepMethod || sleepMethod.FullName != "System.Void System.Threading.Thread::Sleep(System.Int32)"
    || sleep.Previous.OpCode != OpCodes.Ldc_I4_S || Convert.ToInt32(sleep.Previous.Operand) != 50)
    throw new InvalidOperationException("Expected existing 50ms event-loop sleep");
var loopStart = sleep.Previous;
var backedge = main.Body.Instructions.Single(i => (i.OpCode == OpCodes.Brtrue || i.OpCode == OpCodes.Brtrue_S) && Equals(i.Operand, loopStart));
var condition = backedge.Previous.Previous;
if (condition.OpCode != OpCodes.Ldsfld || !Equals(condition.Operand, window)
    || backedge.Previous.Operand is not MethodReference check || check.FullName != exists.FullName)
    throw new InvalidOperationException("Expected existing while(window.Exists) condition");
if (main.Body.Instructions.Any(i => Equals(i.Operand, anchor) || i.Operand is Instruction[] targets && targets.Contains(anchor)))
    throw new InvalidOperationException("Unexpected alternate entry could bypass the visibility guard");
var setter = apply.Body.Instructions.Single(i => i.Operand is MethodReference r && r.Name == "set_Visible").Operand as MethodReference
    ?? throw new InvalidOperationException("No existing visibility property");
var getter = new MethodReference("get_Visible", module.TypeSystem.Boolean, setter.DeclaringType) { HasThis = true };
var guard = new[] {
    Instruction.Create(OpCodes.Ldsfld, window),
    Instruction.Create(OpCodes.Callvirt, getter),
    Instruction.Create(OpCodes.Brfalse, condition)
};
foreach (var instruction in guard) main.Body.GetILProcessor().InsertBefore(anchor, instruction);
// Refuse rather than silently wrap any existing short-branch displacement.
var offsets = new Dictionary<Instruction,int>(); var cursor = 0;
foreach (var instruction in main.Body.Instructions) { offsets[instruction] = cursor; cursor += instruction.GetSize(); }
foreach (var instruction in main.Body.Instructions.Where(i => i.OpCode.OperandType == OperandType.ShortInlineBrTarget))
{
    var displacement = offsets[(Instruction)instruction.Operand] - offsets[instruction] - instruction.GetSize();
    if (displacement < sbyte.MinValue || displacement > sbyte.MaxValue) throw new InvalidOperationException("Existing short branch would overflow");
}
Directory.CreateDirectory(Path.GetDirectoryName(output)!); module.Write(output);
using var after = ModuleDefinition.ReadModule(output);
var b = baseline.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName, Fingerprint);
var a = after.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName, Fingerprint);
if (!b.Keys.Order().SequenceEqual(a.Keys.Order())) throw new InvalidOperationException("Method set changed");
var changed = b.Keys.Where(k => b[k] != a[k]).ToArray();
if (changed.Length != 1 || changed[0] != main.FullName) throw new InvalidOperationException("Only Main may change from 76f");
var patchedMain = after.GetType(program.FullName).Methods.Single(m => m.Name == "Main");
var patchedApplyCall = patchedMain.Body.Instructions.Single(i => i.Operand is MethodReference r && r.FullName == apply.FullName);
var actualGuard = new[] { patchedApplyCall.Next, patchedApplyCall.Next.Next, patchedApplyCall.Next.Next.Next };
if (actualGuard[0].OpCode != OpCodes.Ldsfld || actualGuard[1].Operand is not MethodReference get || get.Name != "get_Visible"
    || actualGuard[2].OpCode != OpCodes.Brfalse || actualGuard[2].Operand is not Instruction conditionTarget
    || conditionTarget.OpCode != OpCodes.Ldsfld || conditionTarget.Next.Operand is not MethodReference alive || alive.Name != "get_Exists"
    || conditionTarget.Next.Next.Operand is not Instruction existingLoopStart || existingLoopStart.OpCode != OpCodes.Ldc_I4_S
    || Convert.ToInt32(existingLoopStart.Operand) != 50)
    throw new InvalidOperationException("Guard does not branch to the existing loop condition");
var controlFlow = new { after_pump_and_alive_check = true, after_visibility_request_consume = true,
    getter = get.FullName, hidden_branch = "existing while(window.Exists) condition -> existing Sleep(50) -> PumpEvents -> ApplyWindowVisibilityRequests",
    visible_fallthrough = actualGuard[2].Next.OpCode.Name,
    draw_and_swap_block_unmodified = true, show_hide_queue_helpers_unmodified = true };
foreach (var instruction in actualGuard) patchedMain.Body.GetILProcessor().Remove(instruction);
if (Fingerprint(patchedMain) != b[main.FullName]) throw new InvalidOperationException("Main changed beyond the three guard instructions");
var originals = original.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName, Fingerprint);
// Compare the written candidate, not the guard-stripped in-memory verification copy.
using var finalRead = ModuleDefinition.ReadModule(output);
var finals = finalRead.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName, Fingerprint);
var overallChanged = originals.Keys.Where(k => originals[k] != finals[k]).ToArray();
if (overallChanged.Length != 3 || overallChanged.Any(k => !new[] { main.FullName,
    program.Methods.Single(m => m.Name == "ShowWindow").FullName,
    program.Methods.Single(m => m.Name == "HideWindow").FullName }.Contains(k)))
    throw new InvalidOperationException("Unexpected original-Core method changes");
var fieldsB = baseline.GetTypes().SelectMany(t => t.Fields).Select(f => f.FullName).ToArray();
var fieldsA = finalRead.GetTypes().SelectMany(t => t.Fields).Select(f => f.FullName).ToArray();
if (!fieldsB.SequenceEqual(fieldsA)) throw new InvalidOperationException("Fields changed from 76f");
if (!baseline.AssemblyReferences.Select(r => r.FullName).SequenceEqual(finalRead.AssemblyReferences.Select(r => r.FullName)))
    throw new InvalidOperationException("Assembly references changed");
if (!Resources(baseline).OrderBy(k => k.Key).SequenceEqual(Resources(finalRead).OrderBy(k => k.Key)))
    throw new InvalidOperationException("Resources changed");
var report = new { status = "candidate_only_not_deployed_not_a_proven_black_screen_fix", input_sha256 = Hash(input), output_sha256 = Hash(output),
    baseline76_method_count = b.Count, changed_from_76f_methods = changed, unchanged_from_76f_methods = b.Count - changed.Length,
    original_c7_method_count = originals.Count, changed_original_c7_methods = overallChanged,
    unchanged_original_c7_methods = originals.Count - overallChanged.Length,
    main_identical_after_removing_only_three_guard_instructions = true, control_flow = controlFlow,
    visibility_request_methods_and_fields_preserved = true, resources_preserved = true, assembly_references_preserved = true,
    all_login_injection_waitgame_methods_preserved = true, native_libraries_changed = false, configuration_changed = false,
    game_started = false, live_app_modified = false };
File.WriteAllText(args[3], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
static Dictionary<string,string> Resources(ModuleDefinition module) => module.Resources.OfType<EmbeddedResource>()
    .ToDictionary(r => r.Name, r => Convert.ToHexString(SHA256.HashData(r.GetResourceData())));
static string Fingerprint(MethodDefinition m)
{
    if (!m.HasBody) return "none";
    var ins = m.Body.Instructions;
    string Operand(object? o) => o switch { null => "", Instruction i => "@" + ins.IndexOf(i), Instruction[] v => string.Join(",", v.Select(ins.IndexOf)), VariableDefinition v => "v" + v.Index, ParameterDefinition p => "p" + p.Index, var v => v.ToString() ?? "" };
    return string.Join("\n", ins.Select(i => i.OpCode.Name + " " + Operand(i.Operand)))
        + string.Join("|", m.Body.Variables.Select(v => v.VariableType.FullName))
        + string.Join("|", m.Body.ExceptionHandlers.Select(e => $"{e.HandlerType}:{ins.IndexOf(e.TryStart)}:{ins.IndexOf(e.TryEnd)}:{ins.IndexOf(e.HandlerStart)}:{ins.IndexOf(e.HandlerEnd)}:{e.CatchType}"));
}
