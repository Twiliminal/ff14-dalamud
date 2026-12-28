using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Security.Cryptography;

try
{
    if (args.Length != 2)
        throw new ArgumentException("Original CN BossMod.dll and a new output file required.");
    var src = Path.GetFullPath(args[0]);
    var output = Path.GetFullPath(args[1]);
    const string sourceHash = "db98827b5008f6062301b44c12319411c8b9d1330cab90c3f5c3e4975ce8b6c7";
    if (File.Exists(output) || Hash(File.ReadAllBytes(src)) != sourceHash)
        throw new InvalidDataException("Use the original CN 7.5.8.7 release and a new destination.");
    using var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(Path.GetDirectoryName(src)!);
    resolver.AddSearchDirectory(Environment.GetEnvironmentVariable("DALAMUD_HOME")!);
    resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
    ReaderParameters Read() => new()
    {
        ReadSymbols = true,
        InMemory = true,
        AssemblyResolver = resolver,
        SymbolReaderProvider = new DefaultSymbolReaderProvider(true)
    };
    using var module = ModuleDefinition.ReadModule(src, Read());
    if (!module.HasSymbols || module.Assembly.Name.HasPublicKey)
        throw new InvalidDataException();
    var b = Methods(module);
    var resources = Resources(module);
    var refs = Refs(module);
    var fields = Fields(module);
    var ctor = ExpandOnAppearance(module);
    var(update, helper) = SkipEmptyDraw(module);
    // Cecil uses the file name to write the embedded debug information.
    var temp = Directory.CreateTempSubdirectory("nav-boss-");
    using var scratch = new Scratch(temp);
    var stage = Path.Combine(temp.FullName, "BossMod.dll");
    module.Write(stage, new WriterParameters { WriteSymbols = true, SymbolWriterProvider = new EmbeddedPortablePdbWriterProvider(), DeterministicMvid = true });
    var result = File.ReadAllBytes(stage);
    using var after = ModuleDefinition.ReadModule(stage, Read());
    var a = Methods(after);
    if (!after.HasSymbols || !resources.SequenceEqual(Resources(after)) || !refs.SequenceEqual(Refs(after)) || !fields.SequenceEqual(Fields(after)))
        throw new InvalidDataException("Resources, assembly references, fields or symbols changed");
    if (!a.Keys.Except(b.Keys).SequenceEqual([helper.FullName]) || b.Keys.Except(a.Keys).Any() || !b.Keys.Where(k => a[k] != b[k]).ToHashSet().SetEquals([ctor.FullName, update.FullName]))
        throw new InvalidDataException("Unexpected method changes");
    // Remove the inserted instructions in the verification copy only.
    var reset = after.GetType("BossMod.BossModuleMainWindow").Methods.Single(m => m.FullName == ctor.FullName);
    for (int n = 0; n < 7; ++n)
        reset.Body.GetILProcessor().Remove(reset.Body.Instructions.Last().Previous);
    if (Fingerprint(reset) != b[ctor.FullName])
        throw new InvalidDataException("Unexpected constructor changes");
    var finalUpdate = after.GetType("BossMod.Camera").Methods.Single(m => m.Name == "Update");
    var newCall = finalUpdate.Body.Instructions.Single(i => i.Operand is MethodReference r && r.FullName == helper.FullName);
    var addedInstructions = new[]
    {
        newCall.Previous,
        newCall,
        newCall.Next
    };
    if (addedInstructions[0].OpCode != OpCodes.Ldarg_0 || addedInstructions[2].OpCode != OpCodes.Brfalse || addedInstructions[2].Operand != finalUpdate.Body.Instructions.Last())
        throw new InvalidOperationException("Wrong gate branch");
    foreach (var i in addedInstructions)
        finalUpdate.Body.GetILProcessor().Remove(i);
    if (Fingerprint(finalUpdate) != b[update.FullName])
        throw new InvalidOperationException("Original Update differs beyond the three inserted gate instructions");
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    using (var file = File.Open(output, FileMode.CreateNew, FileAccess.Write))
        file.Write(result);
    Console.WriteLine($"Verified {b.Count} methods, two local edits, one helper. MVID {after.Mvid}");
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
static string[] Refs(ModuleDefinition m) => m.AssemblyReferences.Select(r => r.FullName).ToArray();
static string[] Fields(ModuleDefinition m) => m.GetTypes().SelectMany(t => t.Fields).Select(f => f.FullName).ToArray();
static (string, string)[] Resources(ModuleDefinition m) => m.Resources.OfType<EmbeddedResource>().Select(r => (r.Name, Hash(r.GetResourceData()))).ToArray();
static Dictionary<string, string> Methods(ModuleDefinition m) => m.GetTypes().SelectMany(t => t.Methods).ToDictionary(f => f.FullName, Fingerprint);
static MethodDefinition ExpandOnAppearance(ModuleDefinition module)
{
    var type = module.GetType("BossMod.BossModuleMainWindow");
    var ctor = type.Methods.Single(m => m.IsConstructor && !m.IsStatic);
    var last = ctor.Body.Instructions.Last();
    if (last.OpCode != OpCodes.Ret || ctor.Body.Instructions.Count(i => i.OpCode == OpCodes.Ret) != 1)
        throw new InvalidOperationException("Unexpected constructor flow");
    var respect = ctor.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Single(m => m.Name == "set_RespectCloseHotkey");
    var window = respect.DeclaringType;
    var actualWindow = window.Resolve();
    var collapseDefinition = actualWindow.Methods.Single(m => m.Name == "set_Collapsed");
    var conditionDefinition = actualWindow.Methods.Single(m => m.Name == "set_CollapsedCondition");
    // Import actual current API signatures, but bind to the core's existing Window assembly identity.
    var nullableBool = (GenericInstanceType)module.ImportReference(collapseDefinition.Parameters[0].ParameterType);
    nullableBool.ElementType.Scope = module.TypeSystem.Object.Scope;
    var nullableCtor = module.GetMemberReferences().OfType<MethodReference>().FirstOrDefault(m => m.Name == ".ctor" && m.DeclaringType.FullName == nullableBool.FullName);
    if (nullableCtor == null)
    {
        nullableCtor = new MethodReference(".ctor", module.TypeSystem.Void, nullableBool)
        {
            HasThis = true
        };
        nullableCtor.Parameters.Add(new ParameterDefinition(nullableBool.ElementType.GenericParameters[0]));
    }

    var setCollapse = new MethodReference("set_Collapsed", module.TypeSystem.Void, window)
    {
        HasThis = true
    };
    setCollapse.Parameters.Add(new ParameterDefinition(nullableBool));
    var conditionType = module.GetTypeReferences().First(t => t.FullName == conditionDefinition.Parameters[0].ParameterType.FullName);
    var appearing = Convert.ToInt32(conditionType.Resolve().Fields.Single(f => f.Name == "Appearing").Constant);
    if (appearing != 8)
        throw new InvalidOperationException("Unexpected ImGuiCond.Appearing value");
    var setCondition = new MethodReference("set_CollapsedCondition", module.TypeSystem.Void, window)
    {
        HasThis = true
    };
    setCondition.Parameters.Add(new ParameterDefinition(conditionType));
    var il = ctor.Body.GetILProcessor();
    foreach (var instruction in new[]
    {
        Instruction.Create(OpCodes.Ldarg_0),
        Instruction.Create(OpCodes.Ldc_I4_0),
        Instruction.Create(OpCodes.Newobj, nullableCtor),
        Instruction.Create(OpCodes.Call, setCollapse),
        Instruction.Create(OpCodes.Ldarg_0),
        Instruction.Create(OpCodes.Ldc_I4, appearing),
        Instruction.Create(OpCodes.Call, setCondition)
    })
        il.InsertBefore(last, instruction);
    return ctor;
}

static (MethodDefinition, MethodDefinition) SkipEmptyDraw(ModuleDefinition module)
{
    var camera = module.GetType("BossMod.Camera");
    var update = camera.Methods.Single(m => m.Name == "Update");
    var draw = update.Body.Instructions.Single(i => i.Operand is MethodReference m && m.DeclaringType.FullName == "Pictomancy.PctService" && m.Name == "Draw");
    if (draw.OpCode != OpCodes.Call)
        throw new InvalidOperationException("Expected static Draw call");
    // This exact input lowers the two optional nullable arguments immediately before
    // Draw. Place the gate before their first instruction, while the stack is empty.
    var instructions = update.Body.Instructions;
    var drawIndex = instructions.IndexOf(draw);
    var viewportStore = instructions.Take(drawIndex).Last(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && f.Name == "ViewportSize");
    var anchor = viewportStore.Next;
    var argumentSetup = instructions.Skip(instructions.IndexOf(anchor)).Take(drawIndex - instructions.IndexOf(anchor)).ToArray();
    if (argumentSetup.Length != 6 ||
        argumentSetup[0].OpCode != OpCodes.Ldloca_S ||
        argumentSetup[1].OpCode != OpCodes.Initobj ||
        argumentSetup[2].OpCode != OpCodes.Ldloc_S ||
        argumentSetup[3].OpCode != OpCodes.Ldloca_S ||
        argumentSetup[4].OpCode != OpCodes.Initobj ||
        argumentSetup[5].OpCode != OpCodes.Ldloc_S ||
        argumentSetup[1].Operand is not TypeReference nullableDrawList ||
        nullableDrawList.FullName != "System.Nullable`1<Dalamud.Bindings.ImGui.ImDrawListPtr>" ||
        argumentSetup[4].Operand is not TypeReference nullableHints ||
        nullableHints.FullName != "System.Nullable`1<Pictomancy.PctDrawHints>")
        throw new InvalidOperationException("Unexpected argument setup: " + string.Join(" | ", argumentSetup.Select(i => i.ToString())));
    if (update.Body.ExceptionHandlers.Any(h => instructions.IndexOf(h.TryStart) <= instructions.IndexOf(anchor) && instructions.IndexOf(anchor) < instructions.IndexOf(h.TryEnd)))
        throw new InvalidOperationException("Gate must precede the original using try/finally");
    var done = update.Body.Instructions.Last();
    if (done.OpCode != OpCodes.Ret)
        throw new InvalidOperationException("Expected original terminal ret");
    var fields = new[]
    {
        "_lines",
        "_cones",
        "_arcs",
        "_circles",
        "_triangles"
    }.Select(n => camera.Fields.Single(f => f.Name == n)).ToArray();
    var helper = new MethodDefinition("HasQueuedGeometry", MethodAttributes.Private | MethodAttributes.HideBySig, module.TypeSystem.Boolean);
    camera.Methods.Add(helper);
    var hil = helper.Body.GetILProcessor();
    var yes = Instruction.Create(OpCodes.Ldc_I4_1);
    for (int n = 0; n < fields.Length; n++)
    {
        var field = fields[n];
        if (field.FieldType is not GenericInstanceType gt || gt.ElementType.FullName != "System.Collections.Generic.List`1")
            throw new InvalidOperationException("Unexpected camera geometry list type");
        var count = new MethodReference("get_Count", module.TypeSystem.Int32, field.FieldType)
        {
            HasThis = true
        };
        hil.Emit(OpCodes.Ldarg_0);
        hil.Emit(OpCodes.Ldfld, field);
        hil.Emit(OpCodes.Callvirt, count);
        if (n < fields.Length - 1)
            hil.Emit(OpCodes.Brtrue, yes);
        else
        {
            hil.Emit(OpCodes.Ldc_I4_0);
            hil.Emit(OpCodes.Cgt_Un);
            hil.Emit(OpCodes.Ret);
        }
    }

    hil.Append(yes);
    hil.Emit(OpCodes.Ret);
    var il = update.Body.GetILProcessor();
    var gate = new[]
    {
        Instruction.Create(OpCodes.Ldarg_0),
        Instruction.Create(OpCodes.Call, helper),
        Instruction.Create(OpCodes.Brfalse, done)
    };
    foreach (var i in gate)
        il.InsertBefore(anchor, i);
    return (update, helper);
}

static string Fingerprint(MethodDefinition m)
{
    if (!m.HasBody)
        return "no-body";
    var ins = m.Body.Instructions;
    string Operand(object? o) => o switch
    {
        null => "",
        Instruction i => "@" + ins.IndexOf(i),
        Instruction[] arr => string.Join(",", arr.Select(ins.IndexOf)),
        VariableDefinition v => "local:" + v.Index,
        ParameterDefinition p => "arg:" + p.Index,
        _ => o.ToString() ?? ""
    };
    return string.Join("\n", ins.Select(i => i.OpCode.Name + " " + Operand(i.Operand))) +
        string.Join("|", m.Body.Variables.Select(v => v.VariableType.FullName)) +
        string.Join("|", m.Body.ExceptionHandlers.Select(e =>
            $"{e.HandlerType}:{ins.IndexOf(e.TryStart)}:{ins.IndexOf(e.TryEnd)}:{ins.IndexOf(e.HandlerStart)}:{ins.IndexOf(e.HandlerEnd)}:{e.CatchType}"));
}

sealed class Scratch(DirectoryInfo temp) : IDisposable
{
    public void Dispose() => temp.Delete(recursive: true);
}
