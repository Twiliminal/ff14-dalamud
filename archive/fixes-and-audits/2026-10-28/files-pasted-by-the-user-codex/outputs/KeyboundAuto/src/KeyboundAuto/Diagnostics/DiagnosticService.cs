using System.Text.Json;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace KeyboundAuto.Diagnostics;

internal sealed class DiagnosticService
{
    private readonly CaptureJournal journal = new();
    private int exporting;
    private long faultRevision;
    public RuntimeFingerprint Runtime { get; }
    public string LastExport { get; private set; } = "尚未导出";
    public bool Exporting => Volatile.Read(ref exporting) != 0;
    public long FaultRevision => Volatile.Read(ref faultRevision);

    public DiagnosticService(string region, string language)
    {
        var dalamud = typeof(IGameGui).Assembly;
        var structs = typeof(AtkUnitBase).Assembly;
        var game = "unknown";
        try
        {
            var directory = Path.GetDirectoryName(Environment.ProcessPath);
            if (directory != null) game = File.ReadAllText(Path.Combine(directory, "ffxivgame.ver")).Trim();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Runtime = new(game, region, language, dalamud.GetName().Version?.ToString() ?? "unknown",
            dalamud.ManifestModule.ModuleVersionId.ToString(), structs.GetName().Version?.ToString() ?? "unknown",
            structs.ManifestModule.ModuleVersionId.ToString());
    }

    public void Record(string kind, object data, JournalLane? lane = null)
    {
        var selected = lane ?? (data switch
        {
            Detection.UiSnapshot s when Detection.EventCapturePolicy.IsCritical(s.Addon) => JournalLane.CriticalSnapshots,
            Detection.AddonEventObservation e when Detection.EventCapturePolicy.IsCritical(e.Addon) => JournalLane.CriticalEvents,
            _ when kind == "baseline" || AutomaticReportFilter.AllowsControlKind(kind) => JournalLane.Control,
            _ => JournalLane.General,
        });
        journal.Add(new(DateTimeOffset.UtcNow, kind, data), selected);
        if (AutomaticReportFilter.IsFaultKind(kind)) Interlocked.Increment(ref faultRevision);
    }

    public DebugRecord[] Recent() => journal.Snapshot();
    public object JournalStatistics => new { journal.Total, journal.Counts, journal.DroppedByLane };

    public bool Export(string directory, object snapshot, bool automatic = false) => BeginExport(directory, snapshot, automatic) != null;

    public ReportWriteTicket? BeginExport(string directory, object snapshot, bool automatic = false)
    {
        if (Interlocked.CompareExchange(ref exporting, 1, 0) != 0) return null;
        var ticket = new ReportWriteTicket();
        var recent = Recent();
        if (automatic)
            recent = recent.Where(r => r.Data switch
            {
                Detection.UiSnapshot s => s.Addon.Contains("KTG", StringComparison.OrdinalIgnoreCase),
                Detection.AddonEventObservation e => e.Addon.Contains("KTG", StringComparison.OrdinalIgnoreCase),
                Detection.AddonLifetimeObservation e => e.Addon.Contains("KTG", StringComparison.OrdinalIgnoreCase),
                _ => AutomaticReportFilter.AllowsControlKind(r.Kind),
            }).ToArray();
        var captured = new { Runtime, ExportedAt = DateTimeOffset.UtcNow, Automatic = automatic,
            Journal = JournalStatistics, Records = recent, Snapshot = snapshot };
        // Only detached managed snapshots go to the worker. No game objects or addresses leave a callback.
        _ = Task.Run(async () =>
        {
            string? temporary = null;
            try
            {
                Directory.CreateDirectory(directory);
                var prefix = automatic ? "keybound-auto-" : "keybound-";
                var path = Path.Combine(directory, $"{prefix}{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.json");
                var json = JsonSerializer.Serialize(captured, new JsonSerializerOptions { WriteIndented = true });
                temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                await File.WriteAllTextAsync(temporary, json).ConfigureAwait(false);
                File.Move(temporary, path);
                temporary = null;
                LastExport = path;
                ticket.Complete(new(true, path, DateTimeOffset.UtcNow));
                if (automatic)
                    try
                    {
                        foreach (var old in new DirectoryInfo(directory).GetFiles("keybound-auto-*.json")
                                     .OrderByDescending(f => f.LastWriteTimeUtc).Skip(12))
                            try { old.Delete(); } // Only our bounded automatic reports; manual exports are preserved.
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                            { Record("auto-retention-warning", new { old.Name, Error = ex.Message }); }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { Record("auto-retention-warning", new { Error = ex.Message }); }
            }
            catch (Exception ex)
            {
                LastExport = $"导出失败：{ex.Message}";
                ticket.Complete(new(false, LastExport, DateTimeOffset.UtcNow));
                Record("auto-save-error", new { Automatic = automatic, Error = ex.Message });
            }
            finally
            {
                if (temporary != null)
                    try { File.Delete(temporary); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                Volatile.Write(ref exporting, 0);
            }
        });
        return ticket;
    }
}
