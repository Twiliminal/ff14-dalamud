#if NAVMESH_DATA
using AutoLevel.LimitedJobs;
using DotRecast.Core.Numerics;
using DotRecast.Detour;
using Lumina;
using Lumina.Excel.Sheets;
using Navmesh;
using System.Numerics;

internal static partial class Tests {
    // 离线读取已有地图缓存。大水晶图标下方可能有不连通的屋顶，取附近最大道路网。
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1416",
        Justification = "vnavmesh 的 Windows 标记覆盖整个程序集。此处只调用已在 macOS x64 验证的托管网格查询，不加载插件。")]
    private static void MeshCheck(GameData gd, IEnumerable<Camp> camps, DirectoryInfo cache) {
        var zones = gd.GetExcelSheet<TerritoryType>() ?? throw new InvalidDataException("TerritoryType");
        var markers = gd.GetSubrowExcelSheet<MapMarker>() ?? throw new InvalidDataException("MapMarker");
        int count = 0, maps = 0;
        foreach (var region in camps.GroupBy(c => c.Territory)) {
            var zone = zones.GetRow(region.Key);
            var prefix = zone.Bg.ExtractText().Replace('/','_');
            var file = cache.GetFiles(prefix + "__*.navmesh").OrderBy(f => f.Name.Length)
                .ThenByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (file == null) { Check(false, $"未缓存地图 {region.Key}"); continue; }
            using var input = new BinaryReader(file.OpenRead());
            input.BaseStream.Position = 8;
            var customVersion = input.ReadInt32();
            input.BaseStream.Position = 0;
            var query = new NavmeshQuery(Navmesh.Navmesh.Deserialize(input, customVersion));
            maps++;
            if (region.Key == 153) {
                // 南部林区杂用商人至液化现象。检查真实地面网格上是否存在可达出口。
                var vendor = new Vector3(-167.12083f,9.869229f,-75.724495f);
                var fate = new Vector3(-105.413f,.25f,422.5815f);
                // 直接用 Detour 验证地面路径。角色应站在可交互位置，摊位中心只有靠近距离要求。
                bool HasPath(Vector3 from, Vector3 to, bool interact=false) {
                    var a = query.FindNearestMeshPoly(from,3,3,false);
                    var b = query.FindNearestMeshPoly(to,3,3,false);
                    if (a==0 || b==0) return false;
                    var path = new List<long>();
                    query.MeshQuery.FindPath(a,b,new RcVec3f(from.X,from.Y,from.Z),new RcVec3f(to.X,to.Y,to.Z),
                        new DtQueryDefaultFilter(),ref path,new DtFindPathOption(DtDefaultQueryHeuristic.Default,0,0));
                    if (path.Count==0 || path[0]!=a) return false;
                    if (path[^1]==b) return true;
                    return interact && query.FindNearestPointOnMeshPoly(to,path[^1]) is { } end &&
                        MathF.Abs(end.Y-to.Y)<=2 && new Vector2(end.X-to.X,end.Z-to.Z).LengthSquared()<=25;
                }
                var respawn = new Vector3(-229.9895f,21.523434f,362.17532f);
                var stall = new Vector3(-163.625f,10,-79.375f);
                var approach = new Vector3(-169.92998f,9.845551f,-73.264404f);
                Check(HasPath(respawn,stall,interact:true), "the cached merchant position can be approached within GBR interaction range");
                Check(HasPath(respawn,approach) && HasPath(approach,vendor) && HasPath(respawn,vendor),
                    "South Shroud ground routes reach the observed approach and actual purchase position");
                var exits = Enumerable.Range(0,8).Select(i => GroundDeparture.Candidate(vendor,fate,i,
                    (p,xz,y) => query.FindNearestPointOnMesh(p,xz,y,false)))
                    .Where(p => p.HasValue && HasPath(vendor,p.Value)).ToArray();
                Check(exits.Length>0, "South Shroud merchant has a complete ground departure");
                Console.WriteLine($"South Shroud merchant · {exits.Length} reachable exits, first {exits.FirstOrDefault()}");
            }
            if (region.Key == 138) {
                // 决战德内维尔。卡在原牛攻击边缘的实际位置与斜坡上目标的最终位置。
                var from = new Vector3(439.48f,-3.94f,224.16f);
                var to = new Vector3(442.22f,-2.37f,217.24f);
                var start = query.FindNearestMeshPoly(from,3,3,false);
                var end = query.FindNearestMeshPoly(to,3,3,false);
                Check(start != 0 && end != 0 && query.FindReachableMeshPolys(start).Contains(end) &&
                    query.FindNearestPointOnMesh(to,3,3,false) is { } goal && Vector3.Distance(goal,to) < 2,
                    "Western La Noscea slope approach is on reachable ground");
            }
            if (region.Key == 152) {
                // 东部林区。用降落前的来路、受击地面位置和不同滞空高度复核备用落点。
                var from = new Vector3(-186.03845f,-1.1394953f,167.88875f);
                var floor = new Vector3(-137.8356f,-1.6134f,171.2734f);
                var source = query.FindNearestMeshPoly(from,3,3,false);
                var network = query.FindReachableMeshPolys(source);
                // 九九藤蔓。角色实际高度低于斜坡网格，PointOnFloor 可能返回地图底层。
                var approach = new Vector3(-57.771755f,16.349022f,5.1838965f);
                foreach (var here in new[]{new Vector3(-38.96f,7.03f,411.57f),new Vector3(-38.9463f,7.0423f,411.5994f)}) {
                    var flat = FieldFlight.Alternate(here,approach,(p,r)=>query.FindPointOnFloor(p,r,false),
                        p=>query.FindNearestPointOnMesh(p,1,1,false));
                    Check(flat is { } alt && network.Contains(query.FindNearestMeshPoly(alt,1,1,false)) &&
                        Math.Abs(alt.Y-here.Y)<.8f && Vector3.Distance(here,alt) is > 2.2f and < 6 &&
                        alt.Z<here.Z-2, $"East Shroud slope avoids the lowest mesh: {here} to {flat}");
                }
                foreach (float offset in new[]{0f,.2f,.5f,1f,1.8f,2.15f}) {
                    var here = floor + offset * Vector3.UnitY;
                    var alternative = FieldFlight.Alternate(here,from,(p,r)=>query.FindPointOnFloor(p,r,false),
                        p=>query.FindNearestPointOnMesh(p,1,1,false));
                    Check(alternative is { } landing && network.Contains(query.FindNearestMeshPoly(landing,1,1,false))
                        && Vector3.Distance(landing,floor) is > 2.2f and < 6,
                        $"East Shroud alternate landing from {here}, got {alternative}");
                }
            }
            if (region.Key == 141) {
                var camp = LimitedPlan.Wild.Single(e => e.Name == 317 && e.Site.Territory == 141).Site.Position;
                Check(query.FindNearestPointOnMesh(camp, 3, 5, false) is { } valley &&
                    Vector3.Distance(valley,new(-216,-31,104)) < 1, "Central Thanalan valley landing");
                var edge = new Vector3(-223.22f,-18.43f,77);
                Check(FieldFlight.GroundBelow(edge,(p,r)=>query.FindPointOnFloor(p,r,false)) is { } below &&
                    edge.Y - below.Y is > 2 and < 15 && Vector3.Distance(edge,below)<16,
                    "reachable floor under Central Thanalan ledge");
            }
            var map = zone.Map.Value;
            foreach (var group in region.GroupBy(c => c.Aetheryte)) {
                var marker = markers.GetRow(map.MapMarkerRange).First(p => p.DataType == 3 && p.DataKey.RowId == group.Key);
                var scale = 100f / map.SizeFactor;
                var center = new Vector3((marker.X - 1024) * scale, 0, (marker.Y - 1024) * scale);
                var networks = new List<HashSet<long>>();
                foreach (var poly in query.FindIntersectingMeshPolys(center, new(16, 2048, 16), false))
                    if (networks.All(n => !n.Contains(poly))) networks.Add(query.FindReachableMeshPolys(poly));
                var roads = networks.MaxBy(n => n.Count);
                foreach (var camp in group) {
                    // 参数和 NearestPointReachable 相同，复核实际寻路采用的默认终点也在这条路网上。
                    var pos = query.FindNearestPointOnMesh(camp.Position, 3, 3, false);
                    Check(roads != null && pos is { } ground && camp.Accepts(ground) &&
                        roads.Contains(query.FindNearestMeshPoly(ground, 3, 3, false)) &&
                        roads.Contains(query.FindNearestMeshPoly(ground)), $"道路不连通 {camp.Label}");
                    count++;
                }
            }
        }
        Console.WriteLine($"Navigation caches checked · {maps} zones, {count} destinations");
    }
}
#endif
