using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoLevel.LimitedJobs;

internal sealed unsafe partial class LimitedGame {
    private LimitedVendor? _vendor;
    private FieldRepair? _fix;
    private Basket? _pending;
    private LimitedVendor? _cleanup;
    private long _cleanupAt;
    public bool Cleaning => _cleanup != null;
    public bool OwnsSupplyRoute => !MenuOpen() && (_fix?.OwnsRoute == true || _vendor?.OwnsRoute == true);
    public void ClearFinished(long now) {
        if (_cleanup == null || now < _cleanupAt) return;
        _cleanupAt = now + 2000;
        try {
            if (!ReferenceEquals(_cleanup.Manager, GbrVendor.Manager(GbrVendor.Gbr())) || _cleanup.Cleanup())
                _cleanup = null;
        } catch (Exception ex) { Note($"临时清单清理失败。{ex.Message}"); _cleanup = null; }
    }

    private Wear ReadWear(List<uint>? damaged = null) {
        var inv = InventoryManager.Instance();
        if (inv == null) return Wear.Unknown;
        var equipped = inv->GetInventoryContainer(InventoryType.EquippedItems);
        if (equipped == null || !equipped->IsLoaded || equipped->Size < 13) return Wear.Unknown;
        var gear = data.GetExcelSheet<Item>();
        var prices = data.GetExcelSheet<ItemRepairPrice>();
        int min = int.MaxValue, total = 0, weapon = 0;
        var worst = "";
        uint lowestId = 0;
        foreach (var (slot, name, _) in PlayerGear.Slots) {
            var part = equipped->GetInventorySlot(slot);
            if (part == null) return Wear.Unknown;
            if (part->ItemId == 0) continue;
            if (!gear.TryGetRow(part->ItemId, out var item)) return Wear.Unknown;
            if (slot == 0) weapon = item.LevelEquip;
            if (item.ClassJobRepair.RowId == 0) continue;
            if (part->Condition < min) { min = part->Condition; worst = name; lowestId = item.RowId; }
            if (part->Condition >= Wear.Full) continue;
            if (!prices.TryGetRow(item.LevelEquip, out var price) || price.Unknown0 == 0) return Wear.Unknown;
            total += Wear.Estimate(part->Condition, price.Unknown0);
            damaged?.Add(item.RowId);
        }
        return min == int.MaxValue || weapon == 0 ? Wear.Unknown : new(min, total, inv->GetGil(), worst, weapon, lowestId);
    }

    private bool SelfRepair(List<uint> ids) {
        var inv = InventoryManager.Instance();
        if (inv == null || !GbrRepair.CanSelfRepair(ids)) return false;
        Span<int> need = stackalloc int[9], stock = stackalloc int[9];
        need.Clear();
        stock.Clear();
        var gear = data.GetExcelSheet<Item>();
        foreach (var id in ids) {
            var grade = gear.GetRow(id).ItemRepair.RowId;
            if (grade is 0 or > 8) return false;
            ++need[(int)grade];
        }
        var matter = data.GetExcelSheet<ItemRepairResource>();
        for (int i=1; i<need.Length; ++i) {
            var id = matter.GetRow((uint)i).Item.RowId;
            if (id == 0) return false;
            stock[i] = inv->GetInventoryItemCount(id, false, false, false);
        }
        return GearPolicy.EnoughMatter(need, stock);
    }

    public Basket Quote(uint job, int level, bool afterDeaths) {
        var inv = InventoryManager.Instance();
        var ids = GearPolicy.EmergencyIds(job);
        if (inv == null || ids.Length != GearPolicy.Slots.Length || player.ClassJob.RowId != job || player.Level != level)
            return Basket.Invalid("职业或等级变化，暂停购买");
        var equipped = inv->GetInventoryContainer(InventoryType.EquippedItems);
        if (equipped == null || !equipped->IsLoaded) return Basket.Invalid("装备尚未就绪");
        foreach (var bag in PlayerGear.NormalBags) {
            var normal = inv->GetInventoryContainer(bag);
            if (normal == null || !normal->IsLoaded) return Basket.Invalid("背包尚未就绪");
        }
        if (GearPolicy.Coffer(job,level,Have) != null) return new([], PlayerGear.NormalFreeSlots());
        var gear = data.GetExcelSheet<Item>();
        var gaps = new List<Gap>();
        var upgrades = new List<Gap>();
        for (int n = 0; n < ids.Length; ++n) {
            int slot = GearPolicy.Slots[n];
            var type = PlayerGear.ArmoryOf(slot);
            var armory = inv->GetInventoryContainer(type);
            var worn = equipped->GetInventorySlot(slot);
            if (armory == null || !armory->IsLoaded || worn == null) return Basket.Invalid("兵装库尚未就绪");
            if (!afterDeaths && worn->ItemId != 0) continue;
            Armor? current = null;
            if (worn->ItemId != 0) {
                if (!gear.TryGetRow(worn->ItemId, out var old)) return Basket.Invalid("无法核对身上防具");
                current = BattleGearSheet.Read(old,slot,job,(worn->Flags & InventoryItem.ItemFlags.HighQuality) != 0);
            }
            var owned = new List<Armor>();
            for (int b = -1; b < PlayerGear.NormalBags.Length; ++b) {
                var inventory = b < 0 ? armory : inv->GetInventoryContainer(PlayerGear.NormalBags[b]);
                if (inventory == null || !inventory->IsLoaded) return Basket.Invalid("库存读取不完整");
                for (int i = 0; i < inventory->Size; ++i) {
                    var part = inventory->GetInventorySlot(i);
                    if (part == null) return Basket.Invalid("无法核实库存");
                    if (part->ItemId == 0) continue;
                    if (!gear.TryGetRow(part->ItemId, out var item)) return Basket.Invalid("背包物品数据异常");
                    if (item.LevelEquip <= level && BattleGearSheet.Fits(item, job, slot))
                        owned.Add(BattleGearSheet.Read(item,slot,job,(part->Flags & InventoryItem.ItemFlags.HighQuality) != 0));
                }
            }
            if (afterDeaths) {
                var offers = new List<Armor>();
                foreach (uint id in GearPolicy.SurvivalIds(job,slot)) {
                    if (!gear.TryGetRow(id, out var item)) return Basket.Invalid("无法核对商店防具");
                    if (item.LevelEquip > level) continue;
                    if (!BattleGearSheet.Ordinary(item,slot,job,level)) return Basket.Invalid("国服装备表变更，跳过购买");
                    offers.Add(BattleGearSheet.Read(item,slot,job));
                }
                if (GearPolicy.SurvivalUpgrade(offers, current, owned) is { } upgrade && !Have(upgrade.Id))
                    (current == null ? gaps : upgrades).Add(new(upgrade, PlayerGear.FreeSlots(type)));
            } else {
                if (!gear.TryGetRow(ids[n], out var item)) return Basket.Invalid("国服装备表变更，暂停购买");
                if (item.LevelEquip > level) continue;
                if (!BattleGearSheet.Ordinary(item,slot,job,level)) return Basket.Invalid("国服装备表变更，暂停购买");
                var offer = BattleGearSheet.Read(item,slot,job);
                if (GearPolicy.Need(offer, false, owned.Count > 0 || Have(offer.Id)))
                    gaps.Add(new(offer, PlayerGear.FreeSlots(type)));
            }
        }
        // 优先填空位，其次换掉明显落后的单件。重新报价时沿用这次采购的触发条件。
        return GearPolicy.Cheapest(gaps.Count > 0 ? gaps : upgrades, PlayerGear.NormalFreeSlots()) with { AfterDeaths = afterDeaths };
    }

    private static bool Have(uint id) {
        var inv = InventoryManager.Instance();
        return inv != null && (inv->GetInventoryItemCount(id, false, true, true) > 0 ||
            inv->GetInventoryItemCount(id, true, true, true) > 0);
    }
    public bool Equipped(Armor item) => PlayerGear.EquippedId(item.Slot) == item.Id;
    public bool Owns(Armor item) => Have(item.Id) || Equipped(item);

    private bool ShopHas(uint shop, uint id) {
        var shops = data.GetSubrowExcelSheet<GilShopItem>();
        if (!shops.TryGetRow(shop, out var rows)) return false;
        foreach (var row in rows)
            if (BattleGearSheet.StandardRow(row, id)) return true;
        return false;
    }

    private bool Visible(string name) {
        var addon = (AtkUnitBase*)gui.GetAddonByName(name, 1).Address;
        return addon != null && addon->IsVisible;
    }

    private bool MenuOpen() => Visible("SelectYesno") || Visible("SelectString") || Visible("SelectIconString") ||
        Visible("Shop") || Visible("Repair") || Visible("Talk") || Visible("Trade");

    private string? Prompt() {
        var box = (AddonSelectYesno*)gui.GetAddonByName("SelectYesno", 1).Address;
        if (box == null || !box->AtkUnitBase.IsVisible) return null;
        return !box->AtkUnitBase.IsReady || box->PromptText == null ? "" : new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(box->PromptText->NodeText.AsSpan()).ExtractText();
    }

    public string? Repair(FieldState f, bool travel) {
        var asm = GbrVendor.Gbr();
        if (asm == null) return "自动修理需要 GatherBuddyReborn";
        if (MenuOpen() || GbrVendor.Busy() || _fix != null || _vendor != null) return "请先关闭对话或商店，再修理";
        var damaged = new List<uint>();
        var wear = ReadWear(damaged);
        bool self = SelfRepair(damaged);
        if (GearPolicy.RepairBlock(wear, self, travel) is { } reason) return reason;
        _fix = new FieldRepair(asm, self, travel, wear.Estimated, f.Zone, f.Now, Prompt, Note);
        return _fix.Begin(self ? [] : GbrRepair.PickNpcs(f.Zone).Where(n => travel || GbrRepair.TerrOf(n) == f.Zone).ToArray());
    }

    public string? Buy(Basket plan) {
        var asm = GbrVendor.Gbr();
        if (asm == null) return "自动购买需要 GatherBuddyReborn";
        if (MenuOpen() || _fix != null || _vendor != null) return "请先关闭对话或商店，再购买";
        var manager = GbrVendor.Manager(asm);
        if (manager == null) return "GBR 购买模块不可用";
        if (Cleaning) return "上次采购仍在收尾";
        var vendor = new LimitedVendor(manager, plan, ShopHas, Have, Note);
        if (vendor.Begin() is { } error) return error;
        _pending = plan;
        _vendor = vendor;
        return null;
    }

    public ServiceResult Poll(FieldState f) {
        if (flags[ConditionFlag.TradeOpen] || flags[ConditionFlag.Crafting] || flags[ConditionFlag.Gathering])
            return new(ServiceState.Failed, "补给途中检测到交易或生产采集，已停止");
        if (_vendor != null) {
            if (!ReferenceEquals(_vendor.Manager, GbrVendor.Manager(GbrVendor.Gbr())))
                return new(ServiceState.Failed,"GBR 已切换，停止补装");
            var r = _vendor.Poll(f, MenuOpen, () => {
                if (_pending == null) return "采购信息已过期，未下单";
                var updated = Quote(f.Job, f.Level, _pending.AfterDeaths);
                if (!updated.Lines.Select(x => x.Offer).SequenceEqual(_pending.Lines.Select(x => x.Offer)))
                    return "防具缺口已变化，暂停购买";
                return updated.Check(f.Wear.Gil, _pending.Price);
            });
            if (r.State == ServiceState.Finished) { _vendor = null; _pending = null; }
            return r;
        }
        if (_fix != null) {
            if (!ReferenceEquals(_fix.Assembly, GbrVendor.Gbr()) || GbrVendor.Busy())
                return new(ServiceState.Failed,"GBR 已切换或正在采购，停止修理");
            var r = _fix.Poll(f);
            if (r.State == ServiceState.Finished) _fix = null;
            return r;
        }
        return new(ServiceState.Failed,"没有本次练级的补给任务");
    }

    public ServicePause Suspend(FieldState f) {
        if (_fix != null) {
            var phase = _fix.Phase;
            _fix.Cancel();   // 只停止本次练级发起的导航；不点击任何确认框
            if (phase == RepairPhase.Navigate) { _fix = null; return ServicePause.Restart; }
            // 已请求付款但确认框已关闭且耐久未恢复：本次修理没有发生，重新检查后可重新发起。
            if (phase == RepairPhase.Pay && Prompt() == null && f.Wear.Raw < Wear.Full) {
                _fix = null;
                return ServicePause.Restart;
            }
            return ServicePause.Resume;
        }
        Cancel();
        return ServicePause.Restart;
    }

    public void Cancel() {
        try { _fix?.Cancel(); _vendor?.Cancel(); }
        finally {
            if (_vendor?.PendingCleanup == true) _cleanup = _vendor;
            _fix = null;
            _pending = null;
            _vendor = null;
        }
    }
}
