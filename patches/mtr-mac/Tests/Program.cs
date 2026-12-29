// Exercise actual patched code without loading a player, logging in, or writing meshes.
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using MappingTheRealm.Geometry;
using MappingTheRealm.Ground;
using MappingTheRealm.IO;

if (args.Length != 2) throw new ArgumentException("Check patched-dir dalamud-dir");
AssemblyLoadContext.Default.Resolving += (ctx, name) =>
{
    foreach (var dir in args)
    {
        var file = Path.Combine(Path.GetFullPath(dir), name.Name + ".dll");
        if (File.Exists(file)) return ctx.LoadFromAssemblyPath(file);
    }
    return null;
};
Replay.Run();

static class Replay
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const string Marker = "MacNavigationTerritory";
    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }
    static MethodInfo Prepare(Type type, string name, int count)
    {
        var m = type.GetMethods(All).Single(m => m.Name == name && m.GetParameters().Length == count);
        RuntimeHelpers.PrepareMethod(m.MethodHandle);
        return m;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Run()
    {
        var assembly = Assembly.Load("MappingTheRealm");
        Type Terrain(string type) => assembly.GetType("MappingTheRealm.Navigation.Terrain." + type, true)!;
        var tiles = Terrain("GroundTiles");
        var manager = Terrain("GroundMeshManager");
        var build = Prepare(tiles,"MacBuildForZone",6);
        var original = Prepare(tiles,"BuildMesh",5);
        var header = Prepare(tiles,"Header",2);
        var walks = Prepare(Terrain("GroundRoutes"),"FindWalkOffs",8);
        var snap = Terrain("MeshSnapshot").GetConstructors(All).Single(c => c.GetParameters().Length == 7);
        RuntimeHelpers.PrepareMethod(snap.MethodHandle);
        Prepare(manager,"Start",9);
        Prepare(manager,"Work",2);
        var assign = Prepare(manager,"MacAssignLiveCache",2);
        var live = tiles.GetNestedTypes(All).SelectMany(t=>t.GetMethods(All))
            .Single(m=>m.Name.StartsWith("<RebuildTouched>") && m.Name.EndsWith("b__0"));
        RuntimeHelpers.PrepareMethod(live.MethodHandle);
        var fringe = Prepare(typeof(PointLocator).Assembly.GetType("MappingTheRealm.Ground.Build.SampleGrid",true)!,"Fringe",15);
        var session = RuntimeHelpers.GetUninitializedObject(manager.GetNestedType("Session",All)!);
        var cache = Activator.CreateInstance(tiles.GetNestedType("LiveCache",All)!,true)!;
        session.GetType().GetField("Territory",All)!.SetValue(session,1345u);
        assign.Invoke(null,[session,cache]);
        Require((uint)cache.GetType().GetField(Marker,All)!.GetValue(cache)! == 1345u,"Live zone");
        assign.Invoke(null,[session,null]);
        Require(session.GetType().GetField("LiveCache",All)!.GetValue(session)==null,"Null live cache");
        ulong Hash(uint zone) => ((ZoneFileHeader)header.Invoke(null,[zone,123UL])!).BuilderHash;
        Require(Hash(1252)==Hash(1346) && Hash(1278)==Hash(1346) && (Hash(1345)^Hash(1346))==0x4D54524D41430001UL,
            "Unexpected cache hash");
        Console.WriteLine("JIT, live updates and zone-specific cache header OK");

        var collision = new CollisionSoup.Builder();
        void Floor(float x, float y, float end)
        {
            collision.Add(new(x,y,2),new(x,y,30),new(end,y,30));
            collision.Add(new(x,y,2),new(end,y,30),new(end,y,2));
        }
        Floor(2,7,20);
        Floor(22,1,60);
        var soup = collision.Build((BodyParams)tiles.GetField("Body",All)!.GetValue(null)!);
        var reference = (NavTile)original.Invoke(null,[soup,0,0,CancellationToken.None,0L])!;
        // The same columns enter the full edge pass outside 1345. Normal empty terrain
        // produces a precomputed Connectivity. The factory lets TileBuilder build it.
        var body = (BodyParams)tiles.GetField("Body",All)!.GetValue(null)!;
        var queries = new BodyQueries(soup,new CollisionBvh(soup),body);
        var settings = tiles.GetField("Settings",All)!.GetValue(null)!;
        foreach (var zone in new uint[]{1345,1252,1346})
        {
            queries.MacNavigationTerritory=zone;
            var result=(ITuple)fringe.Invoke(null,[queries,body,settings,-1,-1,8,-55f,-55f,-5f,15f,
                new int[65],Array.Empty<float>(),Array.Empty<bool>(),Array.Empty<Vector2>(),CancellationToken.None])!;
            Require(result[0]!=null && (result[1]==null)==(zone==1345),"Wrong edge pass");
        }
        Console.WriteLine("Factory fringe guard and two controls OK");
        var high = new Vector3(5,7,8);
        var low = new Vector3(46,1,8);
        foreach(var zone in new uint[]{1345,1346,1252,1345})
        {
            var tile = (NavTile)build.Invoke(null,[soup,0,0,CancellationToken.None,0L,zone])!;
            Require(tile.PolyCount>0,"No ground");
            if(zone != 1345) Require(tile.PolyCount==reference.PolyCount,"Changed ordinary build");
            var world = NavWorld.Unlinked(tile);
            var locator = new PointLocator(world);
            snap.Invoke([1UL,zone,world,locator,1,1,null]);
            Require(locator.MacNavigationTerritory==zone,"Wrong locator");
            Require(locator.Locate(high)!=-1 && locator.Locate(low)!=-1,"Missing floors");
            int near=0;
            Func<Aabb,BodyQueries?> check = _ => {near++;return null;};
            object? Search(Vector3 from,Vector3 to,CancellationToken token) =>
                walks.Invoke(null,[world,locator,check,from,to,Array.Empty<(Vector2,Vector2)>(),9f,token]);
            Search(new(16,7,8),new(26,1,8),CancellationToken.None);
            Require(near==1,"Local descent skipped");
            // A cancelled token distinguishes entering the global search from a simple path miss.
            bool entered=false;
            try { Require(Search(high,low,new CancellationToken(true))==null,"Bogus route"); }
            catch(TargetInvocationException e) when (e.InnerException is OperationCanceledException) {entered=true;}
            Require(entered==(zone!=1346),"Wrong global search");
            Console.WriteLine($"{zone}: {tile.PolyCount} polygons, both floors, local=on, global={entered}");
        }
    }
}
