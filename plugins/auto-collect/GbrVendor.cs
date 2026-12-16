using Dalamud.Plugin.Services;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AutoCollect;

// Buys items from gil vendors through GBR's VendorBuyListManager (needs Allagan Item Search / Allagan Tools).
internal static class GbrVendor {
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static Assembly? Gbr()
        => AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "GatherBuddyReborn");

    public static object? Manager(Assembly? asm)
        => asm?.GetType("GatherBuddy.GatherBuddy")?.GetProperty("VendorBuyListManager", All)?.GetValue(null);

    public static bool Busy() {
        var mgr = Manager(Gbr());
        if (mgr == null) return false;
        try { return (bool)mgr.GetType().GetProperty("IsBusy", All)!.GetValue(mgr)!; } catch { return false; }
    }

    // GBR 认定这个 NPC 商店（金币）真能买到；没有购买路线的不算
    private static readonly Dictionary<uint, bool> _canBuy = [];
    private static long _canBuyReset;
    public static bool CanBuy(uint itemId) {
        var now = Environment.TickCount64;
        if (now > _canBuyReset) { _canBuy.Clear(); _canBuyReset = now + 10 * 60_000; }
        if (_canBuy.TryGetValue(itemId, out var known)) return known;
        var mgr = Manager(Gbr());
        if (mgr == null) return true;   // 查不到就不拦，交给后面的购买流程判定
        bool ok;
        try {
            var m = mgr.GetType().GetMethod("CanAddSupportedItem", All, [typeof(uint)]);
            ok = m == null || m.Invoke(mgr, [itemId]) is true;
        } catch { ok = true; }
        if (VendorReady()) _canBuy[itemId] = ok;
        return ok;
    }

    // GBR 的商店/路线数据是否已就绪（没就绪时 CanBuy 一律 false，不能拿它下结论）
    public static bool VendorReady() {
        try {
            var asm = Gbr();
            var t = asm?.GetType("GatherBuddy.Vulcan.Vendors.VendorShopResolver");
            if (t == null) return false;
            if (t.GetProperty("IsInitialized", All)?.GetValue(null) is true) return true;
            // GBR 平时只在打开它自己的商店页时才读商店数据；这里主动让它开始读，
            // 否则「稍等…」会一直等下去（它自己做了重试冷却，重复调用没副作用）
            if (t.GetProperty("IsInitializing", All)?.GetValue(null) is not true)
                t.GetMethod("InitializeAsync", All, Type.EmptyTypes)?.Invoke(null, null);
            return false;
        } catch { return false; }
    }

    public static void Stop() {
        var mgr = Manager(Gbr());
        try { mgr?.GetType().GetMethod("Stop", All, Type.EmptyTypes)?.Invoke(mgr, null); } catch { }
    }

    // targets: item -> total amount wanted in the bag. Returns null when started, otherwise a reason.
    public static string? Buy(IPluginLog log, string listName, IEnumerable<(uint Item, int Total)> targets, ref Guid listId) {
        var asm = Gbr();
        if (asm == null) return "GatherBuddyReborn 没有加载";
        try {
            var avail = asm.GetType("GatherBuddy.Vulcan.Vendors.VendorAutomationRequirements")
                ?.GetProperty("IsAvailable", All)?.GetValue(null) as bool? ?? false;
            if (!avail) return "自动购买需要 Allagan Item Search 插件";
            var mgr = Manager(asm);
            if (mgr == null) return "找不到 GBR 的购买模块";
            var t = mgr.GetType();
            if (listId != Guid.Empty) t.GetMethod("DeleteList", All)?.Invoke(mgr, [listId]);
            var created = t.GetMethods(All).First(m => m.Name == "CreateList").Invoke(mgr, [listName, false])!;
            listId = (Guid)created.GetType().GetProperty("Id", All)!.GetValue(created)!;

            var req = asm.GetType("GatherBuddy.Vulcan.Vendors.VendorBuyListManager+VendorTargetRequest")!;
            var ctor = req.GetConstructors().First(c => c.GetParameters().Length == 2);
            var reqs = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(req))!;
            foreach (var (item, total) in targets) reqs.Add(ctor.Invoke([item, (uint)total]));
            if (reqs.Count == 0) return "没有要买的东西";

            t.GetMethods(All).First(m => m.Name == "TrySetTargets" && m.GetParameters()[0].ParameterType == typeof(Guid))
                .Invoke(mgr, [listId, reqs, false, false, false]);
            var res = t.GetMethods(All).First(m => m.Name == "Start" && m.GetParameters().Length == 2)
                .Invoke(mgr, [listId, null])?.ToString();
            log.Info($"[GbrVendor] {listName}: start={res}");
            return res switch {
                "Started" or "WaitingForPreviousInteraction" or "AlreadyRunning" => null,
                "VendorDataLoading" or "LocationDataLoading" => "GBR 正在加载商店数据，稍等…",
                "NoPendingEntries" => "NPC 不卖这些东西",
                _ => $"购买没能开始：{res}",
            };
        } catch (Exception ex) {
            log.Error($"[GbrVendor] {ex}");
            return "购买出错：" + (ex.InnerException?.Message ?? ex.Message);
        }
    }
}
