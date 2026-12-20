using AutoLevel.LimitedJobs;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AutoLevel;

// 只在本插件发起换装前取快照。没有待核对的操作时不访问库存，也不跟踪玩家自己换的武器。
internal static unsafe class WeaponBags {
    private sealed record Change(int Slot, WeaponKey Old, uint Expected, WeaponPlaces Before) {
        public (InventoryType Bag, int Index)? Destination;
        public long Sent;
        public int Attempts;
    }
    private static readonly List<Change> Changes = [];
    private static long _deadline, _next;
    private static string? _error;
    private static uint _recommend;
    public static bool Pending => Changes.Count != 0 || _error != null || _recommend != 0;
    public static void Clear() { Changes.Clear(); _error = null; _recommend = 0; }
    private static string Fail(string reason) { Changes.Clear(); return _error = reason; }

    private static WeaponKey Key(InventoryItem* item) => new(item->ItemId,
        (item->Flags & InventoryItem.ItemFlags.HighQuality) != 0, item->Condition, item->SpiritbondOrCollectability,
        item->CrafterContentId, item->GlamourId, Convert.ToHexString(MemoryMarshal.AsBytes(item->Materia)),
        Convert.ToHexString(item->MateriaGrades), Convert.ToHexString(item->Stains));

    private static InventoryContainer* Read(InventoryType type) {
        var inv = InventoryManager.Instance();
        if (inv == null) return null;
        var bag = inv->GetInventoryContainer(type);
        return bag != null && bag->IsLoaded && bag->Size > 0 ? bag : null;
    }
    private static InventoryItem* At(InventoryType type, int index) {
        var c = Read(type);
        return c != null && index >= 0 && index < c->Size ? c->GetInventorySlot(index) : null;
    }
    private static WeaponPlaces? Places(int slot, WeaponKey old) {
        int free = 0, found = 0;
        HashSet<int> armory = [];
        for (int page = -1; page < PlayerGear.NormalBags.Length; ++page) {
            var c = Read(page < 0 ? PlayerGear.ArmoryOf(slot) : PlayerGear.NormalBags[page]);
            if (c == null) return null;
            for (int i = 0; i < c->Size; ++i) {
                var item = c->GetInventorySlot(i);
                if (item == null) return null;
                if (page >= 0 && item->ItemId == 0) ++free;
                if (item->ItemId != old.Id || Key(item) != old) continue;
                if (page < 0) armory.Add(i);
                else ++found;
            }
        }
        return new(found, armory, free);
    }

    public static string? ForSet(RaptureGearsetModule* sets, int index) {
        var s = sets != null && sets->IsValidGearset(index) ? sets->GetGearset(index) : null;
        return s == null ? Fail("无法读取装备套装") : Begin(s->Items[0].ItemId, s->Items[1].ItemId);
    }
    public static void WaitForRecommendation(uint job) {
        if (Pending || job == 0) return;
        _recommend = job;
        _next = Environment.TickCount64 + 100;
        _deadline = _next + 4000;
    }
    public static string? ForRecommended(RecommendEquipModule* re) {
        if (re == null || re->IsUpdating) return "推荐装备计算中";
        var main = re->EquippedMainHand;
        var off = re->EquippedOffHand;
        return Begin(main == null ? null : Key(main).Qualified, off == null ? null : Key(off).Qualified);
    }
    public static string? ForItem(int slot, InventoryType source, int index, uint expected, bool switchJob = false) {
        if (slot is not (0 or 1)) return null;
        var item = At(source, index);
        if (item == null || item->ItemId != expected || expected == 0) return Fail("待换武器已变化，停止换装");
        var id = Key(item).Qualified;
        return slot == 0 ? Begin(id, switchJob ? 0u : null) : Begin(null, id);
    }
    private static string? Begin(uint? main, uint? off) {
        if (Pending) return _error ?? "等待旧武器入包";
        for (int slot = 0; slot < 2; ++slot) {
            if ((slot == 0 ? main : off) is not { } expected) continue;
            var worn = At(InventoryType.EquippedItems, slot);
            if (worn == null) return Fail("读取主副手失败，暂停换装");
            if (worn->ItemId == 0) continue;
            var old = Key(worn);
            if (old.Qualified == expected) continue;
            var before = Places(slot, old);
            if (before == null) return Fail("无法读取背包或兵装库，暂停换装");
            Changes.Add(new(slot, old, expected, before));
        }
        if (Changes.Count == 0) return null;
        if (!WeaponPlaces.Room(Changes[0].Before.Free, Changes.Count))
            return Fail($"请给换下的主副手留 {Changes.Count} 格普通背包，已暂停换装");
        _next = Environment.TickCount64 + 150;
        _deadline = _next + 8500;
        return null;
    }

    // 每次只发一条移动指令。先查原装备是否直接换进背包，再查兵装库新增的完全匹配实例。
    public static string? Tick(long now, bool busy, uint job, bool handoff) {
        if (_error != null) { var error = _error; Clear(); return error; }
        if (now < _next) return null;
        if (_recommend != 0) {
            if (now > _deadline || job != _recommend) { Clear(); return null; }
            if (busy) return null;
            var re = RecommendEquipModule.Instance();
            if (re == null || re->IsUpdating) return null;
            if (re->ClassJob != _recommend) { Clear(); return null; }
            _recommend = 0;
            if (ForRecommended(re) is { } reason) return reason;
            re->EquipRecommendedGear();
            return null;
        }
        if (Changes.Count == 0) return null;
        _next = now + 130;
        var change = Changes[0];
        // 读图、倒地和战斗时无法确认，恢复空闲后留出一次库存刷新时间。
        if (busy && handoff) { _deadline = Math.Max(_deadline, now + 3000); return null; }
        if (now > _deadline) return $"未确认旧{(change.Slot == 0 ? "主" : "副")}手入包，请检查武器 #{change.Old.Id}";
        if (busy) return null;
        var worn = At(InventoryType.EquippedItems, change.Slot);
        if (worn == null || (worn->ItemId == 0 ? 0u : Key(worn).Qualified) != change.Expected) return null;
        var places = Places(change.Slot, change.Old);
        if (places == null) return null;
        int index = change.Before.Locate(places);
        if (index == WeaponPlaces.InBags) {
            if (change.Destination is { } dest) {
                var back = At(dest.Bag, dest.Index);
                if (back == null || Key(back) != change.Old) return null;
            }
            Changes.RemoveAt(0);
            return null;
        }
        if (index < 0 || now - change.Sent < 2300 && change.Attempts > 0) return null;
        if (change.Attempts >= 2) return "旧武器入包未确认，已暂停练级";
        if (!PlayerGear.FirstEmptyNormal(out var bag, out var target)) return "普通背包已满，暂停收纳旧武器";
        var type = PlayerGear.ArmoryOf(change.Slot);
        var from = At(type, index);
        var to = At(bag, target);
        var inv = InventoryManager.Instance();
        if (inv == null || from == null || to == null || to->ItemId != 0 || Key(from) != change.Old) return null;
        change.Sent = now;
        ++change.Attempts;
        if (inv->MoveItemSlot(type, (ushort)index, bag, (ushort)target, true) == 0)
            change.Destination = (bag, target);
        return null;
    }
}
