using System.Reflection;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KeyboundAuto.Input;

var tests = new (string Name, Action Test)[]
{
    ("Large explicit structure uses declared FieldOffset metadata without marshaling", () =>
    { Assert(NativeFieldLayout.OffsetOf<LargeExplicit>(nameof(LargeExplicit.Marker)) == 32); }),
    ("A missing SDK field reports its exact type and name", () =>
    {
        try { NativeFieldLayout.OffsetOf<LargeExplicit>("AbsentSdkField"); throw new Exception("Expected a layout error."); }
        catch (InvalidOperationException e) { Assert(e.Message.Contains(nameof(LargeExplicit)) && e.Message.Contains("AbsentSdkField")); }
    }),
    ("A non-explicit field fails clearly instead of guessing a sequential offset", () =>
    {
        try { NativeFieldLayout.OffsetOf<SequentialOnly>(nameof(SequentialOnly.Marker)); throw new Exception("Expected a layout error."); }
        catch (InvalidOperationException e) { Assert(e.Message.Contains("explicit layout") && e.Message.Contains(nameof(SequentialOnly.Marker))); }
    }),
    ("Actual host SDK input-context named fields resolve without constructing game objects", () =>
    {
        Check<AtkStage>(nameof(AtkStage.AtkInputManager));
        Check<AtkInputManager>(nameof(AtkInputManager.TextInput));
        Check<AtkInputManager>(nameof(AtkInputManager.IsTextInputActive));
        Check<AtkInputManager>(nameof(AtkInputManager.FocusedNode));
        Check<AtkTextInput>(nameof(AtkTextInput.TargetTextInputEventInterface));
        Check<AtkComponentTextInput>(nameof(AtkComponentTextInput.AtkTextInputEventInterface));
    }),
};
var failed = 0;
foreach (var (name, test) in tests)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { failed++; Console.Error.WriteLine($"FAIL {name}: {e}"); }
}
Console.WriteLine($"Layout tests: {tests.Length-failed}/{tests.Length} passed; host {RuntimeInformation.OSDescription}/{RuntimeInformation.ProcessArchitecture}. SDK field metadata only; no plugin construction, game calls or input.");
return failed == 0 ? 0 : 1;

static void Check<T>(string field) where T : unmanaged
{
    var offset = NativeFieldLayout.OffsetOf<T>(field);
    var declared = typeof(T).GetField(field, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
        .GetCustomAttribute<FieldOffsetAttribute>(false)!;
    Assert(offset == declared.Value && offset >= 0);
    Console.WriteLine($"FIELD {typeof(T).Name}.{field} offset=0x{offset:X}");
}
static void Assert(bool value) { if (!value) throw new InvalidOperationException("Assertion failed."); }
[StructLayout(LayoutKind.Explicit, Size = 0x80000)]
struct LargeExplicit { [FieldOffset(32)] public int Marker; }
[StructLayout(LayoutKind.Sequential)]
struct SequentialOnly { public int Marker; }
