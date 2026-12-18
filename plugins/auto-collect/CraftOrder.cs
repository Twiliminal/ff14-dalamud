using System.Collections.Generic;

namespace AutoCollect;

internal sealed partial class GearShop {
    internal readonly record struct Opt(uint ItemId, int Slot, int GainG, int GainP, uint Price);
    internal readonly record struct CraftOrder(List<Opt> Items, int Projected, long Total, long Budget);

    // 预算放宽时从头重算。两次都按部位去重，副手等同一栏位的作业精度不能叠加。
    internal static CraftOrder PickCraft(IReadOnlyList<Opt> ranked, int current, int target, long budget, int limit) {
        var chosen = new List<Opt>();
        int projected = current;
        long total = 0;
        foreach (var item in ranked) {
            if (chosen.Count >= limit || projected >= target) break;
            if (item.GainG <= 0 || total + item.Price > budget) continue;
            if (chosen.Exists(x => x.Slot == item.Slot || x.ItemId == item.ItemId)) continue;
            chosen.Add(item);
            total += item.Price;
            projected += item.GainG;
        }
        return new(chosen,projected,total,budget);
    }
}
