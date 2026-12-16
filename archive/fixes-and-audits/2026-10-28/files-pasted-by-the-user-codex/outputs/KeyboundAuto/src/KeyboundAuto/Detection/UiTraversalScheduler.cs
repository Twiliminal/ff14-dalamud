namespace KeyboundAuto.Detection;

/// <summary>Breadth-first traversal with fair, lazy component groups at each depth.</summary>
internal sealed class UiTraversalScheduler<T> : IDisposable
{
    private readonly SortedDictionary<int, Queue<IEnumerator<T>>> levels = new();
    public int? NextDepth => levels.Count == 0 ? null : levels.First().Key;

    public void AddGroup(int depth, IEnumerable<T> values)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        if (!levels.TryGetValue(depth, out var groups)) levels.Add(depth, groups = new());
        groups.Enqueue(values.GetEnumerator());
    }

    // A hidden clone's lazy descendants must never be enumerated, even to determine
    // their count. Skipping this known-hidden scope is not a diagnostic cap failure.
    public bool AddVisibleGroup(int depth, bool visible, IEnumerable<T> values)
    {
        if (!visible) return false;
        AddGroup(depth, values);
        return true;
    }

    public bool TryTake(int depth, out T value)
    {
        value = default!;
        if (NextDepth != depth || !levels.TryGetValue(depth, out var groups)) return false;
        while (groups.Count > 0)
        {
            var group = groups.Dequeue();
            if (!group.MoveNext()) { group.Dispose(); continue; }
            value = group.Current;
            groups.Enqueue(group);
            return true;
        }
        levels.Remove(depth);
        return false;
    }

    public static IOrderedEnumerable<TNode> VisibleFirst<TNode>(IEnumerable<TNode> nodes,
        Func<TNode, bool> visible, Func<TNode, uint> nodeId) => nodes.OrderByDescending(visible).ThenBy(nodeId);

    public void Dispose()
    {
        foreach (var groups in levels.Values)
            foreach (var group in groups) group.Dispose();
        levels.Clear();
    }
}
