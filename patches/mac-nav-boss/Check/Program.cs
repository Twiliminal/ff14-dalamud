using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 2)
    throw new ArgumentException("Provide a staged plugin directory and the CN Dalamud directory.");
var dir = Path.GetFullPath(args[0]);
var mtr = File.Exists(Path.Combine(dir, "MappingTheRealm.dll"));
string[] plugins = mtr
    ? ["MappingTheRealm", "MappingTheRealm.Core", "MappingTheRealm.WorldTravel"]
    : ["BossMod", "BossMod.Autorotation", "BossMod.Modules", "BossMod.Ultimate", "Pictomancy"];
var tracked = new HashSet<string>(plugins, StringComparer.Ordinal)
{
    "Dalamud", "Dalamud.Bindings.ImGui", "Dalamud.Bindings.ImPlot", "Dalamud.Bindings.ImGuizmo",
    "FFXIVClientStructs", "Lumina", "Lumina.Excel"
};

// The CN API also lacks these world-selection members with MTR 2.0.0.2.
// Keep reporting them. Any new missing member or resolution error must fail.
const string addon = "FFXIVClientStructs.FFXIV.Client.UI.AddonWorldTravelSelect::";
var known = new HashSet<string>(StringComparer.Ordinal)
{
    "FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase " + addon + "AtkUnitBase",
    "System.Boolean " + addon + "SetTab(System.Int32)",
    "System.Int32 " + addon + "TabCount",
    "System.Int32 " + addon + "TabIndex"
};
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(dir);
resolver.AddSearchDirectory(Path.GetFullPath(args[1]));
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
var missing = new SortedDictionary<string, string>();
var worldTravel = new List<string>();
int resolved = 0;
foreach (var name in plugins)
{
    using var module = ModuleDefinition.ReadModule(Path.Combine(dir, name + ".dll"),
        new ReaderParameters { AssemblyResolver = resolver });
    if (module.Assembly.Name.Name != name)
        throw new InvalidDataException($"Unexpected assembly in {name}.dll");

    if (name == "MappingTheRealm")
        CheckNavigation(module);
    if (name == "BossMod.Autorotation")
    {
        var movement = module.GetType("BossMod.Autorotation.MiscAI.NormalMovement")
            .Methods.Single(m => m.Name == "Execute");
        var boundedReads = movement.Body.Instructions.Count(i => i.Operand is MethodReference { Name: "BoundSafeAt" });
        if (boundedReads < 2) throw new InvalidDataException("Expected safe movement map reads.");
    }

    foreach (var member in module.GetMemberReferences())
    {
        if (member.DeclaringType.GetElementType().Scope is not AssemblyNameReference scope || !tracked.Contains(scope.Name))
            continue;
        var key = $"{name} | {scope.Name} | {member.FullName}";
        try
        {
            MemberReference? target = member switch
            {
                MethodReference method => method.Resolve(),
                FieldReference field => field.Resolve(),
                TypeReference type => type.Resolve(),
                _ => member
            };
            if (target != null) resolved++;
            else if (name == "MappingTheRealm" && scope.Name == "FFXIVClientStructs" && known.Contains(member.FullName))
                worldTravel.Add(key);
            else missing[key] = "Member not found";
        }
        catch (Exception ex)
        {
            missing[key] = ex.GetType().Name + ": " + ex.Message;
        }
    }
}
Console.WriteLine(JsonSerializer.Serialize(new { resolved, missing, worldTravel }, new JsonSerializerOptions { WriteIndented = true }));
if (worldTravel.Count > 0)
    Console.Error.WriteLine($"Warning: CN world selection has {worldTravel.Count} unresolved API members.");
return resolved > 0 && missing.Count == 0 ? 0 : 1;

static void CheckNavigation(ModuleDefinition module)
{
    // Ocelot in BOCCHI 5.1.0.2, plus readiness, simulation and avoidance in the custom overlay.
    string[] required = ["GetMeshStatus", "IsPathing", "IsPathingForCaller", "IsMoving", "IsPathfinding",
        "GetNearestPointOnMesh", "GetFloor", "CalculatePath", "PathTo", "PathToAllowPartial", "PathToArea",
        "PathToInteractable", "GetMovementPolicy", "Stop", "StopAsync", "IsReady", "SimulateRoute",
        "AddAvoidanceArea", "RemoveAvoidanceArea"];
    var providers = module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody)
        .SelectMany(m => m.Body.Instructions)
        .Where(i => i.OpCode == OpCodes.Ldstr && i.Next?.Operand is MethodReference { Name: "GetIpcProvider" })
        .Select(i => (string)i.Operand).ToHashSet(StringComparer.Ordinal);
    foreach (var key in required)
        if (!providers.Contains("MappingTheRealm." + key))
            throw new InvalidDataException($"Missing navigation IPC provider {key}");
    Console.WriteLine($"Navigation IPC registrations: {required.Length}");
}
