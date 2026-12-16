using FFXIVClientStructs.FFXIV.Client.Game;
using System;
using System.Linq;

namespace AutoCollect;

// Which levelling method to use right now, and a one-line reason shown in the UI.
internal static unsafe class LevelingPlan {
    public const uint DiademTerritory = 939;
    // 宇宙探索的解锁任务「对未知宇宙的憧憬」（查明威，Lv10）
    public const uint CosmicUnlockQuest = 70790;

    // 10 级以上只有三种：在宇宙探索里练（Cosmic）/ 在外面，自动传送进去（GoCosmic）/ 缺插件（NeedSetup）。
    // FieldGather / Diadem / Fishing / CraftVendor / CraftGather 只给 10 级以下（宇宙探索还接不了任务）用。
    public enum Method { FieldGather, Diadem, Cosmic, Fishing, CraftVendor, CraftGather, GoCosmic, NeedSetup, Done, NotAJob }

    // 进宇宙探索失败（Lifestream 试了几次没进去）：这一轮先不再试，重新按开始会清掉
    public static bool CosmicFailed;

    public static bool IsCrafter(uint jobId) => jobId is >= 8 and <= 15;

    public static bool InCosmic() {
        try {
            var gm = GameMain.Instance();
            return gm != null && (int)gm->CurrentTerritoryIntendedUseId == 60; // TerritoryIntendedUse.CosmicExploration
        } catch { return false; }
    }

    // ICE (Ice's Cosmic Exploration) automates the missions; we only hand over to it.
    public static bool IceLoaded()
        => AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name is "ICE" or "ICE.Plugin");

    // ICE 的制作任务交给 Artisan 去做
    public static bool ArtisanLoaded()
        => AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Artisan");

    public static bool LifestreamLoaded()
        => AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Lifestream");

    // 只作提示用：有的角色明明进过宇宙探索，这里也读成没完成，所以不拿它拦人
    public static bool CosmicUnlocked() {
        try { return QuestManager.IsQuestComplete(CosmicUnlockQuest); } catch { return true; }
    }

    // 10~99 级的采集/钓鱼/生产职业：一律去宇宙探索练（材料任务给、不花钱，经验也最好）。
    // 10 级以下宇宙探索接不了任务，才用老办法（野外采集 / 钓鱼 / NPC 材料制作）。
    public static bool WantsCosmic(uint jobId, int level)
        => level is >= 10 and < 100 && jobId is >= 8 and <= 18;

    // 去宇宙探索还缺什么；空串 = 齐了
    public static string CosmicWhyNot(uint jobId, int level) {
        if (!WantsCosmic(jobId, level)) return level < 10 ? "宇宙探索 10 级才能接任务" : "-";
        var missing = new System.Collections.Generic.List<string>();
        if (!IceLoaded()) missing.Add("ICE");
        if (IsCrafter(jobId) && !ArtisanLoaded()) missing.Add("Artisan");
        if (!InCosmic() && !LifestreamLoaded()) missing.Add("Lifestream");
        if (missing.Count > 0) return "缺插件：" + string.Join("、", missing) + "（在窗口顶上一键启用）";
        if (CosmicFailed && !InCosmic())
            return "这次没能进入宇宙探索" + (CosmicUnlocked() ? "" : "：可能还没解锁（任务「对未知宇宙的憧憬」）") + "，再按一次开始会重试";
        return "";
    }

    public static (Method Method, string Why) Choose(uint jobId, int level, uint territory) {
        if (level >= 100) return (Method.Done, "已经满级");
        var isGatherer = jobId is 16 or 17;
        var isFisher = jobId == 18;
        var isCrafter = IsCrafter(jobId);
        if (!isGatherer && !isFisher && !isCrafter) return (Method.NotAJob, "当前不是采集/钓鱼/制作职业");

        if (WantsCosmic(jobId, level)) {
            var whyNot = CosmicWhyNot(jobId, level);
            if (whyNot.Length > 0) return (Method.NeedSetup, whyNot);
            return InCosmic()
                ? (Method.Cosmic, "宇宙探索 · 由 ICE 按当前职业接练级任务" + (isCrafter ? "，材料和水晶任务给，不花钱" : ""))
                : (Method.GoCosmic, "去宇宙探索练级：经 Lifestream 自动传送过去，再由 ICE 接任务" + (isCrafter ? "（材料任务给，不花钱）" : ""));
        }

        // 10 级以下：宇宙探索还接不了任务，先用老办法练到 10 级，到了自动改去宇宙探索
        if (isCrafter) return (Method.CraftVendor, "10 级以下：用 NPC 卖的材料做便宜配方，到 10 级自动改去宇宙探索");
        if (isFisher) return (Method.Fishing, "10 级以下：自动挑等级最接近的普通鱼，到 10 级自动改去宇宙探索");
        if (territory == DiademTerritory)
            return (Method.Diadem, "云冠群岛 · 按 GBR 的绕圈路线采集");
        return (Method.FieldGather, "10 级以下：野外按等级采集，到 10 级自动改去宇宙探索");
    }
}
