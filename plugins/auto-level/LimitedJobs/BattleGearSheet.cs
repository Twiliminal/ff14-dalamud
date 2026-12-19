using Lumina.Excel.Sheets;
using System;

namespace AutoLevel.LimitedJobs;

// 与离线国服数据检查共用，执行前按本机版本重新核对装备和商店资格。
internal static class BattleGearSheet {
    internal static bool Fits(Item i, uint job, int slot) {
        if (!LimitedPlan.Supports(job) || i.ClassJobCategory.RowId == 0 || i.EquipSlotCategory.RowId == 0) return false;
        var cat = i.ClassJobCategory.Value;
        if (job == LimitedPlan.Bst ? !cat.Unknown0 : !cat.BLU) return false;
        var e = i.EquipSlotCategory.Value;
        if (slot < 2)
            return job == LimitedPlan.Bst && i.ClassJobCategory.RowId == 203 &&
                (slot == 0 ? e.MainHand > 0 && e.OffHand == 0 && i.DamagePhys > 0 :
                    slot == 1 && e.OffHand > 0 && i.Block > 0 && i.BlockRate > 0);
        if (e.Head < 0 || e.Body < 0 || e.Gloves < 0 || e.Legs < 0 || e.Feet < 0) return false;
        return slot switch {
            2 => e.Head > 0, 3 => e.Body > 0, 4 => e.Gloves > 0, 6 => e.Legs > 0, 7 => e.Feet > 0,
            8 => e.Ears > 0, 9 => e.Neck > 0, 10 => e.Wrists > 0, 11 or 12 => e.FingerL > 0 || e.FingerR > 0,
            _ => false
        };
    }

    internal static int Stat(Item i, uint stat, bool hq) {
        int value = 0;
        for (int n = 0; n < i.BaseParam.Count; ++n) {
            if (i.BaseParam[n].RowId == stat) value += i.BaseParamValue[n];
            if (hq && i.BaseParamSpecial[n].RowId == stat) value += i.BaseParamValueSpecial[n];
        }
        return value;
    }

    internal static Armor Read(Item i, int slot, uint job, bool hq = false) =>
        new(slot, i.RowId, i.LevelEquip, (int)i.LevelItem.RowId, Stat(i, job == LimitedPlan.Bst ? 1u : 4u, hq),
            Stat(i, 3, hq), i.DefensePhys, checked((int)i.PriceMid), i.Name.ExtractText(), i.DefenseMag);

    internal static bool Ordinary(Item i, int slot, uint job, int level) =>
        GearPolicy.BodySlot(slot) && i.LevelEquip <= level && i.PriceMid > 0 && i.DefensePhys > 0 && i.EquipRestriction.RowId == 1 &&
        i.ClassJobRepair.RowId != 0 && !i.IsCollectable && !i.IsUntradable && !i.IsUnique && Fits(i, job, slot) &&
        Stat(i, job == LimitedPlan.Bst ? 1u : 4u, false) > 0 && Stat(i, 3, false) > 0;
    internal static bool StandardRow(GilShopItem row, uint id) =>
        row.Item.RowId == id && row.RowId is not (263299 or 262926) && !row.IsHQ &&
        row.AchievementRequired.RowId == 0 && row.QuestRequired[0].RowId == 0 && row.QuestRequired[1].RowId == 0;
}
