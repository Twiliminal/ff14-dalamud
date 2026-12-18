using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace AutoCollect;

// 玩家属性 + 装备处理。
// 采集看鉴别力（不够根本采不到），制作看作业精度（不够做不动），所以练级必须管装备。
internal static unsafe class PlayerGear {
    public static int Craftsmanship => Stat(70);
    public static int Control => Stat(71);
    public static int Gathering => Stat(72);
    public static int Perception => Stat(73);

    private static int Stat(int index) {
        try {
            var ps = PlayerState.Instance();
            return ps == null ? 0 : ps->Attributes[index];
        } catch { return 0; }
    }

    public static string Describe(uint jobId) {
        if (jobId is 16 or 17) return $"采集力 {Gathering} / 鉴别力 {Perception}";
        if (jobId == 18) return "钓鱼不吃采集属性";
        if (jobId is >= 8 and <= 15) return $"作业精度 {Craftsmanship} / 加工精度 {Control}";
        return "";
    }

    // 找到该职业的装备套装（按套装里记录的职业判断）
    public static int FindGearset(uint jobId) {
        try {
            var gs = RaptureGearsetModule.Instance();
            if (gs == null) return -1;
            for (var i = 0; i < 100; ++i) {
                if (!gs->IsValidGearset(i)) continue;
                var e = gs->GetGearset(i);
                if (e == null || e->ClassJob != jobId) continue;
                if (e->ItemLevel <= 0) continue;
                return i;
            }
        } catch { }
        return -1;
    }

    // 工具移到普通背包后，原套装可能把主手记成缺失。轮换职业时直接从背包穿回。
    public static bool SavedMainInBag(int id) {
        var gs = RaptureGearsetModule.Instance();
        var set = gs != null && gs->IsValidGearset(id) ? gs->GetGearset(id) : null;
        if (set == null || (set->Flags & RaptureGearsetModule.GearsetFlag.MainHandMissing) == 0) return false;
        var item = set->Items[0].ItemId % 1_000_000u;
        return item > 0 && InNormalBags(item, out _, out _);
    }

    // 切到目标职业的装备：优先装备套装，没有套装就用"推荐装备"
    public static bool WearFor(uint jobId, out string how) {
        how = "";
        try {
            var id = FindGearset(jobId);
            if (id >= 0) {
                var sets = RaptureGearsetModule.Instance();
                if (WeaponBags.ForSet(sets, id) is { } why) { how = why; return false; }
                var r = sets->EquipGearset(id, 0);
                if (r != 0) { WeaponBags.Clear(); how = "套装未生效"; return false; }
                how = $"已换上装备套装 #{id + 1}";
                return true;
            }
            return WearRecommended(jobId, out how);
        } catch (Exception ex) {
            how = "换装备失败：" + ex.Message;
            return false;
        }
    }

    public static bool WearRecommended(uint jobId, out string how) {
        how = "";
        try {
            var re = RecommendEquipModule.Instance();
            if (re != null && re->SetupForClassJob((byte)jobId)) {
                if (re->IsUpdating) {
                    WeaponBags.WaitForRecommendation(jobId);
                    how = "等待推荐装备";
                    return true;
                }
                if (WeaponBags.ForRecommended(re) is { } why) { how = why; return false; }
                re->EquipRecommendedGear();
                how = "没有套装，已穿上推荐装备";
                return true;
            }
            how = "没有这个职业的装备套装，也没有可用的推荐装备";
            return false;
        } catch (Exception ex) {
            how = "穿推荐装备失败：" + ex.Message;
            return false;
        }
    }

    // 换职业的本质是换主手武器：没有套装时靠它切过去（游戏里把武器拖进装备栏就是换职业）。
    // 挑这个职业能穿、等级够得着、装等最高的那把，再装上。
    // attempt 偶数：MoveItemSlot 直接挪进装备栏主手位（AutoDuty 换装就这么做，HQ/NQ 都认）；
    // attempt 奇数：右键「使用」兜底——这个接口要的是带品质的物品号，HQ 武器要 +1000000，不然游戏直接无视。
    public static bool SwitchByWeapon(uint jobId, int attempt, out string how) {
        how = "";
        try {
            var id = BestMainHandFor(jobId, out var tooHigh);
            if (id == 0) {
                var lv = 0;
                try { lv = PlayerState.Instance()->GetClassJobLevel((int)jobId, false); } catch { }
                how = tooHigh != 0
                    ? $"{JobTitle(jobId)}才 Lv{lv}，手上的主手 {ItemNameOf(tooHigh)} 要 Lv{LevelEquipOf(tooHigh)} 才能装"
                    : $"{JobTitle(jobId)}没有能穿的主手武器";
                return false;
            }
            if (!InArmory(id, out var type, out var slot) && !InNormalBags(id, out type, out slot)) {
                how = "主手武器找不到了"; return false;
            }
            if (WeaponBags.ForItem(0, type, slot, id, true) is { } why) { how = why; return false; }
            if (attempt % 2 == 0) {
                var im = InventoryManager.Instance();
                if (im == null) { how = "游戏还没准备好"; return false; }
                if (im->MoveItemSlot(type, (ushort)slot, InventoryType.EquippedItems, 0, true) != 0) {
                    WeaponBags.Clear(); how = "主手换装未生效"; return false;
                }
            } else {
                var ctx = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentInventoryContext.Instance();
                if (ctx == null) { how = "游戏还没准备好"; return false; }
                var useId = id;
                if (ContainerSlots(type, out var c)) {
                    var sl = c->GetInventorySlot(slot);
                    if (sl != null && sl->IsHighQuality()) useId = id + 1_000_000;
                }
                ctx->UseItem(useId, type, (uint)slot, 0);
            }
            how = "已换上主手 " + ItemNameOf(id);
            return true;
        } catch (Exception ex) { how = "换主手失败：" + ex.Message; return false; }
    }

    // 这个职业能穿的主手武器里最好的一把：只挑等级够得着的（够不着游戏会拒绝装备），同档比装等。
    // 一把都够不着时 tooHigh 给出等级最低的那把，用来告诉玩家为什么切不过去。
    public static uint BestMainHandFor(uint jobId, out uint tooHigh) {
        tooHigh = 0;
        try {
            var sheet = _data?.GetExcelSheet<Item>();
            if (sheet == null) return 0;
            var jobLevel = 0;
            try { jobLevel = PlayerState.Instance()->GetClassJobLevel((int)jobId, false); } catch { }
            var ok = new List<(uint Id, int Lv, uint Il)>();
            var over = new List<(uint Id, int Lv, uint Il)>();
            foreach (var t in new[] { InventoryType.ArmoryMainHand }.Concat(NormalBags)) {
                if (!ContainerSlots(t, out var c)) continue;
                for (var i = 0; i < c->Size; i++) {
                    var sl = c->GetInventorySlot(i);
                    if (sl == null || sl->ItemId == 0) continue;
                    if (!sheet.TryGetRow(sl->ItemId, out var it)) continue;
                    if (!SlotFits(it, "MainHand")) continue;
                    if (it.ClassJobUse.RowId != jobId && !JobFits(it, jobId)) continue;
                    var row = (Id: sl->ItemId, Lv: (int)it.LevelEquip, Il: it.LevelItem.RowId);
                    if (jobLevel <= 0 || row.Lv <= jobLevel) ok.Add(row); else over.Add(row);
                }
            }
            if (ok.Count == 0) {
                tooHigh = over.OrderBy(x => x.Lv).Select(x => x.Id).FirstOrDefault();
                return 0;
            }
            return ok.OrderByDescending(x => x.Lv).ThenByDescending(x => x.Il).Select(x => x.Id).First();
        } catch { return 0; }
    }

    public static int LevelEquipOf(uint id) {
        try {
            var sheet = _data?.GetExcelSheet<Item>();
            if (sheet != null && sheet.TryGetRow(id, out var it)) return it.LevelEquip;
        } catch { }
        return 0;
    }

    public static string ItemNameOf(uint id) {
        try {
            var sheet = _data?.GetExcelSheet<Item>();
            if (sheet != null && sheet.TryGetRow(id, out var it)) return it.Name.ExtractText();
        } catch { }
        return id.ToString();
    }

    public static string JobTitle(uint jobId) {
        try {
            var sheet = _data?.GetExcelSheet<ClassJob>();
            if (sheet != null && sheet.TryGetRow(jobId, out var j)) return j.Name.ExtractText();
        } catch { }
        return "这个职业";
    }

    // 切过去之后给这个职业补一套装备记录：ICE 自己换职业也只认套装
    public static bool SaveGearset(uint jobId, out string how) {
        how = "";
        try {
            var gs = RaptureGearsetModule.Instance();
            if (gs == null) return false;
            var gid = FindGearset(jobId);
            if (gid >= 0) { gs->UpdateGearset(gid); how = $"套装 #{gid + 1} 已更新"; return true; }
            if (gs->FirstEmptyGearsetSlot() < 0) { how = "套装栏满了，这次没存"; return false; }
            var nid = gs->CreateGearset();
            how = nid >= 0 ? $"已存为套装 #{nid + 1}" : $"存套装失败（{nid}）";
            return nid >= 0;
        } catch (Exception ex) { how = "存套装失败：" + ex.Message; return false; }
    }

    public static List<uint> WornItems(out int minimum) {
        minimum = 100;
        var worn = new List<uint>();
        var inventory = InventoryManager.Instance();
        if (inventory == null || _data == null) return worn;
        var equipped = inventory->GetInventoryContainer(InventoryType.EquippedItems);
        if (equipped == null) return worn;
        var sheet = _data.GetExcelSheet<Item>();
        for (var i = 0; i < equipped->Size; i++) {
            var slot = equipped->GetInventorySlot(i);
            if (slot == null || slot->ItemId == 0) continue;
            var percent = slot->Condition / 300;
            if (percent > GbrRepair.Threshold) continue;
            // A broken tool and an item with no durability can both report zero.
            if (!sheet.TryGetRow(slot->ItemId, out var item) || item.ClassJobRepair.RowId == 0) continue;
            minimum = Math.Min(minimum, percent);
            worn.Add(slot->ItemId);
        }
        return worn;
    }

    public static string RepairHint(uint jobId) {
        var worn = WornItems(out var minimum);
        if (worn.Count == 0) return "";
        if (jobId is >= 8 and <= 15) return $"最低装备耐久 {minimum}% · 制作修理由 GBR 的制作设置控制";
        return GbrRepair.CanSelfRepair(worn)
            ? $"最低装备耐久 {minimum}% · 采集时可用暗物质自修"
            : $"最低装备耐久 {minimum}% · 有装备需要找修理商";
    }

    private static IDataManager? _data;
    public static void Init(IDataManager data) { _data = data; CosmicTool.Init(data); }

    // 生产职业的「够用线」：取这个等级的基础配方行（不带星）的建议作业精度。
    // 宇宙探索的配方按等级同步，所以这个值就是「这一级该有的强度」，打个折当够用线。
    public const double CraftEnough = 0.47;
    private static readonly Dictionary<int, int> _craftTargetCache = [];

    public static int CraftTarget(int level) {
        if (_craftTargetCache.TryGetValue(level, out var cached)) return cached;
        var sheet = _data?.GetExcelSheet<Lumina.Excel.Sheets.RecipeLevelTable>();
        if (sheet == null) return 0;
        var best = 0;
        try {
            foreach (var r in sheet) {
                if (r.RowId == 0 || r.Stars > 0) continue;   // RowId 0 是个占位行，建议值 10000，不能算进来
                if ((int)r.ClassJobLevel > level) continue;
                var s = (int)r.SuggestedCraftsmanship;
                if (s > best) best = s;
            }
        } catch { }
        var v = (int)(best * CraftEnough);
        _craftTargetCache[level] = v;
        return v;
    }

    private static readonly string[] JobAbbr = { "", "GLA", "PGL", "MRD", "LNC", "ARC", "CNJ", "THM", "CRP", "BSM", "ARM", "GSM", "LTW", "WVR", "ALC", "CUL", "MIN", "BTN", "FSH" };

    // 这件装备这个职业能不能穿
    public static bool JobFits(Item item, uint jobId) {
        try {
            var cjc = item.ClassJobCategory.Value;
            var abbr = JobAbbr.ElementAtOrDefault((int)jobId) ?? "";
            if (abbr.Length == 0) return false;
            var p = cjc.GetType().GetProperty(abbr);
            return p?.GetValue(cjc) is true;
        } catch { return false; }
    }

    // 装备栏位（0 主手 … 12 戒指），和 GearShop.EqSlots 一致
    public static readonly (int Slot, string Name, string Prop)[] Slots = [
        (0, "主手", "MainHand"), (1, "副手", "OffHand"), (2, "头部", "Head"), (3, "身体", "Body"),
        (4, "手部", "Gloves"), (6, "腿部", "Legs"), (7, "脚部", "Feet"), (8, "耳部", "Ears"),
        (9, "颈部", "Neck"), (10, "腕部", "Wrists"), (11, "戒指", "FingerL"), (12, "戒指", "FingerL"),
    ];

    // 反射很贵：换装时「每件装备 × 每个栏位」都要问一次能穿哪，几百件就是几千次反射，
    // 一次就吃掉主线程几十毫秒（游戏里表现为一帧卡顿）。所以每件装备只反射一次，
    // 结果存成位掩码，之后是纯字典查询。
    private static readonly string[] SlotProps = [
        "MainHand", "OffHand", "Head", "Body", "Gloves", "Legs", "Feet", "Ears", "Neck", "Wrists", "FingerL",
    ];
    private static Dictionary<uint, int>? _slotMask;

    private static int SlotMask(Item item) {
        _slotMask ??= [];
        var row = item.RowId;
        if (row != 0 && _slotMask.TryGetValue(row, out var cached)) return cached;
        var mask = 0;
        try {
            var esc = item.EquipSlotCategory.Value;
            var type = esc.GetType();
            for (var i = 0; i < SlotProps.Length; i++) {
                var p = type.GetProperty(SlotProps[i]);
                if (p == null) continue;
                if (Convert.ToInt32(p.GetValue(esc)) > 0) mask |= 1 << i;
            }
        } catch { mask = 0; }
        if (row != 0) _slotMask[row] = mask;
        return mask;
    }

    public static bool SlotFits(Item item, string prop) {
        var idx = Array.IndexOf(SlotProps, prop);
        return idx >= 0 && (SlotMask(item) & (1 << idx)) != 0;
    }

    public static uint EquippedId(int slot) {
        try {
            var c = InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
            var it = c->GetInventorySlot(slot);
            return it == null ? 0u : it->ItemId;
        } catch { return 0; }
    }

    // 这件是不是正穿在身上（任意栏位）
    public static bool IsEquipped(uint itemId) {
        if (itemId == 0) return false;
        foreach (var (slot, _, _) in Slots) if (EquippedId(slot) == itemId) return true;
        return false;
    }

    // 一件装备的一项属性（游戏表 BaseParam：72 = 获得力 / 73 = 鉴别力）
    private static Dictionary<(uint, int), int>? _itemStat;
    public static int ItemStat(uint itemId, int param) {
        if (itemId == 0 || _data == null) return 0;
        _itemStat ??= [];
        if (_itemStat.TryGetValue((itemId, param), out var cached)) return cached;
        var val = 0;
        try {
            if (_data.GetExcelSheet<Item>().TryGetRow(itemId, out var item)) {
                var bp = item.BaseParam;
                var nums = item.BaseParamValue;
                for (var i = 0; i < bp.Count && i < nums.Count; i++)
                    if (bp[i].RowId == param) val += nums[i];
            }
        } catch { }
        _itemStat[(itemId, param)] = val;
        return val;
    }

    public static int ItemPerception(uint itemId) => ItemStat(itemId, 73);
    public static int ItemGathering(uint itemId) => ItemStat(itemId, 72);
    public static int ItemCraftsmanship(uint itemId) => ItemStat(itemId, 70);
    public static int ItemControl(uint itemId) => ItemStat(itemId, 71);
    public static int ItemCp(uint itemId) => ItemStat(itemId, 11);   // 制作力，制作换装时算价值用

    // ── 装备栏位 ↔ 兵装库容器 ────────────────────────────────────────────────
    // 换装失败的常见原因是这一栏的兵装库满了：换下来的旧装备没地方放。所以先认准容器，
    // 再决定"直接从背包换"还是"先把要穿的挪进兵装库"。
    public static InventoryType ArmoryOf(int equipSlot) => equipSlot switch {
        0 => InventoryType.ArmoryMainHand,
        1 => InventoryType.ArmoryOffHand,
        2 => InventoryType.ArmoryHead,
        3 => InventoryType.ArmoryBody,
        4 => InventoryType.ArmoryHands,
        6 => InventoryType.ArmoryLegs,
        7 => InventoryType.ArmoryFeets,
        8 => InventoryType.ArmoryEar,
        9 => InventoryType.ArmoryNeck,
        10 => InventoryType.ArmoryWrist,
        11 or 12 => InventoryType.ArmoryRings,
        _ => InventoryType.ArmoryMainHand,
    };

    public static readonly InventoryType[] NormalBags = [
        InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4,
    ];

    private static bool ContainerSlots(InventoryType t, out InventoryContainer* c) {
        c = null;
        var im = InventoryManager.Instance();
        if (im == null) return false;
        c = im->GetInventoryContainer(t);
        return c != null && c->IsLoaded;
    }

    public static int FreeSlots(InventoryType t) {
        try {
            if (!ContainerSlots(t, out var c)) return 0;
            var free = 0;
            for (var i = 0; i < c->Size; i++) {
                var sl = c->GetInventorySlot(i);
                if (sl == null || sl->ItemId == 0) free++;
            }
            return free;
        } catch { return 0; }
    }

    public static bool IsHqAt(InventoryType type, int index) {
        if (!ContainerSlots(type, out var bag) || index < 0 || index >= bag->Size) return false;
        var item = bag->GetInventorySlot(index);
        return item != null && (item->Flags & InventoryItem.ItemFlags.HighQuality) != 0;
    }

    public static int NormalFreeSlots() => NormalBags.Sum(FreeSlots);

    // 四页普通背包里第一个真正空着的格子（ItemId == 0）。找不到 = 背包满了。
    public static bool FirstEmptyNormal(out InventoryType type, out int slot) {
        type = InventoryType.Inventory1; slot = -1;
        foreach (var t in NormalBags) {
            try {
                if (!ContainerSlots(t, out var c)) continue;
                for (var i = 0; i < c->Size; i++) {
                    var sl = c->GetInventorySlot(i);
                    if (sl != null && sl->ItemId == 0) { type = t; slot = i; return true; }
                }
            } catch { }
        }
        return false;
    }

    // 某个容器某一格里现在是什么（0 = 空 / 读不到）
    public static uint ItemAt(InventoryType type, int slot) {
        try {
            if (!ContainerSlots(type, out var c) || slot < 0 || slot >= c->Size) return 0;
            var sl = c->GetInventorySlot(slot);
            return sl == null ? 0u : sl->ItemId;
        } catch { return 0; }
    }

    // 已经拥有的装备：身上穿的 + 四页普通背包 + 全部兵装库。买之前一律先查这个。
    public static HashSet<uint> OwnedIds() {
        var set = new HashSet<uint>();
        var types = new List<InventoryType> { InventoryType.EquippedItems };
        types.AddRange(NormalBags);
        types.AddRange(Enum.GetValues<InventoryType>().Where(t => t.ToString().StartsWith("Armory")));
        foreach (var t in types) {
            try {
                if (!ContainerSlots(t, out var c)) continue;
                for (var i = 0; i < c->Size; i++) {
                    var sl = c->GetInventorySlot(i);
                    if (sl != null && sl->ItemId != 0) set.Add(sl->ItemId);
                }
            } catch { }
        }
        return set;
    }
    public static int ArmoryFreeSlots() => Enum.GetValues<InventoryType>().Where(t => t.ToString().StartsWith("Armory")).Sum(FreeSlots);

    // 普通背包里找这件（不含兵装库）
    public static bool InNormalBags(uint itemId, out InventoryType type, out int slot) {
        type = InventoryType.Inventory1; slot = -1;
        foreach (var t in NormalBags) {
            try {
                if (!ContainerSlots(t, out var c)) continue;
                for (var i = 0; i < c->Size; i++) {
                    var it = c->GetInventorySlot(i);
                    if (it != null && it->ItemId == itemId) { type = t; slot = i; return true; }
                }
            } catch { }
        }
        return false;
    }

    // 兵装库里找这件
    public static bool InArmory(uint itemId, out InventoryType type, out int slot) {
        type = InventoryType.ArmoryMainHand; slot = -1;
        foreach (var t in Enum.GetValues<InventoryType>()) {
            if (!t.ToString().StartsWith("Armory")) continue;
            try {
                if (!ContainerSlots(t, out var c)) continue;
                for (var i = 0; i < c->Size; i++) {
                    var it = c->GetInventorySlot(i);
                    if (it != null && it->ItemId == itemId) { type = t; slot = i; return true; }
                }
            } catch { }
        }
        return false;
    }

    // 把一件装备挪进这个栏位的兵装库（换装前先腾位置）。返回 false = 兵装库这一栏满了。
    public static bool MoveIntoArmory(uint itemId, int equipSlot) {
        try {
            var im = InventoryManager.Instance();
            if (im == null) return false;
            var armory = ArmoryOf(equipSlot);
            var srcType = InventoryType.Inventory1;
            var srcSlot = -1;
            if (!InNormalBags(itemId, out srcType, out srcSlot)) return true;   // 本来就在兵装库/身上
            if (!ContainerSlots(armory, out var ac)) return false;
            for (var i = 0; i < ac->Size; i++) {
                var sl = ac->GetInventorySlot(i);
                if (sl == null || sl->ItemId != 0) continue;
                im->MoveItemSlot(srcType, (ushort)srcSlot, armory, (ushort)i, true);
                return true;
            }
            return false;
        } catch { return false; }
    }

    // 兵装库这一栏里最差的一件（装等最低、且不是要穿的那件）——满了就拿它跟背包里的一件换出来
    public static uint WorstInArmory(int equipSlot, HashSet<uint> exclude) {
        try {
            var armory = ArmoryOf(equipSlot);
            if (!ContainerSlots(armory, out var ac)) return 0;
            var sheet = _data?.GetExcelSheet<Item>();
            uint worst = 0;
            var worstLv = int.MaxValue;
            for (var i = 0; i < ac->Size; i++) {
                var sl = ac->GetInventorySlot(i);
                if (sl == null || sl->ItemId == 0) continue;
                var id = sl->ItemId;
                if (exclude.Contains(id)) continue;
                var lv = sheet != null && sheet.TryGetRow(id, out var it) ? (int)it.LevelEquip : 0;
                if (lv >= worstLv) continue;
                worstLv = lv;
                worst = id;
            }
            return worst;
        } catch { return 0; }
    }

    // ── 采集点难度 ────────────────────────────────────────────────────────────
    // 成功率看的是「获得力」。每个采集点有一张游戏表（GatheringItemLevelConvertTable）
    // 对应的基础获得力，GBR 的内嵌表 IlvConvertTable.csv 就是它，按 GatheringItemLevel
    // 的行号索引。练级时拿「这一档采集物的基础获得力」当够用线，比拍脑袋的等级换算准得多。
    private static Dictionary<uint, int>? _glvRow;   // 采集物 → GatheringItemLevel 行号
    private static ushort[]? _baseGathering;         // 行号 → 基础获得力

    private static int GlvRowOf(uint itemId) {
        if (_data == null) return 0;
        if (_glvRow == null) {
            var map = new Dictionary<uint, int>();
            try {
                foreach (var gi in _data.GetExcelSheet<Lumina.Excel.Sheets.GatheringItem>()) {
                    var id = gi.Item.RowId;
                    if (id == 0 || gi.GatheringItemLevel.RowId == 0) continue;
                    map[id] = Math.Max(map.GetValueOrDefault(id), (int)gi.GatheringItemLevel.RowId);
                }
            } catch { }
            _glvRow = map;
        }
        return _glvRow.GetValueOrDefault(itemId);
    }

    private static ushort[] LoadBaseGathering() {
        var list = new List<ushort>();
        try {
            var asm = GbrVendor.Gbr();
            using var s = asm?.GetManifestResourceStream("GatherBuddy.CustomInfo.IlvConvertTable.csv");
            if (s != null) {
                using var r = new System.IO.StreamReader(s);
                r.ReadLine();
                while (r.ReadLine() is { } line) {
                    if (line.Length <= 5) break;
                    var p = line.Split(',');
                    if (p.Length < 3) continue;
                    if (!int.TryParse(p[0], out var idx) || !ushort.TryParse(p[1], out var g)) continue;
                    while (list.Count < idx + 1) list.Add(0);
                    list[idx] = g;
                }
            }
        } catch { }
        // GBR 还没加载时读不到：这次不缓存，下次再读
        _baseGathering = list.Count > 100 ? list.ToArray() : null;
        return list.ToArray();
    }

    private static int BaseGatheringAt(int idx) {
        if (idx <= 0) return 0;
        var arr = _baseGathering ?? LoadBaseGathering();
        if (arr.Length == 0) return 0;
        if (idx >= arr.Length) idx = arr.Length - 1;
        for (var i = idx; i >= 0; i--) if (arr[i] > 0) return arr[i];   // 表是稀疏的，往上找最近一行
        return 0;
    }

    // 这个采集物的基础获得力（成功率的分水岭）。0 = 查不到（宇宙探索的自定义节点等）。
    public static int BaseGathering(uint itemId) => BaseGatheringAt(GlvRowOf(itemId));

    // 「够用」的线：基础获得力的 65%。这条线只用来决定"要不要出门买"，不是"买到这个数"。
    //
    // 以前是 90%：但 NPC 商店的整套装备到 60 级以后最多只到基础值的 70~77%（70 级 77%、90 级 77%、
    // 100 级 76%），90% 根本买不到。于是每升一级都判定"还差"，接着走"每个栏位买最好的那件"的兜底
    // 分支 → 每级一整套。63 级一次 11 万金币，50→100 一共 28 趟 386 万。
    //
    // 按 65% 触发重算（只看一套装备，模拟 63→100）：15 趟 / 264 万 → 10 趟 / 114 万，
    // 触发点落在 63、71、75、81、86、91、96 这些"商店换了新档次、平均值被基础值甩开"的关口，
    // 而不是每一级。买的时候直接买到能买到的最好，中间等级不再动。
    public const double EnoughRatio = 0.65;
    public static int EnoughFor(int baseGathering) => baseGathering > 0 ? (int)Math.Ceiling(baseGathering * EnoughRatio) : 0;

    // 一趟最多花多少：一件装备几百到几万金币，十几件也就十几万；超过这个数说明计划错了。
    public const long TripBudget = 80_000;

    // 出门买的时候补到基础获得力的多少（够得着的话）。
    public const double TargetRatio = 0.85;

    // 单件至少提升这么多才值得为它跑一趟（首饰这种不加获得力的根本进不了候选）。
    public const int MinGain = 20;

    // 这个玩家等级该有的基础获得力（按等级对应的采集等级查）——宇宙探索的任务采集物没有
    // GatheringItem 行，用它当够用线。
    private static Dictionary<int, int>? _glvRowByLevel;
    public static int BaseGatheringForLevel(int level) {
        if (_data == null) return 0;
        if (_glvRowByLevel == null) {
            var map = new Dictionary<int, int>();
            try {
                foreach (var r in _data.GetExcelSheet<Lumina.Excel.Sheets.GatheringItemLevelConvertTable>()) {
                    var lv = (int)r.GatheringItemLevel;
                    if (lv <= 0) continue;
                    var row = (int)r.RowId;
                    if (map.TryGetValue(lv, out var cur) && cur <= row) continue;   // 取无星的最低行号
                    map[lv] = row;
                }
            } catch { }
            _glvRowByLevel = map;
        }
        if (_glvRowByLevel.Count == 0) return 0;
        var best = 0;
        foreach (var (lv, row) in _glvRowByLevel)
            if (lv <= level && lv > best) best = lv;
        return best == 0 ? 0 : BaseGatheringAt(_glvRowByLevel[best]);
    }

    // 一批采集物需要多少获得力 / 鉴别力（各取最高的一项）
    public static int GatheringFor(IEnumerable<uint> itemIds) {
        var need = 0;
        foreach (var id in itemIds) need = Math.Max(need, BaseGathering(id));
        return need;
    }

    // 身上这套是不是该职业的（主手能穿就算）
    public static bool IsWearingFor(uint jobId) {
        try {
            var id = EquippedId(0);
            if (id == 0 || _data == null) return false;
            return _data.GetExcelSheet<Item>().TryGetRow(id, out var item) && JobFits(item, jobId);
        } catch { return false; }
    }

    // 一批采集物的鉴别力要求（游戏表 GatheringItem.PerceptionReq，每个采集点自己的值）。
    // 返回最高的一项：鉴别力达到它才算这个采集点挖得动。
    private static Dictionary<uint, int>? _percReq;
    public static int PerceptionReq(uint itemId) {
        if (_data == null) return 0;
        if (_percReq == null) {
            var map = new Dictionary<uint, int>();
            try {
                foreach (var gi in _data.GetExcelSheet<Lumina.Excel.Sheets.GatheringItem>()) {
                    var id = gi.Item.RowId;
                    if (id == 0) continue;
                    map[id] = Math.Max(map.GetValueOrDefault(id), (int)gi.PerceptionReq);
                }
            } catch { }
            _percReq = map;
        }
        return _percReq.GetValueOrDefault(itemId);
    }

    public static int PerceptionFor(IEnumerable<uint> itemIds) {
        var need = 0;
        foreach (var id in itemIds) need = Math.Max(need, PerceptionReq(id));
        return need;
    }

    // 身上装备的平均「装备等级」（不是品级）。只用于界面说明，不再用来压低采集档位。
    public static int GearLevel() {
        if (_data == null) return 0;
        try {
            var c = InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
            if (c == null) return 0;
            var sheet = _data.GetExcelSheet<Item>();
            int sum = 0, n = 0, main = 0;
            foreach (var (slot, _, _) in Slots) {
                var it = c->GetInventorySlot(slot);
                if (it == null || it->ItemId == 0 || !sheet.TryGetRow(it->ItemId, out var item)) continue;
                sum += item.LevelEquip; n++;
                if (slot == 0) main = item.LevelEquip;
            }
            if (n == 0) return 0;
            var avg = sum / n;
            return main > 0 ? Math.Min(avg, main + 5) : avg;
        } catch { return 0; }
    }
}

// 把装备凑到「这个采集点够用」：先穿背包里更好的，再按每金币提升最多从 NPC 买最少的几件。
// 够用线是采集物的基础获得力（成功率），有鉴别力门槛时一并算上。
// 不是"最低装等"，也不是"推荐装备"：只买能把差额补上的那几件，够用就停。
internal sealed unsafe partial class GearShop {
    // 只差一点点就不算不了够：低于够用线的 90% 才值得花钱跑一趟（1417/1424 这种只差 7 点绝不能买）
    private const double CraftBuyLine = 0.9;
    // 两趟 NPC 装备之间至少隔这么多级：一身装备要顶十几级，1~100 全程最多出门 3~4 次
    private const int MinBuyGap = 12;
    private const long CraftTripBudget = 40_000;      // 一趟先按 4 万挑「最便宜又顶用」的几件
    private const long CraftTripBudgetMax = 70_000;   // 4 万够不到线时最多放宽到 7 万
    private const int MaxCraftItemsPerTrip = 3;
    // 上一次真正开始买装备时的等级 / 计划里的等级：两趟之间至少隔 MinBuyGap 级
    private int _buyAtLevel;
    private int _buyLevel;

    public enum Phase { Idle, Preparing, Buying, Equipping, Done, Blocked }

    private readonly IPluginLog _log;
    private readonly IDataManager _data;
    private readonly ICondition _cond;
    private readonly IClientState _client;
    private readonly AutoCollectConfig _cfg;
    private HashSet<uint>? _shops;

    // 「非必要不购买」：平时只看免费换装；同一个职业同一级连续做失败才允许出门花钱
    private int _failCount;
    private long _failFirst, _failLast;
    private uint _failJob;
    private int _failLevel;

    public void NoteCraftFailure(uint jobId, int level) {
        var now = Environment.TickCount64;
        if (jobId != _failJob || level != _failLevel || now - _failFirst > 15 * 60_000) {
            _failJob = jobId; _failLevel = level; _failCount = 0; _failFirst = now;
        }
        _failCount++;
        _failLast = now;
        _log.Warning($"[GearShop] 制作失败第 {_failCount} 次（{jobId} Lv{level}）{( _failCount >= 2 ? "· 这一级确实做不动了，可以补装备" : "")}");
    }

    // 真的做不动才算必要：同一职业同一级、15 分钟内失败 ≥2 次
    public bool Necessary(uint jobId, int level)
        => _failCount >= 2 && jobId == _failJob && level == _failLevel
           && Environment.TickCount64 - _failLast < 15 * 60_000;

    private void ClearNecessity() { _failCount = 0; _failJob = 0; _failLevel = 0; _failFirst = 0; }

    public Phase Current { get; private set; } = Phase.Idle;
    public string Status { get; private set; } = "";
    public bool Enabled { get; private set; }

    private Guid _list = Guid.Empty;
    private uint _job;
    private int _level, _needG, _needP;
    private int _round;
    private long _startedAt, _blockUntil, _equipNext;
    private List<(uint Item, int Slot)> _pending = [];
    private int _equipTries;
    private long _waitSince;

    // 出门前先站稳：刚交完任务/升级动画/还在走路时游戏不接传送，GBR 会一直傻等
    private long _prepStart, _settleSince, _nextBuyTry;
    private Vector3 _settlePos;
    private string _planNames = "";
    // 买的过程中有没有真的在动（读条传送 / 过图 / 换地图 / 走路）
    private uint _startTerritory;
    private Vector3 _startPos;
    private bool _sawTravel, _sawGbrBusy;
    private Vector3 _lastBuyPos;
    private long _dismountNext;
    private int _dismountTries;
    private int _stuckRetries;

    public GearShop(IPluginLog log, IDataManager data, ICondition cond, IClientState client, AutoCollectConfig cfg) {
        _log = log; _data = data; _cond = cond; _client = client; _cfg = cfg;
        PlayerGear.Init(data);
    }

    public bool Busy => Current is Phase.Preparing or Phase.Buying or Phase.Equipping;

    private static unsafe Vector3 PlayerPos() {
        try {
            var ctrl = FFXIVClientStructs.FFXIV.Client.Game.Control.Control.Instance();
            if (ctrl == null || ctrl->LocalPlayer == null) return Vector3.Zero;
            return ctrl->LocalPlayer->Position;
        } catch { return Vector3.Zero; }
    }

    // 现在能不能发传送：对话、读条、过图、采集、战斗、跳跃中都不行
    private bool FreeToTravel =>
        !(_cond[ConditionFlag.OccupiedInEvent] || _cond[ConditionFlag.OccupiedInQuestEvent]
          || _cond[ConditionFlag.OccupiedInCutSceneEvent] || _cond[ConditionFlag.Occupied]
          || _cond[ConditionFlag.Occupied30] || _cond[ConditionFlag.Occupied33]
          || _cond[ConditionFlag.Occupied38] || _cond[ConditionFlag.Occupied39]
          || _cond[ConditionFlag.OccupiedSummoningBell] || _cond[ConditionFlag.Casting]
          || _cond[ConditionFlag.BetweenAreas] || _cond[ConditionFlag.BetweenAreas51]
          || _cond[ConditionFlag.Gathering] || _cond[ConditionFlag.ExecutingGatheringAction]
          || _cond[ConditionFlag.Crafting] || _cond[ConditionFlag.Jumping61]
          || _cond[ConditionFlag.InCombat] || _cond[ConditionFlag.Unconscious]);

    // 这一轮没得出结论（商店数据还在读 / 正在切地图）——调用方不要因为 false 就降档
    public bool Waiting { get; private set; }

    // 这轮已经买过一次、而且发现「商店买到底也够不着」：别再出去买第二趟（会来回传送、还会打断宇宙探索）
    private bool _atCeiling;
    public bool AtCeiling => _atCeiling;

    // 正在等商店装备换代（见 Ensure 里的「马上换代」判断）：这时候采集练级别降档
    public bool HoldingForTier { get; private set; }

    public void SetEnabled(bool value) {
        if (Enabled == value) return;
        Enabled = value;
        if (!value) Cancel();
    }

    public void Cancel() {
        Waiting = false;
        if (!Busy) return;
        if (Current == Phase.Buying) GbrVendor.Stop();
        Current = Phase.Idle;
        _settleSince = 0;
        Status = "已停止购买和换装";
    }

    // 全部 NPC 商店（金币）卖的东西
    private HashSet<uint> ShopItems {
        get {
            if (_shops != null) return _shops;
            _shops = [];
            try {
                foreach (var shop in _data.GetSubrowExcelSheet<GilShopItem>())
                    foreach (var sub in shop)
                        if (sub.Item.RowId != 0) _shops.Add(sub.Item.RowId);
            } catch (Exception ex) { _log.Warning($"[GearShop] vendor set: {ex.Message}"); }
            return _shops;
        }
    }

    private static readonly InventoryType[] BagTypes = [
        InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4,
        InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand, InventoryType.ArmoryHead, InventoryType.ArmoryBody,
        InventoryType.ArmoryHands, InventoryType.ArmoryLegs, InventoryType.ArmoryFeets, InventoryType.ArmoryEar,
        InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings,
    ];

    private static string SlotName(int slot) {
        foreach (var (s, name, _) in PlayerGear.Slots) if (s == slot) return name;
        return slot.ToString();
    }

    private string ItemName(uint id)
        => _data.GetExcelSheet<Item>().TryGetRow(id, out var it) ? it.Name.ExtractText() : id.ToString();

    private uint Gil() {
        try { return InventoryManager.Instance()->GetGil(); } catch { return 0; }
    }

    private int ItemLv(uint id) => _data.GetExcelSheet<Item>().TryGetRow(id, out var it) ? it.LevelItem.RowId switch {
        var l when l > 0 => (int)l, _ => it.LevelEquip } : 0;

    private static int G(uint id) => PlayerGear.ItemGathering(id);
    private static int P(uint id) => PlayerGear.ItemPerception(id);
    private static int CurG(int slot) => G(PlayerGear.EquippedId(slot));
    private static int CurP(int slot) => P(PlayerGear.EquippedId(slot));

    // 身上每个栏位的获得力/鉴别力，循环前取一次。
    // CurG/CurP 每次都要进游戏取一遍装备容器，放在「每件 × 每栏位」里就是几千次原生调用。
    private static (Dictionary<int, int> G, Dictionary<int, int> P) WornGather() {
        var g = new Dictionary<int, int>();
        var p = new Dictionary<int, int>();
        foreach (var (slot, _, _) in PlayerGear.Slots) {
            var eid = PlayerGear.EquippedId(slot);
            g[slot] = G(eid);
            p[slot] = P(eid);
        }
        return (g, p);
    }

    // 这件装备对「还缺的那一项」值多少：缺的那项按比例算，已经够的那项掉了算负分
    private static double Val(int gainG, int gainP, int lackG, int lackP)
        => (lackG > 0 ? gainG / (double)lackG : gainG < 0 ? gainG / 2000.0 : 0)
         + (lackP > 0 ? gainP / (double)lackP : gainP < 0 ? gainP / 2000.0 : 0);

    public string Summary(uint jobId, int level) {
        if (jobId is not (16 or 17 or 18) and not (>= 8 and <= 15)) return "";
        var avg = 0;
        var n = 0;
        foreach (var (slot, _, _) in PlayerGear.Slots) {
            var id = PlayerGear.EquippedId(slot);
            if (id == 0) continue;
            avg += ItemLv(id);
            n++;
        }
        var ilvl = n > 0 ? avg / n : 0;
        return jobId is 16 or 17
            ? $"装备平均品级 {ilvl}，共 {n} 件 · 获得力 {PlayerGear.Gathering} / 鉴别力 {PlayerGear.Perception}"
            : $"装备平均品级 {ilvl}，共 {n} 件";
    }


    // 背包/兵装库里能提升短板的装备（同栏位、这个职业能穿、等级够），每个栏位最多一件
    private List<(uint Item, int Slot)> BetterInBags(uint jobId, int level, int needG, int needP) {
        var best = new Dictionary<int, (uint Id, double Val)>();
        var items = _data.GetExcelSheet<Item>();
        var im = InventoryManager.Instance();
        if (im == null) return [];
        var g0 = PlayerGear.Gathering;
        var p0 = PlayerGear.Perception;
        var lackG = Math.Max(0, needG - g0);
        var lackP = Math.Max(0, needP - p0);
        var slackG = Math.Max(0, g0 - needG);   // 富余多少：换装时最多允许掉这么多
        var slackP = Math.Max(0, p0 - needP);
        var toolMain = ToolOwnsMain(jobId, level);
        var (wornG, wornP) = WornGather();
        foreach (var t in BagTypes) {
            var c = im->GetInventoryContainer(t);
            if (c == null) continue;
            for (var i = 0; i < c->Size; i++) {
                var s = c->GetInventorySlot(i);
                if (s == null || s->ItemId == 0) continue;
                var id = s->ItemId;
                if (!items.TryGetRow(id, out var item)) continue;
                if (item.LevelEquip == 0 || item.LevelEquip > level) continue;
                if (!PlayerGear.JobFits(item, jobId)) continue;
                if (_equipFailed.Contains(id)) continue;   // 试过穿不上，别再选
                var g = G(id);
                var p = P(id);
                foreach (var (slot, _, prop) in PlayerGear.Slots) {
                    if (slot == 0 && toolMain) continue;
                    if (!PlayerGear.SlotFits(item, prop)) continue;
                    // 戒指有左右两个栏位，都要看：挑现在最差的那个换
                    if (slot == 12 && best.TryGetValue(11, out var l) && l.Id == id && item.IsUnique) break;
                    var gainG = g - wornG[slot];
                    var gainP = p - wornP[slot];
                    if (gainG < -slackG || gainP < -slackP) continue;   // 别把已经够的一项换成不够
                    var v = Val(gainG, gainP, lackG, lackP);
                    if (v <= 0) continue;
                    if (!best.TryGetValue(slot, out var cur) || cur.Val < v) best[slot] = (id, v);
                }
            }
        }
        return best.Where(kv => kv.Value.Val > 0).Select(kv => (kv.Value.Id, kv.Key)).ToList();
    }

    // 从 NPC 商店凑够差额：每个栏位按「每金币提升」挑一件，够用就停
    private List<Opt> Plan(uint jobId, int level, int needG, int needP, out long cost, out List<string> names) {
        cost = 0;
        names = [];
        var items = _data.GetExcelSheet<Item>();
        var gil = Gil();
        long budget = Math.Min(PlayerGear.TripBudget, (long)gil * 9 / 10);
        var g0 = PlayerGear.Gathering;
        var p0 = PlayerGear.Perception;
        // 获得力：掉到够用线（基础 65%）以下才会走到这里；既然出门了，就一次补到基础 85%
        // （60 级以后商店到不了 85%，等于"每个栏位买当前最好的"），之后几级都不用再来。
        var wantG = needG > 0 && g0 < needG ? (int)Math.Ceiling(needG / PlayerGear.EnoughRatio * PlayerGear.TargetRatio) : 0;
        var lackG = Math.Max(0, wantG - g0);
        // 鉴别力是采集点的硬门槛：补到刚好够就行
        var lackP = Math.Max(0, needP - p0);
        var slackG = Math.Max(0, g0 - needG);
        var slackP = Math.Max(0, p0 - needP);
        var cands = new List<Opt>();
        var owned = PlayerGear.OwnedIds();
        var keepToolMain = ToolOwnsMain(jobId, level);
        var (wornG, wornP) = WornGather();
        foreach (var id in ShopItems) {
            if (_cfg.IsBadGear(id)) continue;   // 以前去过、商店里其实没有 / 走不到
            if (_equipFailed.Contains(id)) continue;                  // 买过一次，穿不上
            if (owned.Contains(id)) continue;                         // 身上/背包/兵装库已经有，买第二件纯浪费

            if (!items.TryGetRow(id, out var item)) continue;
            if (item.LevelEquip < 1 || item.LevelEquip > level) continue;
            if (item.PriceMid == 0 || item.PriceMid > budget) continue;
            if (!PlayerGear.JobFits(item, jobId)) continue;
            var g = G(id);
            var p = P(id);
            if (g <= 0 && p <= 0) continue;
            foreach (var (slot, _, prop) in PlayerGear.Slots) {
                if (slot == 0 && keepToolMain) continue;   // 主手是宇宙工具，不买普通武器
                if (!PlayerGear.SlotFits(item, prop)) continue;
                var gainG = g - wornG[slot];
                var gainP = p - wornP[slot];
                if (gainG < -slackG || gainP < -slackP) continue;   // 别把已经够的一项换成不够
                var v = Val(gainG, gainP, lackG, lackP);
                if (v <= 0) continue;      // 戒指两个栏位都要试
                // 只加几点获得力的不值得跑一趟、占一格背包（鉴别力是门槛，不设下限）
                if (!(lackG > 0 && gainG >= PlayerGear.MinGain) && !(lackP > 0 && gainP > 0)) continue;
                cands.Add(new Opt(id, slot, gainG, gainP, item.PriceMid));
            }
        }

        // 每个栏位只留最划算的几件，再问 GBR「这个 NPC 卖不卖」——
        // 不筛的话会挑到商店表里有、但 GBR 没有购买路线的货（以前就是这样买不动）
        if (cands.Count > 0 && !GbrVendor.VendorReady()) {
            Status = "GBR 正在读商店数据，稍等…";
            return [];
        }
        var shortlist = cands
            .GroupBy(o => o.Slot)
            .SelectMany(grp => grp.OrderByDescending(o => Val(o.GainG, o.GainP, lackG, lackP) / Math.Max(1, o.Price)).Take(8))
            .Where(o => GbrVendor.CanBuy(o.ItemId))
            .OrderByDescending(o => Val(o.GainG, o.GainP, lackG, lackP) / Math.Max(1, o.Price))
            .ToList();

        // 商店里每个栏位最好的那件都穿上也凑不够 → 别按性价比一件件试（会来回跑好几趟），
        // 直接每个栏位买能买到的最好那件，一趟买完。
        var bestPerSlot = cands
            .GroupBy(o => o.Slot)
            .Select(grp => grp.OrderByDescending(o => lackG > 0 ? o.GainG : o.GainP).ThenBy(o => o.Price)
                .Take(8).FirstOrDefault(o => GbrVendor.CanBuy(o.ItemId)))
            .Where(o => o.ItemId != 0)
            .ToList();
        var maxG = bestPerSlot.Sum(o => Math.Max(0, o.GainG));
        var maxP = bestPerSlot.Sum(o => Math.Max(0, o.GainP));
        if ((lackG > 0 && maxG < lackG) || (lackP > 0 && maxP < lackP)) {
            // 预算有上限：先买每金币提升最多的，钱不够时留下的是最不划算的那几件
            shortlist = bestPerSlot
                .Where(o => (lackG > 0 && o.GainG > 0) || (lackP > 0 && o.GainP > 0))
                .OrderByDescending(o => Val(o.GainG, o.GainP, Math.Max(1, lackG), Math.Max(1, lackP)) / Math.Max(1, o.Price))
                .ToList();
            lackG = lackG > 0 ? int.MaxValue / 4 : 0;   // 让下面的循环不因「已经够了」提前停
            lackP = lackP > 0 ? int.MaxValue / 4 : 0;
        }

        var used = new HashSet<int>();
        var usedIds = new HashSet<uint>();
        var chosen = new List<Opt>();
        var leftG = lackG;
        var leftP = lackP;
        foreach (var o in shortlist) {
            if (leftG <= 0 && leftP <= 0) break;
            if (used.Contains(o.Slot)) continue;
            if (cost + o.Price > budget) continue;
            // 已经够了的那一项就别再为它花钱；只加这一项的一律跳过
            if (leftG <= 0 && o.GainG > 0 && o.GainP <= 0) continue;
            if (leftP <= 0 && o.GainP > 0 && o.GainG <= 0) continue;
            if (o.Slot is 11 or 12 && usedIds.Contains(o.ItemId) && items.TryGetRow(o.ItemId, out var ring) && ring.IsUnique) continue;
            chosen.Add(o);
            used.Add(o.Slot);
            usedIds.Add(o.ItemId);
            cost += o.Price;
            leftG -= Math.Max(0, o.GainG);
            leftP -= Math.Max(0, o.GainP);
            names.Add(items.TryGetRow(o.ItemId, out var n) ? n.Name.ExtractText() : o.ItemId.ToString());
        }
        return chosen;
    }

    private uint _craftJob;
    private int _craftLevel;

    // 制作职业的装备价值：作业精度 + 加工精度 + 一点制作力
    private static double CraftVal(uint id)
        => PlayerGear.ItemCraftsmanship(id) + PlayerGear.ItemControl(id) + PlayerGear.ItemCp(id) * 0.3;

    // 主手要不要留给宇宙工具：勾了「研明威工具」并且手上有这个职业穿得上的工具
    private bool ToolOwnsMain(uint jobId, int level)
        => _cfg.UseCosmicTool && CosmicTool.BestFor(jobId, level) != 0;

    // 制作职业：背包/兵装库里能穿的、比现在这套好的（同职业、等级够、同栏位）
    private List<(uint Item, int Slot)> CraftBetterInBags(uint jobId, int level, bool skipMain = false) {
        var items = _data.GetExcelSheet<Item>();
        var im = InventoryManager.Instance();
        if (im == null) return [];
        // 身上这套只取一次：EquippedId 每次都要进游戏取一次装备容器，放进「每件 × 每栏位」
        // 的内层循环就是几千次原生调用，一帧能卡出几十毫秒。
        var wornId = new Dictionary<int, uint>();
        var wornVal = new Dictionary<int, double>();
        foreach (var (slot, _, _) in PlayerGear.Slots) {
            var cur = PlayerGear.EquippedId(slot);
            wornId[slot] = cur;
            wornVal[slot] = cur == 0 ? 0 : CraftVal(cur);
        }
        var best = new Dictionary<int, (uint Id, double Val)>();
        foreach (var t in BagTypes) {
            var c = im->GetInventoryContainer(t);
            if (c == null || !c->IsLoaded) continue;
            for (var i = 0; i < c->Size; i++) {
                var sl = c->GetInventorySlot(i);
                if (sl == null || sl->ItemId == 0) continue;
                var id = sl->ItemId;
                if (_equipFailed.Contains(id)) continue;
                if (CosmicTool.IsTool(id)) continue;   // 宇宙工具由 EnsureCosmicTool 单独管
                if (!items.TryGetRow(id, out var item)) continue;
                if (item.LevelEquip == 0 || item.LevelEquip > level) continue;
                if (!PlayerGear.JobFits(item, jobId)) continue;
                var v = CraftVal(id);
                if (v <= 0) continue;
                foreach (var (slot, _, prop) in PlayerGear.Slots) {
                    if (slot is 11 or 12) continue;   // 两个戒指位只算一次
                    if (slot == 0 && skipMain) continue;
                    if (!PlayerGear.SlotFits(item, prop)) continue;
                    if (wornId[slot] == id) continue;
                    if (v <= wornVal[slot]) continue;
                    if (!best.TryGetValue(slot, out var b) || b.Val < v) best[slot] = (id, v);
                }
            }
        }
        return best.Select(kv => (kv.Value.Id, kv.Key)).ToList();
    }

    // 制作职业：换职业时先把背包/兵装库里能补的穿上（不花钱）
    // 关掉「自动买装备」时仍然走这里：只穿背包/兵装库里的，一步也不去 NPC 花金币
    public bool Ensure(uint jobId, int level) {
        if (jobId is < 8 or > 15) return false;
        if (Busy) return true;
        if (jobId == _craftJob && level == _craftLevel) return false;   // 这个职业这一级已经扫过
        if (_cond[ConditionFlag.Occupied39] || _cond[ConditionFlag.Crafting] || _cond[ConditionFlag.BetweenAreas]) {
            Waiting = true;
            return false;
        }
        _craftJob = jobId;
        _craftLevel = level;
        _job = jobId;
        var bag = CraftBetterInBags(jobId, level, ToolOwnsMain(jobId, level));
        if (bag.Count == 0) return false;
        StartEquip(bag, $"换职业：先穿背包/兵装库里更好的 {bag.Count} 件");
        return true;
    }

    // ── 研明威的宇宙工具 ─────────────────────────────────────────────────────
    // 手上有这个职业穿得上的工具、主手却不是它 → 换上（兵装库满了 StartEquip 会从背包直接换）。
    // 不看「自动买装备」开关，只看「研明威工具」那个勾。
    public string ToolStatus { get; private set; } = "";
    private long _toolNext;
    private uint _toolFailed;
    private long _toolFailUntil;

    // ICE 的「宇宙工具完成时自动交付」要求工具不在身上（拿在手里的东西交不进去）。
    // ToolHold = ICE 这时候正要去交工具：先把主手换成别的武器，交完自动把新工具穿回去。
    public bool ToolHold { get; set; }
    private bool _toolHeld;

    // 兵装库/背包里能顶主手的普通武器（不是宇宙工具），挑属性最好的一把
    private uint SpareMain(uint jobId, int level) {
        var items = _data.GetExcelSheet<Item>();
        uint best = 0;
        var bestScore = -1;
        foreach (var id in PlayerGear.OwnedIds()) {
            if (id == 0 || CosmicTool.IsTool(id)) continue;
            if (!items.TryGetRow(id, out var it)) continue;
            if (it.LevelEquip < 1 || it.LevelEquip > level) continue;
            if (it.EquipSlotCategory.RowId is not (1 or 13)) continue;
            if (!PlayerGear.JobFits(it, jobId)) continue;
            var score = PlayerGear.ItemCraftsmanship(id) + PlayerGear.ItemGathering(id) + PlayerGear.ItemPerception(id);
            if (score > bestScore) { bestScore = score; best = id; }
        }
        return best;
    }

    public bool EnsureCosmicTool(uint jobId, int level) {
        if (Busy) return true;
        if (!_cfg.UseCosmicTool || jobId is < 8 or > 18) { ToolStatus = ""; ToolHold = false; return false; }
        var now = Environment.TickCount64;
        if (!ToolHold && _toolHeld) {
            _toolHeld = false;
            _toolNext = 0;          // 交完了：马上看要不要穿新的
            _toolFailed = 0;
        }
        if (ToolHold) {
            var worn = PlayerGear.EquippedId(0);
            if (worn == 0 || !CosmicTool.IsTool(worn)) {
                _toolHeld = true;
                ToolStatus = "宇宙工具已放进兵装库，等研明威那边交完再穿回去";
                return false;
            }
            if (now < _toolNext) return false;
            _toolNext = now + 3_000;
            if (_cond[ConditionFlag.Occupied39] || _cond[ConditionFlag.Crafting] || _cond[ConditionFlag.BetweenAreas]
                || _cond[ConditionFlag.Gathering] || _cond[ConditionFlag.ExecutingGatheringAction]) {
                ToolStatus = "等这一单做完，先把宇宙工具换下来交给研明威";
                return false;
            }
            var spare = SpareMain(jobId, level);
            if (spare == 0) {
                ToolStatus = "要交宇宙工具，但兵装库里没有别的武器能顶主手：先这样交，交不动就手动换一下";
                return false;
            }
            _job = jobId;
            _toolHeld = true;
            ToolStatus = "交工具前先换下 " + CosmicTool.Name(worn);
            StartEquip([(spare, 0)], $"交工具前先把 {CosmicTool.Name(worn)} 换下来（交完自动穿新的）");
            return true;
        }
        if (now < _toolNext) return false;
        _toolNext = now + 5_000;
        var best = CosmicTool.BestFor(jobId, level);
        if (best == 0) {
            ToolStatus = "还没有这个职业穿得上的宇宙工具（去研明威领，或等级还不够）";
            return false;
        }
        var cur = PlayerGear.EquippedId(0);
        if (cur == best) { ToolStatus = "宇宙工具：" + CosmicTool.Name(best); return false; }
        if (best == _toolFailed && now < _toolFailUntil) return false;
        // 制作窗口开着 / 正在采集 / 过图：换不了，等这一单做完
        if (_cond[ConditionFlag.Occupied39] || _cond[ConditionFlag.Crafting] || _cond[ConditionFlag.BetweenAreas]
            || _cond[ConditionFlag.Gathering] || _cond[ConditionFlag.ExecutingGatheringAction]) {
            ToolStatus = $"等这一单做完再换上宇宙工具 {CosmicTool.Name(best)}";
            return false;
        }
        _equipFailed.Remove(best);
        _toolFailed = best;
        _toolFailUntil = now + 10 * 60_000;   // 换不上的话 10 分钟内别反复试
        _job = jobId;
        ToolStatus = "换上宇宙工具 " + CosmicTool.Name(best);
        StartEquip([(best, 0)], $"换上研明威的宇宙工具 {CosmicTool.Name(best)}");
        return true;
    }

    // ── 生产职业：作业精度不够时从 NPC 补装备 ────────────────────────────────
    // 宇宙探索的配方按等级同步，作业精度不够 = 耐久耗光前推不满进展 = 一直失败。
    // 原则：一次买「当前能买的每个栏位最好那件」，够用好多级；差一点点的不买；两级内商店换代就先等。
    // 主手归宇宙工具，不买主手（没有工具时才买）。
    public int CraftNeed { get; private set; }
    // 本轮想出门买装备，但宇宙探索手上还有任务：调用方看到就催 ICE 做完这单就停
    public bool WantTrip { get; private set; }
    private uint _cJob;
    private int _cLevel, _cTries;
    private readonly Dictionary<uint, long> _bagEquipped = [];   // 刚穿过的：30 分钟内不再重复穿
    private bool _cBagDone;
    private long _cWaitMissionSince;
    private readonly Dictionary<(uint, int, bool), int> _vendorCraftSum = [];

    private const double CraftMinGain = 1.40;   // 至少比身上那件强 40%（再 +5）才值得买：提升小的不买，省得一进一出

    // 商店里每个栏位能买到的最好作业精度之和（不含主手的话 skipMain）——判断「马上换代」用
    private int VendorCraftSum(uint jobId, int level, bool skipMain) {
        if (_vendorCraftSum.TryGetValue((jobId, level, skipMain), out var v)) return v;
        var items = _data.GetExcelSheet<Item>();
        var best = new Dictionary<int, int>();
        foreach (var id in ShopItems) {
            if (!items.TryGetRow(id, out var item)) continue;
            if (item.LevelEquip < 1 || item.LevelEquip > level || item.PriceMid <= 1000) continue;
            if (!PlayerGear.JobFits(item, jobId)) continue;
            var c = PlayerGear.ItemCraftsmanship(id);
            if (c <= 0) continue;
            foreach (var (slot, _, prop) in PlayerGear.Slots) {
                if (slot == 12 || (slot == 0 && skipMain)) continue;
                if (!PlayerGear.SlotFits(item, prop)) continue;
                if (!best.TryGetValue(slot, out var b) || b < c) best[slot] = c;
            }
        }
        v = best.Sum(kv => kv.Key == 11 ? kv.Value * 2 : kv.Value);
        _vendorCraftSum[(jobId, level, skipMain)] = v;
        return v;
    }

    private static int WornCraftSum(bool skipMain) {
        var sum = 0;
        foreach (var (slot, _, _) in PlayerGear.Slots)
            if (!(slot == 0 && skipMain)) sum += PlayerGear.ItemCraftsmanship(PlayerGear.EquippedId(slot));
        return sum;
    }

    private long _craftBudget;
    private List<Opt> CraftPlan(uint jobId, int level, bool skipMain, int need, out long cost, out List<string> names) {
        cost = 0;
        names = [];
        var items = _data.GetExcelSheet<Item>();
        var gil = Gil();
        long budget = Math.Min(CraftTripBudget, (long)gil * 9 / 10);
        var owned = PlayerGear.OwnedIds();
        // 身上各栏位的作业精度只算一次（EquippedId 是原生调用，别放进「每件 × 每栏位」里）
        var wornC = new Dictionary<int, int>();
        foreach (var (slot, _, _) in PlayerGear.Slots) wornC[slot] = PlayerGear.ItemCraftsmanship(PlayerGear.EquippedId(slot));
        var cands = new List<Opt>();
        foreach (var id in ShopItems) {
            if (_cfg.IsBadGear(id) || _equipFailed.Contains(id) || owned.Contains(id) || Skipped(id)) continue;
            if (!items.TryGetRow(id, out var item)) continue;
            if (item.LevelEquip < 1 || item.LevelEquip > level) continue;
            if (item.PriceMid <= 1000 || item.PriceMid > budget) continue;   // 1000 金的是兑换品，GBR 买不了
            if (!PlayerGear.JobFits(item, jobId)) continue;
            var c = PlayerGear.ItemCraftsmanship(id);
            if (c <= 0) continue;
            foreach (var (slot, _, prop) in PlayerGear.Slots) {
                if (slot == 0 && skipMain) continue;
                if (!PlayerGear.SlotFits(item, prop)) continue;
                var curC = wornC[slot];
                if (c <= curC * CraftMinGain + 5) continue;   // 只强一点点的不值得跑一趟
                if (slot == 12 && cands.Any(o => o.Slot == 11 && o.ItemId == id)) continue;   // 两只戒指别重复算
                cands.Add(new Opt(id, slot, c - curC, 0, item.PriceMid));
            }
        }
        if (cands.Count > 0 && !GbrVendor.VendorReady()) return [];
        // 省钱优先：同样一栏，先挑「每金币提升最多」的，不是挑最贵最强的那件。
        // 然后按性价比往身上加，加到够用线就停——不再把每个栏位都换一遍。
        var perSlot = cands
            .GroupBy(o => o.Slot)
            .SelectMany(grp => grp.OrderBy(o => o.Price / (double)Math.Max(1, o.GainG)).Take(6))
            .Where(o => GbrVendor.CanBuy(o.ItemId))
            .OrderBy(o => o.Price / (double)Math.Max(1, o.GainG))
            .ToList();
        int current = PlayerGear.Craftsmanship;
        var order = PickCraft(perSlot, current, need, budget, MaxCraftItemsPerTrip);
        var wider = Math.Min(CraftTripBudgetMax, (long)gil * 9 / 10);
        if (order.Projected < need * CraftBuyLine && wider > budget) {
            var second = PickCraft(perSlot, current, need, wider, MaxCraftItemsPerTrip);
            if (second.Projected > order.Projected) order = second;
        }
        cost = order.Total;
        _craftBudget = order.Budget;
        foreach (var o in order.Items)
            names.Add(items.TryGetRow(o.ItemId, out var name) ? name.Name.ExtractText() : o.ItemId.ToString());
        return order.Items;
    }

    // 生产职业的装备检查。missionActive = ICE 手上还有任务（出门买会把任务放掉，尽量等交完）。
    // 返回 true = 正在换/买（调用方先暂停 ICE）。
    public bool EnsureCraft(uint jobId, int level, bool missionActive) {
        Waiting = false;
        WantTrip = false;
        if (jobId is < 8 or > 15) return false;
        if (Busy) return true;
        var now = Environment.TickCount64;
        if (jobId != _cJob || level != _cLevel) {
            _cJob = jobId; _cLevel = level; _cTries = 0; _cBagDone = false; _cWaitMissionSince = 0;
            if (Current is Phase.Done or Phase.Blocked) Current = Phase.Idle;
        }
        var skipMain = ToolOwnsMain(jobId, level);
        var need = PlayerGear.CraftTarget(level);
        CraftNeed = need;
        var c = PlayerGear.Craftsmanship;
        if (_cond[ConditionFlag.Occupied39] || _cond[ConditionFlag.Crafting] || _cond[ConditionFlag.BetweenAreas]) {
            Waiting = true;
            return false;
        }
        // 1) 背包/兵装库里有更好的：直接穿，每级看一次
        if (!_cBagDone) {
            _cBagDone = true;
            var bag = CraftBetterInBags(jobId, level, skipMain)
                .Where(x => !(_bagEquipped.TryGetValue(x.Item, out var until) && now < until))
                .ToList();
            if (bag.Count > 0) {
                _job = jobId;
                foreach (var (id, _) in bag) _bagEquipped[id] = now + 30 * 60_000;
                StartEquip(bag, $"先穿背包/兵装库里更好的 {bag.Count} 件");
                return true;
            }
        }
        if (need <= 0 || c >= need * CraftBuyLine) {
            Current = Phase.Done;
            Status = $"作业精度 {c}/{need}，够用";
            return false;
        }
        // 刚换过一身：12 级内不再出门（只有低到一半、而且已经隔了 6 级以上才破例）
        if (_buyAtLevel > 0 && level < _buyAtLevel + MinBuyGap
            && !(c < need * 0.5 && level >= _buyAtLevel + 6)) {
            if (Current is not Phase.Blocked) {
                Current = Phase.Blocked;
                _blockUntil = now + 30 * 60_000;
            }
            Status = $"作业精度 {c}/{need}，{_buyAtLevel} 级刚换过一身，先凑合到 {_buyAtLevel + MinBuyGap} 级";
            return false;
        }
        if (Current is Phase.Blocked && now < _blockUntil) return false;
        if (!Enabled) {
            Status = $"作业精度 {c}/{need} 偏低，容易做失败 · 勾上「自动买装备」会去 NPC 补";
            return false;
        }
        // 非必要不购买：作业精度低只是提示，真做失败了才出门。这一级还没失败过就一分不花
        if (!Necessary(jobId, level)) {
            Current = Phase.Done;
            Status = $"作业精度 {c}/{need}，还没做失败过，先不买（省钱）";
            return false;
        }
        if (_cTries >= 2) {
            Current = Phase.Blocked;
            _blockUntil = now + 30 * 60_000;
            Status = $"作业精度 {c}/{need}：这一级 NPC 能买的已经买过了，升级后再看";
            return false;
        }
        // 2) 两级内商店装备换代（+20% 以上）、现在也还没低到做不动：先凑合，到那级一次买齐
        var sugg = (int)(need / PlayerGear.CraftEnough);
        if (c >= sugg * 0.4) {
            var nowSum = VendorCraftSum(jobId, level, skipMain);
            var soonSum = VendorCraftSum(jobId, level + 2, skipMain);
            if (soonSum > nowSum * 1.2 && soonSum > WornCraftSum(skipMain)) {
                _cTries = 2;
                Current = Phase.Blocked;
                _blockUntil = now + 30 * 60_000;
                Status = $"作业精度 {c}/{need}，{level + 2} 级商店装备换代，到时一次买齐";
                return false;
            }
        }
        // 3) 出门买：先让 ICE 做完手上这单（出了宇宙探索任务就没了）；等 8 分钟还没空就直接去
        if (missionActive && _cWaitMissionSince == 0) _cWaitMissionSince = now;
        if (missionActive && now - _cWaitMissionSince < 8 * 60_000) {
            WantTrip = true;
            Status = $"作业精度 {c}/{need} 不够，等这单任务交完去 NPC 补装备";
            return false;
        }
        _buyLevel = level;
        var plan = CraftPlan(jobId, level, skipMain, need, out var cost, out var names);
        if (plan.Count == 0 && !GbrVendor.VendorReady()) {
            if (_waitSince == 0) _waitSince = now;
            if (now - _waitSince > 90_000) {
                _waitSince = 0;
                _cTries++;
                Block("GBR 的商店数据一直没读出来（检查 Allagan Tools 是否启用），先用现有装备", now);
                return false;
            }
            Status = "GBR 正在读商店数据，稍等…";
            Waiting = true;
            return false;
        }
        _waitSince = 0;
        _cTries++;
        if (plan.Count == 0) {
            _cTries = 2;
            Block($"作业精度 {c}/{need}，NPC 商店没有明显更好的可买", now);
            return false;
        }
        var gil = Gil();
        if (cost > gil) {
            Block($"想补 {plan.Count} 件要 {cost} 金币，身上只有 {gil}", now);
            return false;
        }
        var reach = c + plan.Sum(o => o.GainG);
        _log.Info($"[GearShop] lv{level} job{jobId}: 作业精度 {c}/{need}（够用线=建议{PlayerGear.CraftEnough:P0}，本趟可用预算{_craftBudget}）"
                + $"{(skipMain ? "，主手是宇宙工具" : "")}，买 {plan.Count} 件 → {string.Join("、", names)} ({cost} gil)，买完约 {reach}");
        _job = jobId;
        _pending = plan.Select(o => (o.ItemId, o.Slot)).ToList();
        _planNames = string.Join("、", names.Take(6));
        _stuckRetries = 0;
        Current = Phase.Preparing;
        _prepStart = now;
        _settleSince = 0;
        _nextBuyTry = 0;
        Status = "准备去买装备：" + _planNames;
        return true;
    }

    // 检查/补装备。needG = 这批采集物的基础获得力，needP = 采集点自己的鉴别力门槛。
    // 返回 true 表示正在买/穿（调用方先别开挖）；false 表示不用管了（够了 / 买不到 / 未启用）。
    public bool Ensure(uint jobId, int level, int needG, int needP) {
        Waiting = false;
        HoldingForTier = false;
        if (jobId is not (16 or 17)) return false;
        if (Busy) return true;
        if (needG <= 0 && needP <= 0) { Status = ""; return false; }

        if (jobId != _job || level != _level || needG != _needG || needP != _needP) {
            // 只有换职业/升级才可能有新的商店装备；同一等级里够用线小幅变化不算，免得反复出门
            if (jobId != _job || level != _level) { _atCeiling = false; _round = 0; }
            _job = jobId; _level = level; _needG = needG; _needP = needP;
            if (Current is Phase.Done or Phase.Blocked) Current = Phase.Idle;
        }

        var now = Environment.TickCount64;
        var g = PlayerGear.Gathering;
        var p = PlayerGear.Perception;
        if (g >= needG && p >= needP) {
            Current = Phase.Done;
            Status = needP > 0 ? $"获得力 {g}/{needG}、鉴别力 {p}/{needP}，够用" : $"获得力 {g}/{needG}，够用";
            return false;
        }
        if (Current is Phase.Blocked && now < _blockUntil) return false;
        if (Current is Phase.Done) Current = Phase.Idle;   // 还是不够，再找一轮
        if (_cond[Dalamud.Game.ClientState.Conditions.ConditionFlag.Occupied39]
            || _cond[Dalamud.Game.ClientState.Conditions.ConditionFlag.Crafting]
            || _cond[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas]) {
            Status = "正在制作/切换地图，稍后再换装备";
            Waiting = true;
            return false;
        }

        if (_round >= 3) {
            _atCeiling = true;
            Block($"已经买过一次，NPC 商店买到底也只有 {g}（要 {needG}），先这样采", now);
            return false;
        }
        // 上一趟买完发现够不着：不要再出门买第二趟
        if (_atCeiling && Current is Phase.Blocked && now < _blockUntil) return false;
        if (_atCeiling) {
            Current = Phase.Blocked;
            _blockUntil = now + 30 * 60_000;
            Status = $"NPC 装备买到底也只到 {g}（要 {needG}），先这样采";
            return false;
        }

        // 0) 上次有装备换不上（兵装库/背包没空位）：先不买——买了也穿不上，还会重复买。
        //    10 分钟后只重试「穿背包里的」；腾出空位后会自动接上。
        _equipFailed.RemoveWhere(id => !FindInBags(id, out _, out _));
        if (_equipFailed.Count > 0) {
            if (now < _equipRetryAt) {
                Current = Phase.Blocked;
                _blockUntil = _equipRetryAt;
                Status = $"{_equipFailNote}：腾出空位后自动再穿，这期间不买装备";
                return false;
            }
            _equipRetryAt = now + 10 * 60_000;
            _equipFailed.Clear();
            var again = BetterInBags(jobId, level, needG, needP);
            if (again.Count > 0) {
                StartEquip(again, $"再试一次穿背包里的 {again.Count} 件");
                return true;
            }
        }

        // 1) 背包里有更好的 → 直接穿（不花钱）。只穿一次，别反复穿同一批
        if (_round == 0) {
            var bag = BetterInBags(jobId, level, needG, needP);
            if (bag.Count > 0) {
                _round++;
                StartEquip(bag, $"先穿背包里更好的 {bag.Count} 件");
                return true;
            }
        }

        // 2) 马上换代（再升两级基础获得力涨 25% 以上：59→61、69→71、79→81、89→91）：
        //    现在买的两级后全部作废。只要还没掉到基础值一半、鉴别力也够，就先凑合，到换代那级一次买齐。
        if (level >= 50 && p >= needP) {
            var b0 = PlayerGear.BaseGatheringForLevel(level);
            var b2 = PlayerGear.BaseGatheringForLevel(level + 2);
            if (b0 > 0 && b2 > b0 * 1.25 && g * 2 >= b0) {
                HoldingForTier = true;
                Block($"获得力 {g}/{needG}，{level + 2} 级商店装备换代，到时一次买齐", now);
                return false;
            }
        }

        // 刚换过一身：不到 MinBuyGap 级不再出门（真的低到八成才破例）
        if (_buyAtLevel > 0 && level < _buyAtLevel + MinBuyGap
            && !(g < needG * 0.8 && level >= _buyAtLevel + 6)) {
            if (Current is not Phase.Blocked) {
                Current = Phase.Blocked;
                _blockUntil = now + 30 * 60_000;
            }
            Status = $"获得力 {g}/{needG}，{_buyAtLevel} 级刚换过一身，先凑合到 {_buyAtLevel + MinBuyGap} 级";
            return false;
        }

        // 3) 从 NPC 买：一趟补到位（有预算上限），之后几级不再出门。
        //    关掉「自动买装备」= 只穿不买：背包/兵装库里更好的照样穿上，但不花一分钱
        if (!Enabled) {
            Status = needP > 0
                ? $"获得力 {g}/{needG}、鉴别力 {p}/{needP} 偏低，先穿着现有的（没开自动买装备）"
                : $"获得力 {g}/{needG} 偏低，先穿着现有的（没开自动买装备）";
            return false;
        }
        //    宇宙探索里买不了：GBR 找不到从宇宙探索出去的路（日志是 No route found to <NPC> in territory xxx），
        //    一趟三条会在几毫秒里全部跳过，还会把好装备拉黑 20 分钟。所以在里面不去买，出图后再补。
        if (LevelingPlan.InCosmic()) {
            _buyAtLevel = level;
            Block("在宇宙探索里买不了装备（GBR 找不到出图的路），先用现有装备；出图后再补", now);
            return false;
        }
        _buyLevel = level;
        var plan = Plan(jobId, level, needG, needP, out var cost, out var names);
        if (plan.Count == 0 && !GbrVendor.VendorReady()) {
            if (_waitSince == 0) _waitSince = now;
            if (now - _waitSince > 90_000) {
                _waitSince = 0;
                Block("GBR 的商店数据一直没读出来（检查 Allagan Tools 是否启用），先用现有装备", now);
                return false;
            }
            Status = "GBR 正在读商店数据，稍等…";
            Waiting = true;
            return false;
        }
        _waitSince = 0;
        if (plan.Count == 0) {
            _atCeiling = true;   // 能买的都试过了：这一级别再出门
            Block(needP > 0
                ? $"获得力 {g}/{needG}、鉴别力 {p}/{needP}，NPC 商店没有更好的可买"
                : $"获得力 {g}/{needG}，NPC 商店没有更好的可买", now);
            return false;
        }
        var gil = Gil();
        if (cost > gil) {
            Block($"想补 {plan.Count} 件要 {cost} 金币，身上只有 {gil}", now);
            return false;
        }

        // 这一趟买完能不能够到线？够不到就说明「商店到头了」，买完这趟不再出去买
        var reachG = g + plan.Sum(o => Math.Max(0, o.GainG));
        var reachP = p + plan.Sum(o => Math.Max(0, o.GainP));
        if ((needG > 0 && reachG < needG) || (needP > 0 && reachP < needP)) _atCeiling = true;

        _log.Info($"[GearShop] lv{level} job{jobId}: 获得力 {g}/{needG}（够用线=基础{PlayerGear.EnoughRatio:P0}）、鉴别力 {p}/{needP}，"
                + $"买 {plan.Count} 件 → {string.Join("、", names)} ({cost} gil)，买完 {reachG}"
                + (_atCeiling ? "（这已是商店上限）" : ""));
        _pending = plan.Select(o => (o.ItemId, o.Slot)).ToList();
        _planNames = string.Join("、", names.Take(6));
        _round++;
        _stuckRetries = 0;
        Current = Phase.Preparing;
        _prepStart = now;
        _settleSince = 0;
        _nextBuyTry = 0;
        Status = "准备去买装备：" + _planNames;
        return true;
    }

    // 站稳了才真正让 GBR 出发
    private void StartBuy(long now) {
        // 掏钱前再扫一遍（计划是几秒前生成的，期间可能已经穿上、或者东西早就在包里了）：
        // 已经有的先穿上，只买还缺的；一件都不缺就直接穿，不跑商店。
        var worn = _pending.Where(x => PlayerGear.IsEquipped(x.Item)).ToList();
        if (worn.Count > 0) {
            _log.Info($"[GearShop] 出发前复查：{string.Join("、", worn.Select(x => ItemName(x.Item)))} 已经穿在身上，不买");
            _pending.RemoveAll(x => worn.Contains(x));
        }
        if (_pending.Count == 0) {
            Current = Phase.Done;
            Status = "要买的都已经有了";
            return;
        }
        var ownedNow = PlayerGear.OwnedIds();
        // 只算「确实还能穿的」：包里/兵装库里同款就别买，先挪出来穿
        var inBags = _pending.Where(x => ownedNow.Contains(x.Item) && FindInBags(x.Item, out _, out _)).ToList();
        if (inBags.Count > 0) {
            _log.Info($"[GearShop] 出发前复查：{string.Join("、", inBags.Select(x => ItemName(x.Item)))} 已经在背包/兵装库里，先穿不买");
            StartEquip(inBags, $"背包/兵装库里已经有 {inBags.Count} 件，先穿");
            return;
        }
        // 背包满了 GBR 买不进来，还会被误记成「商店没有」（放在复查之后：全都有的话不用腾格子）
        try {
            var im = InventoryManager.Instance();
            if (im != null && im->GetEmptySlotsInBag() < (uint)_pending.Count) {
                LogSpace("背包格不够");
                Block("背包满了，腾几格出来再买装备", now);
                return;
            }
        } catch { }
        // GBR 的目标是「背包里一共要有几件」：同一件买两个（两只戒指）就写 2
        var want = _pending.GroupBy(x => x.Item).Select(grp => (grp.Key, grp.Count()));
        var err = GbrVendor.Buy(_log, "一键练级-装备", want, ref _list);
        if (err == null) {
            _buyAtLevel = _buyLevel;   // 这一趟之后要隔十几级才再出门
            ClearNecessity();          // 买过一次就先不买了，等真的再失败
            _startedAt = now;
            _startTerritory = _client.TerritoryType;
            _startPos = PlayerPos();
            _lastBuyPos = _startPos;
            _dismountTries = 0;
            _sawTravel = false;
            _sawGbrBusy = false;
            _equipTries = 0;
            Current = Phase.Buying;
            Status = "正在去买装备：" + _planNames;
            return;
        }
        if (err.Contains("稍等")) { Status = err; return; }   // 还在 Preparing，3 秒后再试

        // 东西已经在背包里（之前买过）：GBR 说没有要买的 → 直接穿上
        var have = _pending.Where(x => FindInBags(x.Item, out _, out _)).ToList();
        if (have.Count > 0) {
            _log.Info($"[GearShop] already owned {have.Count} piece(s), equipping directly");
            StartEquip(have, $"装备已经在背包里，直接穿 {have.Count} 件");
            return;
        }
        if (err == "NPC 不卖这些东西") MarkBad(_pending.Select(x => x.Item), "GBR 说没有可买的条目");
        Block("买装备没能开始：" + err, now);
    }

    // 这趟没到手的东西：20 分钟内不再选（多半是当时卡住/没走到），不是永久拉黑——
    // 之前把「去了商店没有 / 走不到」写成永久黑名单，一次卡住就把好装备全拉黑了
    private readonly Dictionary<uint, long> _softSkip = [];
    private void SoftSkip(IEnumerable<uint> ids, string why, long now) {
        var items = _data.GetExcelSheet<Item>();
        foreach (var id in ids.Distinct()) {
            _softSkip[id] = now + 20 * 60_000;
            var name = items.TryGetRow(id, out var it) ? it.Name.ExtractText() : id.ToString();
            _log.Warning($"[GearShop] {name} 这趟没到手（{why}），20 分钟内先不再去买它");
        }
    }
    private bool Skipped(uint id) {
        if (!_softSkip.TryGetValue(id, out var until)) return false;
        if (Environment.TickCount64 < until) return true;
        _softSkip.Remove(id);
        return false;
    }

    private void MarkBad(IEnumerable<uint> ids, string why) {
        var items = _data.GetExcelSheet<Item>();
        foreach (var id in ids.Distinct()) {
            _cfg.MarkBadGear(id);
            var name = items.TryGetRow(id, out var it) ? it.Name.ExtractText() : id.ToString();
            _log.Warning($"[GearShop] {name} 买不到（{why}），以后不再选它");
        }
    }

    // 诊断：换不上 / 买不了的时候，把背包和各兵装库的空位打一行，省得靠猜
    private void LogSpace(string why) {
        try {
            var im = InventoryManager.Instance();
            if (im == null) return;
            var sb = new System.Text.StringBuilder();
            foreach (var t in Enum.GetValues<InventoryType>()) {
                var name = t.ToString();
                if (!name.StartsWith("Armory") && !name.StartsWith("Inventory")) continue;
                var c = im->GetInventoryContainer(t);
                if (c == null || !c->IsLoaded) continue;
                var free = 0;
                for (var i = 0; i < c->Size; i++) {
                    var sl = c->GetInventorySlot(i);
                    if (sl == null || sl->ItemId == 0) free++;
                }
                if (free < c->Size) sb.Append($"{name}:{free}/{c->Size} ");
            }
            _log.Info($"[GearShop] {why}｜空位 {sb}");
        } catch (Exception ex) { _log.Debug($"[GearShop] LogSpace: {ex.Message}"); }
    }

    // 穿上失败的装备别再买第二件：兵装库没空位时换了也白换
    private readonly HashSet<uint> _equipFailed = [];
    // 换下来的旧装备：slots → 旧装备 id，穿完挪回普通背包
    private readonly Dictionary<int, uint> _replaced = [];
    // 每个要换的栏位换之前穿的是什么（真穿上新的才把它算成「换下来的」）
    private readonly Dictionary<int, uint> _before = [];
    // 正在往普通背包挪的那件：目标格子明确，下一轮看那一格里是不是它
    private (uint Id, int EquipSlot, InventoryType Type, int Slot, long At, int Tries)? _moving;
    private string _equipFailNote = "";
    // 普通背包至少留这么多空位，别把采集物挤没了
    private const int BagReserve = 10;
    private long _equipRetryAt;

    private void StartEquip(List<(uint Item, int Slot)> ids, string why) {
        _pending = ids.Distinct().ToList();
        _before.Clear();
        _replaced.Clear();
        _moving = null;
        _equipTries = 0;
        Current = Phase.Equipping;
        Status = why;
        _log.Info($"[GearShop] {why}: {string.Join(",", _pending.Select(x => $"{x.Item}@{x.Slot}"))}");
    }

    public void Update() {
        if (!Busy) return;
        if (Current == Phase.Preparing) {
            var now = Environment.TickCount64;
            if (now < _nextBuyTry) return;
            if (now - _prepStart > 90_000) {
                Block("一直没能出发去买装备（商店数据没读出来 / 一直在忙），稍后再试", now);
                return;
            }
            if (now - _prepStart < 20_000) {
                if (!FreeToTravel) { _settleSince = 0; Status = "等手上的事做完再去买装备…"; return; }
                var pos = PlayerPos();
                if (_settleSince == 0 || Vector3.Distance(pos, _settlePos) > 0.3f) {
                    _settleSince = now; _settlePos = pos;
                    Status = "先停下来，准备去买装备：" + _planNames;
                    return;
                }
                if (now - _settleSince < 2_500) return;   // 站稳 2.5 秒（升级/交任务的动画放完）
            }
            // 站稳了；或者等了 20 秒还没空下来（某个状态一直挂着）就不等了 —— 传送没出去会被下面的看门狗抓到
            _nextBuyTry = now + 3_000;
            StartBuy(now);
            return;
        }
        if (Current == Phase.Buying) {
            var now = Environment.TickCount64;
            if (_cond[ConditionFlag.Casting] || _cond[ConditionFlag.BetweenAreas] || _cond[ConditionFlag.BetweenAreas51]
                || _client.TerritoryType != _startTerritory
                || (PlayerPos() is var p && p != Vector3.Zero && _startPos != Vector3.Zero && Vector3.Distance(p, _startPos) > 3f))
                _sawTravel = true;
            if (GbrVendor.Busy()) {
                _sawGbrBusy = true;
                // GBR 到了商人跟前却打不开商店，最常见的原因是还骑着坐骑（人停在贸易人员面前不动）。
                // 到点之后还没过图，就自己下来：上和下是同一个键，1.5 秒最多按一次。
                var near = PlayerPos();
                if (near != Vector3.Zero && Vector3.Distance(near, _lastBuyPos) is < 8f and > 0.01f
                    && _cond[ConditionFlag.Mounted] && now >= _dismountNext && _dismountTries < 3) {
                    _dismountTries++;
                    _dismountNext = now + 1_500;
                    IceUtil("Dismount");
                    Status = "到商店了，先下坐骑";
                }
                // GBR 发了传送，游戏没接（刚交完任务、升级动画、人还在动）：GBR 没有超时，会一直等下去。
                // 20 秒内既没读条也没过图也没走动 → 停掉，站稳后重发。
                if (!_sawTravel && now - _startedAt > 20_000) {
                    GbrVendor.Stop();
                    if (_stuckRetries < 2) {
                        _stuckRetries++;
                        _log.Warning($"[GearShop] GBR 传送没出去，停下重试（第 {_stuckRetries} 次）");
                        Current = Phase.Preparing;
                        _prepStart = now;
                        _settleSince = 0;
                        _nextBuyTry = now + 2_000;
                        Status = "传送没出去，重来一次…";
                        return;
                    }
                    Block("GBR 的传送一直没出去，先不买了，稍后再试", now);
                    return;
                }
                if (now - _startedAt > 300_000) {
                    Cancel();
                    Block("买装备超时，请检查购买路线", now);
                }
                return;
            }
            // GBR 根本没接手（列表被别的东西占着）：不记黑名单，过一会儿再来
            if (!_sawGbrBusy) {
                if (now - _startedAt > 30_000) Block("GBR 的购买没有开始，稍后再试", now);
                return;
            }
            // 整趟不到 5 秒：GBR 根本没出门（No route found 之类），不是「商店没有」——
            // 别把好装备拉黑 20 分钟，也别当成买过一趟，先不买。
            if (now - _startedAt < 5_000 && _pending.Any(x => PlayerGear.EquippedId(x.Slot) != x.Item)) {
                _log.Warning("[GearShop] 买东西的路不通（GBR 瞬间跳过整份清单），这趟不买，也不拉黑");
                Current = Phase.Done;
                Block("去商店的路不通（多半在特殊区域里），先用现有装备", now);
                return;
            }
            // GBR 自己结束了：没到手的那几件说明「商店查得到、实际买不到 / 走不到」，记下来以后不再选
            var missing = _pending
                .Where(x => PlayerGear.EquippedId(x.Slot) != x.Item && !FindInBags(x.Item, out _, out _))
                .Select(x => x.Item).ToList();
            if (missing.Count > 0) SoftSkip(missing, "去了商店没有 / 走不到", now);
            if (missing.Count >= _pending.Select(x => x.Item).Distinct().Count()) {
                // 一件都没买到：不用穿，直接回去接着练；下一轮会挑别的（或者确认商店到头了）
                Current = Phase.Done;
                Status = $"{_planNames} 这趟没买到，20 分钟内先不去";
                _log.Info("[GearShop] " + Status);
                return;
            }
            Current = Phase.Equipping;
            Status = "买好了，正在穿";
            return;
        }
        if (Current == Phase.Equipping) {
            if (_cond[Dalamud.Game.ClientState.Conditions.ConditionFlag.Occupied39]
                || _cond[Dalamud.Game.ClientState.Conditions.ConditionFlag.Crafting]
                || _cond[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas]) return;
            var now = Environment.TickCount64;
            if (now < _equipNext) return;
            _equipNext = now + 800;

            // 换之前每个栏位穿的是什么；真换上了，原来那件才进「换下来的」名单
            foreach (var (id, slot) in _pending)
                if (!_before.ContainsKey(slot)) _before[slot] = PlayerGear.EquippedId(slot);
            foreach (var x in _pending.Where(x => PlayerGear.EquippedId(x.Slot) == x.Item).ToList()) {
                if (x.Slot > 1 && _before.TryGetValue(x.Slot, out var was) && was != 0 && was != x.Item) _replaced[x.Slot] = was;
                _before.Remove(x.Slot);
                _equipFailed.Remove(x.Item);
                _pending.Remove(x);
            }
            var left = _pending.Where(x => FindInBags(x.Item, out _, out _)).ToList();
            if (left.Count > 0 && _equipTries < Math.Max(8, _pending.Count * 6)) {
                _equipTries++;
                var (id, slot) = left[0];
                if (!PlayerGear.InArmory(id, out var type, out var bagSlot) && slot > 1) {
                    if (!FindInBags(id, out type, out bagSlot)) return;
                    // 兵装库这一栏满了 → 拿栏里最差的一件跟背包里的这件换（旧的挪进普通背包，不销毁）
                    if (!PlayerGear.MoveIntoArmory(id, slot)) {
                        var worst = PlayerGear.WorstInArmory(slot, _pending.Select(x => x.Item).ToHashSet());
                        if (worst == 0 || !PlayerGear.InArmory(worst, out var at, out var aslot)) {
                            _pending.RemoveAll(x => x.Item == id);
                            _equipFailed.Add(id);
                            Status = $"兵装库{SlotName(slot)}栏满了，{ItemName(id)}先放在背包里";
                            _log.Warning($"[GearShop] {Status}");
                            LogSpace("兵装库满");
                            return;
                        }
                        // 和栏里最差的一件对换：新装备进兵装库，那件旧的落到这个背包格（不销毁）
                        InventoryManager.Instance()->MoveItemSlot(type, (ushort)bagSlot, at, (ushort)aslot, true);
                        Status = $"兵装库{SlotName(slot)}栏满了，先把{ItemName(worst)}换到背包里";
                        return;
                    }
                    Status = "正在把装备挪进兵装库：" + ItemName(id);
                    return;
                }
                if (slot < 2) {
                    if (!FindInBags(id, out type, out bagSlot)) return;
                    if (WeaponBags.ForItem(slot, type, bagSlot, id) is { } why) { Status = why; return; }
                }
                // 奇数次用 MoveItemSlot 直接放进这个栏位（两个戒指位靠它区分），
                // 偶数次用 UseItem 兜底（和游戏里右键装备一致）
                if (_equipTries % 2 == 1) {
                    var im = InventoryManager.Instance();
                    if ((im == null || im->MoveItemSlot(type, (ushort)bagSlot, InventoryType.EquippedItems, (ushort)slot, true) != 0) &&
                        slot < 2) WeaponBags.Clear();
                } else {
                    var ctx = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentInventoryContext.Instance();
                    if (ctx != null) {
                        var useId = id;
                        if (slot < 2 && PlayerGear.IsHqAt(type, bagSlot)) useId += 1_000_000;
                        ctx->UseItem(useId, type, (uint)bagSlot, 0);
                    } else if (slot < 2) WeaponBags.Clear();
                }
                Status = "正在穿：" + ItemName(id);
                return;
            }
            // 主副手已由 WeaponBags 优先入包，其他装备保留采集物所需空位。
            // 目标是四页普通背包里一个确认为空的格子；下一轮看到那一格里确实是它才算挪好。
            if (_moving is { } mv) {
                if (PlayerGear.ItemAt(mv.Type, mv.Slot) == mv.Id) {
                    _replaced.Remove(mv.EquipSlot);
                    _moving = null;
                    _log.Info($"[GearShop] 换下来的 {ItemName(mv.Id)} 放进普通背包 {mv.Type}#{mv.Slot}");
                } else if (now - mv.At < 2500) {
                    return;   // 等服务器回包
                } else if (mv.Tries >= 2) {
                    _replaced.Remove(mv.EquipSlot);
                    _moving = null;
                    _log.Warning($"[GearShop] {ItemName(mv.Id)} 挪不进普通背包，留在兵装库");
                } else {
                    _moving = mv with { Tries = mv.Tries + 1, At = 0 };   // 下面换一个空格再试
                }
            }
            if (_replaced.Count > 0) {
                var (eslot, oldId) = _replaced.First();
                if (!PlayerGear.InArmory(oldId, out var at, out var aslot)) {
                    _replaced.Remove(eslot);   // 换装时已经直接落进普通背包了，不用挪
                    _moving = null;
                    return;
                }
                if (PlayerGear.NormalFreeSlots() <= BagReserve || !PlayerGear.FirstEmptyNormal(out var bt, out var bs)) {
                    _log.Info($"[GearShop] 普通背包只剩 {PlayerGear.NormalFreeSlots()} 格（要留 {BagReserve} 格给采集物），换下的 {_replaced.Count} 件先留在兵装库");
                    _replaced.Clear();
                    _moving = null;
                } else {
                    var tries = _moving is { } m0 && m0.Id == oldId ? m0.Tries : 0;
                    InventoryManager.Instance()->MoveItemSlot(at, (ushort)aslot, bt, (ushort)bs, true);
                    _moving = (oldId, eslot, bt, bs, now, tries);
                    Status = "把换下来的旧装备放进背包：" + ItemName(oldId);
                    return;
                }
            }
            // 把当前这套存回套装：不然下次切职业（或 ICE 自己换职业）会穿回旧套装，
            // 我们刚换上的装备又被打回背包里——日志里「每级都先穿同样三件」就是这么来的。
            // 这个职业还没有套装就先建一个。
            try {
                var gs = RaptureGearsetModule.Instance();
                var gid = PlayerGear.FindGearset(_job);
                if (gid >= 0) {
                    gs->UpdateGearset(gid);
                    _log.Info($"[GearShop] 已把这一套装回套装 #{gid + 1}（下次切职业不会再穿回旧的）");
                } else if (_job != 0 && gs->FirstEmptyGearsetSlot() >= 0) {
                    var nid = gs->CreateGearset();
                    if (nid >= 0) _log.Info($"[GearShop] 这个职业原来没有套装，已存为套装 #{nid + 1}");
                    else _log.Warning($"[GearShop] 保存套装失败（{nid}），下次切职业可能穿回旧装备");
                }
            } catch (Exception ex) { _log.Debug($"[GearShop] 存套装：{ex.Message}"); }
            Current = Phase.Done;
            var g2 = PlayerGear.Gathering;
            var p2 = PlayerGear.Perception;
            var c2 = PlayerGear.Craftsmanship;
            var status = _job is >= 8 and <= 15
                ? $"换好了 · 作业精度 {c2}"
                : $"换好了 · 获得力 {g2}/{_needG}、鉴别力 {p2}/{_needP}";
            if (left.Count > 0) {
                foreach (var (id, _) in left) _equipFailed.Add(id);
                _equipFailNote = $"{string.Join("、", left.Select(x => SlotName(x.Slot)).Distinct())}换不上"
                    + $"（普通背包空 {PlayerGear.NormalFreeSlots()} 格，兵装库空 {string.Join("、", left.Select(x => $"{SlotName(x.Slot)}{PlayerGear.FreeSlots(PlayerGear.ArmoryOf(x.Slot))}").Distinct())} 格）";
                status = $"有 {left.Count} 件没穿上：{_equipFailNote} · " + status;
                _equipRetryAt = now + 10 * 60_000;
                LogSpace($"换不上（{string.Join("、", left.Select(x => x.Item))}）");
            }
            // 计划里还有、但背包/兵装库/身上都找不到的（买到一半没到手）：只说一句，下一轮抽查会自己接上
            var lost = _pending.Where(x => !left.Any(l => l.Item == x.Item)).Select(x => x.Item).Distinct().ToList();
            if (lost.Count > 0) {
                status += $" ｜ {string.Join("、", lost.Select(ItemName))} 没到背包里，下轮再查";
                _log.Warning("[GearShop] 买了但没在背包里找到：" + string.Join("、", lost.Select(ItemName)));
            }
            if (_atCeiling) {
                status += " ｜ NPC 装备已经买到底，先这样采";
                _blockUntil = now + 30 * 60_000;
                Current = Phase.Blocked;
            }
            Status = status;
            _log.Info("[GearShop] " + Status);
        }
    }

    // 借 ICE 的通用动作（下坐骑 / 上坐骑）。ICE 没加载就什么都不做，不影响别的流程
    private static void IceUtil(string method) {
        try {
            var asm = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "ICE");
            asm?.GetType("ICE.Utilities.Utils")
               ?.GetMethod(method, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, Type.EmptyTypes)
               ?.Invoke(null, null);
        } catch { }
    }

    private static bool FindInBags(uint itemId, out InventoryType type, out int slot) {
        type = InventoryType.Inventory1; slot = -1;
        var im = InventoryManager.Instance();
        if (im == null) return false;
        foreach (var t in BagTypes) {
            var c = im->GetInventoryContainer(t);
            if (c == null) continue;
            for (var i = 0; i < c->Size; i++) {
                var it = c->GetInventorySlot(i);
                if (it != null && it->ItemId == itemId) { type = t; slot = i; return true; }
            }
        }
        return false;
    }

    private void Block(string why, long now) {
        Current = Phase.Blocked;
        Status = why;
        _blockUntil = now + 3 * 60_000;
        _log.Warning($"[GearShop] {why}");
    }
}
