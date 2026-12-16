using System.Globalization;
using System.Text;
using System.Text.Json;
using KeyboundAuto.Core.Reading;
using KeyboundAuto.Detection;

// These fixtures exercise the production scheduler and probe schema without native
// memory. They do not prove a live game's node visibility, layout or timing budget.
var tests = new (string Name, Action Test)[]
{
    ("BFS completes root level before component children", () =>
    {
        using var s = new UiTraversalScheduler<string>();
        s.AddGroup(0, ["root-a", "root-b"]); s.AddGroup(1, ["child-a", "child-b"]);
        Check(!s.TryTake(1, out _));
        Equal("root-a", Take(s, 0)); Equal("root-b", Take(s, 0)); Check(!s.TryTake(0, out _));
        Equal("child-a", Take(s, 1));
    }),
    ("same-depth components rotate before one large ULD monopolizes visits", () =>
    {
        using var s = new UiTraversalScheduler<string>();
        s.AddGroup(1, Enumerable.Range(0, 300).Select(i => $"clone-{i}"));
        s.AddGroup(1, ["target-slot"]);
        Equal("clone-0", Take(s, 1)); Equal("target-slot", Take(s, 1)); Equal("clone-1", Take(s, 1));
    }),
    ("twenty hidden clone groups never enumerate or starve a visible low-ID slot", () =>
    {
        using var s = new UiTraversalScheduler<string>();
        var touched = 0;
        IEnumerable<string> HiddenChildren()
        {
            touched++;
            for (var i = 0; i < 300; ++i) yield return $"hidden-{i}";
        }
        var skipped = 0;
        for (var clone = 20000; clone < 20020; clone++)
            if (!s.AddVisibleGroup(1, false, HiddenChildren())) ++skipped;
        Check(s.AddVisibleGroup(1, true, ["root/2/target"]));
        Equal("root/2/target", Take(s, 1)); Check(!s.TryTake(1, out _));
        Equal(20, skipped); Equal(0, touched);
    }),
    ("visible content is ordered before hidden and small IDs before clones", () =>
    {
        var nodes = new[] { new Header(20010, true), new Header(1, false), new Header(2, true), new Header(20000, true) };
        var ordered = UiTraversalScheduler<int>.VisibleFirst(nodes, x => x.Visible, x => x.Id).ToArray();
        Equal((uint)2, ordered[0].Id); Equal((uint)20000, ordered[1].Id); Equal((uint)1, ordered[^1].Id);
    }),
    ("empty component groups cannot block following groups", () =>
    {
        using var s = new UiTraversalScheduler<int>(); s.AddGroup(1, []); s.AddGroup(1, [42]);
        Equal(42, Take(s, 1)); Check(!s.TryTake(1, out _)); Check(s.NextDepth is null);
    }),
    ("lazy groups stop enumeration when the caller stops at a cap", () =>
    {
        var enumerated = 0;
        IEnumerable<int> Large() { for (var i = 0; i < 100000; ++i) { ++enumerated; yield return i; } }
        using var s = new UiTraversalScheduler<int>(); s.AddGroup(0, Large());
        for (var i = 0; i < 256; i++) Equal(i, Take(s, 0));
        Equal(256, enumerated);
    }),
    ("depth queues clear on disposal", () => { var s = new UiTraversalScheduler<int>(); s.AddGroup(0, [1]); s.Dispose(); Check(s.NextDepth is null); }),
    ("empty UTF8 is plain diagnostic text while empty targets stay rejected", () =>
    {
        Check(ProbeText.TryPlainUtf8([], out var value)); Equal("", value);
        Check(!TargetText.TryValidate(value, out _, out _));
    }),
    ("probe plain decode preserves Chinese and punctuation", () =>
    { Check(ProbeText.TryPlainUtf8(Encoding.UTF8.GetBytes("中文A!?"), out var value)); Equal("中文A!?", value); }),
    ("invalid UTF8 cannot be labelled plain", () => { Check(!ProbeText.TryPlainUtf8(new byte[] { 0xC3, 0x28 }, out _)); }),
    ("SeString control payload cannot be labelled plain", () => { Check(!ProbeText.TryPlainUtf8(new byte[] { 2, 0x48, 2, 3 }, out _)); }),
    ("float value changes are part of the content key", () =>
    {
        var a = Snapshot(new(0, "Float", null, null, Number: 1.0));
        var b = Snapshot(new(0, "Float", null, null, Number: 1.5));
        Check(a.ContentKey != b.ContentKey);
    }),
    ("float content key is invariant across display cultures", () =>
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            var a = Snapshot(new(0, "Float", null, null, Number: 1.5)); var before = a.ContentKey;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR"); Equal(before, a.ContentKey);
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }),
    ("source event remains diagnostic metadata without spamming identical content", () =>
    {
        var a = Snapshot(new(0, "Float", null, null, Number: 1.5));
        var b = a with { SourceEvent = "PostRefresh" };
        Equal(a.ContentKey, b.ContentKey); Equal("PostRefresh", b.SourceEvent);
    }),
    ("optional metadata keeps existing snapshot constructors compatible", () =>
    {
        var a = Snapshot(new(0, "Float", null, null, Number: 1.5));
        Check(a.Metrics is null); Equal("", a.SourceEvent);
    }),
    ("JSON exports metrics source and real numeric float", () =>
    {
        var a = Snapshot(new(0, "Float", null, null, Number: 1.5)) with
        {
            SourceEvent = "PostUpdate",
            Metrics = new(31, 20, 20, 0, 0, 4096, 94208, false, [], 0.8),
        };
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(a));
        Equal(1.5, json.RootElement.GetProperty("Values")[0].GetProperty("Number").GetDouble());
        Equal(20, json.RootElement.GetProperty("Metrics").GetProperty("SkippedHiddenComponents").GetInt32());
        Equal("PostUpdate", json.RootElement.GetProperty("SourceEvent").GetString()!);
    }),
};

var failed = 0;
foreach (var (name, test) in tests)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { failed++; Console.Error.WriteLine($"FAIL {name}: {e.Message}"); }
}
Console.WriteLine($"Offline detection/scheduler tests: {tests.Length - failed}/{tests.Length} passed. Native memory and real UI capture remain outside this harness.");
return failed == 0 ? 0 : 1;

static void Check(bool value) { if (!value) throw new InvalidOperationException("Assertion was false."); }
static void Equal<T>(T expected, T actual) where T : notnull
{ if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected {expected}; actual {actual}."); }
static T Take<T>(UiTraversalScheduler<T> scheduler, int depth)
{ if (!scheduler.TryTake(depth, out var value)) throw new InvalidOperationException("Expected a scheduled item."); return value; }
static UiSnapshot Snapshot(ValueObservation value) => new("Synthetic", 1, 1, true, DateTimeOffset.UnixEpoch, [], [value], false);
sealed record Header(uint Id, bool Visible);
