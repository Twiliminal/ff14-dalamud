using System;
using System.Collections.Generic;
using System.Numerics;

namespace AutoCollect.LimitedJobs;

internal readonly record struct Specimen(int Level, uint Name, Camp Site) {
    public int Species => LimitedPlan.Species(Site.Territory, Name);
}

internal static partial class LimitedPlan {
    // 只列野外可抵达的目标，ID 已和国服 BNpcName 对照。坐标是搜索中心，不当作精确刷新点。
    internal static readonly Specimen[] Wild = [
        new(1,37,new(148, 3, "松鼠", new(79.65f, 8.01f, -226.02f))), new(9,120,new(148, 3, "变色龙", new(461, 19.45f, -69))),
        new(10,10,new(148, 3, "凶蛛蝎", new(-89, 2.52f, -144))), new(10,22,new(148, 3, "小红花", new(71, -24.76f, 231))),
        new(14,7466,new(148, 3, "死魂", new(-74, -27.83f, 276))),
        new(3,392,new(134, 52, "迷途羊羔", new(56, 50.5f, 196))), new(4,640,new(134, 52, "陆鱼", new(-71.5f, 38.75f, 80.25f))),
        new(4,401,new(134, 52, "跳蜥幼体", new(-24, 47.17f, -74))), new(5,405,new(134, 52, "小蔓德拉", new(76, 66.11f, -174))),
        new(8,358,new(134, 52, "负伤原牛", new(-149, 45.98f, -199))), new(10,561,new(134, 52, "巨型陆蟹", new(-324, 14.94f, -324))),
        new(5,5,new(154, 7, "奥猴", new(271, -21.11f, 131))), new(4,393,new(135, 10, "渡渡鸟", new(311, 50.1f, -9))),
        new(4,349,new(135, 10, "河蟾蜍", new(176, 32.43f, 76))), new(7,364,new(135, 10, "洞穴蝙蝠", new(226, 72.46f, -274))),
        new(12,354,new(135, 10, "无苔古菩猩猩", new(76, 49.47f, 126))),
        new(6,276,new(140, 17, "锈蚀矿爬虫", new(26, 54.89f, 306))), new(6,299,new(140, 17, "筑巢秃鹫", new(-24, 45.33f, 176))),
        new(13,636,new(140, 17, "薄壳蟹", new(-274, 16.53f, -224))), new(3,287,new(140, 17, "仙人掌", new(326, 67.4f, 176))),
        new(12,244,new(140, 17, "巨龟", new(256, 53.73f, 121))), new(14,635,new(140, 17, "船菊石", new(-224, 15, -324))), new(1,632,new(141, 53, "大黄蜂", new(-74.06f, -6.15f, 176.06f))),
        new(7,317,new(141, 53, "盗墓魔石精", new(-216, -31, 104))), new(16,644,new(138, 14, "螳螂杀手", new(26, -22.75f, 76))),
        new(16,1181,new(138, 14, "罗斯利特鹈鹕", new(121, -15.78f, 101))), new(30,341,new(137, 11, "碧企鹅", new(386, 18.11f, 681))),
        new(33,639,new(137, 11, "蜂鸟", new(426, 37.31f, 126)))
    ];
}

internal sealed partial class LimitedSession {
    private readonly HashSet<int> _visited = [];
    private Specimen? _specimen;
    private long _searchSince;

    private bool VisitSpecies(FieldState f) {
        if (_specimen is { } old && (f.Known & (1UL << old.Species)) != 0) {
            _specimen = null;
            _preferred = 0;
            _searchSince = 0;
        }
        if (_specimen == null) {
            var distance = float.MaxValue;
            foreach (var entry in LimitedPlan.Wild) {
                if (entry.Level > f.Effective || _visited.Contains(entry.Species) ||
                    (f.Known & (1UL << entry.Species)) != 0) continue;
                var remote = entry.Site.Territory != f.Zone;
                // 顺路捕获只走当前图，勾选补图鉴才为缺少的种类传送。先把同一区域搜完。
                if (remote && (!_options.Tour || !_options.Travel || f.Level < 3 || !_game.Unlocked(entry.Site.Aetheryte) ||
                    _travelAt > 0 && f.Now - _travelAt < 45000)) continue;
                var above = entry.Site.Position;
                var d = remote ? 5000 + entry.Species : Vector2.Distance(
                    new(f.Position.X, f.Position.Z), new(above.X, above.Z));
                if (!_options.Tour && d > 110 || d >= distance) continue;
                distance = d;
                _specimen = entry;
            }
        }
        if (_specimen is not { } spec) { _preferred = 0; return false; }
        if (!InCampZone(f, spec.Site)) return true;
        _preferred = spec.Name;
        Status = $"搜索{spec.Site.Label}";
        foreach (var target in f.Targets) {
            if (target.Name == spec.Name && target.Fate == 0 && target.Free && target.Level <= f.Effective &&
                target.Range(f.Position) <= 62 && _ignore.GetValueOrDefault(target.Id) <= f.Now) {
                if (_searchSince == 0) _searchSince = f.Now;
                if (f.Now - _searchSince < 45000 && Fight(f, 0)) return true;
            }
        }
        if (Ground(spec.Site, out var point)) {
            var result = Approach(f, point, 8);
            if (result == MoveResult.Waiting || !Running) return true;
            if (result == MoveResult.Arrived) {
                if (_searchSince == 0) _searchSince = f.Now;
                if (f.Now - _searchSince < 15000) return true;
            }
        }
        _game.Note($"{spec.Site.Name} 暂未确认收录，跳过此点");
        _visited.Add(spec.Species);
        _specimen = null;
        _preferred = 0;
        _searchSince = 0;
        return true;
    }
}
