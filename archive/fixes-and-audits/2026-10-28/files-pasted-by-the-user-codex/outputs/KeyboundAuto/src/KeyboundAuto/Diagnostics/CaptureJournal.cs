namespace KeyboundAuto.Diagnostics;

public enum JournalLane { CriticalSnapshots, CriticalEvents, General, Control }

/// <summary>
/// Bounded, thread-safe diagnostic retention. General HUD traffic cannot evict target
/// observations or control records. Repetition is preserved; caller-side rate limits
/// and semantic filtering must not be confused with retention drops counted here.
/// </summary>
public sealed class CaptureJournal
{
    public const int TotalCapacity = 600;
    private sealed record Entry(long Order, DebugRecord Record);
    private readonly object sync = new();
    private readonly Dictionary<JournalLane, Queue<Entry>> lanes = Enum.GetValues<JournalLane>()
        .ToDictionary(lane => lane, _ => new Queue<Entry>());
    private readonly Dictionary<JournalLane, long> dropped = Enum.GetValues<JournalLane>()
        .ToDictionary(lane => lane, _ => 0L);
    private long nextOrder;

    public static int CapacityFor(JournalLane lane) => lane switch
    {
        JournalLane.CriticalSnapshots => 280,
        JournalLane.CriticalEvents => 200,
        JournalLane.General => 80,
        JournalLane.Control => 40,
        _ => throw new ArgumentOutOfRangeException(nameof(lane), lane, "Unknown journal lane."),
    };

    public int Total { get { lock (sync) return lanes.Values.Sum(queue => queue.Count); } }

    /// <summary>Detached count snapshot; later journal writes do not change this dictionary.</summary>
    public IReadOnlyDictionary<JournalLane, int> Counts
    {
        get { lock (sync) return lanes.ToDictionary(pair => pair.Key, pair => pair.Value.Count); }
    }

    /// <summary>Cumulative per-lane retention evictions. These are separate from capture/rate-limit drops.</summary>
    public IReadOnlyDictionary<JournalLane, long> DroppedByLane
    {
        get { lock (sync) return new Dictionary<JournalLane, long>(dropped); }
    }

    public void Add(DebugRecord record, JournalLane lane)
    {
        ArgumentNullException.ThrowIfNull(record);
        var capacity = CapacityFor(lane);
        lock (sync)
        {
            var queue = lanes[lane];
            queue.Enqueue(new(checked(nextOrder++), record));
            if (queue.Count <= capacity) return;
            queue.Dequeue();
            dropped[lane] = checked(dropped[lane] + 1);
        }
    }

    /// <summary>
    /// Detached array ordered by timestamp and then original insertion order. Records
    /// are immutable containers; the caller owns making their Data detached/immutable.
    /// </summary>
    public DebugRecord[] Snapshot()
    {
        lock (sync)
            return lanes.Values.SelectMany(queue => queue).OrderBy(entry => entry.Record.Time)
                .ThenBy(entry => entry.Order).Select(entry => entry.Record).ToArray();
    }
}
