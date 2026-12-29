// Offline compatibility patch for the original 2.0.0.6 release. No game process access.
using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;
using static Mono.Cecil.Cil.OpCodes;
using static Mono.Cecil.Cil.Instruction;

if (args.Length != 2) {
    Console.Error.WriteLine("Patch original-dir new-output-dir");
    return 2;
}
try {
    Patch(args);
    return 0;
} catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) {
    Console.Error.WriteLine(e.Message);
    return 1;
}

static void Patch(string[] args)
{
    var source = Path.GetFullPath(args[0]);
    var dest = Path.GetFullPath(args[1]);
    if (Directory.Exists(dest)) throw new IOException("Use a fresh output directory");
    using var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(source);
    resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
    resolver.AddSearchDirectory(Environment.GetEnvironmentVariable("DALAMUD_HOME")!);
    ModuleDefinition Read(string name, string hash) {
        string path = Path.Combine(source, name + ".dll");
        if (Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) != hash)
            throw new InvalidDataException("Expected original MTR 2.0.0.6: " + name);
        return ModuleDefinition.ReadModule(path, new ReaderParameters { AssemblyResolver = resolver });
    }
    using var nav = Read("MappingTheRealm", "98f8faf7e52f9eeafa168bc4a16df641d12121416d635e4b218fe4eb6878dd41");
    using var core = Read("MappingTheRealm.Core", "f1e4b84e6952dadf0382e49a8eb6931d34b6aa624d6b77808d9028a8b7393b2f");
    const int NorthHorn = 1346, Factory = 1345;
    const string Terrain = "MappingTheRealm.Navigation.Terrain.";
    const string Build = "MappingTheRealm.Ground.Build.";
    static MethodDefinition Method(TypeDefinition t, string name, int n) =>
        t.Methods.Single(m => m.Name == name && m.Parameters.Count == n);
    static FieldDefinition TerritoryField(TypeDefinition t) {
        var field = new FieldDefinition("MacNavigationTerritory", FieldAttributes.Public, t.Module.TypeSystem.UInt32);
        t.Fields.Add(field);
        return field;
    }
    static void Before(MethodDefinition method, Instruction target, params Instruction[] code) {
        var il = method.Body.GetILProcessor();
        foreach (var i in code) il.InsertBefore(target, i);
    }
    static void Emit(MethodDefinition method, params Instruction[] code) {
        foreach (var i in code) method.Body.Instructions.Add(i);
    }
    static Instruction Called(MethodDefinition method, string name) =>
        method.Body.Instructions.Single(i => i.Operand is MethodReference r && r.Name == name);
    static void Expand(MethodDefinition m) {
        // Insertion may put the target outside the short branch range.
        foreach (var i in m.Body.Instructions.Where(i => i.OpCode.OperandType == OperandType.ShortInlineBrTarget))
            i.OpCode = i.OpCode.Code switch {
                Code.Br_S => Br, Code.Brtrue_S => Brtrue, Code.Brfalse_S => Brfalse,
                Code.Beq_S => Beq, Code.Bne_Un_S => Bne_Un, Code.Bgt_S => Bgt, Code.Bgt_Un_S => Bgt_Un,
                Code.Blt_S => Blt, Code.Blt_Un_S => Blt_Un, Code.Bge_S => Bge, Code.Bge_Un_S => Bge_Un,
                Code.Ble_S => Ble, Code.Ble_Un_S => Ble_Un, Code.Leave_S => Leave,
                _ => throw new InvalidDataException(i.ToString())
            };
    }

    // Keep the snapshot's own zone on its locator. No UI thread calls or shared
    // "current zone" variable, including during transitions and background prebuilds.
    var locatorZone = TerritoryField(core.GetType("MappingTheRealm.Ground.PointLocator"));
    var snapshot = Method(nav.GetType(Terrain+"MeshSnapshot"), ".ctor", 7);
    Before(snapshot, snapshot.Body.Instructions.Last(), Create(Ldarg, snapshot.Parameters[3]),
        Create(Ldarg, snapshot.Parameters[1]), Create(Stfld, nav.ImportReference(locatorZone)));

    // FindWalkOffs first attempts a local two-step descent. Only the subsequent
    // island-wide ledge enumeration calls Floors on every edge. Returning no
    // walk-off there lets the original caller try FindPointJump and rescue paths.
    var walks = Method(nav.GetType(Terrain+"GroundRoutes"), "FindWalkOffs", 8);
    var global = walks.Body.Instructions.Single(i => i.Offset == 0x26f);
    var empty = walks.Body.Instructions.Single(i => i.Offset == 0x264);
    var go = walks.Body.Instructions.Single(i => i.Operand == global);
    if (go.OpCode != Ble_Un_S || global.Previous.OpCode != Ret || empty.Next.OpCode != Initobj ||
        global.Next.OpCode != Ldc_I4_6 || Called(walks, "Floors").Offset <= global.Offset)
        throw new InvalidDataException("Unknown walk-off search");
    var guard = Create(Ldarg, walks.Parameters[1]);
    Before(walks, global, guard, Create(Ldfld, nav.ImportReference(locatorZone)),
        Create(Ldc_I4, NorthHorn), Create(Beq, empty));
    go.Operand = guard;
    Expand(walks);

    // For the factory only, preserve all column samples, collision checks and
    // offsets, but do not extrapolate additional walkable points at the edges.
    // A null Connectivity tells TileBuilder to compute links for this grid.
    var bodyZone = TerritoryField(core.GetType("MappingTheRealm.Geometry.BodyQueries"));
    var grid = core.GetType(Build+"SampleGrid");
    var fringe = Method(grid,"Fringe",15);
    var tuple = (MethodReference)fringe.Body.Instructions.Single(i => i.OpCode == Newobj &&
        i.Operand is MethodReference r && r.DeclaringType.FullName == fringe.ReturnType.FullName).Operand;
    var normal = fringe.Body.Instructions.First();
    var arg = (int n) => Create(Ldarg, fringe.Parameters[n]);
    Before(fringe,normal,arg(0),Create(Ldfld,bodyZone),Create(Ldc_I4,Factory),Create(Bne_Un,normal),
        arg(3),arg(4),arg(5),arg(2),Create(Callvirt,Method(core.GetType(Build+"BuilderSettings"),"get_Spacing",0)),
        arg(6),arg(7),arg(10),arg(11),arg(12),arg(13),
        arg(11),Create(Ldlen),Create(Conv_I4),Create(Newarr,core.TypeSystem.Boolean),
        Create(Ldnull),Create(Ldnull),Create(Newobj,Method(grid,".ctor",13)),
        Create(Ldnull),Create(Newobj,tuple),Create(Ret));

    var tiles = nav.GetType(Terrain+"GroundTiles");
    var manager = nav.GetType(Terrain+"GroundMeshManager");
    var session = manager.NestedTypes.Single(t=>t.Name=="Session");
    var sessionZone = session.Fields.Single(f=>f.Name=="Territory");
    var cacheType = tiles.NestedTypes.Single(t=>t.Name=="LiveCache");
    var cacheZone = TerritoryField(cacheType);
    var start = Method(manager,"Start",9);
    var store = start.Body.Instructions.Single(i => i.OpCode==Stfld && i.Operand is FieldReference { Name:"LiveCache" });
    var assign = new MethodDefinition("MacAssignLiveCache", MethodAttributes.Static|MethodAttributes.Private, nav.TypeSystem.Void);
    manager.Methods.Add(assign);
    assign.Parameters.Add(new ParameterDefinition(session));
    assign.Parameters.Add(new ParameterDefinition(cacheType));
    var set = Create(Ldarg_0);
    Emit(assign,Create(Ldarg_1),Create(Brfalse,set),Create(Ldarg_1),Create(Ldarg_0),Create(Ldfld,sessionZone),
        Create(Stfld,cacheZone),set,Create(Ldarg_1),Create(Stfld,(FieldReference)store.Operand),Create(Ret));
    store.OpCode=Call;
    store.Operand=assign;

    // Both the primary worker and subsequent gate/collider rebuilds must agree.
    // Retain the original public BuildMesh signature for other consumers.
    var build = Method(tiles,"BuildMesh",5);
    var calls = nav.GetTypes().SelectMany(t=>t.Methods).Where(m=>m.HasBody)
        .SelectMany(m=>m.Body.Instructions.Where(i=>i.Operand==build).Select(i=>(caller:m, ins:i))).ToArray();
    if(calls.Length!=2)throw new InvalidDataException("Unexpected build call sites");
    var wrapper = new MethodDefinition(build.Name,build.Attributes,build.ReturnType);
    tiles.Methods.Add(wrapper);
    foreach(var p in build.Parameters) {
        var parameter = new ParameterDefinition(p.Name,p.Attributes,p.ParameterType);
        wrapper.Parameters.Add(parameter);
        Emit(wrapper,Create(Ldarg,parameter));
    }
    build.Name="MacBuildForZone";
    build.IsAssembly=true;
    var zone = new ParameterDefinition("territory",ParameterAttributes.None,nav.TypeSystem.UInt32);
    build.Parameters.Add(zone);
    Emit(wrapper,Create(Ldc_I4_0),Create(Call,build),Create(Ret));
    var body = build.Body.Instructions.Single(i=>i.OpCode==Newobj && i.Operand is MethodReference r &&
        r.DeclaringType.FullName==bodyZone.DeclaringType.FullName);
    Before(build,body.Next,Create(Dup),Create(Ldarg,zone),Create(Stfld,nav.ImportReference(bodyZone)));
    Expand(build);
    var primary = calls.Single(t=>t.caller.Name=="Work" && t.caller.DeclaringType==manager);
    Before(primary.caller, primary.ins, Create(Ldarg_0),Create(Ldfld,sessionZone));
    Expand(primary.caller);
    var live = calls.Single(t=>t.caller.Name.StartsWith("<RebuildTouched>",StringComparison.Ordinal));
    var cache = live.caller.DeclaringType.Fields.Single(f=>f.Name=="cache" && f.FieldType==cacheType);
    var hasCache = Create(Ldfld,cacheZone);
    Before(live.caller,live.ins,Create(Ldarg_0),Create(Ldfld,cache),Create(Dup),Create(Brtrue,hasCache),
        Create(Pop),Create(Ldc_I4_0),Create(Br,live.ins),hasCache);
    Expand(live.caller);

    // Distinguish factory cache files in both directions, including rollback.
    var header = Method(tiles,"Header",2);
    var next = Called(header,"Compute").Next;
    Before(header,next,Create(Ldarg_0),Create(Ldc_I4,Factory),Create(Bne_Un,next),
        Create(Ldc_I8,0x4D54524D41430001L),Create(Xor));

    Directory.CreateDirectory(dest);
    foreach (var module in new[] {core,nav}) {
        var file = Path.Combine(dest,module.Name);
        module.Write(file, new WriterParameters { DeterministicMvid = true });
        using var check=ModuleDefinition.ReadModule(file);
        if (check.Mvid==Guid.Empty || check.Assembly.Name.FullName!=module.Assembly.Name.FullName ||
            !check.Resources.Select(r=>r.Name).SequenceEqual(module.Resources.Select(r=>r.Name)))
            throw new InvalidDataException(module.Name);
        Console.WriteLine($"{module.Name} {check.Mvid}");
    }
}
