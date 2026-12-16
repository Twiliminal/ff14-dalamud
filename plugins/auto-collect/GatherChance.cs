using Dalamud.Plugin.Services;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AutoCollect;

// 读采集窗口上的真实成功率。GBR 自己已经在读这个窗口（GatheringReader），这里只是借用它的结果，
// 用来判断「装备在这批采集物上到底够不够」——比拿公式估算可靠。
internal static class GatherChance {
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    // GatherBuddy.GatherBuddy.AutoGather（静态）→ 实例的 GatheringWindowReader（窗口没开时为 null）
    private static object? WindowReader() {
        try {
            var asm = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "GatherBuddyReborn");
            var gb = asm?.GetType("GatherBuddy.GatherBuddy");
            var ag = gb?.GetProperty("AutoGather", All)?.GetValue(null);
            if (ag == null) return null;
            return ag.GetType().GetProperty("GatheringWindowReader", All)?.GetValue(ag);
        } catch { return null; }
    }

    // 采集窗口开着的时候，返回「我们的目标物品 → 成功率」。窗口没开 / 读不到 → 空。
    // targets: (物品 id, GBR 的 Gatherable 对象)——GBR 的窗口里存的是同一个实例，按引用对照。
    public static Dictionary<uint, int> Read(IReadOnlyList<(uint ItemId, object Gatherable)> targets, IPluginLog? log = null) {
        var res = new Dictionary<uint, int>();
        if (targets.Count == 0) return res;
        try {
            var reader = WindowReader();
            if (reader == null) return res;
            var slots = reader.GetType().GetField("ItemSlots", All)?.GetValue(reader) as IEnumerable;
            if (slots == null) return res;
            foreach (var slot in slots) {
                if (slot == null) continue;
                var st = slot.GetType();
                if (st.GetProperty("IsEmpty", All)?.GetValue(slot) is true) continue;
                object? item;
                try { item = st.GetProperty("Item", All)?.GetValue(slot); } catch { continue; }
                if (item == null) continue;
                var chance = st.GetProperty("GatherChance", All)?.GetValue(slot) is int c ? c : -1;
                if (chance < 0) continue;
                var itemId = item.GetType().GetProperty("ItemId", All)?.GetValue(item) is { } v ? Convert.ToUInt32(v) : 0u;
                foreach (var (id, gatherable) in targets)
                    if (ReferenceEquals(item, gatherable) || (itemId != 0 && itemId == id)) { res[id] = chance; break; }
            }
        } catch (Exception ex) {
            log?.Debug($"[GatherChance] read: {ex.Message}");
        }
        return res;
    }
}
