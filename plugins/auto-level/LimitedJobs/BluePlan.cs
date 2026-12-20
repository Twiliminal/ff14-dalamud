using System;
using System.Collections.Generic;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

internal readonly record struct Pair(ulong Leech, ulong Angel, Vector3 Start, Vector3 Retreat);

internal static partial class LimitedPlan {
    internal static readonly Camp Tempest = new(818, 147, "黑风海 · 鳍人潮池以北", new(251, 408.5f, -779));
    internal const uint Angel = 8618, Leech = 8632;

    // 只打普通怪时的分段营地。FATE 路线另选两张既有活动又能在空档打怪的地图。
    internal static Camp BlueCamp(int level) => level switch {
        < 5 => CentralShroud,
        < 8 => new(134, 52, "中拉诺西亚", new(136, 86.81f, -224)),
        < 10 => new(134, 52, "中拉诺西亚", new(-119, 48.66f, -174)),
        < 13 => new(134, 52, "中拉诺西亚", new(-229, 14.73f, -354)),
        < 15 => new(134, 52, "中拉诺西亚", new(-254, 24.64f, -479)),
        < 20 => new(138, 14, "西拉诺西亚", new(176, -12.56f, 116)),
        < 22 => new(153, 5, "南部林区", new(-269.04f, 22.25f, -173.98f)),
        < 25 => new(153, 5, "南部林区", new(60.6f, 3.5f, -48.8f)),
        < 28 => new(153, 5, "南部林区", new(116, 12.87f, -79)),
        < 30 => new(153, 5, "南部林区", new(261, 4.03f, 16)),
        < 33 => new(137, 11, "东拉诺西亚", new(391, 27.13f, 711)),
        < 36 => new(137, 11, "东拉诺西亚", new(571, 9, 516)),
        < 38 => new(155, 23, "库尔札斯中央高地", new(251, 295.33f, -114)),
        < 40 => new(155, 23, "库尔札斯中央高地", new(286, 237.47f, -319)),
        < 44 => new(137, 12, "东拉诺西亚", new(11, 50.99f, 126)),
        < 46 => new(156, 24, "摩杜纳", new(-49, 18.51f, -629)),
        < 50 => new(156, 24, "摩杜纳", new(266, 32.61f, -654)),
        < 52 => new(397, 71, "库尔札斯西部高地", new(497.11f, 194.86f, 597.11f)),
        < 54 => new(398, 76, "龙堡参天高地", new(612.11f, -49, 32.11f)),
        < 56 => new(400, 78, "翻云雾海", new(267.11f, -38.02f, 517.11f)),
        < 58 => new(401, 72, "阿巴拉提亚云海", new(-542.89f, -178.2f, 452.11f)),
        < 60 => new(401, 73, "阿巴拉提亚云海", new(-647.89f, -58.25f, -267.89f)),
        < 65 => new(612, 98, "基拉巴尼亚边区", new(-579, 124.17f, -424)),
        < 68 => new(622, 110, "太阳神草原", new(126, 11.44f, 241)),
        < 70 => new(620, 101, "基拉巴尼亚山区", new(-359, 268.21f, 516)),
        < 73 => new(814, 138, "珂露西亚岛", new(-179, 17.18f, 351)),
        < 75 => new(816, 146, "伊尔美格", new(306, 85.51f, -729)),
        < 77 => new(817, 143, "拉凯提卡大森林", new(476, 13.63f, -84)),
        _ => new(815, 141, "安穆·艾兰", new(-469, 28.57f, -154))
    };

    // 战斗活动的刷新点和普通怪的分布分别核对。不同等级的同名地图可能隔着断崖，
    // 营地和水晶要配对，不能把两个不同的高度当同一个落点。
    internal static Camp BlueFateCamp(int level) => level switch {
        >= 5 and <= 7 => new(135, 10, "拉诺西亚低地", new(226, 36.32f, 211)),
        >= 8 and <= 11 => new(140, 17, "西萨纳兰", new(176, 50.79f, 66)),
        >= 12 and <= 14 => new(140, 17, "西萨纳兰", new(156, 52.74f, -74)),
        15 => BlueCamp(15),
        >= 20 and <= 22 => new(140, 17, "西萨纳兰", new(-409, 24.68f, -479)),
        < 50 => FateCamp(level),
        62 or 63 => new(613, 105, "红玉海", new(526, .83f, -224)),
        64 => new(614, 107, "延夏", new(591, 74.54f, -204)),
        67 => new(614, 108, "延夏", new(276, 62.23f, -449)),
        69 => new(621, 102, "基拉巴尼亚湖区", new(-459, 5.2f, -114)),
        71 => new(813, 132, "雷克兰德", new(506, 15.57f, -69)),
        72 => new(816, 144, "伊尔美格", new(-109, 24.1f, 526)),
        74 => new(817, 142, "拉凯提卡大森林", new(-269, 19.71f, 181)),
        76 => BlueCamp(77),
        >= 78 => new(814, 139, "珂露西亚岛", new(-339, 411.94f, -529)),
        _ => BlueCamp(level)
    };

    internal static Camp BlueOtherCamp(int level) => level switch {
        20 => new(145, 18, "东萨纳兰", new(-129, -36.49f, 161)), // 南部林区的 20 级场次是首领。
        < 50 => AlternateFateCamp(level),
        <= 51 => new(401, 72, "阿巴拉提亚云海", new(-507.89f, -165.1f, 582.11f)),
        <= 53 => BlueCamp(50),
        <= 55 => BlueCamp(52),
        <= 58 => new(400, 78, "翻云雾海", new(282.11f, -37.85f, 497.11f)),
        <= 61 => new(402, 74, "魔大陆阿济兹拉", new(-462.89f, -200.08f, -682.89f)),
        <= 63 => BlueCamp(60),
        64 => BlueFateCamp(62),
        <= 66 => BlueFateCamp(64),
        <= 69 => new(622, 110, "太阳神草原", new(-9, -4.95f, 331)),
        70 => BlueFateCamp(69),
        71 => BlueCamp(70),
        <= 73 => BlueFateCamp(71),
        <= 75 => new(816, 146, "伊尔美格", new(296, 82.83f, -724)),
        <= 77 => new(817, 143, "拉凯提卡大森林", new(501, 17.18f, -84)),
        _ => new(815, 141, "安穆·艾兰", new(-419, 25.56f, -184))
    };

    internal static bool DeepSea(int level, bool enabled, bool reachable) =>
        enabled && reachable && level is >= 10 and < 80;

    internal static bool SafePair(IReadOnlyList<Target> all, Target leech, Target angel, int previous) {
        if (angel.Name != Angel || leech.Name != Leech || leech.Fate != 0 || angel.Fate != 0 ||
            angel.Level != 79 || leech.Level != 79 || !angel.Free || angel.Growth is < 0 or >= 2 ||
            previous >= 2 || Math.Abs(angel.Position.Y - leech.Position.Y) > 4) return false;
        var delta = angel.Position - leech.Position;
        float length2 = delta.LengthSquared();
        if (length2 is < 49 or > 1225) return false;
        foreach (var other in all) {
            if (other.Id == leech.Id || other.Id == angel.Id) continue;
            if (other.Name == Angel && Vector3.Distance(other.Position, leech.Position) < 15) return false;
            // 不能让路上的第三只水蛭也被吞掉，催眠本身也有范围。
            var t = Math.Clamp(Vector3.Dot(other.Position - leech.Position, delta) / length2, 0, 1);
            if (Vector3.Distance(other.Position, leech.Position + t * delta) < (other.Name == Leech ? 10 : 7))
                return false;
        }
        return true;
    }

    internal static Pair? FindPair(FieldState f, Func<ulong, int> attempts, Func<ulong, bool> skipped) {
        if (f.Job != Blu || f.Zone != Tempest.Territory || f.Combat || f.Companion || f.Level is < 10 or >= 80) return null;
        Pair? choice = null;
        float best = float.PositiveInfinity;
        foreach (var leech in f.Targets) {
            if (leech.Name != Leech || !leech.Free || leech.Sleeping || skipped(leech.Id)) continue;
            foreach (var angel in f.Targets) {
                if (angel.Name != Angel || skipped(angel.Id) || !SafePair(f.Targets, leech, angel, attempts(angel.Id))) continue;
                var direction = leech.Position - angel.Position;
                direction.Y = 0;
                if (direction.LengthSquared() < 1) continue;
                direction = Vector3.Normalize(direction);
                var side = new Vector3(-direction.Z, 0, direction.X);
                var away = leech.Position + direction * 27;
                var start = leech.Position + direction * 11;
                if (Vector3.Distance(angel.Position, start) > 23) {
                    // 两怪较远时先从侧面施法，打中后从水蛭背后引走。
                    var mid = (leech.Position + angel.Position) / 2;
                    start = mid + side * (Vector3.Dot(f.Position - mid, side) < 0 ? -12 : 12);
                }
                var distance = Vector3.Distance(f.Position, start);
                if (distance > 92 || distance >= best || Vector3.Distance(start, angel.Position) > 23.4f) continue;
                bool safe = true;
                foreach (var other in f.Targets) {
                    if (other.Id == angel.Id || other.Id == leech.Id) continue;
                    if (Vector3.Distance(other.Position, start) < 12 || Vector3.Distance(other.Position, away) < 10) {
                        safe = false; break;
                    }
                }
                if (!safe) continue;
                best = distance;
                choice = new(leech.Id, angel.Id, start, away);
            }
        }
        return choice;
    }
}
