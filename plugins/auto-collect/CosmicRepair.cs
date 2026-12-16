using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;

namespace AutoCollect;

// 宇宙探索里的装备修理——由 AutoCollect 自己决定什么时候修、修完再放行。
//
// 为什么不交给 ICE：ICE 的 HubActivityCheck 发现耐久低就进 IceState.Repair，
// 而 OpenSelfRepair 在「暗物质少于保留阈值」时会直接把调度停掉（State=Idle），
// 于是 Repair → Idle → Start → Repair 死循环，整个练级再也不动。
//
// 这里的做法是按顺序轮询四步：等角色能走 / 走到修理商 / 点 NPC 修（借 ICE 的实现）/ 关窗口。
// NPC 数据用 ICE 登记的各星球修理商（1237 Godgyth / 1291 / 1310 / 1319 都有）。
//
// 走路不再借 ICE 的 Task_Repair.Repair_PathTo：它每次调用都在 NPC 半米内随机换一个终点，
// 而 ICE 的 Task_NavTo 只要人 1 秒没动就「跳一下 → 停路径」，跳不起来就立刻停，
// 再配上每 100ms 一次的轮询，就成了 90 秒 69 次「取消 → 换随机点重发」（12/12 20:44 日志）。
// 现在：目标点固定一次；路径还在走/还在算时不动它；只有路径真结束了还没到，才隔几秒原样补发，且有次数上限。
internal sealed class CosmicRepair {
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const long TotalTimeoutMs = 240_000;
    // 每一步自己的时限：等能走 / 走过去 / 点 NPC 修 / 关窗口
    private static readonly long[] StepLimitMs = [15_000, 150_000, 60_000, 15_000];
    private const float ArriveDist = 5f;         // 和 ICE 一样：离 NPC 5 米内算到了
    private const int MaxPathIssues = 4;         // 同一个目标最多发 4 次寻路（含第一次）
    private const long ReissueGapMs = 3_000;     // 路径结束后隔 3 秒才补发
    private const long NoCloserMs = 30_000;      // 30 秒没靠近 2 米以上 = 走不过去
    private const long GuardMs = 10_000;         // 结束后 10 秒内继续清理残留的修理路径
    private const float GuardRadius = 8f;        // 只清「终点在修理商附近」的路径，不碰 ICE 自己的采集路径

    private readonly IPluginLog _log;
    private readonly IGameGui _gui;
    private readonly ICondition _cond;
    private readonly ICallGateSubscriber<Vector3, bool, bool> _moveTo;
    private readonly ICallGateSubscriber<bool> _moveInProgress;
    private readonly ICallGateSubscriber<bool> _pathRunning;
    private readonly ICallGateSubscriber<object> _pathStop;
    private readonly ICallGateSubscriber<List<Vector3>> _waypoints;

    private Func<bool?>[]? _steps;
    private int _index;
    private long _deadline;
    private long _stepStarted;
    private long _nextTry;
    private long _retryAfterFailure;

    // 本次修理的目标
    private Vector3 _target;      // 走到这里（ICE 登记的站位圈中心，固定不变）
    private Vector3 _npcLoc;      // NPC 本人的位置，用来判断到没到
    private bool _haveTarget;
    // 等能走
    private long _freeSince;
    // 走过去
    private int _issues;
    private long _issuedAt;
    private float _bestDist;
    private long _bestAt;
    private bool _mountTried;
    private long _mountWaitUntil;
    private long _dismountAt;
    private long _dismountNext;
    // 结束后的清理窗口
    private long _guardUntil;
    private bool _guardLogged;

    public bool Busy => _steps != null;
    public string Status { get; private set; } = "";
    public string LastError { get; private set; } = "";

    public CosmicRepair(IDalamudPluginInterface pi, IGameGui gui, ICondition cond, IPluginLog log) {
        _log = log;
        _gui = gui;
        _cond = cond;
        _moveTo = pi.GetIpcSubscriber<Vector3, bool, bool>("vnavmesh.SimpleMove.PathfindAndMoveTo");
        _moveInProgress = pi.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
        _pathRunning = pi.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
        _pathStop = pi.GetIpcSubscriber<object>("vnavmesh.Path.Stop");
        _waypoints = pi.GetIpcSubscriber<List<Vector3>>("vnavmesh.Path.ListWaypoints");
    }

    private static Assembly? IceAsm() =>
        AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "ICE");

    private static object? RepairNpc(uint territory) {
        try {
            var dict = IceAsm()?.GetType("ICE.Utilities.NpcData")
                ?.GetField("MoonNpcs", All)?.GetValue(null) as IDictionary;
            if (dict == null || !dict.Contains(territory)) return null;
            if (dict[territory] is not IDictionary inner) return null;
            foreach (DictionaryEntry de in inner)
                if (de.Key?.ToString() == "Repair") return de.Value;
        } catch { }
        return null;
    }

    // 这张地图 ICE 有没有登记修理 NPC（宇宙探索的四个星球都有）
    public static bool HasNpc(uint territory) => RepairNpc(territory) != null;

    public static string NpcName(uint territory) {
        try {
            var npc = RepairNpc(territory);
            return npc?.GetType().GetProperty("Name")?.GetValue(npc) as string ?? "";
        } catch { return ""; }
    }

    public bool Start(uint territory) {
        if (Busy) return true;
        if (Environment.TickCount64 < _retryAfterFailure) return false;
        LastError = "";

        var asm = IceAsm();
        var t = asm?.GetType("ICE.Scheduler.Tasks.Task_Repair");
        if (t == null) { LastError = "ICE 没加载，没法用它的星球修理 NPC"; return false; }
        var npc = RepairNpc(territory);
        if (npc == null) { LastError = "这张地图没有登记修理 NPC"; return false; }
        if (!_moveTo.HasFunction || !_pathRunning.HasFunction || !_pathStop.HasAction) {
            LastError = "vnavmesh 接口没就绪"; return false;
        }

        try {
            _npcLoc = (Vector3)npc.GetType().GetProperty("Location_Npc")!.GetValue(npc)!;
            _target = (Vector3)npc.GetType().GetProperty("Location_Circle")!.GetValue(npc)!;
            _haveTarget = true;
            var repairAtNpc = t.GetMethod("RepairAtNpc", All) ?? throw new MissingMethodException("RepairAtNpc");
            // 只借 ICE 的「点 NPC 修」。走过去、关窗口自己来——
            // ICE 的 CloseRepair 在窗口已经关掉时会一直返回 false（永远走不完）。
            _steps = [WaitFree, MoveToNpc, () => repairAtNpc.Invoke(null, null) as bool?, CloseWindow];
        } catch (Exception ex) {
            LastError = "ICE 修理动作不兼容：" + ex.Message;
            _steps = null;
            return false;
        }

        var now = Environment.TickCount64;
        _index = 0;
        _stepStarted = now;
        _deadline = now + TotalTimeoutMs;
        _freeSince = 0;
        _issues = 0; _issuedAt = 0;
        _bestDist = float.MaxValue; _bestAt = now;
        _mountTried = false; _mountWaitUntil = 0; _dismountAt = 0; _dismountNext = 0;
        _guardUntil = 0;
        var name = NpcName(territory);
        Status = string.IsNullOrEmpty(name) ? "装备耐久低，去找修理商" : $"装备耐久低，去找 {name} 修理";
        _log.Info($"[CosmicRepair] start at {name} (territory {territory})");
        return true;
    }

    // 每帧调用（内部自己限速）
    public void Update() {
        var now = Environment.TickCount64;
        if (_steps == null) { Guard(now); return; }
        if (now < _nextTry) return;
        _nextTry = now + 100;
        if (now > _deadline) { Fail("修理超时，可能卡在半路"); return; }
        try {
            // 步骤是 Func<bool?>：true=这一步做完了，false/null=还没做完，继续轮询
            var r = _steps[_index]();
            if (_steps == null) return;   // 这一步里自己判了失败
            if (r is not true) {
                if (now - _stepStarted > StepLimitMs[Math.Min(_index, StepLimitMs.Length - 1)]) {
                    if (_index == 0) Fail("角色还在采集/读条，等这次结束再去修理", 15_000);
                    else Fail($"修理第 {_index + 1} 步卡住了");
                }
                return;
            }
            _stepStarted = now;
            _index++;
            if (_index >= _steps.Length) {
                _steps = null;
                ClearRepairPath("修理完成");
                if (PlayerGear.WornItems(out var minimum).Count > 0) {
                    Fail($"修理后最低耐久仍为 {minimum}%，检查金币或修理窗口");
                    return;
                }
                Status = "修理完成";
                _log.Info("[CosmicRepair] done");
            }
        } catch (Exception ex) {
            Fail("修理出错：" + (ex.InnerException?.Message ?? ex.Message));
        }
    }

    // 第 1 步：等采集动作、读条、对话这些占用状态结束，连续 1.5 秒能走才出发。
    // 采集窗口开着时人是挪不动的（12/12 20:44：90 秒坐标纹丝不动），这时出发只会原地反复寻路。
    private bool? WaitFree() {
        var now = Environment.TickCount64;
        if (Unstuck.BlocksMovement(_cond) || _cond[ConditionFlag.Jumping61]) {
            _freeSince = 0;
            Status = "等这次采集/读条结束再去修理";
            return false;
        }
        if (_freeSince == 0) { _freeSince = now; return false; }
        if (now - _freeSince < 1_500) return false;
        // ICE 刚被暂停：它停之前发出、还没算完的采集寻路要等落地，再一起清掉，别把人带回采集点
        if (MoveInProgress()) return false;
        StopPath();
        _bestAt = now;
        return true;
    }

    // 第 2 步：走到修理商。目标固定，不反复取消重发。
    private bool? MoveToNpc() {
        var now = Environment.TickCount64;
        var pos = Unstuck.PlayerPos();
        if (pos == Vector3.Zero) return false;
        var dist = Vector3.Distance(pos, _npcLoc);
        var mounted = _cond[ConditionFlag.Mounted];

        if (dist <= ArriveDist) {
            if (PathRunning()) StopPath();
            // 下坐骑再跟 NPC 说话（和 ICE 一样）；下不来也最多等 4 秒，照样往下走
            if (mounted) {
                if (_dismountAt == 0) _dismountAt = now;
                if (now - _dismountAt < 4_000) {
                    // 下坐骑和上坐骑是同一个按键：每 1.5 秒最多按一次，免得刚下来又被按上去
                    if (now >= _dismountNext) { _dismountNext = now + 1_500; IceUtil("Dismount"); }
                    return false;
                }
            }
            return true;
        }

        // 有进展就记下来；30 秒没靠近 2 米以上 = 真走不过去，别无限重试
        if (dist < _bestDist - 2f) { _bestDist = dist; _bestAt = now; }
        if (now - _bestAt > NoCloserMs) {
            Fail($"去修理商的路上 {NoCloserMs / 1000} 秒没靠近（还差 {dist:F0} 米）");
            return false;
        }

        // 远的话先上坐骑（沿用 ICE 的设置和上坐骑方式），只试一次，最多等 3 秒
        if (!mounted && !_mountTried && dist > 30f && IceMountAllowed()) {
            _mountTried = true;
            _mountWaitUntil = now + 3_000;
            IceUtil("MountAction");
            return false;
        }
        if (!mounted && now < _mountWaitUntil) return false;

        // 正在算路 / 正在走（包括 Unstuck 绕开石头的那几秒）：不打扰
        if (MoveInProgress() || PathRunning()) return false;
        if (Unstuck.BlocksMovement(_cond)) return false;

        // 路径结束了还没到：隔几秒原样补发同一个目标，有次数上限
        if (_issuedAt != 0 && now - _issuedAt < ReissueGapMs) return false;
        if (_issues >= MaxPathIssues) {
            Fail($"去修理商寻路 {MaxPathIssues} 次都没走到（还差 {dist:F0} 米）");
            return false;
        }
        bool ok;
        try { ok = _moveTo.InvokeFunc(_target, false); } catch { ok = false; }
        if (!ok) return false;   // vnavmesh 还有别的请求在算：下一轮再试，不计次数
        _issues++;
        _issuedAt = now;
        if (_issues > 1) _log.Info($"[CosmicRepair] 路径结束但还差 {dist:F0} 米，按原目标补发（第 {_issues}/{MaxPathIssues} 次）");
        Status = $"去修理商（还差 {dist:F0} 米）";
        return false;
    }

    // 关掉修理/确认窗口。没有窗口了就算这步完成。
    private unsafe bool? CloseWindow() {
        var repair = (AtkUnitBase*)_gui.GetAddonByName("Repair", 1).Address;
        if (repair != null && repair->IsReady) {
            repair->Close(true);
            return false;
        }
        var yesno = (AtkUnitBase*)_gui.GetAddonByName("SelectYesno", 1).Address;
        if (yesno != null && yesno->IsReady) {
            yesno->Close(true);
            return false;
        }
        return true;
    }

    public void Stop() {
        if (_steps == null) return;
        _steps = null;
        Status = "已停止修理";
        ClearRepairPath("停止修理");
    }

    private void Fail(string why, long retryMs = 90_000) {
        _steps = null;
        ClearRepairPath("修理没完成");
        LastError = why;
        Status = why;
        _retryAfterFailure = Environment.TickCount64 + retryMs;
        _log.Warning("[CosmicRepair] " + why);
    }

    // ── 清理本次修理的路径 ──
    // 以前 Stop 反射调的 Task_NavmeshMove.StopNavigation 在 ICE 里根本不存在（空操作），
    // 最后一条去 NPC 的路径没人停，vnavmesh 的「卡住重试」还会按原终点再发一次，
    // ICE 恢复采集后人被带着往修理商跑（12/12 20:46:31）。
    // 现在：当场停掉终点在修理商附近的路径；还在算的那条等它落地，10 秒内落地就停掉。
    // 用的都是 vnavmesh 公开的 IPC（Path.Stop / Path.ListWaypoints / SimpleMove.PathfindInProgress），
    // 不改它的任何设置。Nav.PathfindCancelAll 会整张网格重载，不用。
    private void ClearRepairPath(string why) {
        if (!_haveTarget) return;
        if (PathRunning() && PathEndsNearTarget()) StopPath();
        _guardUntil = Environment.TickCount64 + GuardMs;
        _guardLogged = false;
        _log.Info($"[CosmicRepair] {why}：清掉去修理商的路径，{GuardMs / 1000} 秒内落地的残留请求也会停掉");
    }

    private void Guard(long now) {
        if (_guardUntil == 0) return;
        if (now > _guardUntil) { _guardUntil = 0; return; }
        if (now < _nextTry) return;
        _nextTry = now + 100;
        if (!PathRunning() || !PathEndsNearTarget()) return;
        StopPath();
        if (!_guardLogged) {
            _guardLogged = true;
            _log.Info("[CosmicRepair] 停掉一条残留的去修理商路径（vnavmesh 重试 / 晚到的寻路结果）");
        }
    }

    private bool PathRunning() {
        try { return _pathRunning.HasFunction && _pathRunning.InvokeFunc(); } catch { return false; }
    }

    private bool MoveInProgress() {
        try { return _moveInProgress.HasFunction && _moveInProgress.InvokeFunc(); } catch { return false; }
    }

    private void StopPath() {
        try { if (_pathStop.HasAction) _pathStop.InvokeAction(); } catch { }
    }

    private bool PathEndsNearTarget() {
        try {
            var wps = _waypoints.HasFunction ? _waypoints.InvokeFunc() : null;
            if (wps is not { Count: > 0 }) return false;
            var end = wps[^1];
            return Vector3.Distance(end, _target) <= GuardRadius || Vector3.Distance(end, _npcLoc) <= GuardRadius;
        } catch { return false; }
    }

    // 沿用 ICE 的上/下坐骑实现
    private static void IceUtil(string method) {
        try { IceAsm()?.GetType("ICE.Utilities.Utils")?.GetMethod(method, All, Type.EmptyTypes)?.Invoke(null, null); } catch { }
    }

    private static bool IceMountAllowed() {
        try {
            var cfg = IceAsm()?.GetType("ICE.ICE")?.GetProperty("C", All)?.GetValue(null);
            return cfg?.GetType().GetProperty("UseMountInMission", All)?.GetValue(cfg) is not false;
        } catch { return true; }
    }
}
