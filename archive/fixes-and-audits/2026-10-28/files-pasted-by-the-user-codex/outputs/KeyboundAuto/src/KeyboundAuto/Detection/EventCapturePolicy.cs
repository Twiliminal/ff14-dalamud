namespace KeyboundAuto.Detection;

/// <summary>A detached, immutable view of policy counters. Durations are in milliseconds.</summary>
public sealed record CapturePolicySummary(
    long Frames,
    long CriticalAccepted,
    long BackgroundAccepted,
    long CriticalBudgetRejected,
    long BackgroundBudgetRejected,
    long BackgroundThrottled,
    long Retained,
    long SuppressedDuplicates,
    long RetentionCacheEvictions,
    long BackgroundCacheEvictions,
    long ClockRegressions,
    long InvalidDurations,
    int FrameCriticalAttempts,
    int FrameBackgroundAttempts,
    double FrameCriticalMilliseconds,
    double FrameBackgroundMilliseconds,
    int RetentionCacheCount,
    int BackgroundCacheCount);

/// <summary>
/// Bounded capture and logging policy only. It interprets no game values, signatures,
/// callback discriminators, key codes or gameplay success states.
/// </summary>
public sealed class EventCapturePolicy
{
    public const int CacheCapacity = 128;
    public const int CriticalFrameLimit = 8;
    public const int BackgroundFrameLimit = 1;
    public const double CriticalFrameBudgetMilliseconds = 2;
    public const double BackgroundFrameBudgetMilliseconds = 0.5;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private readonly object sync = new();
    private readonly Dictionary<RetentionKey, RetentionEntry> retained = [];
    private readonly Dictionary<string, AttemptEntry> backgroundAttempts = new(StringComparer.Ordinal);
    private long serial;
    private long frames;
    private long criticalAccepted;
    private long backgroundAccepted;
    private long criticalBudgetRejected;
    private long backgroundBudgetRejected;
    private long backgroundThrottled;
    private long retainedCount;
    private long suppressedDuplicates;
    private long retentionCacheEvictions;
    private long backgroundCacheEvictions;
    private long clockRegressions;
    private long invalidDurations;
    private int frameCriticalAttempts;
    private int frameBackgroundAttempts;
    private double frameCriticalMilliseconds;
    private double frameBackgroundMilliseconds;
    private DateTimeOffset? lastBackgroundObservation;
    private DateTimeOffset? evictedBackgroundGuardUntil;

    /// <summary>Exact case-sensitive names; a prefix or a similarly named addon is background.</summary>
    public static bool IsCritical(string addon) => addon is "KTGInput" or "KTGEWord" or "KTGResult";

    public CapturePolicySummary Summary
    {
        get
        {
            lock (sync)
                return new(frames, criticalAccepted, backgroundAccepted, criticalBudgetRejected,
                    backgroundBudgetRejected, backgroundThrottled, retainedCount, suppressedDuplicates,
                    retentionCacheEvictions, backgroundCacheEvictions, clockRegressions, invalidDurations,
                    frameCriticalAttempts, frameBackgroundAttempts, frameCriticalMilliseconds,
                    frameBackgroundMilliseconds, retained.Count, backgroundAttempts.Count);
        }
    }

    /// <summary>Resets only frame budgets; heartbeat and background throttle history survive.</summary>
    public void BeginFrame()
    {
        lock (sync)
        {
            ++frames;
            frameCriticalAttempts = frameBackgroundAttempts = 0;
            frameCriticalMilliseconds = frameBackgroundMilliseconds = 0;
        }
    }

    /// <summary>
    /// Reserves one attempt before native capture. Call CompleteCapture after the attempt,
    /// including a failed attempt. Background cost never consumes the critical budget.
    /// </summary>
    public bool ShouldCapture(string addon, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(addon);
        lock (sync)
        {
            if (IsCritical(addon))
            {
                if (frameCriticalAttempts >= CriticalFrameLimit
                    || frameCriticalMilliseconds >= CriticalFrameBudgetMilliseconds)
                {
                    ++criticalBudgetRejected;
                    return false;
                }
                ++frameCriticalAttempts;
                ++criticalAccepted;
                return true;
            }

            var backwards = lastBackgroundObservation is { } lastBackground && now < lastBackground;
            lastBackgroundObservation = now;
            if (backwards)
            {
                ++clockRegressions;
                // Wall-clock throttle deadlines from the abandoned timeline are invalid.
                // Reset only background timing, without touching critical quotas or event history.
                backgroundAttempts.Clear();
                evictedBackgroundGuardUntil = null;
            }
            if (backgroundAttempts.TryGetValue(addon, out var previous))
            {
                previous.Serial = ++serial;
                if (now < previous.AttemptedAt)
                {
                    if (!backwards) ++clockRegressions;
                    evictedBackgroundGuardUntil = null;
                }
                else if (now - previous.AttemptedAt < Interval)
                {
                    ++backgroundThrottled;
                    return false;
                }
            }
            else if (evictedBackgroundGuardUntil is { } guard && now < guard)
            {
                // An unknown name may be one of the evicted recent names. Conservatively
                // throttle unknown background names until all evicted attempts can be retried.
                ++backgroundThrottled;
                return false;
            }
            if (frameBackgroundAttempts >= BackgroundFrameLimit
                || frameBackgroundMilliseconds >= BackgroundFrameBudgetMilliseconds)
            {
                ++backgroundBudgetRejected;
                return false;
            }
            if (previous is null)
            {
                if (backgroundAttempts.Count >= CacheCapacity)
                {
                    var oldest = backgroundAttempts.MinBy(pair => pair.Value.Serial).Key;
                    var evictedAt = backgroundAttempts[oldest].AttemptedAt;
                    var guardUntil = evictedAt > DateTimeOffset.MaxValue - Interval
                        ? DateTimeOffset.MaxValue : evictedAt + Interval;
                    if (evictedBackgroundGuardUntil is null || guardUntil > evictedBackgroundGuardUntil)
                        evictedBackgroundGuardUntil = guardUntil;
                    backgroundAttempts.Remove(oldest);
                    ++backgroundCacheEvictions;
                }
                backgroundAttempts.Add(addon, new(now, ++serial));
            }
            else
            {
                previous.AttemptedAt = now;
                previous.Serial = ++serial;
            }
            ++frameBackgroundAttempts;
            ++backgroundAccepted;
            return true;
        }
    }

    /// <summary>
    /// Accounts for the measured native attempt. An invalid duration saturates only its
    /// own class budget, conservatively stopping that class for the rest of the frame.
    /// </summary>
    public void CompleteCapture(string addon, double elapsedMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(addon);
        lock (sync)
        {
            var critical = IsCritical(addon);
            if (!double.IsFinite(elapsedMilliseconds) || elapsedMilliseconds < 0)
            {
                ++invalidDurations;
                if (critical) frameCriticalMilliseconds = Math.Max(frameCriticalMilliseconds, CriticalFrameBudgetMilliseconds);
                else frameBackgroundMilliseconds = Math.Max(frameBackgroundMilliseconds, BackgroundFrameBudgetMilliseconds);
                return;
            }
            // A measured single attempt can exceed a budget; no pre-check can predict it.
            // Preserve actual over-budget measurements for diagnostics. Saturation only
            // prevents a pathological double overflow, not an ordinary budget overrun.
            if (critical)
                frameCriticalMilliseconds = Math.Min(double.MaxValue,
                    frameCriticalMilliseconds + elapsedMilliseconds);
            else
                frameBackgroundMilliseconds = Math.Min(double.MaxValue,
                    frameBackgroundMilliseconds + elapsedMilliseconds);
        }
    }

    /// <summary>
    /// Only critical PostRefresh events with at least three values are deduplicated.
    /// All short critical events and all critical receive-event metadata are retained.
    /// The discriminator is supplied as raw typed data by the caller, without interpretation.
    /// </summary>
    public bool ShouldRetain(string addon, string eventName, int valueCount, string discriminator,
        string signature, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(addon);
        ArgumentNullException.ThrowIfNull(eventName);
        ArgumentNullException.ThrowIfNull(discriminator);
        ArgumentNullException.ThrowIfNull(signature);
        lock (sync)
        {
            if (IsCritical(addon) && (eventName != "PostRefresh" || valueCount < 3))
            {
                ++retainedCount;
                return true;
            }
            var key = new RetentionKey(addon, eventName, discriminator);
            if (retained.TryGetValue(key, out var previous))
            {
                previous.Serial = ++serial;
                var backwards = now < previous.LastSeenAt;
                previous.LastSeenAt = now;
                if (backwards) ++clockRegressions;
                if (backwards || signature != previous.Signature || now - previous.LastRetainedAt >= Interval)
                {
                    previous.Signature = signature;
                    previous.LastRetainedAt = now;
                    ++retainedCount;
                    return true;
                }
                ++suppressedDuplicates;
                return false;
            }
            if (retained.Count >= CacheCapacity)
            {
                var oldest = retained.MinBy(pair => pair.Value.Serial).Key;
                retained.Remove(oldest);
                ++retentionCacheEvictions;
            }
            retained.Add(key, new(signature, now, ++serial));
            ++retainedCount;
            return true;
        }
    }

    private readonly record struct RetentionKey(string Addon, string EventName, string Discriminator);
    private sealed class RetentionEntry(string signature, DateTimeOffset now, long serial)
    {
        public string Signature = signature;
        public DateTimeOffset LastSeenAt = now;
        public DateTimeOffset LastRetainedAt = now;
        public long Serial = serial;
    }
    private sealed class AttemptEntry(DateTimeOffset now, long serial)
    {
        public DateTimeOffset AttemptedAt = now;
        public long Serial = serial;
    }
}
