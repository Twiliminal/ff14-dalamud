using Dalamud.Plugin.Services;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AutoCollect;

// "Remote control" for GatherBuddyReborn: reaches into the running GBR instance via reflection
// and edits its in-memory auto-gather lists/config directly (GBR only reads its files at startup).
internal sealed class GbrBridge {
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    public const string ListName = "一键采集";

    private readonly IPluginLog _log;
    public string LastError { get; private set; } = "";

    public GbrBridge(IPluginLog log) { _log = log; }
    public void ClearError() => LastError = "";

    private Assembly? FindAssembly()
        => AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "GatherBuddyReborn");

    private sealed record Ctx(Assembly Asm, Type Gb, object Manager, object GameData, object Config);

    private Ctx? Resolve() {
        try {
            var asm = FindAssembly();
            if (asm == null) { LastError = "没有找到 GatherBuddyReborn"; return null; }
            var gb = asm.GetType("GatherBuddy.GatherBuddy")!;
            var autoGather = gb.GetProperty("AutoGather", All)!.GetValue(null);
            if (autoGather == null) { LastError = "GatherBuddyReborn 还没加载完"; return null; }
            var plugin = autoGather.GetType().GetField("_plugin", All)!.GetValue(autoGather)!;
            var manager = gb.GetField("AutoGatherListsManager", All)!.GetValue(plugin)!;
            var gameData = gb.GetProperty("GameData", All)!.GetValue(null)!;
            var config = gb.GetProperty("Config", All)!.GetValue(null)!;
            LastError = "";
            return new(asm, gb, manager, gameData, config);
        }
        catch (Exception ex) {
            LastError = "无法连接 GatherBuddyReborn：" + ex.Message;
            _log.Warning($"[AutoCollect] bridge resolve failed: {ex}");
            return null;
        }
    }

    public bool Available => Resolve() != null;

    private static object? Lookup(object dict, uint id) {
        var tryGet = dict.GetType().GetMethod("TryGetValue")!;
        var args = new object?[] { id, null };
        return (bool)tryGet.Invoke(dict, args)! ? args[1] : null;
    }

    private static IEnumerable<object> Lists(Ctx c)
        => ((IEnumerable)c.Manager.GetType().GetProperty("Lists", All)!.GetValue(c.Manager)!).Cast<object>().ToList();

    private static string NameOf(object list) => (string)list.GetType().GetProperty("Name", All)!.GetValue(list)!;
    private static bool EnabledOf(object list) => (bool)list.GetType().GetProperty("Enabled", All)!.GetValue(list)!;
    private static void SetEnabled(object list, bool v) => list.GetType().GetProperty("Enabled", All)!.SetValue(list, v);

    private static object? P(object? o, string name) {
        if (o == null) return null;
        var t = o.GetType();
        return t.GetProperty(name, All)?.GetValue(o) ?? t.GetField(name, All)?.GetValue(o);
    }

    // One gathering/fishing target for levelling: the item, its level, where (pinned location) and travel info.
    public sealed record Candidate(uint ItemId, string Name, int Level, uint Territory, string TerritoryName,
        object Gatherable, object? Location, uint BaitId, bool Reachable, int ReqPerception);

    // jobId: 16 miner, 17 botanist, 18 fisher. unlocked: aetheryte ids the player has attuned to.
    public List<Candidate> Candidates(uint jobId, int maxLevel, Func<uint, int> fishLevel, HashSet<uint> unlocked,
        uint currentTerritory, bool diademOnly) {
        var res = new List<Candidate>();
        var c = Resolve();
        if (c == null) return res;
        bool Reach(object? territory) {
            var tid = (uint)(P(territory, "Id") ?? 0u);
            if (tid == currentTerritory) return true;
            if (P(territory, "Aetherytes") is not IEnumerable ae) return false;
            foreach (var a in ae) {
                var rowId = (uint)(P(P(a, "Data"), "RowId") ?? 0u);
                if (unlocked.Contains(rowId)) return true;
            }
            return false;
        }
        string Name(object g) => "";   // filled from the game's own Item sheet by the caller (CN names)
        int ReqPerc(object g) {
            try { return Convert.ToInt32(P(P(g, "GatheringData"), "PerceptionReq") ?? 0); } catch { return 0; }
        }

        try {
            if (jobId is 16 or 17) {
                var dict = P(c.GameData, "Gatherables") as IEnumerable;
                foreach (var kv in dict!.Cast<object>()) {
                    var g = P(kv, "Value")!;
                    if (P(g, "IsCrystal") is true || P(g, "IsTreasureMap") is true) continue;
                    var lv = (int)(P(g, "Level") ?? 0);
                    if (lv <= 0 || lv > maxLevel) continue;
                    if (P(g, "NodeList") is not IEnumerable nodes) continue;
                    foreach (var n in nodes) {
                        if (Convert.ToInt32(P(n, "NodeType")) != 0) continue;       // Regular (always up) only
                        if (!diademOnly && P(n, "IsLeveling") is false) continue;      // skip folklore/special (not in Diadem)
                        if (jobId == 16 ? P(n, "IsMiner") is not true : P(n, "IsBotanist") is not true) continue;
                        var terr = P(n, "Territory");
                        var tid = (uint)(P(terr, "Id") ?? 0u);
                        if (tid == 0) continue;
                        if (diademOnly != (tid == LevelingPlan.DiademTerritory)) continue;
                        res.Add(new(Convert.ToUInt32(P(g, "ItemId")), Name(g), lv, tid, P(terr, "Name")?.ToString() ?? "?",
                            g, n, 0, diademOnly || Reach(terr), ReqPerc(g)));
                        break;
                    }
                }
            }
            else if (jobId == 18) {
                var dict = P(c.GameData, "Fishes") as IEnumerable;
                foreach (var kv in dict!.Cast<object>()) {
                    var f = P(kv, "Value")!;
                    if (P(f, "IsSpearFish") is true || P(f, "IsBigFish") is true || P(f, "IsLegendary") is true
                        || P(f, "OceanFish") is true || P(f, "IsCosmicFish") is true) continue;
                    if (Convert.ToInt32(P(f, "FishRestrictions") ?? 0) != 0) continue; // no time/weather fish
                    var id = Convert.ToUInt32(P(f, "ItemId"));
                    var lv = fishLevel(id);
                    if (lv <= 0 || lv > maxLevel) continue;
                    var bait = (uint)(P(P(f, "InitialBait"), "Id") ?? 0u);
                    if (bait == 0) continue;
                    if (P(f, "FishingSpots") is not IEnumerable spots) continue;
                    foreach (var sp in spots) {
                        if (P(sp, "Spearfishing") is true) continue;
                        var terr = P(sp, "Territory");
                        var tid = (uint)(P(terr, "Id") ?? 0u);
                        if (tid == 0) continue;
                        if (diademOnly != (tid == LevelingPlan.DiademTerritory)) continue;
                        res.Add(new(id, Name(f), lv, tid, P(terr, "Name")?.ToString() ?? "?", f, sp, bait,
                            diademOnly || Reach(terr), 0));
                        break;
                    }
                }
            }
        }
        catch (Exception ex) {
            LastError = "读取 GBR 采集数据失败：" + ex.Message;
            _log.Error($"[AutoCollect] candidates: {ex}");
        }
        return res;
    }

    // Like Apply, but each item can be pinned to a location (so GBR doesn't wander to a far zone).
    public int ApplyLeveling(IReadOnlyList<(Candidate C, uint Quantity)> items, uint mountId, List<string> disabledOthers) {
        var c = Resolve();
        if (c == null) return -1;
        try {
            var mgrType = c.Manager.GetType();
            foreach (var old in Lists(c).Where(l => NameOf(l) == ListName))
                mgrType.GetMethod("DeleteList", All)!.Invoke(c.Manager, [old]);
            foreach (var l in Lists(c).Where(EnabledOf)) {
                if (!disabledOthers.Contains(NameOf(l))) disabledOthers.Add(NameOf(l));
                SetEnabled(l, false);
            }
            var listType = c.Asm.GetType("GatherBuddy.AutoGather.Lists.AutoGatherList")!;
            var list = Activator.CreateInstance(listType)!;
            listType.GetProperty("Name", All)!.SetValue(list, ListName);
            listType.GetProperty("Description", All)!.SetValue(list, "由「一键练级」自动生成");
            var add = listType.GetMethods(All).First(m => m.Name == "Add" && m.GetParameters().Length == 2);
            var pin = listType.GetMethod("SetPreferredLocation", All);
            var added = 0;
            foreach (var (cand, qty) in items) {
                if (!(bool)add.Invoke(list, [cand.Gatherable, qty])!) continue;
                added++;
                if (cand.Location != null) {
                    try { pin?.Invoke(list, [cand.Gatherable, cand.Location]); } catch { }
                }
            }
            SetEnabled(list, true);
            mgrType.GetMethod("AddList", All)!.Invoke(c.Manager, [list, null]);
            mgrType.GetMethod("SetActiveItems", All)!.Invoke(c.Manager, [false]);
            mgrType.GetMethod("Save", All)!.Invoke(c.Manager, null);
            ApplyConfig(c, mountId);
            return added;
        }
        catch (Exception ex) {
            LastError = "写入练级列表失败：" + (ex.InnerException?.Message ?? ex.Message);
            _log.Error($"[AutoCollect] apply leveling: {ex}");
            return -1;
        }
    }

    // Replace our list with the selected items, enable only it, and apply our preferred settings.
    public int Apply(IReadOnlyList<(uint ItemId, uint Quantity)> items, uint mountId, List<string> disabledOthers) {
        var c = Resolve();
        if (c == null) return -1;
        try {
            var mgrType = c.Manager.GetType();
            foreach (var old in Lists(c).Where(l => NameOf(l) == ListName))
                mgrType.GetMethod("DeleteList", All)!.Invoke(c.Manager, [old]);

            // turn off every other enabled list so GBR only gathers what we picked
            foreach (var l in Lists(c).Where(EnabledOf)) {
                disabledOthers.Add(NameOf(l));
                SetEnabled(l, false);
            }

            var listType = c.Asm.GetType("GatherBuddy.AutoGather.Lists.AutoGatherList")!;
            var list = Activator.CreateInstance(listType)!;
            listType.GetProperty("Name", All)!.SetValue(list, ListName);
            listType.GetProperty("Description", All)!.SetValue(list, "由「一键采集」自动生成");
            var add = listType.GetMethods(All).First(m => m.Name == "Add" && m.GetParameters().Length == 2);
            var gatherables = c.GameData.GetType().GetProperty("Gatherables", All)!.GetValue(c.GameData)!;
            var fishes = c.GameData.GetType().GetProperty("Fishes", All)!.GetValue(c.GameData)!;
            var added = 0;
            foreach (var (id, qty) in items) {
                var g = Lookup(gatherables, id) ?? Lookup(fishes, id);
                if (g == null) { _log.Info($"[AutoCollect] GBR has no data for item {id}"); continue; }
                if ((bool)add.Invoke(list, [g, qty])!) added++;
            }
            SetEnabled(list, true);
            mgrType.GetMethod("AddList", All)!.Invoke(c.Manager, [list, null]);
            mgrType.GetMethod("SetActiveItems", All)!.Invoke(c.Manager, [false]);
            mgrType.GetMethod("Save", All)!.Invoke(c.Manager, null);

            ApplyConfig(c, mountId);
            return added;
        }
        catch (Exception ex) {
            LastError = "写入采集列表失败：" + (ex.InnerException?.Message ?? ex.Message);
            _log.Error($"[AutoCollect] apply failed: {ex}");
            return -1;
        }
    }

    // Disable our list and re-enable the lists we turned off.
    public void Release(List<string> disabledOthers) {
        var c = Resolve();
        if (c == null) return;
        try {
            foreach (var l in Lists(c)) {
                if (NameOf(l) == ListName) SetEnabled(l, false);
                else if (disabledOthers.Contains(NameOf(l))) SetEnabled(l, true);
            }
            disabledOthers.Clear();
            var mgrType = c.Manager.GetType();
            mgrType.GetMethod("SetActiveItems", All)!.Invoke(c.Manager, [false]);
            mgrType.GetMethod("Save", All)!.Invoke(c.Manager, null);
        }
        catch (Exception ex) { _log.Warning($"[AutoCollect] release failed: {ex}"); }
    }

    private void ApplyConfig(Ctx c, uint mountId) {
        var ag = c.Config.GetType().GetProperty("AutoGatherConfig", All)!.GetValue(c.Config)!;
        void Set(string name, object value) {
            var p = ag.GetType().GetProperty(name, All);
            if (p != null) p.SetValue(ag, Convert.ChangeType(value, p.PropertyType));
        }
        Set("GoHomeWhenDone", false);   // don't teleport home (leaves the Diadem) when done
        Set("GoHomeWhenIdle", false);
        Set("HonkMode", false);         // no sound when it stops
        Set("DoRepair", true);          // 长时间挂机自动修装备
        Set("RepairThreshold", 40);
        if (mountId != 0) Set("AutoGatherMountId", mountId);
        c.Config.GetType().GetMethod("Save", All, Type.EmptyTypes)?.Invoke(c.Config, null);
    }

    public uint CurrentMount() {
        var c = Resolve();
        if (c == null) return 0;
        try {
            var ag = c.Config.GetType().GetProperty("AutoGatherConfig", All)!.GetValue(c.Config)!;
            return (uint)ag.GetType().GetProperty("AutoGatherMountId", All)!.GetValue(ag)!;
        }
        catch { return 0; }
    }

    // Items GBR knows how to gather (filters out quest/unknown items from the Excel scan).
    public bool Knows(uint itemId) {
        var c = Resolve();
        if (c == null) return true;
        var gatherables = c.GameData.GetType().GetProperty("Gatherables", All)!.GetValue(c.GameData)!;
        var fishes = c.GameData.GetType().GetProperty("Fishes", All)!.GetValue(c.GameData)!;
        return Lookup(gatherables, itemId) != null || Lookup(fishes, itemId) != null;
    }
}
