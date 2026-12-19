using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoLevel.LimitedJobs;

internal static partial class GearPolicy {
    // 国服普通金币店，按职业、部位列出候选。用 ClientGear 对照本机物品/商店表；
    // 游戏内只读取这几个部位，不在主线程枚举完整商店表。成交前再由 GBR 核实商人、币种和单价。
    internal static ReadOnlySpan<uint> SurvivalIds(uint job, int slot) => (job, slot) switch {
        (LimitedPlan.Bst, 2) => [2662, 2665, 2677, 2697, 2708, 2725, 2729, 2753, 2767, 2776, 2810,
            2825],
        (LimitedPlan.Bst, 3) => [3016, 3017, 3022, 3028, 3039, 3043, 3060, 3066, 3100, 3125, 3147,
            3172],
        (LimitedPlan.Bst, 4) => [3539, 3541, 3546, 3552, 3559, 3570, 3576, 3597, 3611, 3625, 3651],
        (LimitedPlan.Bst, 6) => [3318, 3319, 3321, 3332, 3337, 3345, 3349, 3365, 3367, 3383, 3408,
            3342, 3427],
        (LimitedPlan.Bst, 7) => [3770, 3772, 3780, 3784, 3791, 3802, 3808, 3827, 3833, 3841, 3851,
            3883],
        (LimitedPlan.Blu, 2) => [2661, 2668, 2675, 2699, 2703, 2719, 2728, 2735, 2763, 2774, 2806,
            2702, 2835, 10922, 10923, 10924, 10925, 10926, 10927, 18085, 18241, 18397,
            18553, 18709, 25682, 25842, 26002, 26162, 26322],
        (LimitedPlan.Blu, 3) => [3015, 3018, 3036, 3050, 3062, 3106, 3131, 3146, 3178, 3108, 10929,
            10930, 10931, 10932, 10933, 10934, 18086, 18242, 18398, 18554, 18710, 25683,
            25843, 26003, 26163, 26323],
        (LimitedPlan.Blu, 4) => [3538, 3542, 3547, 3568, 3572, 3581, 3603, 3616, 3640, 3656, 10936,
            10937, 10938, 10939, 10940, 10941, 18087, 18243, 18399, 18555, 18711, 25684,
            25844, 26004, 26164, 26324],
        (LimitedPlan.Blu, 6) => [3316, 3320, 3327, 3334, 3343, 3354, 3355, 3372, 3397, 3413, 3429,
            10950, 10951, 10952, 10953, 10954, 10955, 18088, 18244, 18400, 18556, 18712,
            25685, 25845, 26005, 26165, 26325],
        (LimitedPlan.Blu, 7) => [3769, 3773, 3777, 3788, 3800, 3806, 3821, 3831, 3844, 3856, 3881,
            10957, 10958, 10959, 10960, 10961, 10962, 18089, 18245, 18401, 18557, 18713,
            25686, 25846, 26006, 26166, 26326],
        _ => []
    };

    // 用能穿的本部位普通店装作参照。已有防御达到同部位最高值的 75% 就不花钱。
    // 换下旧装还要同时提高耐力和至少 20% 物防，不能损失主属性、魔防或装等。
    internal static Armor? SurvivalUpgrade(IReadOnlyList<Armor> offers, Armor? worn, IReadOnlyList<Armor> owned) {
        if (offers.Count == 0) return null;
        int best = offers.Max(x => x.Defense);
        bool Enough(Armor a) => a.Defense * 4 >= best * 3;
        bool Upgrade(Armor a) => worn is not { } old ||
            a.ItemLevel >= old.ItemLevel && a.Main >= old.Main && a.MagicDefense >= old.MagicDefense &&
            a.Vitality > old.Vitality && a.Defense > old.Defense && a.Defense * 5 >= old.Defense * 6;
        if (worn is { } current && Enough(current)) return null;
        // 库存里已有可用物、同款或有待修理的升级装，保留金币。低档重复装不挡真正的升级。
        if (owned.Any(a => Enough(a) || Upgrade(a))) return null;
        foreach (var item in offers.Where(a => Enough(a) && Upgrade(a))
                     .OrderBy(a => a.Cost).ThenByDescending(a => a.Vitality).ThenByDescending(a => a.Defense))
            return item;
        return null;
    }
}
