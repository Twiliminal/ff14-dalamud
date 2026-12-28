using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using System.Numerics;

if (System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64)
    throw new PlatformNotSupportedException("Use x64 dotnet for the plugin tests.");
if (args.Length != 3)
    throw new ArgumentException("candidate-BossMod.dll source-dependencies Dalamud-dependencies");
var candidate = Path.GetFullPath(args[0]);
var directories = new[]
{
    Path.GetDirectoryName(candidate)!,
    Path.GetFullPath(args[1]),
    Path.GetFullPath(args[2])
};
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    foreach (var dir in directories)
    {
        var path = Path.Combine(dir, name.Name + ".dll");
        if (File.Exists(path))
            return AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
    }

    return null;
};
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate);
var camera = assembly.GetType("BossMod.Camera", true)!;
var instance = RuntimeHelpers.GetUninitializedObject(camera);
var names = new[]
{
    "_lines",
    "_cones",
    "_arcs",
    "_circles",
    "_triangles"
};
var lists = names.Select(name =>
{
    var field = camera.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!;
    var list = (IList)Activator.CreateInstance(field.FieldType)!;
    field.SetValue(instance, list);
    return list;
}).ToArray();
var gate = camera.GetMethod("HasQueuedGeometry", BindingFlags.Instance | BindingFlags.NonPublic)!;
var update = camera.GetMethod("Update", BindingFlags.Instance | BindingFlags.Public)!;
int assertions = 0;
var cases = new List<string>();
void Check(bool ok)
{
    assertions++;
    if (!ok)
        throw new Exception("Assertion " + assertions + " failed");
}

bool HasGeometry() => (bool)gate.Invoke(instance, null)!;
void Add(int index)
{
    lists[index].Add(Activator.CreateInstance(lists[index].GetType().GetGenericArguments()[0]));
}

void Clear()
{
    foreach (var list in lists)
        list.Clear();
}

// These public fields are updated by original Update before the new gate.
var fields = new[]
{
    "Origin",
    "View",
    "Proj",
    "ViewProj",
    "NearPlane",
    "ViewportSize"
}.Select(n => camera.GetField(n)!).ToArray();
camera.GetField("Origin")!.SetValue(instance, new Vector3(11, 22, 33));
camera.GetField("View")!.SetValue(instance, Matrix4x4.CreateScale(3));
camera.GetField("ViewportSize")!.SetValue(instance, new Vector2(1920, 1080));
var values = fields.Select(f => f.GetValue(instance)).ToArray();
Check(!HasGeometry());
cases.Add("all five geometry queues empty: gate false");
for (int index = 0; index < names.Length; index++)
{
    Clear();
    Add(index);
    Check(HasGeometry());
    Check(lists[index].Count == 1);
    cases.Add(names[index] + " nonempty by itself: gate true and queue untouched");
}

Clear();
foreach (var i in Enumerable.Range(0, names.Length))
    Add(i);
Check(HasGeometry());
Check(lists.All(l => l.Count == 1));
cases.Add("all five queues nonempty: gate true and all geometry retained");
Clear();
Check(!HasGeometry());
cases.Add("queues cleared: gate false again");
for (int iteration = 0; iteration < 100; iteration++)
{
    Clear();
    Check(!HasGeometry());
    Add(iteration % names.Length);
    Check(HasGeometry());
    Clear();
    Check(!HasGeometry());
}

cases.Add("100 empty-to-geometry-to-empty queue cycles preserve the predicate and queue contents");
for (int i = 0; i < fields.Length; i++)
    Check(Equals(fields[i].GetValue(instance), values[i]));
Check(camera.GetField("picto", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(instance) == null);
cases.Add("matrix/viewport fields remain unchanged; native Pictomancy context was never constructed");
RuntimeHelpers.PrepareMethod(gate.MethodHandle);
RuntimeHelpers.PrepareMethod(update.MethodHandle);
cases.Add("actual complete candidate Camera.Update and helper JIT successfully on x64 without executing native code");
Console.WriteLine(JsonSerializer.Serialize(new
{
    result = "PASS",
    candidate_sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(candidate))).ToLowerInvariant(),
    runtime_architecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
    assertions,
    groups = cases.Count,
    cases,
    actual_candidate_type_and_helper_executed = true,
    camera_constructor_invoked = false,
    full_update_invoked = false,
    full_update_jit_passed = true,
    game_process_or_native_context_used = false,
    user_configuration_modified = false
}, new JsonSerializerOptions { WriteIndented = true }));
