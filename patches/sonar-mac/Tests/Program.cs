using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;

try
{
    Run(args);
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.GetBaseException().Message);
    return 1;
}

static void Run(string[] args)
{
    if (args.Length != 3 || args[2] is not ("original" or "patched" or "sizes"))
        throw new ArgumentException("Tests <Sonar目录> <卫月目录> original|patched|sizes");

    AssemblyLoadContext.Default.Resolving += (context, name) =>
    {
        foreach (var directory in args.Take(2))
        {
            var path = Path.Combine(directory, name.Name + ".dll");
            if (File.Exists(path)) return context.LoadFromAssemblyPath(Path.GetFullPath(path));
        }
        return null;
    };

    var utils = Assembly.Load("SonarUtils");
    var helper = utils.GetType("SonarUtils.Collections.MacShardCapacity");
    if ((helper == null) != (args[2] == "original"))
        throw new InvalidOperationException("SonarUtils.dll 来源不符");
    if (args[2] == "sizes")
    {
        // Explicitly force the original sizing routine only in this separate control process.
        var stock = Assembly.Load("AG").GetType("AG.PrimeUtils", true)!
            .GetMethod("FindNext", [typeof(int)])!.CreateDelegate<Func<int, int>>();
        var fast = helper!.GetMethod("Next", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<int, int>>();
        int n = 0, checkedSizes = 0;
        do
        {
            int request = checked(n * 2);
            int expected = stock(request);
            if (fast(request) != expected || expected <= n) throw new Exception($"扩容结果不同 {request}");
            n = expected;
            checkedSizes++;
        } while ((long)n * n + n <= int.MaxValue);
        if (checkedSizes != 15 || fast(100) != stock(100)) throw new Exception("扩容回退检查失败");
        Console.WriteLine($"OK {checkedSizes} sizes + fallback");
        return;
    }

    var db = Assembly.Load("Sonar").GetType("Sonar.Data.Database", true)!;
    var lang = db.GetProperty("DefaultLanguage")!;
    lang.SetValue(null, Enum.Parse(lang.PropertyType, "ChineseSimplified"));
    _ = db.GetProperty("Zones")!.GetValue(null);
    var plugin = Assembly.Load("SonarPlugin");
    var provider = plugin.GetType("SonarPlugin.Utility.IndexProvider", true)!;
    var widget = plugin.GetType("SonarPlugin.GUI.IndexSelectionWidget", true)!;
    var counts = new Dictionary<string, int> { ["Zones"] = 61, ["Hunts"] = 207, ["Fates"] = 1536 };
    var sw = Stopwatch.StartNew();
    var indexes = Activator.CreateInstance(provider)!;
    var panel = Activator.CreateInstance(widget, [indexes])!;
    long ready = sw.ElapsedMilliseconds;
    var all = counts.Keys.ToDictionary(k => k, k => provider.GetProperty(k)!.GetValue(indexes)!);
    sw.Stop();
    Console.Error.WriteLine($"{args[2]} widget={ready}ms indexes={sw.ElapsedMilliseconds}ms");

    var display = (Array)widget.GetField("_zones", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(panel)!;
    if (display.Length != counts["Zones"] + 1) throw new Exception("地图选择框条目数错误");
    static uint Id(object item) => (uint)item.GetType().GetProperty("Id")!.GetValue(item)!;
    Console.WriteLine(string.Join(",", display.Cast<object?>().Select(x => x == null ? "-" : Id(x).ToString())));

    foreach (var (key, index) in all)
    {
        var type = index.GetType();
        var table = (IReadOnlyDictionary<string, ImmutableArray<int>>)type.GetProperty("Index")!.GetValue(index)!;
        var rows = (IEnumerable)type.GetProperty("Items")!.GetValue(index)!;
        var ids = rows.Cast<object>().Select(Id).ToArray();
        if (ids.Length != counts[key] || table.Count == 0) throw new Exception(key);
        using var bytes = new MemoryStream();
        using var snapshot = new BinaryWriter(bytes, Encoding.UTF8);
        foreach (var (word, values) in table.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            snapshot.Write(word);
            snapshot.Write(values.Length);
            foreach (int position in values) snapshot.Write(ids[position]);
        }
        foreach (var text in new[] { "", "伊", "库尔札斯", "黑风海", "A", "S", "S 80", "100", "北征之章", "NoMatchTest99999" })
        {
            var hits = (IEnumerable)type.GetMethod("Search")!.Invoke(index, [text])!;
            var result = hits.Cast<object>().Select(Id).ToArray();
            if (text.Length == 0 && !result.SequenceEqual(ids)) throw new Exception("空搜索结果错误");
            snapshot.Write(text);
            snapshot.Write(result.Length);
            foreach (uint id in result) snapshot.Write(id);
        }
        Console.WriteLine($"{key} {ids.Length} {table.Count} {Convert.ToHexString(SHA256.HashData(bytes.ToArray()))}");
    }

    // Four concurrent writers exercise both resize hooks, including insert #7.
    var dict = (IDictionary<int, int>)Activator.CreateInstance(utils
        .GetType("SonarUtils.Collections.ConcurrentDictionarySlim`2", true)!.MakeGenericType(typeof(int), typeof(int)))!;
    var set = (ISet<int>)Activator.CreateInstance(utils
        .GetType("SonarUtils.Collections.ConcurrentHashSetSlim`1", true)!.MakeGenericType(typeof(int)))!;
    const int total = 16000;
    Parallel.For(0, 4, worker =>
    {
        for (int i = worker; i < total; i += 4)
        {
            dict.Add(i, i + 1);
            if (!set.Add(i)) throw new Exception("集合写入失败");
        }
    });
    if (set.Count != total || dict.Count != total) throw new Exception("条目数不一致");
    for (int i = 0; i < total; i++)
        if (dict[i] != i + 1 || !set.Contains(i)) throw new Exception("条目读取失败");
    Console.WriteLine($"OK {total} dictionary + {total} set");
}
