using Dalamud.Configuration;
using System;
using System.Collections.Generic;

namespace AutoLevel;

[Serializable]
public sealed class AutoLevelConfig : IPluginConfiguration {
    public int Version { get; set; } = 1;

    // 设限特职只保留偏好和上次进度。开始、试跑、选怪及导航状态不序列化。
    public bool LimitedTravel { get; set; } = true;
    public bool LimitedGear { get; set; } = true;
    public bool LimitedChocobo { get; set; } = true;
    // 兼容旧配置。原来启用职业任务会暂停驯兽师买装，升级后不能悄悄恢复花费。
    public bool BeastQuests { get; set; }
    public bool? BeastBuy { get; set; }
    internal bool BuyEnabled(bool beast) => beast ? BeastBuy ?? (LimitedBuy && !BeastQuests) : LimitedBuy;
    public bool LimitedReturn { get; set; } = true;
    public bool LimitedRepair { get; set; } = true;
    public int LimitedThreshold { get; set; } = 40;
    public bool LimitedBuy { get; set; } = true;
    public int LimitedBudget { get; set; } = AutoLevel.LimitedJobs.GearPolicy.DefaultBudget;
    public bool BeastScoutFates { get; set; } = true;
    public bool BeastFateOnly { get; set; }
    public bool BeastCapture { get; set; } = true;
    public bool BeastTour { get; set; } = true;
    public bool BeastThenBlue { get; set; } = true;
    public bool BeastBoards { get; set; } = true;
    // 旧版默认打开黑风海。新路线优先，只有手动选择黑风海才允许走这条高风险路线。
    public bool BlueFates { get; set; } = true;
    public bool BlueDeepSea { get; set; }
    internal bool UseDeepSea => BlueDeepSea && !BlueFates;
    public Dictionary<string, LimitedProgress> LimitedJobs { get; set; } = [];

    [Serializable]
    public sealed class LimitedProgress {
        public int Level { get; set; }
        public int Xp { get; set; }
        public long Gained { get; set; }
        public int Rounds { get; set; }
        // 仅保存未完成的装备检查，不保存自动启动或交易指令。
        public bool ReviewAfterDeaths { get; set; }
    }

    // 「一键练级」页上的开关：插件重载/重开游戏后保持
    public bool AutoBuyGear { get; set; } = true;
    // 生产职业开工前先换上研明威发的宇宙工具（当前等级能穿的最高阶段）。
    // 宇宙探索的主手基本就靠它，比 NPC 装备强得多；兵装库满了就直接从背包换，不硬塞。
    public bool UseCosmicTool { get; set; } = true;
    public bool PreferDiadem { get; set; }
    // 练级时一个配方至少连做几级才换（3 = 省钱、4 = 平衡、5 = 少换）；0 = 不排长路线，用旧的每批重选
    public int CraftMinLevels { get; set; } = 4;
    // 生产职业 10 级以上优先去宇宙探索做制作任务（材料、水晶由任务提供，几乎不花钱）
    public bool CraftCosmic { get; set; } = true;
    // 一个生产职业满级后自动切下一个没满的，接着练
    public bool RotateCrafters { get; set; }

    // 商店里「查得到、买不到」的装备（失物管理人这类要拥有过才卖的东西，GBR 以为有货，
    // 实际打开商店没有）。记下来，别每升一级都白跑一趟。值 = 发现时的时间（UTC ticks），7 天作废。
    public Dictionary<uint, long> BadShopGear { get; set; } = [];

    private static readonly long BadGearTtl = TimeSpan.FromDays(7).Ticks;

    public bool IsBadGear(uint itemId)
        => BadShopGear.TryGetValue(itemId, out var at) && DateTime.UtcNow.Ticks - at < BadGearTtl;

    public void MarkBadGear(uint itemId) {
        BadShopGear[itemId] = DateTime.UtcNow.Ticks;
        Save();
    }

    public void Save() {
        try { AutoLevelPlugin.PluginInterface?.SavePluginConfig(this); } catch { }
    }

    public static AutoLevelConfig Load() {
        try { return AutoLevelPlugin.PluginInterface?.GetPluginConfig() as AutoLevelConfig ?? new AutoLevelConfig(); }
        catch { return new AutoLevelConfig(); }
    }
}
