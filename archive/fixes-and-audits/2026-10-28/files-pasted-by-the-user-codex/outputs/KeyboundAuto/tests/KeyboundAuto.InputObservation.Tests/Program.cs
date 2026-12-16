using System.Text.Json;
using KeyboundAuto.Core.Reading;
using KeyboundAuto.Detection;

var tests = new (string Name, Action Test)[]
{
    ("Pre-observation positional UiSnapshot constructor remains compatible", () =>
    {
        var s = new UiSnapshot("KTGInput", 1, 2, true, Time(), [], [], false);
        Assert(s.TextInputs is null && s.SourceEvent == "" && s.Error == "");
    }),
    ("Existing source-event positional argument remains in its original position", () =>
    {
        var s = new UiSnapshot("KTGInput", 1, 2, true, Time(), [], [], false, "", null, "PostUpdate");
        Assert(s.SourceEvent == "PostUpdate" && s.TextInputs is null);
        var withInput = s with { TextInputs = [Observation()] };
        Assert(withInput.SourceEvent == "PostUpdate" && withInput.TextInputs.Count == 1);
    }),
    ("JSON roundtrip preserves raw and evaluated bytes separately", () =>
    {
        var observed = Observation() with
        {
            RawText = "fu huo", RawHex = "024802430366752068756F0248020103", RawPlainText = false,
            EvaluatedText = "复活", EvaluatedRawHex = "E5A48DE6B4BB", EvaluatedPlainText = true,
        };
        var s = Snapshot(observed);
        var copy = JsonSerializer.Deserialize<UiSnapshot>(JsonSerializer.Serialize(s))!;
        Assert(copy.TextInputs is { Count: 1 } && copy.TextInputs[0] == observed);
    }),
    ("Schema carries candidates and no canonical/focus/IME/trust conclusions", () =>
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(Observation()));
        var properties = document.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
        Assert(properties.Contains("IsActiveCandidate"));
        Assert(!properties.Any(p => new[] { "Canonical", "Focused", "Focus", "IME", "Composition", "Trusted", "Accepted" }
            .Any(term => p.Contains(term, StringComparison.OrdinalIgnoreCase))));
    }),
    ("Failed ownership observation has absent buffers and absent scalar candidates", () =>
    {
        var denied = new TextInputObservation("root/7", "TextInput", false, false,
            null, null, false, null, null, false, null, null, null, null,
            "OwnerNode mismatch; buffers were not read.");
        var copy = JsonSerializer.Deserialize<TextInputObservation>(JsonSerializer.Serialize(denied))!;
        Assert(copy == denied && copy.RawText is null && copy.EvaluatedRawHex is null
            && copy.IsActiveCandidate is null && copy.CursorPos is null);
    }),
    ("Empty input observation is valid diagnostic data while empty target remains rejected", () =>
    {
        Assert(ProbeText.TryPlainUtf8([], out var empty) && empty == "");
        var observed = Observation() with
        {
            RawText = empty, RawHex = "", RawPlainText = true,
            EvaluatedText = empty, EvaluatedRawHex = "", EvaluatedPlainText = true,
        };
        var copy = JsonSerializer.Deserialize<TextInputObservation>(JsonSerializer.Serialize(observed))!;
        Assert(copy.RawText == "" && copy.RawPlainText && copy.EvaluatedText == "" && copy.EvaluatedPlainText);
        Assert(!TargetText.TryValidate(empty, out _, out _));
    }),
    ("Raw buffer changes update ContentKey when displayed text is unchanged", () =>
    {
        var before = Snapshot(Observation());
        var after = Snapshot(Observation() with { RawText = "a", RawHex = "61" });
        Assert(before.ContentKey != after.ContentKey);
    }),
    ("Evaluated buffer changes independently update ContentKey", () =>
    {
        var before = Snapshot(Observation());
        var after = Snapshot(Observation() with { EvaluatedText = "b", EvaluatedRawHex = "62" });
        Assert(before.ContentKey != after.ContentKey);
    }),
    ("Ownership and read failures cannot keep a previous healthy ContentKey", () =>
    {
        var original = Observation();
        var changed = original with { OwnerAddonMatch = false, ReadingStatus = "OwnerAddon mismatch; buffers were not read." };
        Assert(Snapshot(original).ContentKey != Snapshot(changed).ContentKey);
    }),
    ("Cursor and selection numbers roundtrip unchanged without assuming units", () =>
    {
        var original = Observation() with { RawText = "😀中", RawHex = "F09F9880E4B8AD", CursorPos = 7, SelectionStart = 4, SelectionEnd = 7 };
        var copy = JsonSerializer.Deserialize<TextInputObservation>(JsonSerializer.Serialize(original))!;
        Assert(copy.CursorPos == 7 && copy.SelectionStart == 4 && copy.SelectionEnd == 7);
        Assert(Snapshot(original).ContentKey != Snapshot(original with { CursorPos = 4 }).ContentKey);
    }),
    ("Activity candidate changes update ContentKey without becoming a focus property", () =>
    {
        Assert(Snapshot(Observation()).ContentKey != Snapshot(Observation() with { IsActiveCandidate = true }).ContentKey);
    }),
    ("Existing text-input constructors default callback metadata to absent", () =>
    {
        var observed = Observation();
        Assert(observed.CallbackEventKind is null && observed.HasCallback is null);
        var denied = observed with { OwnerNodeMatch = false, OwnerAddonMatch = false };
        Assert(denied.CallbackEventKind is null && denied.HasCallback is null);
    }),
    ("Legacy JSON without callback metadata remains readable", () =>
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(Observation()))!.AsObject();
        node.Remove("CallbackEventKind"); node.Remove("HasCallback");
        var copy = JsonSerializer.Deserialize<TextInputObservation>(node.ToJsonString())!;
        Assert(copy.CallbackEventKind is null && copy.HasCallback is null && copy == Observation());
    }),
    ("Raw callback metadata roundtrips without assigning Enter or success semantics", () =>
    {
        foreach (var kind in new[] { int.MinValue, -1, 0, 42, int.MaxValue })
        {
            var original = Observation() with { CallbackEventKind = kind, HasCallback = true };
            var copy = JsonSerializer.Deserialize<TextInputObservation>(JsonSerializer.Serialize(original))!;
            Assert(copy == original && copy.CallbackEventKind == kind && copy.HasCallback == true);
        }
    }),
    ("Callback presence distinguishes false from unknown without retaining an address", () =>
    {
        var observed = Observation() with { CallbackEventKind = 42, HasCallback = false };
        var copy = JsonSerializer.Deserialize<TextInputObservation>(JsonSerializer.Serialize(observed))!;
        Assert(copy.HasCallback == false);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(observed));
        Assert(!document.RootElement.EnumerateObject().Any(p => p.Name.Contains("Address", StringComparison.OrdinalIgnoreCase)
            || p.Name.Contains("Pointer", StringComparison.OrdinalIgnoreCase)));
    }),
    ("Callback event kind and presence independently affect ContentKey", () =>
    {
        var original = Observation();
        var kind = original with { CallbackEventKind = 42 };
        var absent = kind with { HasCallback = false };
        var present = kind with { HasCallback = true };
        Assert(new[] { Snapshot(original).ContentKey, Snapshot(kind).ContentKey,
            Snapshot(absent).ContentKey, Snapshot(present).ContentKey }.Distinct().Count() == 4);
    }),
};
var failed = 0;
foreach (var (name, test) in tests)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception error) { failed++; Console.WriteLine($"FAIL {name}: {error.Message}"); }
}
Console.WriteLine($"Input observation schema tests: {tests.Length - failed}/{tests.Length} passed. Pure managed DTO/serialization tests; no component memory, focus, IME or game-input acceptance verified.");
return failed == 0 ? 0 : 1;

static DateTimeOffset Time() => new(2026, 10, 28, 0, 0, 0, TimeSpan.Zero);
static TextInputObservation Observation() => new("root/7", "TextInput", true, true,
    "复活", "E5A48DE6B4BB", true, "复活", "E5A48DE6B4BB", true,
    false, 0, 0, 0, "Cursor/selection units unknown; activity is only a candidate.");
static UiSnapshot Snapshot(TextInputObservation observation) => new("KTGInput", 1, 2, true,
    Time(), [], [], false, TextInputs: [observation]);
static void Assert(bool condition) { if (!condition) throw new InvalidOperationException("Assertion failed."); }
