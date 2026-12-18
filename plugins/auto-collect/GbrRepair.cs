using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;

namespace AutoCollect;

// 采集练级时的装备修理：
//  - 会自己修（有够级的制作职业 + 暗物质）→ 交给 GBR 的 DoRepair，自己就修了
//  - 不会自己修 → 借 GBR 制作模块里的"找修理 NPC"流程：传送过去 → 对话 → 全部修理
internal sealed class GbrRepair {
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    public const int Threshold = 40;   // 和 GBR 的 RepairThreshold 一致

    private readonly IPluginLog _log;
    private readonly IClientState _client;
    private readonly ICondition _cond;
    private Func<object?>[]? _steps;
    private int _index;
    private long _deadline;
    private long _nextTry;
    private long _retryAfterFailure;

    // 一个修理商走不到就换下一个（同地图 → 主城），全部走不到就放弃，别把人卡在墙角
    private List<object> _cands = [];
    private int _cand;
    private Vector3 _lastPos;
    private float _bestDist = float.MaxValue;
    private long _lastProgress;
    private static readonly HashSet<string> BadNpcs = [];   // 走不到/点不到的，本局内不再试
    private static long _badClearAt;

    public bool Busy => _steps != null;
    public string Status { get; private set; } = "";
    public string LastError { get; private set; } = "";

    public GbrRepair(IPluginLog log, IClientState client, ICondition cond) {
        _log = log; _client = client; _cond = cond;
    }

    private static Assembly? Gbr() => GbrVendor.Gbr();

    // GBR 自己能修（会修的制作职业 + 暗物质）
    public static bool CanSelfRepair(IReadOnlyList<uint> worn) {
        try {
            var t = Gbr()?.GetType("GatherBuddy.Crafting.RepairManager");
            var check = t?.GetMethod("CanRepairItem", All, [typeof(uint)]);
            return worn.Count > 0 && check != null && worn.All(id => check.Invoke(null, [id]) is true);
        } catch { return false; }
    }

    // 修理 NPC 的候选顺序：当前地图的 → 三大主城的。GBN 登记的坐标不一定是走得过去的位置，
    // 所以第一个走不到就换下一个。
    internal static List<object> PickNpcs(uint territory) {
        var res = new List<object>();
        var asm = Gbr();
        var list = asm?.GetType("GatherBuddy.Crafting.RepairNPCHelper")?.GetProperty("RepairNPCs", All)?.GetValue(null) as IEnumerable;
        if (list == null) return res;
        var npcs = list.Cast<object>().ToList();
        uint Terr(object n) => Convert.ToUInt32(n.GetType().GetProperty("TerritoryType")!.GetValue(n));
        bool Ok(object? n) => n != null && !BadNpcs.Contains(Key(n)) && SameLayer(n);
        bool SameLayer(object n) {
            if (TerrOf(n) != territory) return true;      // 别的图靠传送过去，不用判断
            var pos = PlayerPos();
            if (pos == Vector3.Zero) return true;
            var p = PosOf(n);
            if (p == Vector3.Zero) return false;
            // 同一张图里高度差太大 = 登记的是另一层的坐标，走不过去
            return Math.Abs(p.Y - pos.Y) < 60f && Vector3.Distance(pos, p) < 400f;
        }
        void Add(object? n) { if (n != null && !res.Contains(n)) res.Add(n); }
        Add(Ok(npcs.FirstOrDefault(n => Terr(n) == territory)) ? npcs.FirstOrDefault(n => Terr(n) == territory) : null);
        foreach (var city in new uint[] { 129, 128, 132, 133, 130, 131 }) {
            var n = npcs.FirstOrDefault(x => Terr(x) == city && Ok(x));
            Add(n);
        }
        return res;
    }

    private static unsafe Vector3 PlayerPos() {
        try {
            var ctrl = FFXIVClientStructs.FFXIV.Client.Game.Control.Control.Instance();
            if (ctrl == null) return Vector3.Zero;
            var p = ctrl->LocalPlayer;
            return p == null ? Vector3.Zero : p->Position;
        } catch { return Vector3.Zero; }
    }

    private static string Key(object npc) => $"{npc.GetType().GetProperty("DataId")?.GetValue(npc)}@{TerrOf(npc)}";

    private static void MarkBad(object npc) {
        if (Environment.TickCount64 > _badClearAt) { BadNpcs.Clear(); _badClearAt = Environment.TickCount64 + 30 * 60_000; }
        BadNpcs.Add(Key(npc));
    }

    private static string NameOf(object npc) => npc.GetType().GetProperty("Name")?.GetValue(npc) as string ?? "?";
    private static Vector3 PosOf(object npc) {
        var v = npc.GetType().GetProperty("Position")?.GetValue(npc);
        return v is Vector3 p ? p : Vector3.Zero;
    }
    internal static uint TerrOf(object npc) => Convert.ToUInt32(npc.GetType().GetProperty("TerritoryType")!.GetValue(npc));

    public bool Start(uint territory) {
        if (Busy) return true;
        if (Environment.TickCount64 < _retryAfterFailure) return false;
        LastError = "";
        // 有菜单/对话开着时不要开始走，vnavmesh 走不动，只会在原地反复重排路径
        if (_cond[ConditionFlag.OccupiedInEvent] || _cond[ConditionFlag.OccupiedInQuestEvent]) {
            Status = "有窗口/对话开着，关掉后再去修理"; return false;
        }
        _cands = PickNpcs(territory);
        if (_cands.Count == 0) { LastError = "找不到修理 NPC，GBR 可能还没读完 NPC 数据"; return false; }
        _cand = 0;
        return StartNpc();
    }

    private bool StartNpc() {
        if (_cand >= _cands.Count) {
            Fail("附近的修理商都走不到");
            return false;
        }
        var asm = Gbr();
        var tasks = asm?.GetType("GatherBuddy.Crafting.CraftingTasks");
        if (tasks == null) { LastError = "GBR 版本不支持 NPC 修理"; return false; }
        var npc = _cands[_cand];
        var name = NameOf(npc);

        Func<object?> Call(string method, params object?[] args) {
            var m = tasks.GetMethods(All).First(x => x.Name == method && x.GetParameters().Length == args.Length);
            return () => m.Invoke(null, args);
        }
        try {
            tasks.GetMethod("StopNavigation", All)?.Invoke(null, null);
            tasks.GetMethod("ResetRepairState", All)?.Invoke(null, null);
            _steps = [
                Call("TaskNavigateToRepairNPC", npc),
                Call("TaskInteractWithRepairNPC"),
                Call("TaskSelectRepairFromMenu"),
                Call("TaskExecuteRepair", false),
                Call("TaskCloseRepairWindow"),
                Call("TaskWaitForRepairAutoClose"),
            ];
        } catch (Exception ex) {
            LastError = "GBR 修理流程不兼容：" + ex.Message;
            _steps = null;
            return false;
        }
        _index = 0;
        _deadline = Environment.TickCount64 + 240_000;
        _bestDist = float.MaxValue;
        _lastProgress = Environment.TickCount64;
        _lastPos = PlayerPos();
        var where = TerrOf(npc) == _client.TerritoryType ? "" : "（要传送）";
        Status = $"装备快坏了，去找 {name} 修理{where}";
        _log.Info($"[Repair] NPC repair at {name} territory {TerrOf(npc)} try {_cand + 1}/{_cands.Count}");
        return true;
    }

    // 走不到就换下一个修理商：90 秒没靠近，或者人 20 秒没动
    private bool CheckStuck(long now) {
        var pos = PlayerPos();
        if (pos == Vector3.Zero) return false;
        var target = PosOf(_cands[_cand]);
        var dist = Vector3.Distance(pos, target);
        if (dist < 10f) { _lastProgress = now; return false; }
        if (dist < _bestDist - 1f) { _bestDist = dist; _lastProgress = now; _lastPos = pos; return false; }
        var still = Vector3.Distance(pos, _lastPos) < 2.5f;
        var waited = now - _lastProgress;
        if (waited < (still ? 25_000 : 60_000)) return false;
        _log.Warning($"[Repair] can't reach {NameOf(_cands[_cand])} in {TerrOf(_cands[_cand])} (dist {dist:F0}), next one");
        MarkBad(_cands[_cand]);
        try { Gbr()?.GetType("GatherBuddy.Crafting.CraftingTasks")?.GetMethod("StopNavigation", All)?.Invoke(null, null); } catch { }
        _steps = null;
        _cand++;
        if (_cand >= _cands.Count) Fail("能传送过去的修理商都走不到，先带着低耐久继续");
        else StartNpc();
        return true;
    }

    // 每帧调用
    public void Update() {
        if (_steps == null) return;
        var now = Environment.TickCount64;
        if (now < _nextTry) return;
        _nextTry = now + 100;
        if (now > _deadline) { Fail("修理超时，可能卡在半路"); return; }
        if (_index == 0 && CheckStuck(now)) return;
        try {
            var r = _steps[_index]()?.ToString();
            if (r == "Retry") return;
            if (r == "Abort") {
                // 走到地方了点不到 NPC（位置不对），换下一个
                _log.Warning($"[Repair] step {_index + 1} aborted at {NameOf(_cands[_cand])}");
                MarkBad(_cands[_cand]);
                try { Gbr()?.GetType("GatherBuddy.Crafting.CraftingTasks")?.GetMethod("StopNavigation", All)?.Invoke(null, null); } catch { }
                _steps = null;
                _cand++;
                if (_cand >= _cands.Count) Fail("修理商都点不到，先带着低耐久继续");
                else StartNpc();
                return;
            }
            _index++;
            if (_index >= _steps.Length) {
                _steps = null;
                if (PlayerGear.WornItems(out var minimum).Count > 0) {
                    Fail($"修理后最低耐久仍为 {minimum}%，请检查金币和修理窗口");
                    return;
                }
                Status = "修理完成";
                _log.Info("[Repair] done");
            }
        } catch (Exception ex) {
            Fail("修理出错：" + (ex.InnerException?.Message ?? ex.Message));
        }
    }

    public void Stop() {
        if (_steps == null) return;
        _steps = null;
        try { Gbr()?.GetType("GatherBuddy.Crafting.CraftingTasks")?.GetMethod("StopNavigation", All)?.Invoke(null, null); } catch { }
        Status = "已停止修理";
    }

    private void Fail(string why) {
        Stop();
        LastError = why;
        Status = why;
        _retryAfterFailure = Environment.TickCount64 + 60_000;
        _log.Warning($"[Repair] {why}");
    }
}
