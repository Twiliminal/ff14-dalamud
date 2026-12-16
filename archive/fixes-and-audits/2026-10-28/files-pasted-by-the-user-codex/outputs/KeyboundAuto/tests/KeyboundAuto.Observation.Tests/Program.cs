using System.Text;
using System.Text.Json;
using KeyboundAuto.Core.Reading;
using KeyboundAuto.Detection;
using KeyboundAuto.Diagnostics;
using KeyboundAuto.Reading;

var fixturePath = Path.Combine(AppContext.BaseDirectory, "real-derived-fixture.json");
var fixture = JsonSerializer.Deserialize<FixtureFile>(File.ReadAllText(fixturePath))
    ?? throw new InvalidDataException("Missing sanitized real-derived fixture.");
var tests = new List<(string Name, Action Test)>();
foreach (var replayCase in fixture.Cases)
{
    var captured = replayCase;
    tests.Add(($"real capture replay {captured.SourceFile}", () =>
    {
        var source = new FakeSource(captured.Addons);
        var reader = new KeyboundObservationReader(source, captured.Runtime, () => captured.ReplayAt);
        var observation = reader.Read();
        Equal(string.Join('|', captured.ExpectedCandidateTexts), string.Join('|', observation.Candidates.Select(c => c.Text)));
        Equal(captured.ExpectedInputDisplay, observation.InputDisplayRawText);
        Check(!observation.AutomationEligible);
        Check(observation.Status.Contains("非原子", StringComparison.Ordinal));
        Check(observation.Candidates.All(c => c.AddonGeneration == 264));
        var inputNode = captured.Addons.Single(a => a.Addon == "KTGInput").Texts.Single();
        Equal(inputNode.PlainText, observation.InputDisplayPlain); Equal(inputNode.Visible, observation.InputDisplayVisible);
    }));
}

tests.AddRange(new (string Name, Action Test)[]
{
    ("real fixture contains expected five four two candidate cases", () =>
    { Equal("5,4,2", string.Join(',', fixture.Cases.Select(c => c.ExpectedCandidateTexts.Length))); Equal(",可琳,", string.Join(',', fixture.Cases.Select(c => c.ExpectedInputDisplay))); }),
    ("fixture records full-original source hashes", () =>
    { Check(fixture.Cases.Length == 3); Check(fixture.Cases.All(c => c.SourceSha256.Length == 64 && c.SourceSha256.All(Uri.IsHexDigit))); }),
    ("fixture retains only allowed word input and numeric score display fields", () =>
    {
        foreach (var c in fixture.Cases)
        foreach (var s in c.Addons)
        {
            Check(s.Addon is "KTGEWord" or "KTGInput" or "KTGHudScore"); Equal(0, s.Values.Count);
            foreach (var t in s.Texts)
                Check(s.Addon switch
                {
                    "KTGEWord" => t.NodeId == 20 && t.Path.EndsWith("/20", StringComparison.Ordinal),
                    "KTGInput" => t.Path == "root/7/16",
                    _ => t.Text.Length > 0 && t.Text.All(ch => ch is >= '0' and <= '9'),
                });
        }
    }),
    ("observation reader has no trusted-target interface", () =>
    { Check(!typeof(ITargetReader).IsAssignableFrom(typeof(KeyboundObservationReader))); Check(typeof(KeyboundObservation).GetProperty("AutomationEligible")!.SetMethod is null); }),
    ("valid display observations need no profile and are never automation eligible", () =>
    { var f = new Synthetic(); var o = f.Read(); Equal(1, o.Candidates.Length); Check(!o.AutomationEligible); }),
    ("snapshot age exactly five hundred milliseconds is accepted for display", () =>
    { var f = new Synthetic(); f.Word = f.Word with { ObservedAt = f.Now.AddMilliseconds(-500) }; Equal(1, f.Read().Candidates.Length); }),
    ("stale word is rejected without hiding a fresh independent input display", () =>
    { var f = new Synthetic(); f.Word = f.Word with { ObservedAt = f.Now.AddMilliseconds(-501) }; f.SetInput("编辑", true); var o = f.Read(); Equal(0, o.Candidates.Length); Equal("编辑", o.InputDisplayRawText); Check(!o.AutomationEligible); }),
    ("future word capture is rejected", () =>
    { var f = new Synthetic(); f.Word = f.Word with { ObservedAt = f.Now.AddTicks(1) }; Equal(0, f.Read().Candidates.Length); }),
    ("truncated word capture cannot supply candidates", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Truncated = true }; Equal(0, f.Read().Candidates.Length); }),
    ("failed word capture cannot supply candidates", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Error = "synthetic bounded read failure" }; Equal(0, f.Read().Candidates.Length); }),
    ("hidden word Addon cannot supply visible candidates", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Visible = false }; Equal(0, f.Read().Candidates.Length); }),
    ("hidden word node cannot supply a candidate", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Texts = [Synthetic.Text("候选") with { Visible = false }] }; Equal(0, f.Read().Candidates.Length); }),
    ("payload-bearing word is excluded even when display text looks normal", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Texts = [Synthetic.Text("候选") with { PlainText = false }] }; Equal(0, f.Read().Candidates.Length); }),
    ("empty word is excluded while empty input remains a valid display observation", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Texts = [Synthetic.Text("")] }; var o = f.Read(); Equal(0, o.Candidates.Length); Equal("", o.InputDisplayRawText); Check(o.InputDisplayPlain); }),
    ("unicode punctuation is preserved in candidate display", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Texts = [Synthetic.Text("中😀A!?")] }; Equal("中😀A!?", f.Read().Candidates[0].Text); }),
    ("wrong text node ID is excluded", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Texts = [Synthetic.Text("候选") with { NodeId = 19 }] }; Equal(0, f.Read().Candidates.Length); }),
    ("deeper clone path is excluded rather than guessed as a display slot", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Texts = [Synthetic.Text("候选") with { Path = "root/2/7/20" }] }; Equal(0, f.Read().Candidates.Length); }),
    ("nonnumeric component path is excluded", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Texts = [Synthetic.Text("候选") with { Path = "root/unknown/20" }] }; Equal(0, f.Read().Candidates.Length); }),
    ("duplicate visible slot paths are rejected as ambiguous display evidence", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Texts = [Synthetic.Text("甲"), Synthetic.Text("乙")] }; Equal(0, f.Read().Candidates.Length); }),
    ("equal words in different slots remain separate display candidates", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Texts = [Synthetic.Text("相同"), Synthetic.Text("相同") with { Path = "root/20001/20" }] }; var o = f.Read(); Equal(2, o.Candidates.Length); Check(!o.AutomationEligible); }),
    ("reused slot never manufactures a new game identity", () =>
    {
        var f = new Synthetic(); var a = f.Read(); f.Word = f.Word with { Texts = [Synthetic.Text("换词")] }; var b = f.Read();
        Equal(a.Candidates[0].Path, b.Candidates[0].Path); Equal(a.Candidates[0].AddonGeneration, b.Candidates[0].AddonGeneration);
        Check(a.Candidates[0].Text != b.Candidates[0].Text); Check(!a.AutomationEligible && !b.AutomationEligible);
        Equal("AddonGeneration,Path,Text", string.Join(',', typeof(KeyboundCandidate).GetProperties().Select(p => p.Name).Order()));
    }),
    ("returned candidate collection is detached from subsequent captures", () =>
    { var f = new Synthetic(); var old = f.Read(); f.Word = f.Word with { Texts = [] }; Equal("候选", old.Candidates[0].Text); Equal(0, f.Read().Candidates.Length); }),
    ("input composition text is displayed without canonical progress inference", () =>
    { var f = new Synthetic(); f.SetInput("ke ling", false); var o = f.Read(); Equal("ke ling", o.InputDisplayRawText); Check(!o.InputDisplayPlain); Check(o.InputDisplayVisible); Check(!o.AutomationEligible); }),
    ("hidden input text preserves its visibility flag without making it progress", () =>
    { var f = new Synthetic(); f.SetInput("旧显示", true, false); var o = f.Read(); Equal("旧显示", o.InputDisplayRawText); Check(!o.InputDisplayVisible); Check(!o.AutomationEligible); }),
    ("hidden input Addon is rejected", () =>
    { var f = new Synthetic(); f.SetInput("输入", true); f.Input = f.Input with { Visible = false }; var o = f.Read(); Equal("", o.InputDisplayRawText); Check(!o.InputDisplayVisible); }),
    ("stale input is rejected while current words remain displayable", () =>
    { var f = new Synthetic(); f.SetInput("输入", true); f.Input = f.Input with { ObservedAt = f.Now.AddMilliseconds(-501) }; var o = f.Read(); Equal(1, o.Candidates.Length); Equal("", o.InputDisplayRawText); }),
    ("duplicate input paths do not choose an arbitrary editor value", () =>
    { var f = new Synthetic(); f.Input = f.Input with { Texts = [Synthetic.InputText("甲", true), Synthetic.InputText("乙", true)] }; Equal("", f.Read().InputDisplayRawText); }),
    ("input display text is bounded", () =>
    { var f = new Synthetic(); f.SetInput(new string('a', 4097), true); Equal("", f.Read().InputDisplayRawText); }),
    ("cross Addon sample times remain separate and explicitly non atomic", () =>
    { var f = new Synthetic(); f.Input = f.Input with { ObservedAt = f.Now.AddMilliseconds(-20) }; var o = f.Read(); Check(o.WordObservedAt != o.InputObservedAt); Check(o.Status.Contains("非原子", StringComparison.Ordinal)); }),
    ("runtime patch language and MVID drift close the observation schema", () =>
    {
        var f = new Synthetic();
        var runtimes = new[] { f.Runtime with { GameVersion = "other" }, f.Runtime with { Region = "other" },
            f.Runtime with { ClientLanguage = "other" }, f.Runtime with { DalamudMvid = "other" },
            f.Runtime with { ClientStructsMvid = "other" } };
        foreach (var runtime in runtimes)
        { var o = new KeyboundObservationReader(f.Source, runtime, () => f.Now).Read(); Equal(0, o.Candidates.Length); Equal("", o.InputDisplayRawText); Check(!o.AutomationEligible); }
    }),
    ("wrong source Addon and negative generation are rejected", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Addon = "AnotherSyntheticAddon" }; Equal(0, f.Read().Candidates.Length); f.Word = f.Word with { Addon = "KTGEWord", Generation = -1 }; Equal(0, f.Read().Candidates.Length); }),
    ("oversized text-node collection is rejected", () =>
    { var f = new Synthetic(); f.Word = f.Word with { Texts = Enumerable.Range(0, 257).Select(i => Synthetic.Text("候选") with { Path = $"root/{i}/20" }).ToArray() }; Equal(0, f.Read().Candidates.Length); }),
    ("source exception returns an ineligible empty observation", () =>
    { var f = new Synthetic(); f.Source.Throw = true; var o = f.Read(); Equal(0, o.Candidates.Length); Check(!o.AutomationEligible); }),
});

var failed = 0;
foreach (var (name, test) in tests)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { failed++; Console.Error.WriteLine($"FAIL {name}: {e.Message}"); }
}
Console.WriteLine($"Observation replay/boundary tests: {tests.Count - failed}/{tests.Count} passed. These are display observations, never trusted targets or native input acceptance evidence.");
return failed == 0 ? 0 : 1;

static void Check(bool value) { if (!value) throw new InvalidOperationException("Assertion was false."); }
static void Equal<T>(T expected, T actual) where T : notnull
{ if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected {expected}; actual {actual}."); }

sealed class FixtureFile
{
    public FixtureCase[] Cases { get; set; } = [];
}
sealed class FixtureCase
{
    public string SourceFile { get; set; } = "";
    public string SourceSha256 { get; set; } = "";
    public DateTimeOffset ReplayAt { get; set; }
    public RuntimeFingerprint Runtime { get; set; } = null!;
    public string[] ExpectedCandidateTexts { get; set; } = [];
    public string ExpectedInputDisplay { get; set; } = "";
    public UiSnapshot[] Addons { get; set; } = [];
}
sealed class FakeSource : IUiSnapshotSource
{
    public Dictionary<string, UiSnapshot> Snapshots { get; } = new(StringComparer.Ordinal);
    public bool Throw { get; set; }
    public FakeSource(IEnumerable<UiSnapshot> snapshots) { foreach (var s in snapshots) Snapshots[s.Addon] = s; }
    public UiSnapshot? Find(string name) => Throw ? throw new InvalidOperationException("synthetic source failure") : Snapshots.GetValueOrDefault(name);
}
sealed class Synthetic
{
    public RuntimeFingerprint Runtime { get; } = KeyboundObservationSchema.KnownCnRuntime;
    public DateTimeOffset Now { get; } = DateTimeOffset.UnixEpoch.AddSeconds(10);
    public FakeSource Source { get; }
    public UiSnapshot Word { get => Source.Snapshots["KTGEWord"]; set => Source.Snapshots["KTGEWord"] = value; }
    public UiSnapshot Input { get => Source.Snapshots["KTGInput"]; set => Source.Snapshots["KTGInput"] = value; }
    public Synthetic()
    {
        Source = new([new UiSnapshot("KTGEWord", 1, 7, true, Now, [Text("候选")], [], false),
            new UiSnapshot("KTGInput", 2, 8, true, Now, [InputText("", true)], [], false)]);
    }
    public KeyboundObservation Read() => new KeyboundObservationReader(Source, Runtime, () => Now).Read();
    public void SetInput(string text, bool plain, bool visible = true) => Input = Input with { Texts = [InputText(text, plain) with { Visible = visible }] };
    public static TextObservation Text(string text) => new("root/2/20", 20, true, text, Convert.ToHexString(Encoding.UTF8.GetBytes(text)), true);
    public static TextObservation InputText(string text, bool plain) => new("root/7/16", 16, true, text, Convert.ToHexString(Encoding.UTF8.GetBytes(text)), plain);
}
