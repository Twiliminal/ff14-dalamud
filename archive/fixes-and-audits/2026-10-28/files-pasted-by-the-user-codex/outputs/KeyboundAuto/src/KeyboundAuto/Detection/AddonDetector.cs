using System.Diagnostics;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin.Services;
using KeyboundAuto.Diagnostics;

namespace KeyboundAuto.Detection;

internal sealed class AddonDetector : IDisposable, IUiSnapshotSource
{
    private sealed class Entry(long generation, nint address)
    {
        public long Generation = generation;
        // Address is compared for identity only. It is NEVER dereferenced on a later callback.
        public nint Address = address;
        public DateTimeOffset LastCapture;
        public UiSnapshot? Snapshot;
    }
    private readonly IAddonLifecycle lifecycle;
    private readonly IGameGui gameGui;
    private readonly DiagnosticService diagnostics;
    private readonly UiInspector inspector = new();
    private readonly AddonEventInspector eventInspector = new();
    private readonly EventCapturePolicy eventPolicy = new();
    private readonly Dictionary<string, Entry> entries = new();
    private readonly object sync = new();
    private long generation;
    private double capturedMilliseconds;
    private int captures;
    private bool watchedCaptured;
    private int faults;
    private bool listening;
    public bool ProbeEnabled { get; private set; }
    public string WatchedAddon { get; private set; } = "";
    public string Status { get; private set; } = "探测关闭";
    public string Filter { get; set; } = "";
    public UiSnapshot[] Snapshots { get { lock (sync) return entries.Values.Select(e => e.Snapshot).OfType<UiSnapshot>()
        .OrderByDescending(s => s.ObservedAt).ToArray(); } }
    public string[] Names { get { lock (sync) return entries.Keys.Order().ToArray(); } }

    public AddonDetector(IAddonLifecycle lifecycle, IGameGui gameGui, DiagnosticService diagnostics)
        => (this.lifecycle, this.gameGui, this.diagnostics) = (lifecycle, gameGui, diagnostics);

    public void BeginFrame() { capturedMilliseconds = 0; captures = 0; watchedCaptured = false; eventPolicy.BeginFrame(); }
    public CapturePolicySummary EventStatistics => eventPolicy.Summary;
    public UiSnapshot? Find(string name) { lock (sync) return entries.GetValueOrDefault(name)?.Snapshot; }

    public void Configure(bool probe, string watched)
    {
        ProbeEnabled = probe;
        WatchedAddon = watched;
        var required = probe || watched.Length > 0;
        if (required == listening) return;
        if (required)
        {
            faults = 0;
            foreach (var ev in new[] { AddonEvent.PostSetup, AddonEvent.PostUpdate, AddonEvent.PostRefresh,
                         AddonEvent.PostRequestedUpdate, AddonEvent.PostReceiveEvent, AddonEvent.PreFinalize })
                lifecycle.RegisterListener(ev, OnAddon);
            listening = true;
            Status = "监听生命周期；无目标字段预设";
        }
        else
        {
            lifecycle.UnregisterListener(OnAddon);
            listening = false;
            lock (sync) entries.Clear();
            Status = "探测关闭；快照已失效";
        }
    }

    public void MarkBaseline()
    {
        diagnostics.Record("baseline", new { Addons = Snapshots });
        Status = "已记录基线；继续进入/退出小游戏，导出比较变化";
    }

    private void OnAddon(AddonEvent type, AddonArgs args)
    {
        lock (sync)
        {
            try
            {
                var name = args.AddonName;
                if (string.IsNullOrEmpty(name)) return;
                if (type == AddonEvent.PreFinalize)
                {
                    if (entries.TryGetValue(name, out var old) && old.Address == args.Addon.Address)
                    {
                        entries.Remove(name);
                        diagnostics.Record("finalize", new AddonLifetimeObservation(name, old.Generation, "PreFinalize"),
                            EventCapturePolicy.IsCritical(name) ? JournalLane.CriticalEvents : JournalLane.General);
                    }
                    return; // Do not inspect a finalizing object.
                }
                if (!ProbeEnabled && name != WatchedAddon) return;
                if (name != WatchedAddon && Filter.Length > 0 && !name.Contains(Filter, StringComparison.OrdinalIgnoreCase)) return;
                var address = args.Addon.Address;
                if (address == 0) return;
                // Reject another instance BEFORE mutating generation. Otherwise identical text could be retyped.
                var current = gameGui.GetAddonByName(name, 1);
                if (current.Address != address) return;
                if (!entries.TryGetValue(name, out var entry) || entry.Address != address || type == AddonEvent.PostSetup)
                {
                    if (!entries.ContainsKey(name) && entries.Count >= 160)
                    {
                        var victim = entries.Where(x => x.Key != WatchedAddon).MinBy(x => x.Value.LastCapture);
                        if (victim.Key == null) { Status = "探测缓存已满"; return; }
                        entries.Remove(victim.Key);
                        diagnostics.Record("bounded-eviction", new { Addon = victim.Key });
                    }
                    entry = new(++generation, address);
                    entries[name] = entry;
                    diagnostics.Record("observed-addon", new AddonLifetimeObservation(name, entry.Generation, type.ToString()));
                }
                var now = DateTimeOffset.UtcNow;
                var watched = name == WatchedAddon;
                if (!watched && Filter.Length > 0 && !name.Contains(Filter, StringComparison.OrdinalIgnoreCase)) return;
                if (name.Contains("KTG", StringComparison.OrdinalIgnoreCase) &&
                    (args is AddonRefreshArgs or AddonSetupArgs or AddonReceiveEventArgs) && eventPolicy.ShouldCapture(name, now))
                {
                    var started = Stopwatch.GetTimestamp();
                    AddonEventObservation? observation = args switch
                    {
                        AddonRefreshArgs refresh => eventInspector.CaptureValues(name, entry.Generation, type.ToString(), refresh.AtkValues, refresh.AtkValueCount, now),
                        AddonSetupArgs setup => eventInspector.CaptureValues(name, entry.Generation, type.ToString(), setup.AtkValues, setup.AtkValueCount, now),
                        AddonReceiveEventArgs receive => new(name, entry.Generation, type.ToString(), now,
                            "Lifecycle event metadata only; no AtkEventData pointer dereference", 0, [], false,
                            NativeEventType: receive.AtkEventType.ToString(), EventParam: receive.EventParam),
                        _ => null,
                    };
                    if (observation != null)
                    {
                        var first = observation.Values.FirstOrDefault();
                        var discriminator = first == null ? "metadata" : $"{first.Type}:{first.Integer}:{first.Unsigned}:{first.Number}";
                        var signature = System.Text.Json.JsonSerializer.Serialize(new { observation.Values,
                            observation.NativeEventType, observation.EventParam, observation.Truncated, observation.Error });
                        if (eventPolicy.ShouldRetain(name, observation.Event, observation.Values.Length, discriminator, signature, now))
                            diagnostics.Record("addon-event", observation);
                        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                        eventPolicy.CompleteCapture(name, elapsed);
                        if (!EventCapturePolicy.IsCritical(name)) capturedMilliseconds += elapsed;
                    }
                }
                if (type == AddonEvent.PostReceiveEvent) return;
                var interval = name.Contains("KTG", StringComparison.OrdinalIgnoreCase) ? 100 : 300;
                if (!watched && now - entry.LastCapture < TimeSpan.FromMilliseconds(interval)) return;
                // Reserve one of the eight slots for the verified reader, regardless of callback order.
                if (watched ? watchedCaptured : captures >= 7 || capturedMilliseconds >= 3) return;
                ++captures;
                if (watched) watchedCaptured = true;
                var captureStart = Stopwatch.GetTimestamp();
                var snapshot = inspector.Capture(name, address, entry.Generation, now) with { SourceEvent = type.ToString() };
                capturedMilliseconds += Stopwatch.GetElapsedTime(captureStart).TotalMilliseconds;
                if (snapshot.ContentKey != entry.Snapshot?.ContentKey)
                    diagnostics.Record("ui-change", snapshot);
                entry.Snapshot = snapshot;
                entry.LastCapture = now;
                Status = $"{entries.Count} 个 Addon；{Snapshots.Length} 份有界快照";
            }
            catch (Exception ex)
            {
                diagnostics.Record("probe-error", new { Error = ex.Message });
                if (++faults >= 3)
                {
                    Configure(false, "");
                    Status = "连续探测异常，已停止；请导出诊断";
                }
            }
        }
    }

    public void Dispose() { if (listening) lifecycle.UnregisterListener(OnAddon); lock (sync) entries.Clear(); listening = false; }
}
