using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using KeyboundAuto.Core.Reading;
using KeyboundAuto.Core.Automation;
using KeyboundAuto.Input;

var tests = new (string Name, Action Test)[]
{
    ("Native INPUT uses x64 union alignment and size", () =>
    {
        var type = typeof(Win32InputApi).GetNestedType("NativeInput", BindingFlags.NonPublic)!;
        Assert(Marshal.SizeOf(type) == 40 && Marshal.OffsetOf(type, "Keyboard") == 8);
    }),
    ("A native macOS host cannot activate the native backend", () =>
    {
        if (!OperatingSystem.IsWindows()) Assert(!new Win32InputApi().IsSupported);
    }),
    ("Default backend has no input permission", () =>
    {
        var (b, n) = Setup(); Assert(!b.IsAvailable); Assert(!b.TryKeyDown(new('A'), out _)); Assert(n.Events.Count == 0);
    }),
    ("Untrusted reading cannot start a probe", () => Reject(T() with { IsTrusted = false })),
    ("Stale reading cannot start a probe", () => Reject(T() with { ObservedAt = Time() - TimeSpan.FromSeconds(1) })),
    ("Future reading cannot start a probe", () => Reject(T() with { ObservedAt = Time() + TimeSpan.FromSeconds(1) })),
    ("Multiple active targets cannot start a probe", () => Reject(T() with { ActiveTargetCount = 2 })),
    ("Completed target cannot start a probe", () => Reject(T() with { IsComplete = true })),
    ("Unknown phase cannot start a probe", () => Reject(T() with { Phase = MiniGamePhase.Unknown })),
    ("Missing identity cannot start a probe", () => Reject(T() with { Identity = default })),
    ("Control characters cannot start a probe", () => Reject(T() with { Text = "\n" })),
    ("Invalid UTF16 cannot start a probe", () => Reject(T() with { Text = "\uD800" })),
    ("Foreground process must be the game", () =>
    {
        var (b,n) = Setup(); n.Focused = false; Assert(!b.BeginCalibration(T(),Time(),out _)); Assert(n.Events.Count == 0);
    }),
    ("Physical modifiers block down events", () =>
    {
        var (b,n) = Setup(); n.Modifiers = true; Assert(!b.BeginCalibration(T(),Time(),out _)); Assert(n.Events.Count == 0);
    }),
    ("Open IME blocks calibration", () =>
    {
        var (b,n) = Setup(); n.Ime = "Open"; Assert(!b.BeginCalibration(T(),Time(),out _)); Assert(n.Events.Count == 0);
    }),
    ("Transport success alone does not verify game acceptance", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.UpdateCalibration(T(0,16),Time(16));
        Assert(n.Events.Count == 2 && n.Events[1].Up); Assert(!b.IsAvailable && b.IsCalibrating);
    }),
    ("Probe down and normal up never occur in the same Framework tick", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.UpdateCalibration(T(),Time());
        Assert(n.Events.Count == 1 && !n.Events[0].Up); b.UpdateCalibration(T(0,16),Time(16));
        Assert(n.Events.Count == 2 && n.Events[1].Up); b.Cancel();
    }),
    ("Focus loss overrides probe hold time and cleans up immediately", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); n.Focused=false;
        b.UpdateCalibration(T(0,1),Time(1)); Assert(n.Events.Count == 2 && n.Events[1].Up && !b.IsCalibrating);
    }),
    ("Invalid data overrides probe hold time and cleans up immediately", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _));
        b.UpdateCalibration(T(0,1) with { IsTrusted = false },Time(1));
        Assert(n.Events.Count == 2 && n.Events[1].Up && !b.IsCalibrating);
    }),
    ("Only exact +1 feedback unlocks the current Rune", () =>
    {
        var (b,n) = Calibrated(); Assert(b.IsAvailable && b.VerifiedCharacters == "A");
        Assert(!b.TryKeyDown(new('a'),out _)); Assert(n.Events.Count == 2);
        Assert(b.TryKeyDown(new('A'),out _)); Assert(b.TryKeyUp(new('A'),out _)); Assert(n.Events.Count == 4);
    }),
    ("Same text with a new identity cannot verify a probe", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _));
        b.UpdateCalibration(T(1,16) with { Identity = new("session",1,2) },Time(16)); Assert(!b.IsAvailable && !b.IsCalibrating);
    }),
    ("Text mutation under the same identity cannot verify a probe", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _));
        b.UpdateCalibration(T(1,16) with { Text = "Another" },Time(16)); Assert(!b.IsAvailable && !b.IsCalibrating);
    }),
    ("Progress +2 is rejected", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.UpdateCalibration(T(2,16),Time(16));
        Assert(!b.IsAvailable && !b.IsCalibrating);
    }),
    ("Unchanged observation timestamp cannot confirm acceptance", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.UpdateCalibration(T(1),Time(16)); Assert(!b.IsAvailable);
    }),
    ("A progress snapshot captured before sending cannot confirm acceptance", () =>
    {
        var (b,n) = Setup(); var start = T() with { ObservedAt = Time(-100) };
        Assert(b.BeginCalibration(start,Time(),out _));
        b.UpdateCalibration(T(1,-50),Time(16)); Assert(!b.IsAvailable);
    }),
    ("Late feedback cannot resurrect an expired probe", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.UpdateCalibration(T(1,2100),Time(2100));
        Assert(!b.IsAvailable && !b.IsCalibrating && n.Events.Count == 2);
    }),
    ("Untrusted feedback releases owned event and rejects calibration", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _));
        b.UpdateCalibration(T(1,16) with { IsTrusted = false },Time(16)); Assert(!b.IsAvailable && n.Events.Last().Up);
    }),
    ("Focus loss releases without another down", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); n.Focused = false;
        b.UpdateCalibration(T(1,16),Time(16)); Assert(!b.IsAvailable && n.Events.Count == 2 && n.Events.Last().Up);
    }),
    ("Explicit final progress is accepted without guessing completion", () =>
    {
        var (b,n) = Setup(); var start = T() with { Text = "A" }; Assert(b.BeginCalibration(start,Time(),out _));
        b.UpdateCalibration(start with { EnteredCharacters = 1, Phase = MiniGamePhase.TargetComplete,
            IsComplete = true, ObservedAt = Time(16) },Time(16)); Assert(b.IsAvailable);
    }),
    ("Cancel releases owned packet and removes probe", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.Cancel();
        b.UpdateCalibration(T(1,16),Time(16)); Assert(n.Events.Count == 2 && n.Events.Last().Up && !b.IsAvailable);
    }),
    ("A cancelled probe cannot resend at the same target progress", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.Cancel();
        Assert(!b.BeginCalibration(T(0,16),Time(16),out _)); Assert(n.Events.Count == 2);
    }),
    ("A timed out probe cannot resend at the same target progress", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.UpdateCalibration(T(0,2100),Time(2100));
        Assert(!b.BeginCalibration(T(0,2200),Time(2200),out _)); Assert(n.Events.Count == 2);
    }),
    ("Observed progress change permits a probe for the new position", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.Cancel();
        Assert(b.BeginCalibration(T(1,16),Time(16),out _)); Assert(n.Events.Count == 3); b.Cancel();
    }),
    ("Regressed progress under the same identity does not permit another probe", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(1),Time(),out _)); b.Cancel();
        Assert(!b.BeginCalibration(T(0,16),Time(16),out _)); Assert(n.Events.Count == 2);
    }),
    ("Changed text under the same identity does not permit another probe", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.Cancel();
        Assert(!b.BeginCalibration(T(1,16) with { Text = "New target" },Time(16),out _)); Assert(n.Events.Count == 2);
    }),
    ("A new target identity permits its own same-text probe", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.Cancel();
        Assert(b.BeginCalibration(T(0,16) with { Identity = new("session",1,2) },Time(16),out _));
        Assert(n.Events.Count == 3); b.Cancel();
    }),
    ("Explicit revoke clears the probe attempt latch", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.Cancel(); b.RevokeCalibration();
        Assert(b.BeginCalibration(T(0,16),Time(16),out _)); Assert(n.Events.Count == 3); b.Cancel();
    }),
    ("Revoke clears session-only evidence", () =>
    {
        var (b,n) = Calibrated(); b.RevokeCalibration(); Assert(!b.IsAvailable && b.VerifiedCharacters.Length == 0);
    }),
    ("Changed keyboard layout invalidates evidence", () =>
    {
        var (b,n) = Calibrated(); n.Layout = "0x409"; Assert(!b.TryKeyDown(new('A'),out _));
        Assert(!b.IsAvailable && n.Events.Count == 2);
    }),
    ("IME change during a probe clears evidence", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); n.Ime = "Open";
        b.UpdateCalibration(T(1,16),Time(16)); Assert(!b.IsAvailable && !b.IsCalibrating);
    }),
    ("Supplementary Rune uses two UTF16 events and scalar progress", () =>
    {
        var (b,n) = Setup(); var start = T() with { Text = "🙂A" }; Assert(b.BeginCalibration(start,Time(),out _));
        b.UpdateCalibration(start with { EnteredCharacters = 1, ObservedAt = Time(16) },Time(16));
        Assert(b.IsAvailable && b.VerifiedCharacters == "🙂"); Assert(n.Events[0].Units.SequenceEqual(new ushort[] {0xD83D,0xDE42}));
        Assert(n.Events[1].Up && n.Events[1].Units.SequenceEqual(n.Events[0].Units));
    }),
    ("Partial down is not retried and releases only inserted prefix", () =>
    {
        var (b,n) = Setup(); n.NextDownCount = 1;
        Assert(!b.BeginCalibration(T() with { Text = "🙂A" },Time(),out _));
        Assert(!b.IsAvailable && n.Events.Count == 2 && n.Events[1].Up && n.Events[1].Units.Length == 1);
    }),
    ("Zero accepted down events do not fabricate cleanup key ups", () =>
    {
        var (b,n) = Setup(); n.NextDownCount = 0; Assert(!b.BeginCalibration(T(),Time(),out _)); Assert(n.Events.Count == 1);
    }),
    ("Release failure is a hard stop", () =>
    {
        var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); n.NextUpCount = 0;
        b.UpdateCalibration(T(1,16),Time(16)); Assert(!b.IsAvailable && !b.IsCalibrating);
        b.Cancel(); Assert(n.Events.Last().Up); b.RevokeCalibration(); Assert(!b.IsAvailable);
    }),
    ("Wrong Rune release cannot release a different owned character", () =>
    {
        var (b,n) = Calibrated(); Assert(b.TryKeyDown(new('A'),out _)); Assert(!b.TryKeyUp(new('a'),out _));
        Assert(n.Events.Count == 3); b.Cancel(); Assert(n.Events.Count == 4 && n.Events.Last().Up);
    }),
    ("A held Rune prevents another down", () =>
    {
        var (b,n) = Calibrated(); Assert(b.TryKeyDown(new('A'),out _)); Assert(!b.TryKeyDown(new('A'),out _));
        Assert(n.Events.Count == 3); b.Cancel();
    }),
    ("Cancel exposes a failed native release to the caller", () =>
    {
        var (b,n) = Calibrated(); Assert(b.TryKeyDown(new('A'),out _)); n.NextUpCount = 0;
        var threw = false; try { b.Cancel(); } catch (InvalidOperationException) { threw = true; }
        Assert(threw && !b.IsAvailable); b.Cancel();
    }),
    ("Revoke clears evidence even when releasing input fails", () =>
    {
        var (b,n) = Calibrated(); Assert(b.TryKeyDown(new('A'),out _)); n.NextUpCount = 0;
        var threw = false; try { b.RevokeCalibration(); } catch (InvalidOperationException) { threw = true; }
        Assert(threw && !b.IsAvailable && b.VerifiedCharacters.Length == 0); b.Cancel();
    }),
    ("State machine Stop reports ERROR when the native cancellation failed", () =>
    {
        var (b,n) = Calibrated();
        var reader = new MockTargetReader { Current = T(0,16) with { Identity = new("session",1,2) } };
        var machine = new AutomationStateMachine(reader,b); machine.Enable();
        machine.Tick(Time(16),true);
        reader.Current = reader.Current with { ObservedAt = Time(32) }; machine.Tick(Time(32),true);
        reader.Current = reader.Current with { ObservedAt = Time(48) }; machine.Tick(Time(48),true);
        Assert(machine.Input.IsHoldingKey, $"Expected a held key before stop; {machine.State}: {machine.Status}");
        n.NextUpCount = 0; machine.Stop(); Assert(machine.State == AutomationState.ERROR && !machine.Enabled,
            $"Expected ERROR after release failure; {machine.State}: {machine.Status}");
    }),
    ("Partial release cleanup retries only the unreleased UTF16 suffix", () =>
    {
        var (b,n) = Setup(); var start = T() with { Text = "🙂A" }; Assert(b.BeginCalibration(start,Time(),out _));
        n.NextUpCount = 1; b.UpdateCalibration(start with { EnteredCharacters = 1, ObservedAt = Time(16) },Time(16));
        Assert(!b.IsAvailable && n.Events[1].Units.Length == 2); b.Cancel();
        Assert(n.Events[2].Up && n.Events[2].Units.SequenceEqual(new ushort[] {0xDE42}));
    }),
};

var failed = 0;
foreach (var (name,test) in tests)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception e) { failed++; Console.Error.WriteLine($"FAIL {name}: {e.Message}"); }
}
Console.WriteLine($"Input tests: {tests.Length-failed}/{tests.Length} passed. Fake native boundary; zero real keyboard events.");
return failed == 0 ? 0 : 1;

static void Assert(bool condition, string message = "Assertion failed.") { if (!condition) throw new InvalidOperationException(message); }
static DateTimeOffset Time(int offsetMs = 0) => DateTimeOffset.UnixEpoch.AddDays(1).AddMilliseconds(offsetMs);
static TargetSnapshot T(int entered = 0, int offsetMs = 0) =>
    new(new("session",1,1),"Abc!",entered,MiniGamePhase.Active,true,Time(offsetMs));
static (WineCompatibleInputBackend Backend, FakeNative Native) Setup()
{
    var native = new FakeNative(); return (new(native), native);
}
static (WineCompatibleInputBackend Backend, FakeNative Native) Calibrated()
{
    var (b,n) = Setup(); Assert(b.BeginCalibration(T(),Time(),out _)); b.UpdateCalibration(T(1,16),Time(16)); return (b,n);
}
static void Reject(TargetSnapshot target)
{
    var (b,n) = Setup(); Assert(!b.BeginCalibration(target,Time(),out _)); Assert(n.Events.Count == 0);
}

sealed class FakeNative : IWin32InputApi
{
    public bool IsSupported { get; set; } = true;
    public bool Focused { get; set; } = true;
    public bool Modifiers { get; set; }
    public string Ime { get; set; } = "Closed";
    public string Layout { get; set; } = "0x804";
    public uint? NextDownCount { get; set; }
    public uint? NextUpCount { get; set; }
    public List<(ushort[] Units,bool Up)> Events { get; } = [];
    public InputRuntimeDiagnostics Diagnose() => new("Fake Windows","X64","ffxiv_dx11",true,"fake-wine",Layout,Ime,IsSupported);
    public bool IsGameFocused(out string reason) { reason = Focused ? "" : "Fake focus loss"; return Focused; }
    public bool HasPressedModifiers() => Modifiers;
    public uint SendUnicode(ushort[] codeUnits,bool keyUp,out int error)
    {
        Events.Add((codeUnits,keyUp)); error=0;
        var count = (keyUp ? NextUpCount : NextDownCount) ?? (uint)codeUnits.Length;
        if (keyUp) NextUpCount = null; else NextDownCount = null;
        return count;
    }
}
