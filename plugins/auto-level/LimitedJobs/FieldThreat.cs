using System;

namespace AutoLevel.LimitedJobs;

// 游戏仇恨表记录的是敌人实体，不是怪物名称。同名的另一只怪不继承仇恨。
internal readonly record struct FieldThreat(bool Mine, bool Player, bool Companion, bool Listed) {
    public bool Threat => Player || Companion || Listed;
    public static int ValidCount(int count, int capacity) => count > 0 && count <= capacity ? count : 0;
    private static bool Valid(ulong id) => id is not (0 or 0xE0000000);

    public static FieldThreat Read(uint enemy, uint player, uint companion, ulong target, uint claim,
        ReadOnlySpan<uint> haters, bool combat, bool fighting) {
        if (!Valid(enemy) || !Valid(player)) return default;
        bool buddy = Valid(companion) && companion != player;
        bool mine = claim == player || buddy && claim == companion;
        if (!mine && Valid(claim)) return default;
        bool active = combat || fighting;
        return new(mine, active && target == player, active && buddy && target == companion,
            combat && haters.Contains(enemy) && (mine || !Valid(target) || target == player || buddy && target == companion));
    }

    // 只处理实际接敌的普通怪。优先能打到的目标，同一档位保持当前目标，避免来回切换打断读条。
    public static Target? Choose(FieldState f, ulong previous) {
        if (!f.Combat) return null;
        Target? best = null;
        float bestScore = float.MinValue;
        int range = f.Job == LimitedPlan.Blu ? BlueActions.Ranged(f).Range : 3;
        foreach (var mob in f.Targets) {
            if (mob.Fate != 0 || !mob.Ours || mob.Hp <= 0 || mob.Sleeping || !Valid(mob.Id)) continue;
            float distance = mob.Range(f.Position);
            if (!(distance <= 45)) continue;
            float score = (distance <= range ? 1000 : 0) + (mob.Id == previous ? 400 : 0)
                + (mob.AttackingMe ? 200 : mob.AttackingCompanion ? 150 : mob.Listed ? 100 : 0)
                + (mob.Id == f.Selected ? 50 : 0) - distance;
            if (score > bestScore) { best = mob; bestScore = score; }
        }
        return best;
    }
}

internal sealed partial class LimitedSession {
    private ulong _defending;

    private bool EndDefense() {
        if (!Control(BattleMode.Idle)) return false;
        _game.Note("野外自卫结束，重新核对原任务");
        return true;
    }

    // 借用已有的单目标预设。绝不把路过的野怪写成练级、捕获或 FATE 目标。
    // 常规野外战斗已有 Fight 负责，保留其捕获、战果和经验结算。
    private bool Defend(FieldState f, bool delegated = false) {
        if (!f.Combat || f.Flying || f.Diving || f.Bound || f.WaitingDuty || f.Busy || f.Dead ||
            f.Hp <= 0 || f.Zone == LimitedPlan.Tempest.Territory && Job == LimitedPlan.Blu) return false;
        if (FieldThreat.Choose(f, _defending) is not { } mob) {
            if (_defending != 0 && !EndDefense()) return true;
            return false;
        }

        bool blue = Job == LimitedPlan.Blu;
        if (_defending == 0 && _fate == 0 && _path.Ready) {
            if (!delegated && _struck && _enemy == mob.Id) return false;
            // 普通驯兽师战斗仍交给原来的图鉴或 BossMod 仇恨预设。
            if (!blue && !mob.AttackingCompanion) return false;
        }
        _nav.Cancel();
        if (f.Mounted) {
            if (!f.Casting && f.Now >= _nextAction) Dismount(f);
            return true;
        }
        if (f.Casting || f.Jumping) return true;
        if (_defending != mob.Id) {
            if (!Control(BattleMode.Idle)) return true;
            _defending = mob.Id;
            string source = mob.AttackingMe ? "攻击角色" : mob.AttackingCompanion ? "攻击搭档" :
                mob.Listed ? "仇恨列表" : "已接敌";
            _game.Note($"野外自卫 · {source} · 名称编号 {mob.Name} · 距离 {mob.Range(f.Position):F1}m");
        }
        Status = $"野外自卫 · Lv{mob.Level} · 结束后继续";
        if (f.Selected != mob.Id && !_game.Select(mob.Id)) return true;
        if (!blue) { Control(BattleMode.Beast); return true; }
        if (Control(BlueMode(f, mob))) CheckBlueCast(f);
        return true;
    }
}
