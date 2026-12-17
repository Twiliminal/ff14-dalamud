namespace QstPriority;

// NormalQuests slots are reused. A slot number or a higher quest ID is not a timestamp.
internal sealed class Journal
{
    private ushort[]? previous;
    public void Reset() => previous = null;

    public int Observe(ReadOnlySpan<ushort> ids, Span<ushort> added)
    {
        if (previous == null || previous.Length != ids.Length)
        {
            previous = ids.ToArray();
            return 0;
        }
        if (ids.SequenceEqual(previous)) return 0;
        int count = 0;
        foreach (var id in ids)
            if (id != 0 && !previous.AsSpan().Contains(id) && !added[..count].Contains(id))
                added[count++] = id;
        ids.CopyTo(previous);
        return count;
    }

    public static bool CanResume(bool previousComplete, bool nextReady) => previousComplete && nextReady;

    public static bool Remember(List<string> saved, string item)
    {
        if (saved.Count > 0 && saved[0] == item) return false;
        saved.RemoveAll(s => s == item);
        saved.Insert(0, item);
        return true;
    }

    public static readonly ushort[] Hildibrand = [
        1204,1205,1206,1207,1315,1316,1317,1318,1438,1439,1440,1441,166,202,203,204,490,491,492,493,502,
        2226,2227,2228,2229,2369,2370,2371,2372,3008,3020,3021,3094,3095,3150,3151,3167,3168,
        4542,4543,4641,4642,4718,4719,4754,4755,4799,4800,5192,5295,5296,5378,5379,5446,5447,5481,5482
    ];
}
