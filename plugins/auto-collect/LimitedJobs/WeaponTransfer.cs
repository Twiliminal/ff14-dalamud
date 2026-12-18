using System.Collections.Generic;

namespace AutoCollect.LimitedJobs;

// 同款武器可以有多把，不能凭物品号取兵装库里的第一把。
internal readonly record struct WeaponKey(uint Id, bool Hq, ushort Condition, ushort Bond,
    ulong Creator, uint Glamour, string Materia, string Grades, string Stains) {
    public uint Qualified => Id + (Hq ? 1_000_000u : 0u);
}

internal sealed record WeaponPlaces(int BagCount, HashSet<int> Armory, int Free) {
    public const int InBags = -1, Wait = -2;
    public int Locate(WeaponPlaces current) {
        if (current.BagCount == BagCount + 1 && current.Armory.SetEquals(Armory)) return InBags;
        if (current.BagCount != BagCount || current.Armory.Count != Armory.Count + 1 ||
            !current.Armory.IsSupersetOf(Armory)) return Wait;
        foreach (var slot in current.Armory)
            if (!Armory.Contains(slot)) return slot;
        return Wait;
    }
    public static bool Room(int free, int displaced) => displaced is >= 0 and <= 2 && free >= displaced;
}
