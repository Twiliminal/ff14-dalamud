using System;
using System.Collections.Generic;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

// 只保存值，游戏对象和指针不得跨帧保存。所有计时用 TickCount64。
internal readonly record struct Camp(uint Territory, uint Aetheryte, string Name, Vector3 Position) {
    // 此表所选地图偏移均为 0。与 Dalamud MapUtil 的国服 X/Z 换算互逆。
    internal float Origin => 1f + 2048f / (Territory is >= 397 and <= 402 ? 95 : 100);
    internal float X => Position.X * .02f + Origin;
    internal float Y => Position.Z * .02f + Origin;
    // 营地存实际三维坐标。只接受当前网格中邻近的可达点，避免从高空向下误选树冠或屋顶。
    internal bool Accepts(Vector3 floor) => Vector3.DistanceSquared(Position, floor) <= 16;
    internal string Label => $"{Name}  X{X:0.#} Y{Y:0.#}";
}

internal readonly record struct FieldEvent(ushort Id, int Level, int MaxLevel, long Seconds,
    int Progress, float Distance, bool Bonus, uint MapIcon, int Players = 0) {
    internal const uint Slay = 60501, Boss = 60502, Defend = 60504;
    internal static uint CombatIcon(uint map, uint icon) => map != 0 ? map : icon switch {
        60721 => Slay, 60722 => Boss, 60724 => Defend, _ => 0
    };

    // 国服防卫战为规则 4，护送为规则 3。仅参加不要求物品和任务前置的普通防卫战。
    internal static bool SimpleDefense(uint rule, uint required, uint turnIn, uint eventItem, uint quest) =>
        rule == 4 && required == 0 && turnIn == 0 && eventItem == 0 && quest == 0;

    // 青魔单练避开单挑首领。受挫后只打低一级以上的歼灭战，低等级保留新手活动。
    internal bool ForBlue(int level, bool cautious) =>
        (MapIcon == Slay || !cautious && MapIcon == Defend) &&
        (Level <= (cautious && level > 4 ? level - 1 : level) ||
            level <= 2 && Level == 3 && Id is 183 or 227);

    // 首领和防卫限同级及以下，优先歼灭。保留路程和剩余时间的限制。
    internal double Score(int level) {
        // 出生地图最低的歼灭战是 3 级。只对这两场新手歼灭战放宽 1 级的上限。
        int ceiling = MapIcon is Boss or Defend ? level :
            level == 1 && Id is 183 or 227 && Level == 3 ? 3 : level + 1;
        if (Id == 0 || MapIcon is not (Slay or Boss or Defend) || Level < 1 || MaxLevel < Level ||
            Level > ceiling || Level < level - 7 || Progress is < 0 or >= 92 ||
            !float.IsFinite(Distance) || Distance < 0 || Seconds < 60 + Distance / 5)
            return double.NegativeInfinity;
        return (Bonus ? 35 : 0) - (MapIcon switch { Boss => 18, Defend => 12, _ => 0 }) + Math.Min(Players, 4) * 4 - Math.Abs(Level - level) * 7
            - Distance / 18 - Math.Max(0, Progress - 50) * 0.6 - (MaxLevel < level ? 5 : 0);
    }
}

internal readonly record struct Board(uint Territory, uint Content, int Level, int ItemLevel, int Pets, string Name) {
    internal static readonly Board First = new(1339, 56001, 30, 25, 15, "第一盘");
    internal static readonly Board Second = new(1340, 56002, 40, 35, 20, "第二盘");

    internal string? Missing(int level, int ilvl, int pets, bool unlocked) {
        if (level < Level) return $"需 {Level} 级";
        if (pets < 0) return "等待读取魔兽图鉴";
        if (pets < Pets) return $"图鉴 {pets}/{Pets}";
        if (ilvl < ItemLevel) return $"装等 {ilvl}/{ItemLevel}";
        if (!unlocked) return Level == 30 ? "需解锁「奇盘上的战斗」" : "需解锁「同门较量」";
        return null;
    }
}

internal readonly record struct ProgressPoint(int Level, int Xp) {
    internal bool AdvancedFrom(ProgressPoint start) =>
        Level > start.Level || Level == start.Level && Xp > start.Xp;

    internal long GainedFrom(ProgressPoint start, Func<int, int> xpToNext) {
        if (start.Level < 1 || !AdvancedFrom(start)) return 0;
        long diff = Xp - start.Xp;
        for (int lv = start.Level; lv < Level; ++lv) diff += xpToNext(lv);
        return Math.Max(0, diff);
    }
}

// 比较同一轮内的角色经验，纳入出发、排队、读图和回到野外的时间。
internal sealed class RunRates {
    private readonly Dictionary<uint, (long Exp, long Ms)> _samples = [];
    private readonly HashSet<uint> _failed = [];
    public int DryRounds { get; private set; }
    public void ResetDryRounds() => DryRounds=0;

    public void Record(uint board, long xp, long ms) {
        if (xp <= 0) {
            if (board != 0) _failed.Add(board);
            ++DryRounds;
            return;
        }
        DryRounds = 0;
        var old = _samples.GetValueOrDefault(board);
        _samples[board] = (old.Exp + xp, old.Ms + Math.Max(ms, 1000));
    }

    public double PerMinute(uint route) => _samples.TryGetValue(route, out var sample)
        ? sample.Exp * 60000d / sample.Ms : 0;

    public void Exclude(uint board) => _failed.Add(board);

    // 有门槛的盘先各试一次。没有野外基准时先做一次野外，再择优。
    public Board? Choose(bool first, bool second) {
        Board? best = null;
        double rate = PerMinute(0);
        foreach (var b in new[] { Board.Second, Board.First }) {
            if ((b == Board.First ? !first : !second) || _failed.Contains(b.Territory)) continue;
            var current = PerMinute(b.Territory);
            if (current == 0) return b;
            if (rate > 0 && current > rate) { best = b; rate = current; }
        }
        return best;
    }
}

internal static partial class LimitedPlan {
    internal const uint Bst = 43, Blu = 36;
    internal static bool ArmorSlot(int slot) => slot is 2 or 3 or 4 or >= 6 and <= 12;
    internal static bool Supports(uint job) => job is Bst or Blu;
    internal static int Cap(uint job) => job switch { Bst => 50, Blu => 80, _ => 0 };

    // 临危受命的高低等级区域经常交错，营地只负责选地图和空档时的搜索中心。
    internal static readonly Camp CentralShroud = new(148, 3, "中央林区", new(79.65f, 8.01f, -226.02f));
    internal static Camp BeastCamp(int level) => level switch {
        < 5  => CentralShroud,
        < 8  => new(148, 3, "中央林区", new(176, -2.46f, -124)),
        < 13 => new(148, 3, "中央林区", new(-74, 1.15f, -124)),
        < 16 => new(148, 3, "中央林区", new(-74, -27.83f, 276)),
        < 20 => new(138, 14, "西拉诺西亚", new(176, -12.56f, 116)),
        < 23 => new(152, 4, "东部林区", new(-69.75f, -8, 227.75f)),
        < 28 => new(153, 5, "南部林区", new(60.6f, 3.5f, -48.8f)),
        < 30 => new(148, 3, "中央林区", new(-394.46f, 49.5f, 17.23f)),
        < 33 => new(137, 11, "东拉诺西亚", new(391, 27.13f, 711)),
        < 35 => new(137, 11, "东拉诺西亚", new(571, 9, 516)),
        < 38 => new(155, 23, "库尔札斯中央高地", new(251, 295.33f, -114)),
        < 41 => new(155, 23, "库尔札斯中央高地", new(286, 237.47f, -319)),
        < 44 => new(137, 12, "东拉诺西亚", new(11, 50.99f, 126)),
        < 46 => new(156, 24, "摩杜纳", new(-49, 18.51f, -629)),
        _    => new(156, 24, "摩杜纳", new(266, 32.61f, -654))
    };

    // 普通怪等级和同地图的 FATE 等级不总是一致。用国服 planevent.lgb 校对各段的可选场次。
    internal static Camp FateCamp(int level) => level switch {
        <= 4 => new(134, 52, "中拉诺西亚", new(-39, 44.76f, 116)),
        >= 25 and <= 27 => new(153, 5, "南部林区", new(150.59f, 10.89f, 27.78f)),
        >= 28 and <= 30 => new(153, 6, "南部林区", new(81, 8.17f, -114)),
        >= 40 and <= 43 => new(155, 23, "库尔札斯中央高地", new(-104, 298.63f, -164)),
        >= 46 => new(156, 24, "摩杜纳", new(-469, -6.74f, -454)),
        _ => BeastCamp(level)
    };

    // 每段另一张有适级战斗 FATE 的地图。落点选在有同级或低 1～4 级普通怪的可达地面。
    internal static Camp AlternateFateCamp(int level) => level switch {
        <= 4  => new(154, 7, "北部林区", new(441, -1.95f, 226)),
        <= 8  => new(134, 52, "中拉诺西亚", new(121, 77.78f, -189)),
        <= 11 => new(134, 52, "中拉诺西亚", new(-59, 52, -229.5f)),
        <= 14 => new(134, 52, "中拉诺西亚", new(-329, 28.35f, -474)),
        <= 17 => new(145, 18, "东萨纳兰", new(-444, -31.63f, 221)),
        <= 19 => new(145, 18, "东萨纳兰", new(-274, -31.07f, 106)),
        <= 22 => new(153, 5, "南部林区", new(-284, 23.5f, -189)),
        <= 24 => new(140, 17, "西萨纳兰", new(-359, 15.18f, -734)),
        <= 27 => new(145, 18, "东萨纳兰", new(91, -1.95f, -44)),
        <= 29 => new(145, 18, "东萨纳兰", new(71, 2.66f, -74)),
        30    => BeastCamp(30),
        <= 32 => new(153, 6, "南部林区", new(-189, 0, 281)),
        <= 34 => new(153, 6, "南部林区", new(-129, 0.04f, 341)),
        <= 37 => new(137, 11, "东拉诺西亚", new(326, 36.74f, 221)),
        <= 39 => new(154, 7, "北部林区", new(76, -23.28f, 186)),
        <= 42 => new(145, 18, "东萨纳兰", new(425.75f, 10.75f, 131.25f)),
        <= 44 => new(145, 18, "东萨纳兰", new(291, -19, 131)),
        <= 47 => new(155, 23, "库尔札斯中央高地", new(-604, 205.71f, -429)),
        _     => new(155, 23, "库尔札斯中央高地", new(-134, 217.18f, 431))
    };

    // BNpcName 是野外实例的名字，和图鉴里召唤兽的名字 ID 不同。
    internal static int Species(uint zone, uint name) => (zone, name) switch {
        (148, 37) => 2,    (134, 392) => 3,  (134, 640) => 4,  (154, 5) => 5,
        (135, 393) => 6,   (140, 276) => 7,  (148, 10) => 8,   (134, 561) => 9,
        (141, 632) => 10,  (140, 13 or 299) => 11, (134, 405) => 12, (148, 7466) => 13,
        (134, 401) => 14,  (140, 636) => 15, (138, 644) => 16, (135, 364) => 19,
        (148, 22) => 20,   (138, 1181) => 21,(140, 287) => 22, (146, 280) => 23,
        (137, 341) => 24,  (140 or 141, 244) => 25, (134, 358) => 26, (140, 635) => 27,
        (146, 290) => 28,  (141, 317) => 29, (135, 354) => 30, (135, 349) => 31,
        (137, 639) => 32,  (148, 120) => 34,
        _ => 0
    };

    internal static bool CanMark(int species, ulong known, int playerLevel, int monsterLevel,
        bool inFate, bool marked) => species is >= 1 and <= 50 && monsterLevel >= 1 &&
        monsterLevel <= playerLevel && !inFate && !marked && (known & (1UL << species)) == 0;


}
