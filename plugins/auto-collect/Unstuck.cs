using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace AutoCollect;

// 卡住看门狗：vnavmesh 正在走路、人却几秒没挪窝（卡在石头/墙角）时自己想办法出来。
// ICE 自带的「卡住就跳」对跳不过去的石头没用，会一直原地跳，所以这里分三步：
//   1) 跳一下（大部分小石头就过去了）
//   2) 还不动 → 停掉当前路径，在网格上找身边 8~20 米一个能站的点走过去，再让 ICE/GBR 自己重新寻路
//   3) 连续几次都出不来 → 只在状态里报出来，不乱动
internal sealed unsafe class Unstuck {
    private readonly IPluginLog _log;
    private readonly ICondition _cond;
    private readonly ICallGateSubscriber<bool>? _isRunning;
    private readonly ICallGateSubscriber<bool>? _pathfinding;
    private long _lastNavAt;
    private readonly ICallGateSubscriber<object>? _stop;
    private readonly ICallGateSubscriber<List<Vector3>>? _waypoints;
    private readonly ICallGateSubscriber<List<Vector3>, bool, object>? _moveTo;
    private readonly ICallGateSubscriber<Vector3, bool, float, Vector3?>? _pointOnFloor;

    private Vector3 _anchor;
    private long _anchorAt;
    private int _stage;          // 0 = 还没处理；1 = 跳过；2 = 绕开过
    private long _stageAt;
    private long _cooldownUntil;
    private long _detourUntil;
    private int _fails;          // 连续出不来的次数（成功走出去会清零）

    private string _action = "";
    private long _actionAt;
    // 只显示最近 20 秒的脱困动作，别一直挂在状态栏上
    public string LastAction => _action.Length > 0 && Environment.TickCount64 - _actionAt < 20_000 ? _action : "";
    private void Say(string text) { _action = text; _actionAt = Environment.TickCount64; }
    public int Rescues { get; private set; }

    private const float MoveEps = 1.5f;        // 小于这个距离算没动
    private const long StuckMs = 6_000;        // 走路中 6 秒没动 = 卡住
    private const long JumpWaitMs = 3_000;     // 跳完给 3 秒看看过没过去
    private const long DetourMs = 4_000;       // 绕开走 4 秒

    public Unstuck(IDalamudPluginInterface pi, IPluginLog log, ICondition cond) {
        _log = log; _cond = cond;
        try {
            _isRunning = pi.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
            _pathfinding = pi.GetIpcSubscriber<bool>("vnavmesh.Nav.PathfindInProgress");
            _stop = pi.GetIpcSubscriber<object>("vnavmesh.Path.Stop");
            _waypoints = pi.GetIpcSubscriber<List<Vector3>>("vnavmesh.Path.ListWaypoints");
            _moveTo = pi.GetIpcSubscriber<List<Vector3>, bool, object>("vnavmesh.Path.MoveTo");
            _pointOnFloor = pi.GetIpcSubscriber<Vector3, bool, float, Vector3?>("vnavmesh.Query.Mesh.PointOnFloor");
        } catch (Exception ex) { _log.Warning($"[Unstuck] vnavmesh IPC: {ex.Message}"); }
    }

    private bool PathRunning {
        get { try { return _isRunning?.HasFunction == true && _isRunning.InvokeFunc(); } catch { return false; } }
    }
    private bool Pathfinding {
        get { try { return _pathfinding?.HasFunction == true && _pathfinding.InvokeFunc(); } catch { return false; } }
    }

    public static Vector3 PlayerPos() {
        try {
            var ctrl = FFXIVClientStructs.FFXIV.Client.Game.Control.Control.Instance();
            if (ctrl == null || ctrl->LocalPlayer == null) return Vector3.Zero;
            return ctrl->LocalPlayer->Position;
        } catch { return Vector3.Zero; }
    }

    // 这些状态下站着不动是正常的、也走不了：采集中、对话、过图、读条、坐在坐骑上等起飞……
    // 修理、换站位之前也用它判断「角色现在能不能自己走」。
    public static bool BlocksMovement(ICondition c) =>
        c[ConditionFlag.Gathering] || c[ConditionFlag.ExecutingGatheringAction]
        || c[ConditionFlag.Crafting] || c[ConditionFlag.ExecutingCraftingAction]
        || c[ConditionFlag.Fishing] || c[ConditionFlag.OccupiedInEvent]
        || c[ConditionFlag.OccupiedInQuestEvent] || c[ConditionFlag.OccupiedInCutSceneEvent]
        || c[ConditionFlag.BetweenAreas] || c[ConditionFlag.BetweenAreas51]
        || c[ConditionFlag.Casting]
        || c[ConditionFlag.Occupied39] || c[ConditionFlag.Unconscious];

    private bool BusyStanding => BlocksMovement(_cond);

    // 给别的模块用：从当前位置往旁边让开一段，几秒后自动停下（走的是下面同一套绕开逻辑）。
    // 宇宙探索里「站在采集点前交互不上」时用它换个方向重新靠近。
    public bool StepAside(string why) {
        var pos = PlayerPos();
        if (pos == Vector3.Zero || _detourUntil > 0) return false;
        if (!Detour(pos)) return false;
        var now = Environment.TickCount64;
        _anchor = pos; _stage = 2; _stageAt = now;
        _detourUntil = now + DetourMs;
        Say(why);
        return true;
    }

    public void Reset() {
        _anchor = Vector3.Zero; _anchorAt = 0; _stage = 0; _stageAt = 0; _detourUntil = 0;
    }

    // 每帧调用都可以，内部自己节流
    public void Update() {
        var now = Environment.TickCount64;
        var pos = PlayerPos();
        if (pos == Vector3.Zero) { Reset(); return; }

        // 正在绕开：时间到了就停下，让 ICE/GBR 自己重新寻路
        if (_detourUntil > 0) {
            if (now < _detourUntil && Vector3.Distance(pos, _anchor) < 6f) return;
            try { _stop?.InvokeAction(); } catch { }
            var moved = Vector3.Distance(pos, _anchor);
            _detourUntil = 0;
            if (moved >= 3f) {
                _fails = 0;
                Say($"卡住了，已绕开（挪了 {moved:F0} 米）");
                _log.Info($"[Unstuck] detour ok, moved {moved:F1}");
            } else {
                _fails++;
                Say($"卡住了，绕不开（第 {_fails} 次）");
                _log.Warning($"[Unstuck] detour failed ({_fails})");
            }
            Reset();
            _cooldownUntil = now + 5_000;
            return;
        }

        // ICE 自己卡住时会「跳 → 停路径 → 重新寻路」，路径会断一下又续上；
        // 所以不能一看到路径停了就清零，3 秒内还在寻路/走路都算「在赶路」
        if (PathRunning || Pathfinding) _lastNavAt = now;
        if (now < _cooldownUntil || BusyStanding || now - _lastNavAt > 3_000) { Reset(); return; }
        if (_cond[ConditionFlag.Jumping61]) return;   // 跳的过程中不算，也不清零

        if (_anchorAt == 0 || Vector3.Distance(pos, _anchor) > MoveEps) {
            // 在动：重新记一个起点。之前跳过/绕过之后走出来了 → 算成功
            if (_stage > 0) { _fails = 0; Say("卡住了，跳一下过去了"); _log.Info("[Unstuck] jump ok"); }
            _anchor = pos; _anchorAt = now; _stage = 0;
            return;
        }

        var still = now - _anchorAt;
        if (_stage == 0 && still >= StuckMs) {
            if (_fails >= 4) {   // 这个位置连续几次都出不来：别再乱跳乱跑了
                Say("卡在原地出不来，需要手动挪一下");
                _cooldownUntil = now + 30_000;
                _fails = 0;
                _log.Warning("[Unstuck] giving up for 30s");
                return;
            }
            Jump();
            _stage = 1; _stageAt = now;
            Rescues++;
            Say("卡住了，跳一下");
            _log.Info($"[Unstuck] stuck {still / 1000}s at {pos}, jump");
            return;
        }
        if (_stage == 1 && now - _stageAt >= JumpWaitMs) {
            if (Detour(pos)) {
                _stage = 2; _stageAt = now;
                _detourUntil = now + DetourMs;
                _anchor = pos;
                Say("卡住了，往旁边绕一下");
            } else {
                _fails++;
                Reset();
                _cooldownUntil = now + 5_000;
            }
        }
    }

    internal static bool Jump() {
        try {
            var am = ActionManager.Instance();
            return am != null && am->GetActionStatus(ActionType.GeneralAction, 2) == 0 &&
                am->UseAction(ActionType.GeneralAction, 2);
        } catch { return false; }
    }

    // 停掉当前路径，在身边找一个网格上能站的点（尽量背离下一个路点方向的侧面），走过去
    private bool Detour(Vector3 pos) {
        if (_pointOnFloor?.HasFunction != true || _moveTo?.HasAction != true) return false;
        Vector3 next = Vector3.Zero;
        try {
            var wps = _waypoints?.HasFunction == true ? _waypoints.InvokeFunc() : null;
            if (wps is { Count: > 0 }) next = wps[0];
        } catch { }
        var fwd = next != Vector3.Zero ? Vector3.Normalize(new Vector3(next.X - pos.X, 0, next.Z - pos.Z)) : Vector3.UnitX;
        if (float.IsNaN(fwd.X)) fwd = Vector3.UnitX;
        var side = new Vector3(-fwd.Z, 0, fwd.X);
        var rng = new Random();
        // 先试左右侧，再试后退斜着走，再随便试几个方向
        var dirs = new List<Vector3> { side, -side, Vector3.Normalize(side - fwd), Vector3.Normalize(-side - fwd), -fwd };
        if (rng.Next(2) == 0) (dirs[0], dirs[1]) = (dirs[1], dirs[0]);
        for (var i = 0; i < 6; i++) {
            var a = rng.NextSingle() * MathF.PI * 2;
            dirs.Add(new Vector3(MathF.Cos(a), 0, MathF.Sin(a)));
        }
        foreach (var d in dirs) {
            foreach (var dist in new[] { 8f, 12f, 18f }) {
                var probe = pos + d * dist;
                Vector3? hit;
                try { hit = _pointOnFloor.InvokeFunc(probe, false, 5f); } catch { continue; }
                if (hit is not { } p || p == Vector3.Zero) continue;
                if (Vector3.Distance(p, pos) < 5f || MathF.Abs(p.Y - pos.Y) > 6f) continue;
                try {
                    _stop?.InvokeAction();
                    _moveTo.InvokeAction([p], false);
                    _log.Info($"[Unstuck] detour to {p} ({Vector3.Distance(p, pos):F0}m)");
                    return true;
                } catch (Exception ex) { _log.Warning($"[Unstuck] move: {ex.Message}"); return false; }
            }
        }
        _log.Warning("[Unstuck] no floor point nearby for detour");
        return false;
    }
}
