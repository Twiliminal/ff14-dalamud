using System.Numerics;
using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Security.Cryptography;

var core = Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (ctx, name) =>
{
    foreach (var dir in new[]
    {
        Path.GetDirectoryName(core)!,
        Path.GetFullPath(args[1])
    })
    {
        var f = Path.Combine(dir, name.Name + ".dll");
        if (File.Exists(f))
            return ctx.LoadFromAssemblyPath(f);
    }

    return null;
};
var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(core);
var service = asm.GetType("BossMod.Service")!;
var windowSystem = service.GetField("WindowSystem")!;
var proxy = DispatchProxy.Create(windowSystem.FieldType, typeof(WindowSystemProxy));
WindowSystemProxy.WindowsList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(windowSystem.FieldType.GetProperty("Windows")!.PropertyType.GenericTypeArguments[0]))!;
windowSystem.SetValue(null, proxy);
object Build(string type) => Activator.CreateInstance(asm.GetType(type)!, new object?[] { null, null, null })!;
Dictionary<string, object?> Snapshot(object obj)
{
    var t = obj.GetType();
    var d = new Dictionary<string, object?>();
    foreach (var n in new[]
    {
        "WindowName",
        "Collapsed",
        "CollapsedCondition",
        "RespectCloseHotkey",
        "ShowCloseButton",
        "Flags",
        "IsOpen",
        "Size",
        "SizeCondition",
        "ForceMainWindow",
        "DisableWindowSounds"
    })
    {
        var v = t.GetProperty(n)!.GetValue(obj);
        d[n] = v is null or string or bool ? v : v.ToString();
    }

    return d;
}

var control = Build("BossMod.BossModuleHintsWindow");
var main = Build("BossMod.BossModuleMainWindow");
if (Snapshot(main)["Collapsed"] is not false || !Equals(Snapshot(main)["CollapsedCondition"], "Appearing"))
    throw new Exception("Window startup state changed");
if (WindowSystemProxy.WindowsList.Count != 2 || WindowSystemProxy.DrawCalls != 0 || Snapshot(control)["Collapsed"] != null)
    throw new Exception("Unexpected hints window state or window registration");
// Compile the patched drawing method, without calling native ImGui outside the game.
System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(main.GetType().GetMethod("Draw")!.MethodHandle);
var fit = main.GetType().GetMethod("TryRestoreRadar", BindingFlags.Static | BindingFlags.NonPublic)!;
var cases = new (Vector2 Input, float Scale, Vector2 Expected)[] {
    (new(439, 32), 1, new(520, 660)),
    (new(439, 32), 1.25f, new(650, 825)),
    (new(720, 32), 1, new(720, 660)),
    (new(32, 790), 1, new(520, 790)),
    (new(439, 410), 1, new(439, 410)),
    (new(96, 96), 1, new(96, 96)),
    (new(800, 825), 1.25f, new(800, 825)),
};
foreach (var (input, scale, expected) in cases)
{
    object[] call = [input, scale];
    if ((bool)fit.Invoke(null, call)! != (input != expected) || (Vector2)call[0] != expected ||
        (bool)fit.Invoke(null, call)! || (Vector2)call[0] != expected)
        throw new Exception($"Unexpected main radar recovery at {input}, scale {scale}");
}
var result = new
{
    core_sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(core))).ToLowerInvariant(),
    window_base_assembly = main.GetType().BaseType!.BaseType!.Assembly.FullName,
    main = Snapshot(main),
    hints = Snapshot(control),
    registered_windows = WindowSystemProxy.WindowsList.Count,
    draw_calls = WindowSystemProxy.DrawCalls,
    radar_size_checks = cases.Length,
    native_imgui_draw_executed = false
};
((IDisposable)main).Dispose();
((IDisposable)control).Dispose();
if (WindowSystemProxy.WindowsList.Count != 0)
    throw new Exception("window registration did not dispose");
Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
public class WindowSystemProxy : DispatchProxy
{
    public static IList WindowsList = null!;
    public static int DrawCalls;
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        switch (method?.Name)
        {
            case "get_Windows":
                return WindowsList;
            case "AddWindow":
                WindowsList.Add(args![0]);
                return null;
            case "RemoveWindow":
                WindowsList.Remove(args![0]);
                return null;
            case "RemoveAllWindows":
                WindowsList.Clear();
                return null;
            case "Draw":
                DrawCalls++;
                throw new Exception("Draw must not be called in this test");
        }

        return method?.ReturnType is { IsValueType: true } rt && rt != typeof(void) ? Activator.CreateInstance(rt) : null;
    }
}
