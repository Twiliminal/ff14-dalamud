using System.Collections.Concurrent;
using KeyboundAuto.Detection;
using KeyboundAuto.Input;
using KeyboundAuto.Reading;
using Dalamud.Plugin.Services;

namespace KeyboundAuto.Diagnostics;

/// <summary>
/// Independent observer for the existing gameplay implementation. This class has
/// no reference to a typing controller or writable input backend, and never calls
/// gameplay actions. Every observer exception is contained in this session.
/// </summary>
internal sealed class ReadOnlyDiagnosticsSession : IDisposable
{
    private readonly Plugin plugin;
    private readonly object lifetime = new();
    private readonly ConcurrentQueue<Action> actions = new();
    private readonly Win32InputApi runtime = new();
    private readonly KeyboundObservationReader reader;
    private readonly KeyObservationService keyObservation;
    private readonly AutomaticReportState reports = new();
    private bool disposed;
    public DiagnosticService Diagnostics { get; }
    public AddonDetector Detector { get; }
    public KeyboundObservation? GameObservation { get; private set; }
    public InputRuntimeDiagnostics RuntimeInput => runtime.Diagnose();
    public bool HasGameFocus => runtime.IsGameFocused(out _);
    public bool AutomaticDiagnostics => Service.Configuration.AutomaticDiagnostics;
    public string Status { get; private set; } = "只读观察已准备";

    public ReadOnlyDiagnosticsSession(Plugin plugin)
    {
        this.plugin = plugin;
        Diagnostics = new(Service.Configuration.Region, Service.ClientState.ClientLanguage.ToString());
        Detector = new(Service.AddonLifecycle, Service.GameGui, Diagnostics) { Filter = "KTG" };
        reader = new(Detector, Diagnostics.Runtime);
        keyObservation = new(Service.KeyState, Diagnostics, () => runtime.IsGameFocused(out _));
        try
        {
            if (AutomaticDiagnostics) Detector.Configure(true, "");
            Diagnostics.Record("plugin-loaded", new { CaptureVersion = "0.2.4", Mode = "independent read-only observer" });
            Service.Framework.Update += Update;
        }
        catch
        {
            Detector.Dispose();
            throw;
        }
    }

    public void Queue(Action action) { lock (lifetime) { if (!disposed) actions.Enqueue(action); } }
    public void StartKeyboundProbe()
    {
        lock (lifetime) { if (disposed) return; Detector.Filter = "KTG"; Detector.Configure(true, ""); }
    }
    public void SetProbe(bool enabled)
    {
        lock (lifetime) { if (!disposed) Detector.Configure(enabled, ""); }
    }
    public void SetAutomaticDiagnostics(bool enabled)
    {
        lock (lifetime)
        {
        if (disposed) return;
        Service.Configuration.AutomaticDiagnostics = enabled;
        Detector.Filter = "KTG";
        Detector.Configure(enabled, "");
        Service.Configuration.Save();
        }
    }

    private void Update(IFramework framework)
    {
        lock (lifetime)
        {
        if (disposed) return;
        try
        {
            Detector.BeginFrame();
            for (var i = 0; i < 16 && actions.TryDequeue(out var action); ++i)
            {
                try { action(); }
                catch (Exception ex) { RecordFailure("诊断操作失败", ex); }
            }
            GameObservation = reader.Read();
            keyObservation.Update(Detector.ProbeEnabled ? Detector.Find("KTGInput") : null, DateTimeOffset.UtcNow);
            Status = Detector.ProbeEnabled ? GameObservation.Status : "只读探测已关闭；辅助功能照常运行";
            SaveAutomatic(DateTimeOffset.UtcNow);
        }
        catch (Exception ex) { RecordFailure("只读检测暂不可用", ex); }
        }
    }

    private void RecordFailure(string label, Exception ex)
    {
        Status = $"{label}（{ex.GetType().Name}）；原有辅助不受此检测状态控制";
        try { Diagnostics.Record("probe-error", new { Error = ex.ToString(), IsolatedObserver = true }); }
        catch { /* A failed observer must never interrupt the gameplay subscriber. */ }
    }

    private object Snapshot(bool automatic) => new
    {
        CaptureVersion = "0.2.4", Mode = "read-only", Status,
        Gameplay = new { plugin.TypingStage, plugin.TargetWord, plugin.KeyboundActive },
        Observation = GameObservation, KeyObservationStatus = keyObservation.Status,
        Backend = RuntimeInput,
        Probe = new { Detector.ProbeEnabled, Detector.Filter, Detector.EventStatistics },
        Addons = automatic ? Detector.Snapshots.Where(x => x.Addon.Contains("KTG", StringComparison.OrdinalIgnoreCase)).ToArray() : Detector.Snapshots,
    };

    public void Export()
    {
        lock (lifetime)
        {
            if (!disposed) Diagnostics.Export(Path.Combine(plugin.ConfigDirectory, "exports"), Snapshot(false));
        }
    }

    private void SaveAutomatic(DateTimeOffset now)
    {
        var active = Detector.ProbeEnabled && Detector.Snapshots.Any(x =>
            x.Addon.Contains("KTG", StringComparison.OrdinalIgnoreCase) && x.Visible
            && x.ObservedAt <= now && now - x.ObservedAt <= TimeSpan.FromMilliseconds(500));
        reports.Observe(AutomaticDiagnostics, active, Diagnostics.FaultRevision, now);
        if (!reports.ShouldStart(now)) return;
        if (Diagnostics.Exporting) { reports.DeferBusy(now); return; }
        try
        {
            var ticket = Diagnostics.BeginExport(Path.Combine(plugin.ConfigDirectory, "exports"), Snapshot(true), true);
            if (ticket == null) reports.DeferBusy(now); else reports.Track(ticket);
        }
        catch (Exception ex) { reports.DeferFailure(now); RecordFailure("诊断保存失败", ex); }
    }

    public void Dispose()
    {
        lock (lifetime)
        {
        if (disposed) return;
        disposed = true;
        Service.Framework.Update -= Update;
        Detector.Dispose();
        while (actions.TryDequeue(out _)) { }
        }
    }
}
