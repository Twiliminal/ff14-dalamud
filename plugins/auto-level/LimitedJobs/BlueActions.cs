using System;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

// 仅补已装备、可重复的普通魔法。能力技和走位仍交给战斗插件。
// 这里不遍历施放任意法术，避免自爆、终极针、位移、强制控制和地面选点。
internal readonly record struct BlueSpell(uint Id, string Name, int Range, int Radius = 0, int Width = 0) {
    public bool Area => Radius > 0 || Width > 0;
    public bool Self => Range == 0;
    public bool Hits(FieldState f, Target primary, Vector3 position, float radius) {
        if (Width == 0) return Vector3.Distance(Self ? f.Position : primary.Position, position) <= Radius + radius;
        var direction = primary.Position - f.Position;
        if (direction.LengthSquared() < .01f) return true;
        direction = Vector3.Normalize(direction);
        var rel = position - f.Position;
        var along = Vector3.Dot(rel, direction);
        return along >= -radius && along <= Range + radius &&
            (rel - along * direction).Length() <= Width * .5f + radius;
    }
}

internal static class BlueActions {
    public static readonly BlueSpell Heal = new(11406, "白风", 0);
    public static readonly BlueSpell Drain = new(11395, "吸血", 25);
    public static readonly BlueSpell Sardine = new(11423, "投掷沙丁鱼", 25);
    // 名称、目标类型、射程、范围和公共冷却组由国服客户端表核对。
    public static readonly BlueSpell[] Attacks = [
        new(23284, "陆行鸟陨石", 25, 8),
        new(11394, "精神冲击", 0, 6),
        new(11419, "寒冰咆哮", 0, 6),
        new(11404, "怒视", 15, Width:3),
        new(11398, "钻头炮", 20, Width:3),
        new(18295, "高山气流", 20, Width:4),
        new(23266, "掀地板之术", 20, Width:5),
        new(23286, "生成外设", 20, Width:4),
        new(18298, "生物电", 25, 6),
        new(23278, "冰焰", 25, 6),
        new(11425, "火投枪", 25, 4),
        new(18308, "音爆", 25),
        new(18300, "深渊贯穿", 25),
        new(18319, "逆流", 25),
        new(11385, "水炮", 25),
        new(18314, "永恒射线", 25),
        Drain
    ];

    // 选怪时一定使用法书里实际存在的对敌技能。黑风海另用投掷沙丁鱼。
    public static BlueSpell Ranged(FieldState f) {
        BlueSpell best = default;
        foreach (var spell in Attacks)
            if (spell.Range > best.Range && f.HasBlue(spell.Id)) best = spell;
        return best;
    }

    // 只允许已接敌的普通怪和当前场次混合。任何未接敌、睡眠或其他场次的单位都会阻止范围攻击。
    public static bool SafeArea(FieldState f, Target mob, BlueSpell spell, out bool multiple) {
        multiple = false;
        if (f.Bystanders != null)
            foreach (var other in f.Bystanders)
                if (spell.Hits(f, mob, other.Position, other.Radius)) return false;
        foreach (var other in f.Targets) {
            if (other.Id == mob.Id || other.Hp <= 0 || !spell.Hits(f, mob, other.Position, other.Radius)) continue;
            if (!other.Ours || other.Sleeping) return false;
            if (other.Fate != mob.Fate && (!f.Combat || !mob.Ours || f.InsideFate == 0 ||
                other.Fate != 0 && other.Fate != f.InsideFate || mob.Fate != 0 && mob.Fate != f.InsideFate)) return false;
            multiple = true;
        }
        return true;
    }
}

internal sealed partial class LimitedSession {
    private ulong _blueTarget;
    private long _blueReadyAt, _blueRetryAt, _healAt, _blueLogAt;
    private BlueSpell _pendingBlue;
    private long _pendingSince;
    private uint _loggedBlue;
    private long _healStarted;
    private long _blueTurnLogAt, _blueErrorLogAt;
    private Vector3 _bluePosition;
    private long _bluePositionAt, _movingSince, _lastBlueMove;

    private void ObserveBlueMovement(FieldState f) {
        if (!f.Combat || f.Dead || f.Zone != _zone || f.Mounted || f.Flying || f.Diving ||
            _bluePositionAt == 0 || f.Now - _bluePositionAt > 900) {
            _movingSince = _lastBlueMove = 0;
        } else if (Vector3.DistanceSquared(f.Position, _bluePosition) > .12f * .12f) {
            if (_movingSince == 0) _movingSince = _bluePositionAt;
            _lastBlueMove = f.Now;
        } else if (f.Now - _lastBlueMove > 300) {
            _movingSince = _lastBlueMove = 0;
        }
        _bluePosition = f.Position;
        _bluePositionAt = f.Now;
    }

    // 判定游戏真实读条和公共冷却。BossMod 的候选队列里可能一直有冷却中的飞翎雨。
    private void ObserveBlueCast(FieldState f) {
        // 白风开读就登记节流，但读条和公共冷却一起提早消失时，允许停稳后再补一次。
        if (_healStarted != 0 && (!f.Casting || f.CastId != BlueActions.Heal.Id)) {
            if (f.Combat && !f.Dead && f.Zone == _zone && !f.BlueGcd && f.Now - _healStarted < 1250)
                _healAt = Math.Min(_healAt, _healStarted + 2000);
            _healStarted = 0;
        }
        if (_pendingBlue.Id == 0) return;
        if (f.Dead || f.Zone != _zone || f.Hp <= 0 || f.Bound || f.WaitingDuty) {
            _pendingBlue = default;
            return;
        }
        if (f.Casting && f.CastId == _pendingBlue.Id) {
            if (_loggedBlue != _pendingBlue.Id || f.Now >= _blueLogAt) {
                _game.Note($"青魔 · 已确认读条 {_pendingBlue.Name}");
                _loggedBlue = _pendingBlue.Id;
                _blueLogAt = f.Now + 30000;
            }
            if (_pendingBlue.Id == BlueActions.Heal.Id) {
                _healStarted = _pendingSince;
                _healAt = f.Now + 7500;
            }
            _pendingBlue = default;
        } else if ((f.BlueGcd && f.Now - _pendingSince >= 700) || f.Now - _pendingSince >= 2000) {
            // 瞬发或被其他技能占用只能证明公共冷却，不能算作指定技能命中。
            if (f.BlueGcd && _pendingBlue.Id == BlueActions.Heal.Id) _healAt = f.Now + 7500;
            if (!f.BlueGcd && f.Now >= _blueLogAt) {
                _game.Note($"青魔 · 未确认{_pendingBlue.Name}读条或冷却，重新核对可用技能");
                _blueLogAt = f.Now + 15000;
            }
            _pendingBlue = default;
        }
    }

    private ulong _blueClosing, _failedBlue;
    private long _failedBlueAt;

    // 搭档仍在输出不能证明角色能打到。只对当前已接敌的同一目标要求 BossMod 靠近。
    private BattleMode BlueMode(FieldState f, Target? selected, bool fate = false) {
        var normal = fate ? BattleMode.BlueFate : BattleMode.Blue;
        if (!f.Combat || selected is not { Ours: true, Sleeping: false, Hp: > 0 } mob ||
            mob.Fate != (fate ? _fate : 0) || mob.Range(f.Position) > 45) {
            _blueClosing = _failedBlue = 0;
            return normal;
        }
        if (mob.Id != _failedBlue) _failedBlue = 0;
        if (mob.Id != _blueClosing) {
            _blueClosing = 0;
            var spell = BlueActions.Ranged(f);
            if (spell.Id == 0) return normal;
            bool stalled = _failedBlue != 0 && f.Now - _failedBlueAt >= 3000 && mob.Range(f.Position) > 12;
            if (!stalled && mob.Range(f.Position) <= spell.Range &&
                (BlueAim.NeedsTurn(f, mob) || BlueAim.CanRequest(_game.BlueReach(spell.Id, mob.Id)))) return normal;
            _blueClosing = mob.Id;
            _game.Note($"青魔 · {(stalled ? "持续施法失败" : "射程或视线受阻")} · BossMod 靠近名称编号 {mob.Name}");
        }
        return fate ? BattleMode.BlueFateClose : BattleMode.BlueApproach;
    }

    private void CheckBlueCast(FieldState f) {
        if (Job != LimitedPlan.Blu || !Assist.BlueControlled || f.Dead || f.Hp <= 0 || f.Busy || f.Casting ||
            f.Bound || f.WaitingDuty || f.Mounted || f.Flying || f.Jumping || f.Diving || f.ActionBusy ||
            f.Zone == LimitedPlan.Tempest.Territory || f.Get(f.Selected) is not { } mob ||
            mob.Hp <= 0 || mob.Sleeping || mob.Range(f.Position) > 25) return;
        bool allowed = _mode switch {
            BattleMode.Blue or BattleMode.BlueApproach when _defending != 0 => f.Combat && _defending == mob.Id && mob.Fate == 0 && mob.Ours,
            BattleMode.Blue or BattleMode.BlueApproach => _enemy == mob.Id && mob.Fate == 0 && (mob.Ours || mob.Free),
            BattleMode.BlueFate or BattleMode.BlueFateClose => _fate != 0 && f.InsideFate == _fate && mob.Fate == _fate,
            BattleMode.BlueEngaged => f.Combat && mob.Ours,
            _ => false
        };
        if (!allowed) return;
        if (_blueTarget != mob.Id) {
            _blueTarget = mob.Id;
            _blueReadyAt = f.Now + 800;
        }
        if (f.BlueGcd || _pendingBlue.Id != 0 || f.Now < _blueReadyAt || f.Now < _blueRetryAt) return;
        // 战斗插件已经有正常读条、排队动作或 GCD 时始终让出。每次最多发出一个有效请求。
        _blueRetryAt = f.Now + 400;
        bool triedAttack = false, aimed = false;
        BlueRequest rejection = default;
        BlueSpell failed = default;
        bool Use(BlueSpell spell) {
            if (!f.HasBlue(spell.Id) || !spell.Self && mob.Range(f.Position) > spell.Range) return false;
            if (!spell.Self) {
                triedAttack = true;
                if (!aimed && BlueAim.NeedsTurn(f, mob)) {
                    aimed = true;
                    if (_game.FaceBlue(mob.Id) && f.Now >= _blueTurnLogAt) {
                        _game.Note($"青魔 · 施法前请求转向 · 名称编号 {mob.Name} · 距离 {mob.Range(f.Position):F1}m");
                        _blueTurnLogAt = f.Now + 15000;
                    }
                }
            }
            var result = _game.CastBlue(spell.Id, spell.Self ? 0 : mob.Id);
            if (!result.Sent) {
                if (failed.Id == 0 || failed.Self && !spell.Self) { failed = spell; rejection = result; }
                return false;
            }
            if (spell.Id != BlueActions.Heal.Id) _failedBlue = 0;
            _pendingBlue = spell;
            _pendingSince = f.Now;
            _blueRetryAt = f.Now + 1450;
            return true;
        }
        // 躲避中不反复开始两秒读条。持续移动时只在已接敌、已装备且留够治疗魔力时用瞬发。
        if (_movingSince != 0) {
            if (f.Now - _movingSince >= 900 && mob.Ours && f.Hp > .55f && f.Mp >= 2400 && f.Sardine)
                Use(BlueActions.Sardine);
            else _blueRetryAt = f.Now;
            return;
        }
        if (f.Combat && f.Hp <= .55f && f.Mp >= 1800 && f.Now >= _healAt && Use(BlueActions.Heal)) return;
        bool drain = f.Mp < 2400 && f.HasBlue(BlueActions.Drain.Id);
        if (drain && Use(BlueActions.Drain)) return;
        foreach (var spell in BlueActions.Attacks) {
            if (!f.HasBlue(spell.Id) || drain && spell.Id == BlueActions.Drain.Id) continue;
            if (spell.Area) {
                if (mob.Range(f.Position) > (spell.Self ? spell.Radius : spell.Range) ||
                    !BlueActions.SafeArea(f, mob, spell, out var multiple)) continue;
                if (spell.Self && (!multiple || !f.Combat)) continue;
                if (!multiple && !(spell.Id == 23284 && f.Companion) && f.HasSingleBlue) continue;
            }
            if (Use(spell)) return;
        }
        if (triedAttack && _failedBlue != mob.Id) {
            _failedBlue = mob.Id;
            _failedBlueAt = f.Now;
        }
        if (f.Now >= _blueErrorLogAt) {
            string why = failed.Id == 0 ? "无可安全施放的法术" : rejection.Busy ? "技能忙碌" :
                $"{failed.Name} · 范围检查 {rejection.Reach} · 技能状态 {rejection.Status} · 请求转向 {aimed}";
            _game.Note($"青魔 · 未能施法 · {why} · 名称编号 {mob.Name} · 距离 {mob.Range(f.Position):F1}m · 魔力 {f.Mp}");
            _blueErrorLogAt = f.Now + 5000;
        }
    }
}
