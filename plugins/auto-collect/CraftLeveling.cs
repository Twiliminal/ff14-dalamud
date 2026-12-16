using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AutoCollect;

// One-click crafting levelling on top of GatherBuddyReborn:
//  - picks the highest-level recipe the current crafter can make from gil-vendor materials
//    (same-job sub-crafts allowed, e.g. ingots from ore)
//  - buys the missing materials (GBR VendorBuyListManager, needs Allagan Tools / Allagan Item Search)
//  - queues the crafts (GBR Vulcan solver) and repeats until level 100 or the user stops
internal sealed unsafe class CraftLeveling {
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    public const int BatchSize = 10;

    public enum Phase { Idle, Buying, Crafting, Blocked }

    private readonly IPluginLog _log;
    private readonly IDataManager _data;
    private readonly IPlayerState _player;
    private readonly GearShop _gear;

    private HashSet<uint>? _vendorItems;
    private ILookup<uint, Recipe>? _recipesByResult;

    public Phase Current { get; private set; } = Phase.Idle;
    public string Status { get; private set; } = "未开始";
    public string Warning { get; private set; } = "";
    public string CurrentItemName { get; private set; } = "";
    public int RecipeLevel { get; private set; }
    public int StartLevel { get; private set; }
    public int Batches { get; private set; }
    public bool AutoBuy = true;
    public bool AllowGather = true;
    // 一个配方至少连做几级才换（3 = 省钱、4 = 平衡、5 = 少换）
    public int MinLevels = 4;
    public bool Gathering = false;   // true while GBR is out gathering missing materials

    private long _nextCheck;
    private Guid _vendorListId = Guid.Empty;
    private int _buyAttemptsForRecipe;
    private uint _lastRecipe;

    // 锁定的配方：选定之后只要还做得动就一直做它，不每批都换（换一次就要重新买一套材料）
    private Recipe? _sticky;
    // 配方成本估算缓存：成品配方 -> (材料花费估算, 材料种类数, 是否全部 NPC 可买)
    private readonly Dictionary<(uint, int), (int Cost, int Distinct, bool AllVendor)> _costCache = [];
    // 做不出来 / 买不到的配方先放一边 30 分钟，换下一个，不整段停下
    private readonly Dictionary<uint, long> _bad = [];
    private uint _batchRecipe;
    private uint _batchItem;
    private int _batchBefore;
    private long _batchAt;
    private bool _batchSeenBusy;
    private int _noOutput;

    public CraftLeveling(IPluginLog log, IDataManager data, IPlayerState player, GearShop gear) {
        _log = log; _data = data; _player = player; _gear = gear;
    }

    public bool Running => Current is Phase.Buying or Phase.Crafting;
    public int CraftType => _player.ClassJob.RowId is >= 8 and <= 15 ? (int)_player.ClassJob.RowId - 8 : -1;
    public string JobName => _player.ClassJob.ValueNullable?.Name.ExtractText() ?? "?";
    public int Level => _player.Level;

    // a GBR assembly can linger after unload, so also require its live plugin instance
    private static bool GbrUp() {
        var asm = Gbr();
        try { return asm?.GetType("GatherBuddy.GatherBuddy")?.GetProperty("AutoGather", All)?.GetValue(null) != null; }
        catch { return false; }
    }

    private static Assembly? Gbr()
        => AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "GatherBuddyReborn");

    // ---------- data ----------
    private HashSet<uint> VendorItems {
        get {
            if (_vendorItems != null) return _vendorItems;
            _vendorItems = [];
            try {
                foreach (var shop in _data.GetSubrowExcelSheet<GilShopItem>())
                    foreach (var sub in shop)
                        if (sub.Item.RowId != 0) _vendorItems.Add(sub.Item.RowId);
            } catch (Exception ex) { _log.Warning($"[CraftLeveling] vendor set: {ex.Message}"); }
            return _vendorItems;
        }
    }

    private ILookup<uint, Recipe> RecipesByResult
        => _recipesByResult ??= _data.GetExcelSheet<Recipe>()
            .Where(r => r.ItemResult.RowId != 0 && r.SecretRecipeBook.RowId == 0 && !r.IsExpert && !r.IsSpecializationRequired)
            .ToLookup(r => r.ItemResult.RowId);

    private static bool IsCrystal(uint itemId) => itemId is >= 2 and <= 19;
    private static int Lv(Recipe r) => r.RecipeLevelTable.Value.ClassJobLevel;

    private IEnumerable<(uint Item, int Amount)> Ingredients(Recipe r) {
        for (var i = 0; i < r.Ingredient.Count; ++i) {
            var it = r.Ingredient[i].RowId;
            var amt = r.AmountIngredient[i];
            if (it != 0 && amt != 0) yield return (it, amt);
        }
    }

    private bool DirectlyBuyable(Recipe r)
        => Ingredients(r).All(x => IsCrystal(x.Item) || VendorItems.Contains(x.Item));

    // same-job sub-craft at or below the level, made only from vendor materials
    private Recipe? SubCraft(uint itemId, int craftType, int level)
        => RecipesByResult[itemId].Where(s => s.CraftType.RowId == craftType && Lv(s) <= level && DirectlyBuyable(s))
            .Cast<Recipe?>().FirstOrDefault();

    private bool Makeable(Recipe r, int craftType, int level) {
        var any = false;
        foreach (var (it, _) in Ingredients(r)) {
            if (IsCrystal(it)) continue;
            any = true;
            if (VendorItems.Contains(it) || SubCraft(it, craftType, level) != null) continue;
            return false;
        }
        return any;
    }

    // ---------- 最省钱 / 最不占地方的配方 ----------
    // 花费：NPC 商店价（Item.PriceMid）× 数量，子制作（矿石→锭）按它自己的材料算；
    //       要采集的材料没有价格，按 3 倍工时折算，自然排到后面。
    // 背包：每种材料至少占 1 格，成品不能堆叠的每做一个就占 1 格 —— 这两样都扣分。
    private int Price(uint itemId) {
        if (!_data.GetExcelSheet<Item>().TryGetRow(itemId, out var it)) return 20;
        if (it.PriceMid > 0) return (int)Math.Min(5_000, it.PriceMid);
        return it.PriceLow > 0 ? (int)Math.Min(5_000, it.PriceLow * 2) : 20;
    }

    private bool Stackable(uint itemId)
        => _data.GetExcelSheet<Item>().TryGetRow(itemId, out var it) && it.StackSize > 1;

    // 成品一格能放多少个：999 最好（一个物品就能堆满一格，背包不占地方）
    private int StackSize(uint itemId)
        => _data.GetExcelSheet<Item>().TryGetRow(itemId, out var it) ? (int)it.StackSize : 0;

    private int _costJob = -1;
    private (int Cost, int Distinct, bool AllVendor) CostOf(Recipe r, int craftType, int level, int depth = 0) {
        if (craftType != _costJob) { _costCache.Clear(); _costJob = craftType; }
        if (depth == 0 && _costCache.TryGetValue((r.RowId, level), out var hit)) return hit;
        var cost = 0;
        var distinct = new HashSet<uint>();
        var allVendor = true;
        foreach (var (it, amt) in Ingredients(r)) {
            if (IsCrystal(it)) continue;
            distinct.Add(it);
            if (VendorItems.Contains(it)) { cost += amt * Price(it); continue; }
            var sub = depth < 2 ? SubCraft(it, craftType, level) : null;
            if (sub == null) { allVendor = false; cost += amt * Price(it) * 3; continue; }
            var (sc, _, sv) = CostOf(sub.Value, craftType, level, depth + 1);
            var outN = Math.Max(1, (int)sub.Value.AmountResult);
            cost += sc * ((amt + outN - 1) / outN);
            allVendor &= sv;
        }
        var res = (Math.Max(1, cost), distinct.Count, allVendor);
        if (depth == 0) _costCache[(r.RowId, level)] = res;
        return res;
    }

    // 配方等级比人物等级低时，每个成品给的经验变少（粗略估计，只用来排序）
    private static double XpMult(int recipeLevel, int level) {
        var d = level - recipeLevel;
        return d <= 0 ? 1.0 : d switch { 1 => 0.75, 2 => 0.55, 3 => 0.35, 4 => 0.20, _ => 0.08 };
    }

    // 配方本身的经验量随配方等级涨（用游戏自带的等级经验表 GatheringExp 当比例尺）：
    // 只看"衰减"会让 50 级回去做 1 级木材——每个只给几点经验，要敲几万次
    private double BaseXp(int lv)
        => _data.GetExcelSheet<GatheringExp>().TryGetRow((uint)Math.Clamp(lv, 1, 100), out var g) && g.Exp > 0 ? g.Exp : 1;

    // 每敲一次的时间也算一点钱（约 10 金币/次）：省钱优先，时间其次；只防止"省 1 金币却要多敲 10 倍"的配方
    private const int TimeCost = 10;

    // 经验/金币为主，再按占背包格数扣分
    private double Score(Recipe r, int craftType, int level) {
        var (cost, distinct, allVendor) = CostOf(r, craftType, level);
        var xp = XpMult(Lv(r), level) * BaseXp(Lv(r)) / BaseXp(level);
        return xp * 100_000 / (cost + TimeCost)
             - Math.Max(0, distinct - 2) * 40                       // 材料种类多 = 占格子多
             - (StackSize(r.ItemResult.RowId) >= 999 ? 0
                : Stackable(r.ItemResult.RowId) ? 150 : 600)        // 成品堆得越高越不占格子：999 最好
             - (allVendor ? 0 : 5_000)                              // 要去采的放最后
             + Lv(r) * 0.01;
    }

    private bool Craftable(Recipe r, int craftType, int level) => Lv(r) <= level && Usable(r, craftType);

    // 不看等级：这个职业、现在这身装备能不能做（checkGear = false：以后的配方先假设装备会跟上）
    private bool Usable(Recipe r, int craftType, bool checkGear = true) {
        if (r.CraftType.RowId != craftType || r.ItemResult.RowId == 0) return false;
        if (r.SecretRecipeBook.RowId != 0 || r.IsExpert || r.IsSpecializationRequired) return false;
        if (!r.ExpRewarded) return false;                              // 不给经验的配方（如 50 级「假果实」）做了白做
        if (r.RecipeLevelTable.Value.Stars > 0) return false;          // 星级配方难度高，练级不碰
        // 作业精度 / 加工精度不够做不出来：跳过，让它退到低一档
        var craft = checkGear ? PlayerGear.Craftsmanship : 0;
        if (craft > 0) {
            var need = r.RequiredCraftsmanship > 0 ? (int)r.RequiredCraftsmanship : (int)r.RecipeLevelTable.Value.SuggestedCraftsmanship;
            if (need > craft) return false;
        }
        if (checkGear && r.RequiredControl > 0 && PlayerGear.Control > 0 && r.RequiredControl > PlayerGear.Control) return false;
        return !_bad.TryGetValue(r.RowId, out var until) || Environment.TickCount64 > until;
    }

    // 先在「经验没怎么打折」（低 0~2 级）的配方里挑最划算的；那一段没有能做的，才放宽到更低的配方
    private Recipe? Best(int craftType, int level) {
        foreach (var maxGap in new[] { 2, 5, 100 }) {
            Recipe? best = null;
            var bestScore = double.MinValue;
            foreach (var r in _data.GetExcelSheet<Recipe>()) {
                if (!Craftable(r, craftType, level)) continue;
                var lv = Lv(r);
                if (level - lv > maxGap) continue;
                var (_, _, allVendor) = CostOf(r, craftType, level);
                if (!allVendor && (!AllowGather || lv < level - 4)) continue;   // 要自己采：只做接近等级的
                if (!AllowGather && Ingredients(r).Any(x => IsCrystal(x.Item) && CountOf(x.Item) < x.Amount)) continue;   // 水晶 NPC 不卖
                var score = Score(r, craftType, level);
                if (score > bestScore) { bestScore = score; best = r; }
            }
            if (best != null && (CostOf(best.Value, craftType, level).AllVendor || maxGap == 100)) return best;
        }
        return null;
    }


    // ---------- 长计划：一个配方连做几级 ----------
    // 用户要的是"别每 2 级就换配方"：按当前等级和装备，用 DP 排一条到 100 级的路线，
    // 每个配方至少连做 MinLevels 级，配方最多比人物低 Gap 级（50~57 这段例外，那时只有低级配方做得动）。
    // 花费只算材料和一点时间（10 金币/次），所以是"能一直敲最便宜的那个"。
    private const int PlanGap = 8;        // 配方最多比人物低几级
    private const int PlanGapFrom = 57;   // 这个等级以前不限（50 级刚开始只有低级配方做得动）
    private const int PlanMaxSegs = 40;

    private readonly List<(int From, int To, Recipe R)> _plan = [];
    private int _planJob = -1, _planLevel = -1;
    private long _planAt;
    private int _planFails;

    private long ExpToNext(int level)
        => _data.GetExcelSheet<ParamGrow>().TryGetRow((uint)Math.Clamp(level, 1, 99), out var g) && g.ExpToNext > 0
            ? g.ExpToNext : 1_000_000;

    // 这个配方在 lv 级时敲一次的相对经验（2.5 是中间情景的经验系数）
    private double XpPerCraft(Recipe r, int lv) => 2.5 * BaseXp(Lv(r)) * XpMult(Lv(r), lv);

    // 材料买得到、水晶够（不吃采集、也不碰要自备的水晶）——和 Best() 里的过滤一致
    private bool Ready(Recipe r, int craftType, int level) {
        if (!CostOf(r, craftType, level).AllVendor) return false;
        return AllowGather || !Ingredients(r).Any(x => IsCrystal(x.Item) && CountOf(x.Item) < x.Amount);
    }

    private static bool GapOk(int recipeLv, int lv) => lv < PlanGapFrom || lv - recipeLv <= PlanGap;

    private bool BuildPlan(int craftType, int level) {
        _plan.Clear();
        _planJob = craftType; _planLevel = level; _planAt = Environment.TickCount64;
        if (level >= 100) return true;
        var minLen = Math.Clamp(MinLevels, 2, 10);
        // 候选按"成品堆 999 → 能堆叠 → 都行"三档试，前一档排不出来才放宽
        foreach (var minStack in new[] { 999, 2, 1 }) {
            var cands = new List<Recipe>();
            foreach (var r in _data.GetExcelSheet<Recipe>()) {
                var rl = Lv(r);
                if (rl >= 100) continue;
                if (level >= PlanGapFrom && rl < level - PlanGap) continue;
                // 现在就要做的（≤ 当前等级）按身上装备判断；以后的先假设装备会跟上（到时做不动会重排）
                if (!Usable(r, craftType, checkGear: rl <= level)) continue;
                if (StackSize(r.ItemResult.RowId) < minStack) continue;
                if (rl <= level ? !Ready(r, craftType, level) : !CostOf(r, craftType, rl).AllVendor) continue;
                cands.Add(r);
            }
            if (cands.Count > 0 && DpPlan(cands, craftType, level, minLen)) return true;
        }
        _plan.Clear();
        return false;
    }

    // f[b] = 从当前等级做到 b 级最少花多少金币；每段（同一个配方）至少 minLen 级，做到 100 的最后一段可以短
    private bool DpPlan(List<Recipe> cands, int craftType, int level, int minLen) {
        var n = cands.Count;
        // pre[i][lv] = 配方 i 从 0 级一直做到 lv 级（不含）的累计花费；配方等级以下的等级记 0（不会被选到）
        var pre = new double[n][];
        var lvs = new int[n];
        var exp = new double[101];
        for (var lv = 1; lv < 100; lv++) exp[lv] = ExpToNext(lv);
        for (var i = 0; i < n; i++) {
            var r = cands[i]; var rl = lvs[i] = Lv(r);
            var cost = Math.Max(1, CostOf(r, craftType, Math.Max(level, rl)).Cost) + TimeCost;
            if (StackSize(r.ItemResult.RowId) < 999) cost = (int)(cost * 1.1);       // 堆不满 999 的稍微扣分
            var p = pre[i] = new double[101];
            for (var lv = 1; lv <= 100; lv++)
                p[lv] = p[lv - 1] + (lv - 1 >= Math.Max(1, rl) ? exp[lv - 1] / XpPerCraft(r, lv - 1) * cost : 0);
        }
        var f = new double[101]; var back = new (int A, int R)[101];
        for (var i = 0; i <= 100; i++) { f[i] = double.PositiveInfinity; back[i] = (-1, -1); }
        f[level] = 0;
        for (var b = level + 1; b <= 100; b++) {
            for (var a = level; a < b; a++) {
                if (double.IsInfinity(f[a])) continue;
                if (b - a < minLen && b != 100) continue;
                for (var i = 0; i < n; i++) {
                    if (lvs[i] > a || !GapOk(lvs[i], b - 1)) continue;   // 段首就要做得了；段尾不能比人物低太多
                    var v = f[a] + pre[i][b] - pre[i][a];
                    if (v < f[b]) { f[b] = v; back[b] = (a, i); }
                }
            }
        }
        if (double.IsInfinity(f[100])) return false;
        var segs = new List<(int From, int To, Recipe R)>();
        for (var b = 100; b > level;) {
            var (a, i) = back[b];
            if (a < 0 || segs.Count > PlanMaxSegs) return false;
            segs.Insert(0, (a, b, cands[i]));
            b = a;
        }
        _plan.AddRange(segs);
        _log.Info($"[CraftLeveling] {JobName} {level} 级排路线（每个配方连做 {minLen} 级以上，共 {segs.Count} 段，估计 {f[100] / 1e4:N0} 万金币）：" +
                  string.Join(" → ", segs.Select(s => $"{s.From}-{s.To} {ItemName(s.R.ItemResult.RowId)}(L{Lv(s.R)})")));
        return true;
    }

    // 计划里当前等级该敲哪个配方；没有计划/走完了就重排
    private Recipe? PlanRecipe(int craftType, int level) {
        if (Level >= 100) return null;
        if (level != _planLevel || craftType != _planJob) _planFails = 0;   // 升级/换职业后再试着排一次
        var hit = _plan.FirstOrDefault(s => level >= s.From && level < s.To);
        if (hit.R.RowId == 0 || hit.R.CraftType.RowId != craftType) {
            if (_planFails > 3) return null;      // 一直排不出来就别每 2 秒重排，交给旧的贪心逻辑
            if (!BuildPlan(craftType, level)) { _planFails++; return null; }
            hit = _plan.FirstOrDefault(s => level >= s.From && level < s.To);
            if (hit.R.RowId == 0) { _planFails++; return null; }
        }
        // 计划里这个配方突然做不动了（换了装备、被标记坏了）→ 重排一次
        if (!Craftable(hit.R, craftType, level) || !Ready(hit.R, craftType, level)) {
            _plan.Clear();
            if (_planFails > 3 || !BuildPlan(craftType, level)) { _planFails++; return null; }
            hit = _plan.FirstOrDefault(s => level >= s.From && level < s.To);
            if (hit.R.RowId == 0) return null;
        }
        _planFails = 0;
        return hit.R;
    }

    // 换了"几级换一次"的设置：下一批按新设置重排（正在做的这一批不打断）
    public void ResetPlan() { _plan.Clear(); _planFails = 0; _preview = null; _previewAt = 0; }

    // UI：当前这条路线（从当前等级往后）
    public List<string> PlanLines(int max = 8) {
        var res = new List<string>();
        if (CraftType < 0 || _plan.Count == 0) return res;
        var lv = Level;
        foreach (var s in _plan.Where(s => s.To > lv).Take(max))
            res.Add($"{Math.Max(s.From, lv)}-{s.To} 级：{ItemName(s.R.ItemResult.RowId)}（配方 {Lv(s.R)} 级，约 {CostOf(s.R, CraftType, Math.Max(lv, Lv(s.R))).Cost:N0} 金币/个）");
        var rest = _plan.Count(s => s.To > lv) - res.Count;
        if (rest > 0) res.Add($"…还有 {rest} 段");
        return res;
    }

    public bool FromPlan { get; private set; }
    public Recipe? PickRecipe(int craftType, int level) {
        FromPlan = false;
        if (PlanRecipe(craftType, level) is { } planned) { FromPlan = true; _sticky = planned; return planned; }
        var fresh = Best(craftType, level);
        // 上了锁就一直敲同一个材料：只要还做得动、经验衰减没超过一半左右，就继续做它。
        // 只有新配方明显更好（好 60% 以上）才换——避免每批都在几个同分配方之间来回跳、反复买料。
        // 配合上面"最多比人物低 3 级"，一个配方一般能连敲 3~4 级。
        if (_sticky is { } s && Craftable(s, craftType, level) && CostOf(s, craftType, level).AllVendor
            && XpMult(Lv(s), level) >= 0.35) {
            if (fresh == null || fresh.Value.RowId == s.RowId) return s;
            if (Score(s, craftType, level) * 1.6 >= Score(fresh.Value, craftType, level)) return s;
        }
        if (fresh is { } f && _sticky is { } old && old.RowId != f.RowId)
            _log.Info($"[CraftLeveling] 换配方：{ItemName(old.ItemResult.RowId)} → {ItemName(f.ItemResult.RowId)}" +
                      $"（{Lv(old)} → {Lv(f)} 级，估价 {CostOf(old, craftType, level).Cost} → {CostOf(f, craftType, level).Cost}）");
        _sticky = fresh;
        return fresh;
    }

    // total vendor materials (and crystals) needed for `count` crafts, expanding sub-crafts
    private Dictionary<uint, int> Requirements(Recipe r, int count, int craftType, int level) {
        var need = new Dictionary<uint, int>();
        void Add(uint id, int n) => need[id] = need.GetValueOrDefault(id) + n;
        foreach (var (it, amt) in Ingredients(r)) {
            var total = amt * count;
            if (IsCrystal(it) || VendorItems.Contains(it)) { Add(it, total); continue; }
            var sub = SubCraft(it, craftType, level);
            if (sub == null) { Add(it, total); continue; }
            var have = CountOf(it);
            var toMake = Math.Max(0, total - have);
            if (have > 0) Add(it, Math.Min(have, total));
            var crafts = (toMake + sub.Value.AmountResult - 1) / Math.Max(1, (int)sub.Value.AmountResult);
            foreach (var (sit, samt) in Ingredients(sub.Value)) Add(sit, samt * crafts);
        }
        return need;
    }

    // 一批做几个：成品能堆叠就做 BatchSize 个（只占 1~2 格）；不能堆叠的按剩余格子算，至少给背包留 BagReserve 格
    public const int BagReserve = 5;
    public const int BigBatch = 40;      // 成品能堆 999 的一批做 40 个：少跑几趟商店，背包也只多占 1 格
    public int BatchFor(Recipe r, int craftType, int level) {
        var (_, distinct, _) = CostOf(r, craftType, level);
        var free = PlayerGear.NormalFreeSlots() - BagReserve - distinct - 2;
        var want = StackSize(r.ItemResult.RowId) >= 999 ? BigBatch : BatchSize;
        // 每种材料一格装得下（材料也按一格算，别为一批占好几格）
        foreach (var (it, amt) in Ingredients(r)) {
            if (IsCrystal(it)) continue;
            var ss = StackSize(it);
            if (ss > 1) want = Math.Min(want, Math.Max(1, ss / Math.Max(1, amt)));
        }
        if (!Stackable(r.ItemResult.RowId)) want = Math.Min(want, free);
        return Math.Max(1, want);
    }

    private static int CountOf(uint itemId) {
        var im = FFXIVClientStructs.FFXIV.Client.Game.InventoryManager.Instance();
        return im == null ? 0 : im->GetInventoryItemCount(itemId) + im->GetInventoryItemCount(itemId, true);
    }

    private string ItemName(uint id)
        => _data.GetExcelSheet<Item>().TryGetRow(id, out var it) ? it.Name.ExtractText() : id.ToString();

    // ---------- control ----------
    public void Start() {
        Warning = "";
        if (!GbrUp()) { Block("GatherBuddyReborn 没有加载：去 /xlsettings → 实验性 勾上它，再到 /xlplugins 启用"); return; }
        if (CraftType < 0) { Block("请先切换到要练级的制作职业"); return; }
        if (Level >= 100) { Block("这个职业已经满级了"); return; }
        StartLevel = Level;
        Batches = 0;
        _lastRecipe = 0;
        _sticky = null;
        _plan.Clear(); _planFails = 0; _planJob = -1; _planLevel = -1;
        _costCache.Clear();
        _bad.Clear();
        _batchRecipe = 0;
        _noOutput = 0;
        if (!PlayerGear.WearFor(_player.ClassJob.RowId, out var how)) _log.Warning($"[CraftLeveling] gear: {how}");
        if (_gear.Enabled && _gear.Ensure(_player.ClassJob.RowId, Level)) {
            Status = "换装备：" + _gear.Status;
        }
        Current = Phase.Crafting;   // so Step() treats it as "between batches"
        Status = "准备中…";
        _nextCheck = 0;
    }

    public void Stop() {
        var wasRunning = Running;
        Current = Phase.Idle;
        Status = "已停止";
        if (!wasRunning) return;
        _gear.Cancel();
        try {
            var asm = Gbr();
            asm?.GetType("GatherBuddy.Crafting.CraftingGatherBridge")?.GetMethod("StopQueue", All)?.Invoke(null, null);
            var mgr = VendorManager(asm);
            mgr?.GetType().GetMethod("Stop", All, Type.EmptyTypes)?.Invoke(mgr, null);
        } catch (Exception ex) { _log.Warning($"[CraftLeveling] stop: {ex.Message}"); }
    }

    private void Block(string why) {
        Current = Phase.Blocked;
        Status = why;
        _log.Info($"[CraftLeveling] blocked: {why}");
    }

    private static object? VendorManager(Assembly? asm)
        => asm?.GetType("GatherBuddy.GatherBuddy")?.GetProperty("VendorBuyListManager", All)?.GetValue(null);

    private static bool CraftBusy(Assembly asm) {
        try {
            var bridge = asm.GetType("GatherBuddy.Crafting.CraftingGatherBridge");
            return bridge?.GetMethod("GetActiveExecutionPlan", All, Type.EmptyTypes)?.Invoke(null, null) != null;
        } catch { return false; }
    }

    private static bool VendorBusy(Assembly asm) {
        var mgr = VendorManager(asm);
        if (mgr == null) return false;
        try { return (bool)mgr.GetType().GetProperty("IsBusy", All)!.GetValue(mgr)!; } catch { return false; }
    }

    public void Update() {
        if (!Running) return;
        var now = Environment.TickCount64;
        if (now < _nextCheck) return;
        _nextCheck = now + 2000;
        try { Step(); }
        catch (Exception ex) { Block("出错：" + ex.Message); _log.Error($"[CraftLeveling] step: {ex}"); }
    }

    private void Step() {
        var asm = Gbr();
        if (asm == null) { Block("GatherBuddyReborn 被关闭了"); return; }
        if (CraftBusy(asm)) { _batchSeenBusy = true; Current = Phase.Crafting; Status = $"制作中：{CurrentItemName}"; return; }

        // 刚交出去的一批做完了：看成品有没有真的增加。一个都没出来 = 这个配方做不出来，
        // 先放一边 30 分钟换下一个，不整段停下，也不每 2 秒重排一次。
        // GBR 排队要一两秒才开始；没见它开工、又没过 30 秒就先等着，别误判
        if (_batchRecipe != 0 && !_batchSeenBusy && Environment.TickCount64 - _batchAt < 30_000) {
            Status = $"等 GBR 开始制作：{CurrentItemName}";
            return;
        }
        if (_batchRecipe != 0) {
            var made = CountOf(_batchItem) - _batchBefore;
            if (made <= 0) {
                _noOutput++;
                _bad[_batchRecipe] = Environment.TickCount64 + (_noOutput >= 2 ? 30 * 60_000 : 2 * 60_000);
                _log.Warning($"[CraftLeveling] {ItemName(_batchItem)} 一批做完但成品没增加，先换配方（第 {_noOutput} 次）");
                _sticky = null;
                _plan.Clear();
            } else {
                _noOutput = 0;
            }
            _batchRecipe = 0;
        }
        if (VendorBusy(asm)) { Current = Phase.Buying; Status = "正在找 NPC 买材料…"; return; }
        if (_gear.Busy) { Current = Phase.Buying; Status = "换装备：" + _gear.Status; return; }

        var ct = CraftType;
        if (ct < 0) { Block("当前职业不是制作职业，可能被切换了"); return; }
        var lv = Level;
        if (lv >= 100) {
            // 满级了：GBR 队列里剩下的也别做了（材料留着给下一个职业用不上，但至少不再白耗时间）
            try { asm?.GetType("GatherBuddy.Crafting.CraftingGatherBridge")?.GetMethod("StopQueue", All)?.Invoke(null, null); } catch { }
            Current = Phase.Idle; Status = $"完成！{JobName} 已经 {lv} 级"; return;
        }

        if (_gear.Enabled && _gear.Ensure((uint)(ct + 8), lv)) { Current = Phase.Buying; Status = "换装备：" + _gear.Status; return; }

        var recipe = PickRecipe(ct, lv);
        if (recipe == null) {
            Block(AllowGather
                ? $"{JobName} {lv} 级没有现在做得动、材料又能弄到的配方（检查作业/加工精度和背包）"
                : $"{JobName} {lv} 级没有能用 NPC 材料做的配方，这一段需要采集材料");
            return;
        }
        var r = recipe.Value;
        CurrentItemName = r.ItemResult.Value.Name.ExtractText();
        RecipeLevel = Lv(r);
        Warning = !FromPlan && RecipeLevel <= lv - 5
            ? $"{lv} 级没有合适的 NPC 材料配方，暂时做 {RecipeLevel} 级的「{CurrentItemName}」，经验会少一些" + GearNote(lv)
            : "";
        if (r.RowId != _lastRecipe) { _lastRecipe = r.RowId; _buyAttemptsForRecipe = 0; }
        // 同一配方同一批数：材料清单和制作队列用同一个数，才不会多买（多出来的材料就是占背包的那部分）
        var batch = BatchFor(r, ct, lv);

        var needs = Requirements(r, batch, ct, lv);
        var missing = needs.Where(kv => CountOf(kv.Key) < kv.Value).ToList();

        var crystalShort = missing.Where(kv => IsCrystal(kv.Key)).ToList();
        if (crystalShort.Count > 0 && !AllowGather) {
            Block("水晶/碎晶不够，NPC 不卖，请先准备：" + string.Join("、",
                crystalShort.Select(kv => $"{ItemName(kv.Key)} {kv.Value - CountOf(kv.Key)} 个")));
            return;
        }

        var toBuy = missing.Where(kv => !IsCrystal(kv.Key)).ToList();
        if (toBuy.Count > 0 || crystalShort.Count > 0) {
            // 能买的先买；买不到/没开自动买 → 交给 GBR 先采集再制作（它会在采齐后自动开做）
            var buyable = toBuy.Where(kv => VendorItems.Contains(kv.Key)).ToList();
            if (AutoBuy && buyable.Count > 0 && _buyAttemptsForRecipe < 2) {
                _buyAttemptsForRecipe++;
                if (StartBuying(asm, buyable)) { Current = Phase.Buying; Status = "正在找 NPC 买材料…"; return; }
                if (Current == Phase.Blocked) return;
            }
            if (AllowGather) {
                var gl = CreateList(asm, r, batch);
                if (gl != null) {
                    StartList(asm, gl);
                    Current = Phase.Crafting;
                    Batches++;
                    Gathering = true;
                    Status = "缺材料：正在自动采集，采齐后自动制作…";
                    _log.Info($"[CraftLeveling] gather+craft batch {Batches} {CurrentItemName}: " +
                              string.Join(",", missing.Select(kv => $"{kv.Key}x{kv.Value - CountOf(kv.Key)}")));
                    return;
                }
            }
            Block("缺材料：" + string.Join("、", missing.Select(kv => $"{ItemName(kv.Key)} {kv.Value - CountOf(kv.Key)}")) +
                  (AutoBuy ? " · 买不到" : " · 没开自动买"));
            return;
        }

        // all materials present -> craft a batch
        _buyAttemptsForRecipe = 0;
        if (PlayerGear.NormalFreeSlots() <= BagReserve + 2) {
            Block($"背包快满了（普通背包只剩 {PlayerGear.NormalFreeSlots()} 格），清一下再继续");
            return;
        }
        _batchRecipe = r.RowId;
        _batchItem = r.ItemResult.RowId;
        _batchBefore = CountOf(_batchItem);
        _batchAt = Environment.TickCount64;
        _batchSeenBusy = false;
        var list = CreateList(asm, r, batch);
        if (list == null) { _batchRecipe = 0; Block("无法创建制作队列，GBR 版本不兼容"); return; }
        StartList(asm, list);
        Current = Phase.Crafting;
        Batches++;
        Gathering = false;
        Status = $"制作中：{CurrentItemName} ×{batch}";
        _log.Info($"[CraftLeveling] batch {Batches}: {CurrentItemName} ×{batch} (recipe {r.RowId}, lv {RecipeLevel}) at {JobName} {lv}, " +
                  $"estimated {CostOf(r, ct, lv).Cost} gil / {CostOf(r, ct, lv).Distinct} kinds");
    }

    // GBR 的「开始制作清单」：7.5.x 里是制作窗口（VulcanWindow）对象上的方法，不是静态方法。
    // 以前直接 Invoke(null, …) 会报「Non-static method requires a target」。这里两种都兼容。
    private static void StartList(Assembly asm, object list) {
        var win = asm.GetType("GatherBuddy.Gui.VulcanWindow")
            ?? throw new InvalidOperationException("这个版本的 GatherBuddyReborn 没有制作窗口（VulcanWindow）");
        var m = win.GetMethod("StartCraftingList", All)
            ?? throw new InvalidOperationException("这个版本的 GatherBuddyReborn 没有 StartCraftingList");
        object? target = null;
        if (!m.IsStatic) {
            target = asm.GetType("GatherBuddy.GatherBuddy")?.GetProperty("VulcanWindow", All)?.GetValue(null)
                  ?? asm.GetType("GatherBuddy.GatherBuddy")?.GetField("_vulcanWindow", All)?.GetValue(null);
            if (target == null)
                throw new InvalidOperationException("GatherBuddyReborn 的制作窗口还没初始化，稍等几秒再点开始");
        }
        m.Invoke(target, [list]);
    }

    // 配方等级明显低于人物等级时，看看是不是装备不够
    private static string GearNote(int lv) {
        var c = PlayerGear.Craftsmanship;
        return c > 0 ? $"作业精度 {c} · 装备太差会做不动高等级配方" : "";
    }

    private bool StartBuying(Assembly asm, List<KeyValuePair<uint, int>> toBuy) {
        var err = GbrVendor.Buy(_log, "一键练级", toBuy.Select(kv => (kv.Key, kv.Value)), ref _vendorListId);
        if (err == null) return true;
        if (err.Contains("稍等")) { Status = err; return false; }
        if (err.Contains("Allagan") && !AllowGather) { Block("自动买材料需要先安装 Allagan Item Search 插件；或关掉「自动买材料」自己准备"); return false; }
        _log.Warning($"[CraftLeveling] buy: {err}");
        return false;
    }

    private bool StartBuyingLegacy(Assembly asm, List<KeyValuePair<uint, int>> toBuy) {
        try {
            var reqType = asm.GetType("GatherBuddy.Vulcan.Vendors.VendorAutomationRequirements");
            var avail = reqType?.GetProperty("IsAvailable", All)?.GetValue(null) as bool? ?? false;
            if (!avail) {
                Block("自动买材料需要 Allagan Item Search 插件，或者关掉「自动买材料」自己准备");
                return false;
            }
            var mgr = VendorManager(asm);
            if (mgr == null) { Block("找不到 GBR 的买东西模块"); return false; }
            var mgrType = mgr.GetType();

            // a fresh list each time so old targets don't linger
            if (_vendorListId != Guid.Empty)
                mgrType.GetMethod("DeleteList", All)?.Invoke(mgr, [_vendorListId]);
            var created = mgrType.GetMethods(All).First(m => m.Name == "CreateList").Invoke(mgr, ["一键练级", false])!;
            _vendorListId = (Guid)created.GetType().GetProperty("Id", All)!.GetValue(created)!;

            var reqRecord = asm.GetType("GatherBuddy.Vulcan.Vendors.VendorBuyListManager+VendorTargetRequest")!;
            var ctor = reqRecord.GetConstructors().First(c => c.GetParameters().Length == 2);
            var reqs = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(reqRecord))!;
            // target = total amount wanted in the bag
            foreach (var (item, total) in toBuy) reqs.Add(ctor.Invoke([item, (uint)total]));

            var set = mgrType.GetMethods(All).First(m => m.Name == "TrySetTargets" && m.GetParameters()[0].ParameterType == typeof(Guid))
                .Invoke(mgr, [_vendorListId, reqs, false, false, false]);
            var res = mgrType.GetMethods(All).First(m => m.Name == "Start" && m.GetParameters().Length == 2)
                .Invoke(mgr, [_vendorListId, null])?.ToString();
            _log.Info($"[CraftLeveling] vendor targets set={set}, start={res}");
            switch (res) {
                case "Started" or "WaitingForPreviousInteraction" or "AlreadyRunning": return true;
                case "VendorDataLoading" or "LocationDataLoading": Status = "GBR 正在加载商店数据，稍等…"; return false;
                case "NoPendingEntries": return false;
                default: Block($"买材料没能开始：{res}"); return false;
            }
        } catch (Exception ex) {
            Block("买材料出错：" + (ex.InnerException?.Message ?? ex.Message));
            _log.Error($"[CraftLeveling] buy: {ex}");
            return false;
        }
    }

    private object? CreateList(Assembly asm, Recipe recipe, int qty) {
        var listType = asm.GetType("GatherBuddy.Crafting.CraftingListDefinition");
        var itemType = asm.GetType("GatherBuddy.Crafting.CraftingListItem");
        if (listType == null || itemType == null) return null;
        var list = Activator.CreateInstance(listType)!;
        listType.GetProperty("ID", All)?.SetValue(list, -1);
        listType.GetProperty("Name", All)!.SetValue(list, $"一键练级 {CurrentItemName}");
        listType.GetProperty("Ephemeral", All)?.SetValue(list, true);
        var item = Activator.CreateInstance(itemType, [recipe.RowId, qty])!;
        ((IList)listType.GetProperty("Recipes", All)!.GetValue(list)!).Add(item);
        return list;
    }

    // preview for the UI without starting anything
    private (string Item, int RecipeLv, int Batch, int EstGils, List<string> Mats)? _preview;
    private long _previewAt;
    public (string Item, int RecipeLv, int Batch, int EstGils, List<string> Mats)? Preview() {
        var now = Environment.TickCount64;
        if (now - _previewAt < 2_000) return _preview;
        _previewAt = now;
        return _preview = BuildPreview();
    }

    private (string Item, int RecipeLv, int Batch, int EstGils, List<string> Mats)? BuildPreview() {
        if (CraftType < 0) return null;
        var r = PickRecipe(CraftType, Level);
        if (r == null) return null;
        var batch = BatchFor(r.Value, CraftType, Level);
        var (cost, _, _) = CostOf(r.Value, CraftType, Level);
        var mats = Requirements(r.Value, batch, CraftType, Level)
            .Select(kv => $"{ItemName(kv.Key)} {kv.Value}{(IsCrystal(kv.Key) ? " · 水晶自备" : "")}").ToList();
        return (r.Value.ItemResult.Value.Name.ExtractText(), Lv(r.Value), batch, cost, mats);
    }
}
