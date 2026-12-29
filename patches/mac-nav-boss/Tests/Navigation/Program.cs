// Read-only replay against the local CN installation. No game login or plugin startup.
using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using MappingTheRealm.Ground.Search;
using MappingTheRealm.IO;

const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
try
{
    if (args.Length != 2 && !(args.Length == 3 && args[2] == "--check-updates"))
        throw new ArgumentException("Usage: Navigation <CN data root> <CharacterEntry DLL directory> [--check-updates]");
    var root = Path.GetFullPath(args[0]);
    var libraries = Path.GetFullPath(args[1]);
    var installed = Path.Combine(root, "installedPlugins");
    var mtr = Directory.EnumerateDirectories(Path.Combine(installed, "MappingTheRealm"))
        .Single(d => File.Exists(Path.Combine(d, "MappingTheRealm.json")));
    var version = Version.Parse(Path.GetFileName(mtr));
    if (version != new Version(2, 0, 0, 2) && version != new Version(2, 0, 0, 6))
        throw new InvalidDataException("Expected MTR 2.0.0.2 or 2.0.0.6.");
    AssemblyLoadContext.Default.Resolving += (ctx, name) =>
    {
        foreach (var dir in new[] { mtr, libraries })
        {
            var file = Path.Combine(dir, name.Name + ".dll");
            if (File.Exists(file)) return ctx.LoadFromAssemblyPath(file);
        }
        return null;
    };
    CheckOrder(installed, args.Length == 3);
    CheckMesh(Path.Combine(root, "pluginConfigs", "MappingTheRealm", "Navigation", "meshcache"), version);
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine(e.GetBaseException().Message);
    return 1;
}

static void CheckOrder(string installed, bool checkUpdates)
{
    var dalamud = Assembly.Load("Dalamud");
    var manifest = dalamud.GetType("Dalamud.Plugin.Internal.Types.Manifest.LocalPluginManifest", true)!;
    var def = dalamud.GetType("Dalamud.Plugin.Internal.Types.PluginDef", true)!;
    var read = manifest.GetMethod("Load", All)!;
    var sorter = def.GetMethod("Sorter", All)!;
    var create = def.GetConstructors(All).Single(c => c.GetParameters().Length == 3);
    var targets = new HashSet<Guid>();
    var rows = new List<(string Name, object Plugin)>();
    foreach (var dir in new DirectoryInfo(installed).EnumerateDirectories())
    {
        // Parse with the installed loader. Do not execute the plugins.
        var versions = dir.EnumerateDirectories().Select(d => new FileInfo(Path.Combine(d.FullName, dir.Name + ".json")))
            .Where(f => f.Exists).Select(f => (File: f, Manifest: read.Invoke(null, [f])!)).ToList();
        if (versions.Count == 0) continue;
        var (file, data) = versions.MaxBy(v => (Version)manifest.GetProperty("AssemblyVersion", All)!.GetValue(v.Manifest)!);
        var dll = new FileInfo(Path.ChangeExtension(file.FullName, "dll"));
        var instance = create.Invoke([dll, data, null]);
        var name = (string)manifest.GetProperty("InternalName", All)!.GetValue(data)!;
        if (name is "MappingTheRealm" or "BOCCHI")
            targets.Add((Guid)manifest.GetProperty("WorkingPluginId", All)!.GetValue(data)!);
        rows.Add((name, instance));
    }
    rows.Sort((a,b) => (int)sorter.Invoke(null, [a.Plugin, b.Plugin])!);
    var names = rows.Select(r => r.Name).ToList();
    Console.WriteLine($"Dalamud {dalamud.GetName().Version} ({names.Count}): {string.Join(" ", names)}");
    var sonar = names.IndexOf("SonarPlugin");
    var nav = names.IndexOf("MappingTheRealm");
    if (!(sonar >= 0 && sonar < nav && nav < names.IndexOf("BOCCHI")))
        throw new InvalidDataException("Unexpected Sonar / MappingTheRealm / BOCCHI order.");
    if (!checkUpdates) return;
    var config = Path.Combine(installed, "..", "dalamudConfig.json");
    using var document = JsonDocument.Parse(File.ReadAllBytes(config));
    var prefs = document.RootElement.GetProperty("PluginAutoUpdatePreferences").GetProperty("$values");
    var type = dalamud.GetType("Dalamud.Configuration.Internal.AutoUpdatePreference", true)!;
    var converter = Assembly.Load("Newtonsoft.Json").GetType("Newtonsoft.Json.JsonConvert", true)!;
    var readArray = converter.GetMethod("DeserializeObject", [typeof(string), typeof(Type)])!;
    var rules = (Array)readArray.Invoke(null, [prefs.GetRawText(), type.MakeArrayType()])!;
    if (targets.Count != 2 || targets.Contains(Guid.Empty))
        throw new InvalidDataException("Invalid plugin identifiers.");
    foreach (var id in targets)
    {
        var rule = rules.Cast<object>().Single(p => (Guid)type.GetProperty("WorkingPluginId")!.GetValue(p)! == id);
        if (type.GetProperty("Kind")!.GetValue(rule)?.ToString() != "NeverUpdate")
            throw new InvalidDataException("Missing auto-update protection.");
    }
    Console.WriteLine("MappingTheRealm / BOCCHI: NeverUpdate");
}

static void CheckMesh(string cache, Version version)
{
    var asm = Assembly.Load("MappingTheRealm");
    if (asm.GetName().Version != version)
        throw new InvalidDataException("MTR folder / assembly version mismatch.");
    var tiles = asm.GetType("MappingTheRealm.Navigation.Terrain.GroundTiles", true)!;
    var reuse = asm.GetType("MappingTheRealm.Navigation.Terrain.TileReuse", true)!;
    var settings = tiles.GetField("Settings", All)!.GetValue(null)!;
    var seam = (float)settings.GetType().GetProperty("SeamHeightTolerance", All)!.GetValue(settings)!;
    foreach (var (id, area, count) in new[] { (1346u, "o6b2", 1024), (1252u, "o6b1", 1024), (1278u, "o6e1", 30) })
    {
        var path = Directory.EnumerateFiles(cache, $"*{area}*.ground").Single();
        using var zone = ZoneFile.Open(File.OpenRead(path));
        using var jumps = TileLayerFile.Open(File.OpenRead(path + "jumps"));
        using var index = File.OpenRead(path + "tiles");
        var h = zone.Header;
        if (h.Territory != id || !h.Equals(tiles.GetMethod("Header", All)!.Invoke(null, [id, h.SceneHash])) ||
            !jumps.Header.Equals(tiles.GetMethod("TransferHeader", All)!.Invoke(null, [id, jumps.Header.SceneHash])))
            throw new InvalidDataException($"Cache builder or zone mismatch: {area}");
        var entries = (IDictionary)reuse.GetMethod("ReadEntries", All)!.Invoke(null, [index])!;
        Func<(int,int),bool> include = _ => true;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        object?[] parameters = [path, zone, entries, include, true, jumps, 8, timeout.Token, false, 0];
        var read = (IDictionary)tiles.GetMethod("ReadCached", All)!.Invoke(null, parameters)!;
        if (entries.Count != count || read.Count != count || parameters[8] is not true || parameters[9] is not 0)
            throw new InvalidDataException($"Incomplete tiles or transfers: {area}");
        Console.WriteLine($"{id}: {read.Count} cached tiles, jumps OK");
        if (id == 1346) CheckWalks(path, h, seam, timeout.Token);
    }
}

static void CheckWalks(string file, ZoneFileHeader header, float seam, CancellationToken token)
{
    // Use walkable points beside aetherytes, not their solid centers. These legs exclude teleports.
    var spawn = new Vector3(907.13f, 259.99f, 907.1f);
    var camp = new Vector3(884, 258.5f, 884);
    var crossing = new Vector3(893, 258.5f, 893);
    var center = new Vector3(-11.364f, 1.88549f, -38.512f);
    var goal = new Vector3(28.1f, 4, -16.7f);
    var northWest = new Vector3(-386.073f, 39.20197f, -438.02f);
    var west = new Vector3(-512, 42, -389);
    var legs = new[] { (spawn,camp), (camp,spawn), (center,goal), (goal,center),
        (northWest,west), (west,northWest), (spawn,crossing), (crossing,camp) };
    var search = new RemoteGround(true);
    foreach (var (a,b) in legs)
    {
        var result = search.Measure(file, header, seam, a, b, false, token);
        if (result.Length is not float length || !(length > 0 && float.IsFinite(length)) ||
            result.Points is not { Length: >= 2 } points || Vector3.Distance(points[^1], b) > 1)
            throw new InvalidDataException($"No complete walk: {a} -> {b}");
    }
    Console.WriteLine($"North Horn: {legs.Length} walks OK");
}
