using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;

namespace AutoCollect;

// 宇宙探索的「宇宙工具」（研明威发的）：每个生产/采集职业各一把主手，13 个阶段 v0.1 … v1.4。
// 装备等级门槛跟着阶段走（v0.5 = 70 级、v0.6 = 80 级、v0.7 = 90 级…），
// 所以只挑「当前等级穿得上」的最高阶段。工具本身要带在身上才吃得到月球信用点加成，
// 属性也是宇宙探索里最大的一块，比任何 NPC 装备都强。
internal static class CosmicTool {
    private static IDataManager? _data;
    public static void Init(IDataManager data) => _data = data;

    // 物品 → 是不是宇宙工具（描述里带「宇宙工具第N阶段」）
    private static readonly Dictionary<uint, bool> _isTool = [];

    public static bool IsTool(uint itemId) {
        if (itemId == 0 || _data == null) return false;
        if (_isTool.TryGetValue(itemId, out var cached)) return cached;
        var yes = false;
        try {
            if (_data.GetExcelSheet<Item>().TryGetRow(itemId, out var item))
                yes = item.Description.ExtractText().Contains("宇宙工具");
        } catch { }
        _isTool[itemId] = yes;
        return yes;
    }

    // 已拥有的、这个职业穿得上的最高阶段（0 = 没有）
    public static uint BestFor(uint jobId, int level) {
        if (_data == null) return 0;
        var items = _data.GetExcelSheet<Item>();
        uint best = 0;
        var bestLv = -1;
        try {
            foreach (var id in PlayerGear.OwnedIds()) {
                if (!IsTool(id)) continue;
                if (!items.TryGetRow(id, out var it)) continue;
                if (it.LevelEquip == 0 || it.LevelEquip > level) continue;   // 等级不够，穿了也穿不上
                if (!PlayerGear.JobFits(it, jobId)) continue;
                var lv = (int)it.LevelItem.RowId;
                if (lv > bestLv) { bestLv = lv; best = id; }
            }
        } catch { }
        return best;
    }

    // 这个职业的全部阶段（按物品品级从低到高），用来判断「交上去之后拿到的下一阶段穿不穿得上」
    private static readonly Dictionary<uint, List<(uint Id, int ItemLv, int EquipLv)>> _stages = [];

    public static List<(uint Id, int ItemLv, int EquipLv)> Stages(uint jobId) {
        if (_stages.TryGetValue(jobId, out var cached)) return cached;
        var list = new List<(uint, int, int)>();
        if (_data != null) {
            try {
                foreach (var it in _data.GetExcelSheet<Item>()) {
                    if (it.EquipSlotCategory.RowId != 1 && it.EquipSlotCategory.RowId != 13) continue;   // 主手（单手/双手）
                    if (it.LevelEquip < 10) continue;            // 复制品（幻化用）是 1 级，不算
                    if (!PlayerGear.JobFits(it, jobId)) continue;
                    if (!IsTool(it.RowId)) continue;
                    list.Add((it.RowId, (int)it.LevelItem.RowId, it.LevelEquip));
                }
            } catch { }
        }
        list.Sort((a, b) => a.Item2.CompareTo(b.Item2));
        _stages[jobId] = list;
        return list;
    }

    // 交了现在这把之后会拿到的那一阶段（0 = 已经是最后一阶段 / 不认识）
    public static (uint Id, int EquipLv) NextStage(uint jobId, uint currentTool) {
        var st = Stages(jobId);
        var i = st.FindIndex(x => x.Id == currentTool);
        if (i < 0 || i + 1 >= st.Count) return (0, 0);
        return (st[i + 1].Id, st[i + 1].EquipLv);
    }

    public static string Name(uint itemId)
        => _data != null && _data.GetExcelSheet<Item>().TryGetRow(itemId, out var it)
            ? it.Name.ExtractText() : itemId.ToString();
}
