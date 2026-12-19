using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoLevel.LimitedJobs;

internal readonly record struct Wear(int Raw, int Estimated, long Gil, string Slot, int WeaponLevel = 0, uint Item = 0) {
    internal const int Full = 30000;
    internal int Percent => Raw / 300;
    internal static int At(int limit) => (limit == 0 ? 40 : Math.Clamp(limit, 10, 80)) * 300;
    internal bool Low(int limit) => Raw <= At(limit);
    internal static int Estimate(int condition, int zeroCost) =>
        checked((int)(((long)(Full - Math.Clamp(condition, 0, Full)) * zeroCost + Full - 1) / Full));
    internal static readonly Wear Unknown = new(-1, 0, 0, "");
}

// 以最低耐久的同一件装备为样本。换件、修理或最差部位变化后，重新观察。
internal sealed class WearTrend {
    private Wear _first = Wear.Unknown, _last = Wear.Unknown;
    private int _round, _drops;
    public int? Left { get; private set; }

    public void Observe(Wear current, int round, int threshold) {
        if (current.Raw < 0 || _last.Raw < 0 || current.Raw > _last.Raw ||
            current.Item != _last.Item || current.Slot != _last.Slot || current.Low(threshold)) {
            _round = round;
            _drops = 0;
            _first = _last = current;
            Left = null;
            return;
        }
        if (current.Raw < _last.Raw) ++_drops;
        _last = current;
        int used = _first.Raw - current.Raw, completed = round - _round;
        // 少于三轮、两次损耗或一个百分点时不外推。
        if (completed >= 3 && _drops >= 2 && used >= 300)
            Left = (int)Math.Min(int.MaxValue, (long)(current.Raw - Wear.At(threshold)) * completed / used);
    }
}

internal readonly record struct Armor(int Slot, uint Id, int Level, int ItemLevel, int Main, int Vitality,
    int Defense, int Cost, string Name, int MagicDefense = 0);
internal readonly record struct Gap(Armor Offer, int Free);
internal sealed record Basket(Gap[] Lines, int Bags, string? Problem = null, bool AfterDeaths = false) {
    public int Price => Lines.Sum(x => x.Offer.Cost);
    public static Basket Invalid(string reason) => new([], 0, reason);
    public string? Check(long gil, int left) {
        if (Problem != null || Lines.Length == 0) return Problem;
        if (Lines.Length != 1 || Lines[0].Offer is not { Id: > 0, Cost: > 0, Main: > 0, Vitality: > 0, Defense: > 0 } ||
            !GearPolicy.BodySlot(Lines[0].Offer.Slot)) return "仅允许应急购买一件防具";
        foreach (var line in Lines)
            if (line.Free <= 0) return $"{line.Offer.Name} 对应兵装库已满，暂停购买";
        if (Bags < Lines.Length + 2) return $"买 {Lines.Length} 件需背包空 {Lines.Length + 2} 格，现有 {Bags} 格，旧装已保留";
        if (Price > left) return $"补装需 {Price:N0}，本次买装额度还剩 {left:N0} 金币";
        if (gil < (long)Price + GearPolicy.Reserve) return $"补装需 {Price:N0}，还需预留 {GearPolicy.Reserve:N0} 金币";
        return null;
    }
}

// 预算仅用于应急补缺，两个职业共用。路费预留不是消费目标。
internal static partial class GearPolicy {
    internal const int Reserve = 3000, Unlimited = -1, DefaultBudget = Unlimited;
    internal static bool BodySlot(int slot) => slot is 2 or 3 or 4 or 6 or 7;
    internal static readonly int[] Slots = [2, 3, 4, 6, 7];
    internal static string? WeaponHint(int level, int worn) {
        var (target, quest) = level switch {
            >= 40 => (40, "同门较量"), >= 30 => (30, "奇盘上的战斗"), >= 22 => (22, "露流派的驯兽术"),
            >= 16 => (16, "与魔兽心意相通"), >= 5 => (5, "最初的搭档"), _ => (1, "")
        };
        return worn >= target ? null : $"可领取 Lv{target} 斧盾 · {quest}";
    }
    // 各栏只选国服普通金币店中提供主属性和耐力的廉价单件。下单前还会查实际价格及库存。
    internal static ReadOnlySpan<uint> EmergencyIds(uint job) => job switch {
        LimitedPlan.Bst => [2662,3016,3539,3318,3770],
        LimitedPlan.Blu => [2661,3015,3538,3316,3769],
        _ => []
    };
    internal static string? Coffer(uint job, int level, Func<uint,bool> have) {
        if (job != LimitedPlan.Bst) return null;
        if (level >= 40 && have(52651)) return "兽卫装备箱";
        if (level >= 30 && have(52650)) return "兽驯装备箱";
        return have(52649) ? "兽牧装备箱" : null;
    }
    internal static bool Starter(uint id, int slot, uint job) =>
        job == LimitedPlan.Bst && id == (slot switch { 2 => 50727u, 3 => 50728u, 4 => 50729u,
            6 => 50730u, 7 => 50731u, _ => uint.MaxValue });

    // 低血量触发时仍只补空位。连续倒地的升级判断见 SurvivalGear。
    internal static bool Need(Armor offer, bool occupied, bool owned) =>
        !occupied && !owned && BodySlot(offer.Slot) && offer.Id != 0 && offer.Main > 0 &&
        offer.Vitality > 0 && offer.Defense > 0 && offer.Cost > 0;
    internal static Basket Cheapest(IEnumerable<Gap> available, int bags) =>
        new(available.OrderBy(x => x.Offer.Cost).ThenByDescending(x => x.Offer.Defense).Take(1).ToArray(), bags);

    internal static string? RepairBlock(Wear wear, bool self, bool travel) {
        if (wear.Raw < 0) return "装备耐久暂不可用";
        if (self) return null;
        if (wear.Estimated <= 0) return "无法核算修理费";
        if (wear.Gil < wear.Estimated + (travel ? Reserve : 0)) return "金币不足以支付修理及预留路费";
        return null;
    }

    // 高级暗物质能代替低级，先从最高要求往下分配，不能把同一份算给多件装备。
    internal static bool EnoughMatter(ReadOnlySpan<int> need, ReadOnlySpan<int> stock) {
        if (need.Length != stock.Length || need.Length < 2 || need[0] != 0) return false;
        long spare = 0;
        for (int i = need.Length - 1; i > 0; --i) {
            if (stock[i] < 0 || need[i] < 0) return false;
            spare += stock[i] - need[i];
            if (spare < 0) return false;
        }
        return true;
    }

    // 国服 Addon 860–863。不得确认全分页、交易、其他修理委托等弹窗。
    internal static bool RepairPrompt(string text, bool self, long maximum) {
        var s = string.Concat(text.Where(c => !char.IsWhiteSpace(c))).Replace('?', '？');
        const string a = "要修理当前所有装备吗？", b = "要修理下列装备吗？";
        if (s.StartsWith(a, StringComparison.Ordinal)) s = s[a.Length..];
        else if (s.StartsWith(b, StringComparison.Ordinal)) s = s[b.Length..];
        else return false;
        if (self) return s.Length == 0 || s.StartsWith("消耗：", StringComparison.Ordinal);
        if (!s.StartsWith("费用：", StringComparison.Ordinal)) return false;
        // 国服实测：金币图标（私用区字符，如 U+E049）在数字之后，如「费用：42」；也兼容在前或带千位分隔符。
        var amount = string.Concat(s[3..].Where(c => !IconGlyph(c) && c is not (',' or '，')));
        return int.TryParse(amount, System.Globalization.NumberStyles.None, null, out var gil) && gil > 0 && gil <= maximum;
    }

    private static bool IconGlyph(char c) => c is >= '\uE000' and <= '\uF8FF';

    // 估价按出发时的耐久计算，路上继续掉耐久会让实际费用略高。容许少量上浮，但不超过持有金币。
    internal static long RepairAllowance(int estimate, long gil) =>
        Math.Min(gil, (long)estimate + Math.Max(50, estimate / 2));

    // 记录被拒绝的原始提示，私用区字符写成 \uXXXX，便于核对。
    internal static string Visible(string text) =>
        string.Concat(text.Select(c => IconGlyph(c) || char.IsControl(c) ? $"\\u{(int)c:X4}" : c.ToString()));
}

internal sealed class PurchaseBudget {
    private readonly int _limit;
    public int Left { get; private set; }
    public PurchaseBudget(int amount) {
        _limit = Left = amount == GearPolicy.Unlimited ? int.MaxValue : Math.Max(0, amount);
    }
    public void Reserve(Basket plan) {
        if (plan.Price <= 0 || plan.Price > Left) throw new InvalidOperationException("采购预算异常");
        Left -= plan.Price;
    }
    // 只在核实背包里没有本次防具（即没有成交）时退回预留额度。
    public void Release(Basket plan) => Release(plan.Price);
    public void Release(int price) => Left = (int)Math.Min(_limit, (long)Left + Math.Max(0, price));
}

internal enum ServiceState { Waiting, Finished, Failed }
internal readonly record struct ServiceResult(ServiceState State, string Message);
// Restart：当前补给已取消（导航已停），脱战后重新检查耐久再决定；Resume：已请求付款或已完成，脱战后只继续确认或收尾。
internal enum ServicePause { Restart, Resume }
internal interface IFieldSupply {
    Basket Quote(uint job, int level, bool afterDeaths);
    // 仅跟踪本轮实际发出的补给导航，付款和其他插件的导航不能强制中断。
    bool OwnsSupplyRoute { get; }
    string? Repair(FieldState f, bool travel);
    string? Buy(Basket plan);
    ServiceResult Poll(FieldState f);
    // 遇敌时挂起本次补给：只停止自己发起的导航，不点击任何确认框。
    ServicePause Suspend(FieldState f);
    void Cancel();
    bool Equipped(Armor item);
    // 身上、背包或兵装库已有该防具（用于判断被打断的采购是否已成交）。
    bool Owns(Armor item);
    // 上次采购的 GBR 临时清单仍在收尾，此时不能重新下单。
    bool Cleaning { get; }
}
