namespace KeyboundAuto.Diagnostics;

public sealed record ReportWriteResult(bool Success, string Detail, DateTimeOffset CompletedAt);

/// <summary>Detached completion published only after the background writer finishes.</summary>
public sealed class ReportWriteTicket
{
    private ReportWriteResult? result;
    public ReportWriteResult? Result => Volatile.Read(ref result);
    public bool Complete(ReportWriteResult completed) => Interlocked.CompareExchange(ref result, completed, null) == null;
}

/// <summary>Framework-thread scheduling only; performs no serialization, filesystem or game operations.</summary>
public sealed class AutomaticReportState
{
    private bool enabled;
    private bool active;
    private long faultRevision;
    private long finalRevision;
    private long endRevision = -1;
    private long flightFinalRevision = -1;
    private ReportWriteTicket? flight;
    private DateTimeOffset retryBlockedUntil = DateTimeOffset.MinValue;
    private DateTimeOffset nextFaultReportAt = DateTimeOffset.MinValue;
    public static TimeSpan RetryInterval => TimeSpan.FromSeconds(15);
    public bool PendingFinalSave { get; private set; }
    public bool InFlight => flight != null;
    public DateTimeOffset NextAttemptAt { get; private set; } = DateTimeOffset.MinValue;
    public ReportWriteResult? LastResult { get; private set; }

    public void Observe(bool automaticEnabled, bool gameActive, long currentFaultRevision, DateTimeOffset now)
    {
        if (flight?.Result is { } result)
        {
            LastResult = result;
            if (result.Success && flightFinalRevision == finalRevision) PendingFinalSave = false;
            if (result.Success && flightFinalRevision >= endRevision) endRevision = -1;
            retryBlockedUntil = result.Success ? DateTimeOffset.MinValue : now + RetryInterval;
            nextFaultReportAt = now + RetryInterval;
            NextAttemptAt = result.Success && PendingFinalSave && endRevision >= 0 ? now : now + RetryInterval;
            flight = null;
            flightFinalRevision = -1;
        }
        if (!automaticEnabled)
        {
            enabled = active = PendingFinalSave = false;
            endRevision = -1;
            faultRevision = currentFaultRevision;
            return;
        }
        enabled = true;
        var ended = active && !gameActive;
        if (ended || currentFaultRevision > faultRevision)
        {
            PendingFinalSave = true;
            ++finalRevision;
            if (ended) endRevision = finalRevision;
            // Game-end evidence outranks periodic timing. Fault reports coalesce at
            // fifteen seconds and never bypass a failed/busy worker backoff.
            var earliest = endRevision >= 0 ? now : nextFaultReportAt > now ? nextFaultReportAt : now;
            NextAttemptAt = retryBlockedUntil > earliest ? retryBlockedUntil : earliest;
        }
        faultRevision = currentFaultRevision;
        active = gameActive;
    }

    public bool ShouldStart(DateTimeOffset now) => enabled && flight == null && now >= NextAttemptAt && (active || PendingFinalSave);
    public void Track(ReportWriteTicket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        if (flight != null) throw new InvalidOperationException("A report is already in flight.");
        flight = ticket;
        flightFinalRevision = PendingFinalSave ? finalRevision : -1;
    }
    public void DeferFailure(DateTimeOffset now) => NextAttemptAt = retryBlockedUntil = now + RetryInterval;
    public void DeferBusy(DateTimeOffset now)
    {
        var blocked = now + TimeSpan.FromMilliseconds(250);
        if (blocked > retryBlockedUntil) retryBlockedUntil = blocked;
        NextAttemptAt = retryBlockedUntil;
    }
}

public static class AutomaticReportFilter
{
    // Baselines can contain arbitrary UI/chat and are intentionally not an automatic
    // control record. Typed Addon records are filtered separately by their KTG name.
    public static bool AllowsControlKind(string kind) => kind is "key-observation" or "key-read-error"
        or "probe-session" or "plugin-loaded" or "automation-state" or "profile-load"
        or "probe-error" or "framework-error" or "input-cleanup-error" or "auto-snapshot-error"
        or "auto-save-error" or "auto-retention-warning" or "calibration-start" or "backend-selected";
    public static bool IsFaultKind(string kind) => kind is "probe-error" or "framework-error"
        or "input-cleanup-error" or "key-read-error" or "auto-snapshot-error" or "auto-save-error";
}
