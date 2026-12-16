using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RotationSolver.Data;

var mode = args.FirstOrDefault() ?? "baseline";
if (mode is not ("baseline" or "patched")) throw new ArgumentException("Use baseline or patched.");
RotationSolver.UI.RotationConfigWindow.CNLanguageClient = true;
var expected = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "expected-native-zh.json")))!;
var values = Enum.GetValues<UiString>();
Assert(values.Length == 222 && expected.Count == 222, "Expected exact 222-member version.");
var generic = typeof(EnumExtensions).GetMethods().Single(m => m.Name == "GetDescription" && m.IsGenericMethodDefinition).MakeGenericMethod(typeof(UiString));
var counters = new Dictionary<string, int>();
foreach (var value in values)
{
    var name = value.ToString();
    var english = typeof(UiString).GetField(name)!.GetCustomAttribute<DescriptionAttribute>()!.Description;
    var actualGeneric = (string)generic.Invoke(null, [value])!;
    var native = expected[name];
    Assert(actualGeneric == (mode == "baseline" ? english : native), $"{name}: generic result mismatch.");
    Count(mode == "baseline" ? "original_generic_english" : "patched_generic_native_zh");
    Assert(EnumExtensions.GetDescription((Enum)value) == native, $"{name}: non-generic result mismatch.");
    Count("non_generic_native_zh");
    Assert(Tokens(english).SequenceEqual(Tokens(native)), $"{name}: formatting token mismatch.");
    var numbers = Enumerable.Repeat<object>(1234.5m, 16).ToArray();
    _ = string.Format(CultureInfo.InvariantCulture, native, numbers);
    Count("format_tokens_preserved");
    Assert((string)generic.Invoke(null, [value])! == actualGeneric, $"{name}: repeated generic result changed.");
    Count("repeat_cache_stable");
}
// Concrete typed calls exercise ordinary overload resolution, as used by the plugin UI.
Assert(UiString.ConfigWindow_ConditionSetDesc.GetDescription() == (mode == "baseline" ? "The condition value you chose. Click to modify." : "您选择的条件值。点击修改。"), "Concrete typed invocation mismatch.");
Assert(UiString.ConfigWindow_Duty_PvP.GetDescription() == "PvP", "Native PvP label should remain PvP.");
var fallbacks = new Dictionary<Fallback, string>
{
    [Fallback.Described] = "Fallback description {0:N2}",
    [Fallback.Plain] = "Plain",
    [(Fallback)999] = "999",
};
foreach (var pair in fallbacks)
{
    Assert(pair.Key.GetDescription() == pair.Value, "Typed enum fallback mismatch.");
    Assert(EnumExtensions.GetDescription((Enum)pair.Key) == pair.Value, "Boxed enum fallback mismatch.");
    Assert(pair.Key.GetDescription() == pair.Value, "Repeated fallback mismatch.");
    Count("unknown_or_unmapped_enum_fallback");
}
Assert(((UiString)9999).GetDescription() == "9999", "Undefined UiString value fallback mismatch.");
Console.WriteLine(JsonSerializer.Serialize(new { status = "PASS", mode, counters }, new JsonSerializerOptions { WriteIndented = true }));
return;

void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
void Count(string key) { counters[key] = counters.GetValueOrDefault(key) + 1; }
string[] Tokens(string text) => Regex.Matches(text, @"(?<!\{)\{\d+(?:,[^}:]+)?(?::[^}]+)?\}(?!\})").Select(m => m.Value).Order().ToArray();

enum Fallback
{
    [Description("Fallback description {0:N2}")] Described,
    Plain,
}
