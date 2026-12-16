using System.Text;
using System.Text.Json;
using KeyboundAuto.Core.Reading;
using KeyboundAuto.Detection;
using KeyboundAuto.Diagnostics;
using KeyboundAuto.Reading;

// Every Addon name, field index, phase and fingerprint here is SYNTHETIC TEST DATA.
// Linked production parser sources are tested without Dalamud or a game process.
var tests = new (string Name, Action Test)[]
{
    ("synthetic complete profile validates", () => { var f = new Fixture(); Check(f.Profile.Validate(f.Runtime, out _)); }),
    ("missing profile cannot trust a target", () => { var f = new Fixture(); f.Reader.Profile = null; Untrusted(f); }),
    ("unverified semantics rejected", () => { var f = new Fixture(); f.Profile.SemanticsVerified = false; Untrusted(f); }),
    ("missing evidence rejected", () => { var f = new Fixture(); f.Profile.Evidence = ""; Untrusted(f); }),
    ("JSON null evidence rejected without exception", () => { var p = JsonSerializer.Deserialize<ReaderProfile>("{\"SemanticsVerified\":true,\"Evidence\":null}")!; Check(!p.Validate(Fixture.Fingerprint, out _)); }),
    ("JSON null phase map rejected without exception", () => { var f = new Fixture(); var json = JsonSerializer.Serialize(f.Profile).Replace("\"PhaseMap\":{\"0\":\"Inactive\",\"1\":\"Active\",\"2\":\"TargetComplete\",\"3\":\"Completed\",\"4\":\"Failed\"}", "\"PhaseMap\":null", StringComparison.Ordinal); var p = JsonSerializer.Deserialize<ReaderProfile>(json)!; Check(p.PhaseMap == null); Check(!p.Validate(f.Runtime, out _)); }),
    ("null unused node path permits a valid value source", () => { var f = new Fixture(); f.UseValueSource(); f.Profile.TargetNodePath = null!; Check(f.Profile.Validate(f.Runtime, out _)); Check(f.Reader.Read().IsTrusted); }),
    ("null node path without a value source rejected", () => { var f = new Fixture(); f.Profile.TargetNodePath = null!; Untrusted(f); }),
    ("null addon name rejected", () => { var f = new Fixture(); f.Profile.AddonName = null!; Untrusted(f); }),
    ("control in addon name rejected", () => { var f = new Fixture(); f.Profile.AddonName = "fake\0addon"; Untrusted(f); }),
    ("two target sources rejected", () => { var f = new Fixture(); f.Profile.TargetValueIndex = 5; Untrusted(f); }),
    ("no target source rejected", () => { var f = new Fixture(); f.Profile.TargetNodePath = ""; Untrusted(f); }),
    ("target value index bounded", () => { var f = new Fixture(); f.Profile.TargetNodePath = ""; f.Profile.TargetValueIndex = 128; Untrusted(f); }),
    ("unknown negative target source rejected", () => { var f = new Fixture(); f.Profile.TargetValueIndex = -2; Untrusted(f); }),
    ("distinct target identity fields required", () => { var f = new Fixture(); f.Profile.SequenceIndex = f.Profile.EnteredCountIndex; Untrusted(f); }),
    ("text and numeric fields cannot alias", () => { var f = new Fixture(); f.Profile.TargetNodePath = ""; f.Profile.TargetValueIndex = f.Profile.SessionIndex; Untrusted(f); }),
    ("unknown character count unit rejected", () => { var f = new Fixture(); f.Profile.ProgressIsUnicodeScalarCount = false; Untrusted(f); }),
    ("numeric phase names rejected", () => { var f = new Fixture(); f.Profile.PhaseMap[2] = "3"; Untrusted(f); }),
    ("undefined phase names rejected", () => { var f = new Fixture(); f.Profile.PhaseMap[2] = "Typo"; Untrusted(f); }),
    ("missing active phase mapping rejected", () => { var f = new Fixture(); f.Profile.PhaseMap.Remove(1); Untrusted(f); }),
    ("runtime mismatch rejected", () => { var f = new Fixture(); f.Profile.Runtime = f.Runtime with { DalamudMvid = "other-build" }; Untrusted(f); }),
    ("game version mismatch rejected", () => { var f = new Fixture(); f.Profile.Runtime = f.Runtime with { GameVersion = "other-patch" }; Untrusted(f); }),
    ("region mismatch rejected", () => { var f = new Fixture(); f.Profile.Runtime = f.Runtime with { Region = "other-region" }; Untrusted(f); }),
    ("client language mismatch rejected", () => { var f = new Fixture(); f.Profile.Runtime = f.Runtime with { ClientLanguage = "other-language" }; Untrusted(f); }),
    ("client structs build mismatch rejected", () => { var f = new Fixture(); f.Profile.Runtime = f.Runtime with { ClientStructsMvid = "other-structs" }; Untrusted(f); }),
    ("unknown actual game version cannot validate", () => { var r = Fixture.Fingerprint with { GameVersion = "unknown" }; var f = new Fixture(r); Check(!f.Profile.Validate(r, out _)); }),
    ("synthetic plain text read and Rune progress", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Texts = [Fixture.Text("A😀中!")] }; f.Number(0, 2); var s = f.Reader.Read(); Check(s.IsTrusted); Equal(4, s.CharacterCount); Equal("中!", s.Remaining); Equal(2, s.EnteredCharacters); Equal(MiniGamePhase.Active, s.Phase); }),
    ("same text new sequence has new identity", () => { var f = new Fixture(); var before = f.Reader.Read(); f.Number(2, 12); var after = f.Reader.Read(); Check(after.IsTrusted); Equal(before.Text, after.Text); Check(before.Identity != after.Identity); }),
    ("new addon generation has new identity", () => { var f = new Fixture(); var before = f.Reader.Read(); f.Snapshot = f.Snapshot with { Generation = 8 }; Check(before.Identity != f.Reader.Read().Identity); }),
    ("same sequence text and generation retain identity", () => { var f = new Fixture(); var before = f.Reader.Read(); f.Snapshot = f.Snapshot with { ObservedAt = f.Now.AddMilliseconds(-1) }; Equal(before.Identity, f.Reader.Read().Identity); }),
    ("no addon capture rejected", () => { var f = new Fixture(); f.Source.Current = null; Untrusted(f); }),
    ("wrong addon capture rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Addon = "DifferentSyntheticAddon" }; Untrusted(f); }),
    ("negative addon generation rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Generation = -1 }; Untrusted(f); }),
    ("expired capture rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { ObservedAt = f.Now.AddMilliseconds(-501) }; Untrusted(f); }),
    ("future capture rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { ObservedAt = f.Now.AddTicks(1) }; Untrusted(f); }),
    ("hidden addon rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Visible = false }; Untrusted(f); }),
    ("truncated capture rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Truncated = true }; Untrusted(f); }),
    ("bounded read error rejects whole capture", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Error = "synthetic read failed" }; Untrusted(f); }),
    ("null snapshot collections rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Texts = null! }; Untrusted(f); }),
    ("missing numeric field rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Values = f.Snapshot.Values.Where(v => v.Index != 2).ToArray() }; Untrusted(f); }),
    ("numeric payload with wrong type rejected", () => { var f = new Fixture(); f.ReplaceValue(0, new(0, "String", null, 0)); Untrusted(f); }),
    ("missing numeric union value rejected", () => { var f = new Fixture(); f.ReplaceValue(0, new(0, "UInt64", null, null)); Untrusted(f); }),
    ("duplicate numeric field rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Values = [..f.Snapshot.Values, new(0, "Int", null, 0)] }; Untrusted(f); }),
    ("negative progress rejected", () => { var f = new Fixture(); f.Number(0, -1); Untrusted(f); }),
    ("progress beyond target length rejected", () => { var f = new Fixture(); f.Number(0, 6); Untrusted(f); }),
    ("oversized progress rejected", () => { var f = new Fixture(); f.Number(0, 4097); Untrusted(f); }),
    ("negative session rejected", () => { var f = new Fixture(); f.Number(1, -1); Untrusted(f); }),
    ("negative sequence rejected", () => { var f = new Fixture(); f.Number(2, -1); Untrusted(f); }),
    ("unknown phase rejected", () => { var f = new Fixture(); f.Number(3, 99); Untrusted(f); }),
    ("multiple active targets are ambiguous", () => { var f = new Fixture(); f.Number(4, 2); Untrusted(f); }),
    ("zero active targets cannot type", () => { var f = new Fixture(); f.Number(4, 0); Untrusted(f); }),
    ("unbounded active count rejected", () => { var f = new Fixture(); f.Number(4, 33); Untrusted(f); }),
    ("hidden target text rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Texts = [Fixture.Text("abc") with { Visible = false }] }; Untrusted(f); }),
    ("duplicate visible target paths rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Texts = [Fixture.Text("abc"), Fixture.Text("abc")] }; Untrusted(f); }),
    ("SeString display text is not automatically input text", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Texts = [Fixture.Text("abc") with { PlainText = false, RawHex = "02130361626303" }] }; Untrusted(f); }),
    ("raw control in plain target rejected", () => { var f = new Fixture(); f.Snapshot = f.Snapshot with { Texts = [Fixture.Text("a\u0002b")] }; Untrusted(f); }),
    ("value text source supported", () => { var f = new Fixture(); f.UseValueSource(); Check(f.Reader.Read().IsTrusted); Equal("abc", f.Reader.Read().Text); }),
    ("value source requires a string type", () => { var f = new Fixture(); f.UseValueSource(); f.ReplaceValue(5, new(5, "Pointer", "abc", null)); Untrusted(f); }),
    ("duplicate value text source rejected", () => { var f = new Fixture(); f.UseValueSource(); f.Snapshot = f.Snapshot with { Values = [..f.Snapshot.Values, new(5, "String", "abc", null)] }; Untrusted(f); }),
    ("value string with unverified payload rejected", () => { var f = new Fixture(); f.UseValueSource(); f.ReplaceValue(5, new(5, "ManagedString", "abc", null, PlainText: false)); Untrusted(f); }),
    ("verified terminal phase can omit target text", () => { var f = new Fixture(); f.Number(3, 3); f.Number(4, 0); f.Snapshot = f.Snapshot with { Texts = [] }; var s = f.Reader.Read(); Check(s.IsTrusted); Check(s.IsComplete); Equal(MiniGamePhase.Completed, s.Phase); Equal("", s.Text); }),
    ("terminal phase still requires identity fields", () => { var f = new Fixture(); f.Number(3, 3); f.Snapshot = f.Snapshot with { Values = f.Snapshot.Values.Where(v => v.Index != 1).ToArray() }; Untrusted(f); }),
    ("inactive phase preserved", () => { var f = new Fixture(); f.Number(3, 0); f.Number(4, 0); Equal(MiniGamePhase.Inactive, f.Reader.Read().Phase); }),
    ("game failure phase preserved", () => { var f = new Fixture(); f.Number(3, 4); var s = f.Reader.Read(); Check(s.IsTrusted); Equal(MiniGamePhase.Failed, s.Phase); }),
    ("target complete requires full observed progress", () => { var f = new Fixture(); f.Number(3, 2); Untrusted(f); f.Number(0, 3); var s = f.Reader.Read(); Check(s.IsTrusted); Check(s.IsComplete); Equal(MiniGamePhase.TargetComplete, s.Phase); }),
};
var failed = 0;
foreach (var (name, test) in tests)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { failed++; Console.Error.WriteLine($"FAIL {name}: {e.Message}"); }
}
Console.WriteLine($"Offline reader/profile tests: {tests.Length - failed}/{tests.Length} passed. All Addon names, indices and fingerprints in this harness are synthetic.");
return failed == 0 ? 0 : 1;

static void Check(bool value) { if (!value) throw new InvalidOperationException("Assertion was false."); }
static void Equal<T>(T expected, T actual) where T : notnull
{ if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected {expected}; actual {actual}."); }
static void Untrusted(Fixture fixture) { Check(!fixture.Reader.Read().IsTrusted); }

sealed class FakeSource : IUiSnapshotSource
{
    public UiSnapshot? Current { get; set; }
    public UiSnapshot? Find(string name) => Current;
}

sealed class Fixture
{
    public static RuntimeFingerprint Fingerprint => new("synthetic-game-1", "SYNTHETIC", "SyntheticLanguage", "test-api", "test-dalamud-mvid", "test-structs", "test-structs-mvid");
    public RuntimeFingerprint Runtime { get; }
    public DateTimeOffset Now { get; } = DateTimeOffset.UnixEpoch.AddSeconds(10);
    public FakeSource Source { get; } = new();
    public ReaderProfile Profile { get; }
    public TargetReader Reader { get; }
    public UiSnapshot Snapshot { get => Source.Current!; set => Source.Current = value; }

    public Fixture(RuntimeFingerprint? runtime = null)
    {
        Runtime = runtime ?? Fingerprint;
        Profile = new()
        {
            AddonName = "SyntheticTestAddon", Runtime = Runtime, Evidence = "Synthetic fixture evidence only; never use as a game mapping.",
            SemanticsVerified = true, TargetNodePath = "root/42", EnteredCountIndex = 0, SessionIndex = 1,
            SequenceIndex = 2, PhaseIndex = 3, ActiveTargetCountIndex = 4, ProgressIsUnicodeScalarCount = true,
            PhaseMap = new() { [0] = "Inactive", [1] = "Active", [2] = "TargetComplete", [3] = "Completed", [4] = "Failed" },
        };
        Snapshot = new("SyntheticTestAddon", 1, 7, true, Now, [Text("abc")],
            [new(0, "Int", null, 0), new(1, "Int64", null, 100), new(2, "UInt", null, 11),
                new(3, "Int", null, 1), new(4, "Int", null, 1)], false);
        Reader = new(Source, Runtime, () => Now) { Profile = Profile };
    }

    public static TextObservation Text(string text) => new("root/42", 42, true, text, Convert.ToHexString(Encoding.UTF8.GetBytes(text)), true);
    public void Number(int index, long number) => ReplaceValue(index, new(index, "Int64", null, number));
    public void ReplaceValue(int index, ValueObservation replacement) => Snapshot = Snapshot with { Values = Snapshot.Values.Select(v => v.Index == index ? replacement : v).ToArray() };
    public void UseValueSource()
    {
        Profile.TargetNodePath = "";
        Profile.TargetValueIndex = 5;
        Snapshot = Snapshot with { Values = [..Snapshot.Values, new(5, "String", "abc", null)] };
    }
}
