using System;
using System.Collections.Generic;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

internal sealed partial class LimitedSession {
    private enum SeaStep { Approach, Sleep, Lure, Retreat, Settle }
    private SeaStep _sea;
    private Pair? _pair;
    private long _stepAt, _searchAt, _settledAt;
    private readonly Dictionary<ulong, int> _fed = [];
    private int _blueFailures;
    private ProgressPoint _seaStart;

    private long _withdrawWait, _seaInterrupted;
    internal bool SeaDisabled { get; private set; }
    private uint _lastDangerZone;
    private long _cautiousUntil;
    internal bool WaitingForBag { get; private set; }

    private bool BlueEvents => Job == LimitedPlan.Blu && (_options.BlueFates || SeaDisabled);
    internal bool DeepRoute(FieldState f) => !SeaDisabled && LimitedPlan.DeepSea(f.Level, _options.DeepSea,
        f.Zone == LimitedPlan.Tempest.Territory || _options.Travel && _game.Unlocked(LimitedPlan.Tempest.Aetheryte));

    private bool Cautious(FieldState f) => f.Now < _cautiousUntil;
    private bool AvoidBlueZone(FieldState f, uint zone) => Cautious(f) && zone == _lastDangerZone;

    // 旧版即使途中倒地也会传回同一处。一次失败就退出高危路线，余下流程沿用普通练级和补给。
    private void RetireSea(string cause) {
        if (SeaDisabled || !_options.DeepSea) return;
        SeaDisabled = true;
        _pair = null;
        _searchAt = _settledAt = _withdrawWait = 0;
        _nav.Cancel();
        _game.Note($"黑风海 · {cause}，已改为适级 FATE 和普通怪");
    }

    private void SaferBlueRoute(FieldState f) {
        _lastDangerZone = f.Zone;
        _cautiousUntil = f.Now + 600000;
        _huntZone = 0;
        _nearby = null;
        if (f.Zone == LimitedPlan.Tempest.Territory) {
            _seaInterrupted = 0;
            RetireSea("途中或引怪时倒地");
        }
    }

    internal Camp BlueDestination(FieldState f) {
        if (!BlueEvents) return LimitedPlan.BlueCamp(f.Level);
        var main = LimitedPlan.BlueFateCamp(f.Level);
        var other = LimitedPlan.BlueOtherCamp(f.Level);
        if (f.Zone == main.Territory && !AvoidBlueZone(f, f.Zone)) return main;
        if (f.Zone == other.Territory && !AvoidBlueZone(f, f.Zone)) return other;
        if (TravelAvailable && _game.Unlocked(other.Aetheryte) && !AvoidBlueZone(f, other.Territory) &&
            (AvoidBlueZone(f, main.Territory) || _huntZone == other.Territory || !_game.Unlocked(main.Aetheryte) ||
             Cautious(f) && _huntZone == 0 && f.Level >= 52))
            return other;
        if (f.Zone == other.Territory && (!TravelAvailable || !_game.Unlocked(main.Aetheryte))) return other;
        if (TravelAvailable && !_game.Unlocked(main.Aetheryte) && !_game.Unlocked(other.Aetheryte)) {
            var wild = LimitedPlan.BlueCamp(f.Level);
            if (_game.Unlocked(wild.Aetheryte)) return wild;
        }
        return main;
    }

    private long _waterAfter;
    private ulong _waterTarget;
    // 本机 xan.BLU 的常用远程技能是音爆和搭档在场时的陆行鸟陨石，没有初始水炮。
    // 只给战斗插件已选好的合法目标补这个基础动作，换目标或已有动作时先让出队列。
    private void CheckBlueStarter(FieldState f) {
        if (Job != LimitedPlan.Blu || !f.Water || f.SonicBoom || f.ChocoMeteor && f.Companion ||
            f.Dead || f.Hp <= 0 || f.Busy || f.Casting || f.Mounted || f.Flying || f.Jumping ||
            f.Zone == LimitedPlan.Tempest.Territory || f.Get(f.Selected) is not { } mob ||
            mob.Hp <= 0 || mob.Range(f.Position) > 25 || !Assist.BlueQueueIdle) return;
        bool allowed = _mode switch {
            BattleMode.Blue => _enemy == mob.Id && mob.Fate == 0 && (mob.Free || mob.Mine || mob.AttackingMe),
            BattleMode.BlueFate => _fate != 0 && f.InsideFate == _fate && mob.Fate == _fate,
            BattleMode.BlueEngaged => f.Combat && (mob.Mine || mob.AttackingMe),
            _ => false
        };
        if (!allowed) return;
        if (_waterTarget != mob.Id) {
            _waterTarget = mob.Id;
            _waterAfter = f.Now + 1400;
        } else if (f.Now >= _waterAfter) {
            _waterAfter = f.Now + (_game.Cast(11385, mob.Id) ? 2500 : 450);
        }
    }

    private void RunBlueField(FieldState f) {
        if (!f.Water && !f.SonicBoom) { Stop("请在青魔法书中设置水炮或音爆"); return; }
        if (BlueEvents && StartFate(f)) return;
        var camp = BlueDestination(f);
        if (BlueEvents && ScoutForFate(f, camp)) return;
        camp = NearbyHunt(f, camp) ?? camp;
        if (WaitForFates(f)) { WaitForEvent(f, camp); return; }
        if (!InCampZone(f, camp)) return;
        if (BlueEvents && f.Now >= _nextFateNote) {
            _nextFateNote = f.Now + 120000;
            _game.Note($"青魔 · {camp.Name}无适级 FATE，空档打怪 · Lv{f.Level} · 背包余 {f.FreeBagSlots} 格");
        }
        if (!Fight(f, 0)) Patrol(f, camp);
    }

    // 只拦截新一轮。已经催眠或引到的目标先完成撤离、结算，不能在怪群中途停手。
    private bool WaitForBag(FieldState f) {
        if (BlueEvents || !LowBag(f) || f.Combat || _pair != null && _sea != SeaStep.Approach ||
            _enemy != 0 && _struck && f.Get(_enemy) == null) return false;
        _nav.Cancel();
        if (_enemy != 0) ClearTarget();
        if (!Running) return true;
        _pair = null;
        _searchAt = 0;
        WaitingForBag = true;
        _lastGain = f.Now;
        Status = $"背包仅余 {f.FreeBagSlots} 格 · 腾出至 {ReserveSlots + 1} 格后自动继续";
        return true;
    }

    // 仍有仇恨时提前 Stop 会一并撤掉倒地返回。停止引怪、释放移动，等脱战或复活。
    private void InterruptSea(FieldState f, string reason) {
        if (!Running) return;
        if (!f.Combat || !_options.ReturnHome || f.Zone != LimitedPlan.Tempest.Territory) {
            RecoverRoute(f,reason);
            return;
        }
        _nav.Cancel();
        if (_pair is { } pair) {
            _ignore[pair.Leech] = f.Now + 30000;
            _ignore[pair.Angel] = f.Now + 30000;
        }
        _pair = null;
        _searchAt = 0;
        _seaInterrupted = f.Now;
        _game.Note($"黑风海 · {reason}，等待脱战或返回点");
        Status = "暂停引怪，等待脱战或返回点";
    }

    // 传送、靠近水蛭和催眠之前共用一个门槛。没有确认离开时绝不引怪。
    private bool PrepareTempest(FieldState f) {
        if (SeaDisabled || !LimitedPlan.DeepSea(f.Level, _options.DeepSea, true)) return false;
        // 刚升到 10 级时让上一只野怪先结算，避免脱战前占用技能。
        if (f.Zone != LimitedPlan.Tempest.Territory && (_enemy != 0 || f.Combat)) return false;
        if (!DeepRoute(f)) {
            RetireSea("鳍人潮池未解锁或未开启传送");
            return false;
        }
        if (!f.Companion && !_bird.Recalling) { _withdrawWait = 0; return false; }
        if (f.Combat) {
            InterruptSea(f, "黑风海引怪时出现战斗搭档");
            return true;
        }
        _nav.Cancel();
        _pair = null;
        _searchAt = 0;
        if (!_options.Chocobo) { Stop("请先收回战斗陆行鸟，避免打醒水蛭"); return true; }
        if (_withdrawWait != 0) {
            // 保留延迟回读的时间，不能在搭档无法离开时一直原地等待。
            if (f.Now - _withdrawWait >= 45000) {
                RetireSea("收回搭档未确认");
                return false;
            }
            _lastGain = f.Now;
            Status = "等待陆行鸟离开后继续黑风海";
            return true;
        }
        var result = _bird.Withdraw(f, _game);
        if (result == Recall.Clear) return false;
        if (result == Recall.Failed) {
            if (f.Mounted) { RecoverRoute(f,"无法下坐骑，未前往黑风海"); return true; }
            _withdrawWait = f.Now;
            Status = "等待陆行鸟离开后继续黑风海";
            _game.Note(Status);
            return true;
        }
        Status = "去黑风海前收回陆行鸟";
        return true;
    }

    private void RunBlue(FieldState f) {
        if (!DeepRoute(f)) {
            RunBlueField(f);
            return;
        }
        if (!f.Water && !f.Sardine) { Stop("请先设置水炮或投掷沙丁鱼"); return; }
        if (f.Companion) { Stop("请先收回战斗陆行鸟，避免打醒水蛭"); return; }
        var sea = LimitedPlan.Tempest;
        if (!InCampZone(f, sea)) return;
        if (LimitedPlan.FindPair(f, id => _fed.GetValueOrDefault(id), id => _ignore.GetValueOrDefault(id) > f.Now)
            is not { } found) {
            if (!Ground(sea, out var spot)) { RetireSea("鳍人潮池以北不可达"); return; }
            if (Vector3.Distance(spot, f.Position) > 45) {
                Status = "前往黑风海 · 鳍人潮池以北";
                if (Approach(f, spot, 40) == MoveResult.Failed && Running) RetireSea("无法到达搜索点");
                return;
            }
            _nav.Cancel();
            if (_searchAt == 0) _searchAt = f.Now;
            Status = "等待安全的冰海天使与水蛭";
            if (f.Now - _searchAt > 120000) RetireSea("附近没有安全目标");
            return;
        }
        _nav.Cancel();
        var start = _path.NearestGround(found.Start);
        var end = _path.NearestGround(found.Retreat, 4, 5);
        if (start == null || end == null || Vector3.Distance(start.Value, found.Start) > 4 ||
            Vector3.Distance(end.Value, found.Retreat) > 6) {
            _ignore[found.Leech] = f.Now + 30000;
            return;
        }
        _pair = found with { Start=start.Value, Retreat=end.Value };
        _sea = SeaStep.Approach;
        _stepAt = f.Now;
        _searchAt = 0;
        _settledAt = 0;
        _seaStart = f.Progress;
        Status = "准备催眠深海水蛭";
    }

    private bool HandleBlueAttempt(FieldState f) {
        if (_pair is not { } p) {
            if (f.Combat && f.Zone == LimitedPlan.Tempest.Territory && _enemy == 0) {
                InterruptSea(f, "黑风海途中遇敌");
                return true;
            }
            return false;
        }
        if (f.Zone != LimitedPlan.Tempest.Territory || f.Companion) { InterruptSea(f, "黑风海练级条件已改变"); return true; }
        var leech = f.Get(p.Leech);
        var angel = f.Get(p.Angel);
        var elapsed = f.Now - _stepAt;
        int fed = _fed.GetValueOrDefault(p.Angel);
        bool valid = leech is { } l && angel is { } a &&
            LimitedPlan.SafePair(f.Targets, l, a, fed);
        if (_sea == SeaStep.Approach) {
            if (f.Combat) { InterruptSea(f, "抵达前遇敌"); return true; }
            if (!valid || leech is not { Free:true } || elapsed > 30000) {
                _nav.Cancel();
                _ignore[p.Leech] = f.Now + 20000;
                _pair = null;
                return true;
            }
            var moved = Approach(f, p.Start, 1.7f, false);
            if (moved == MoveResult.Failed) { _ignore[p.Leech] = f.Now + 30000; _pair = null; }
            if (moved != MoveResult.Arrived || Dismount(f)) return true;
            if (angel!.Value.Range(f.Position) > 24 || leech.Value.Range(f.Position) > 28) {
                _pair = null;
                _ignore[p.Leech] = f.Now + 20000;
            } else if (_game.Cast(25880, p.Leech)) {
                _stepAt = f.Now;
                _sea = SeaStep.Sleep;
                _nextAction = f.Now + 2300;
            }
            return true;
        }
        var gained = f.Progress.AdvancedFrom(_seaStart);
        if (_sea is SeaStep.Sleep or SeaStep.Lure) {
            if (gained && leech == null) { _sea = SeaStep.Settle; _settledAt = f.Now; }
            else if (leech is not { Sleeping:true, Mine:true }) {
                Status = "等待确认水蛭的睡眠与归属";
                if (elapsed > 6500 || _sea == SeaStep.Lure) InterruptSea(f, "未确认自己的催眠和归属，已取消引怪");
                return true;
            } else if (!valid || angel is not { Free:true } predator || predator.Range(f.Position) > 24.5f) {
                InterruptSea(f, "冰海天使状态或周边目标已变化，未继续引怪");
                return true;
            } else {
                _sea = SeaStep.Lure;
                Status = "引导冰海天使";
                if (_game.Cast(f.Sardine ? 11423u : 11385u, p.Angel)) {
                    // 先预留一次，即使状态更新延迟也不会对同一实体发起第三次。
                    _fed[p.Angel] = Math.Max(predator.Growth, fed) + 1;
                    _sea = SeaStep.Retreat;
                    _stepAt = f.Now;
                    _nextAction = f.Now + (f.Sardine ? 350 : 1950);
                } else if (elapsed > 9000) InterruptSea(f, "引怪技能不可用");
                return true;
            }
        }
        if (_sea == SeaStep.Retreat) {
            Status = "退到水蛭后方，等待吞食";
            if (leech == null || elapsed > 12500) {
                _sea = SeaStep.Settle;
                _settledAt = f.Now;
            } else if (leech is not { Sleeping:true }) {
                InterruptSea(f, "水蛭已醒");
                return true;
            } else if (Approach(f, p.Retreat, 2.5f, false) == MoveResult.Failed) {
                InterruptSea(f, "退路不可达");
                return true;
            }
        }
        if (_sea == SeaStep.Settle) {
            Status = "核对本轮角色经验";
            if (f.Combat) {
                if (f.Now - _settledAt > 15000) InterruptSea(f, "未能及时脱战");
                else if (Approach(f, p.Retreat, 2.5f, false) == MoveResult.Failed) InterruptSea(f, "退路不可达");
                return true;
            }
            _nav.Cancel();
            if (f.Now - _settledAt < (gained && leech == null ? 1800 : 5500)) return true;
            if (leech != null && gained) { RecoverRoute(f,"水蛭仍在，无法确认经验来源"); return true; }
            _ignore[p.Leech] = f.Now + 30000;
            _ignore[p.Angel] = f.Now + 10000;
            _pair = null;
            _blueFailures = gained ? 0 : _blueFailures + 1;
            Finish(f);
            if (_blueFailures == 2) RetireSea("连续两轮吞食未获得角色经验");
            else if (Running) Detail = gained ? "已确认角色获得经验" : "本轮无经验，换一组目标";
        }
        return true;
    }
}
