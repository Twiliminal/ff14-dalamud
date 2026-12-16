using System.ComponentModel;
using System.Text.Json;
using RotationSolver.Data;
using RotationSolver.UI;
using ECommons.DalamudServices;

var mode = args.FirstOrDefault() ?? "baseline-cn";
if (mode is not ("baseline-cn" or "patched-cn")) throw new ArgumentException("Use baseline-cn or patched-cn.");
var language = args.Length > 1 ? int.Parse(args[1]) : 4;
Svc.ClientState.ClientLanguage = (FakeHost.ClientLanguage)language;
var expected = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "expected-native-zh.json")))!;
var values = Enum.GetValues<UiString>();
var rows = new List<object>();
Assert(values.Length == 222 && expected.Count == 222, "Expected exact 222-member version.");
CheckStage("before_open", false);
RotationConfigWindow.Open();
CheckStage("after_open", language == 4);
RotationConfigWindow.Close();
CheckStage("after_close", false);
Console.WriteLine(JsonSerializer.Serialize(new { status = "PASS", mode, language, languageName = Svc.ClientState.ClientLanguage.ToString(), stages = rows }, new JsonSerializerOptions { WriteIndented = true }));
return;

void CheckStage(string stage, bool originalCN)
{
    var cn = mode == "patched-cn" ? language == 4 : originalCN;
    Assert(RotationConfigWindow.CNLanguageClient == cn, $"{stage}: CN getter mismatch.");
    foreach (var value in values)
    {
        var english = typeof(UiString).GetField(value.ToString())!.GetCustomAttribute<DescriptionAttribute>()!.Description;
        // Original baseline caches English before the window opens; even after opening,
        // the non-generic cache is polluted. Patched detection is ready before first read.
        var want = mode == "patched-cn" && language == 4 ? expected[value.ToString()] : english;
        Assert(value.GetDescription() == want, $"{stage}: typed generic localization mismatch for {value}.");
        Assert(EnumExtensions.GetDescription((Enum)value) == want, $"{stage}: boxed localization mismatch for {value}.");
    }
    Assert(((UiString)9999).GetDescription() == "9999", $"{stage}: unknown enum fallback mismatch.");
    rows.Add(new { stage, cn, genericChecked = values.Length, nonGenericChecked = values.Length, undefinedFallback = "PASS" });
}
void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
