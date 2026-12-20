using System;
using System.Collections.Generic;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

internal sealed partial class LimitedSession {
    private ushort _fate;
    private bool _participated, _syncRequested;
    private long _fateAt, _syncAt, _settleAt, _withoutEnemy;
    private int _fateProgress, _regroupProgress;
    private long _regroupUntil;
    private bool _regroupPastBlocked;
    private int _noDamageTries;
    private readonly HashSet<ulong> _nudgedTargets = [];
    private readonly HashSet<ulong> _fateTargets = [];
    private BattleMode _mode;
    private bool InFateBattle => _mode is BattleMode.Fate or BattleMode.FateClose or BattleMode.BlueFate or BattleMode.BlueFateClose;
    private ulong _approachTarget;
    private Vector3 _approachAnchor;
    private long _approachSince, _approachSample;
    private bool _approachCombat, _closeFate;
    private (ulong Target, long Until)? _reposition;
    private IFieldAssist Assist => (IFieldAssist)_path;
    private bool Control(BattleMode mode) {
        if (mode == BattleMode.Idle) _defending = _blueClosing = _failedBlue = 0;
        if (mode == BattleMode.Idle && _mode == mode) return true;
        if (Assist.Control(mode) is { } error) { Stop(error); return false; }
        if (_mode != mode) {
            _approachTarget = 0;
            _blueTarget = 0;
        }
        _mode = mode;
        return true;
    }
    internal ushort CbtEvent => _mode == BattleMode.Fate && Assist.CbtActive ? _fate : (ushort)0;
    internal void LeaveCbtEvent() {
        if (CbtEvent != 0) Control(BattleMode.Idle);
    }
    private bool Engaged => _mode is BattleMode.BeastEngaged or BattleMode.BlueEngaged;

    // 结算和仇恨表更新并不同步。只在游戏确认仍处于战斗状态时临时接管。
    private void DelegateEngagement(FieldState f) {
        if (Defend(f, delegated: true)) return;
        _nav.Cancel();
        if (!Engaged) _game.Note("仍在战斗 · 委托 BossMod 处理已接敌目标");
        Status = "等待已接敌战斗结束";
        if (Control(Job == LimitedPlan.Bst ? BattleMode.BeastEngaged : BattleMode.BlueEngaged) && Job == LimitedPlan.Blu)
            CheckBlueCast(f);
    }

    private void ReleaseAssist() {
        Assist.EndControl();
        _mode = BattleMode.Idle;
    }
    private ulong _enemy;
    private long _enemyAt, _damageAt, _lastSeen, _markedAt, _noVictimSince;
    private int _marks;
    private long _captureDeadline;
    private bool _struck, _wanted, _confirmed, _collecting;
    private float _enemyHp;
    private int _bookBefore;
    private ProgressPoint _beforeEnemy;
    private uint _preferred;

    private EventSite? BestFate(FieldState f) {
        EventSite? best = null;
        var score = double.NegativeInfinity;
        foreach (var ev in f.Events) {
            if (_badFates.GetValueOrDefault(ev.Info.Id) > f.Now) continue;
            if (Job == LimitedPlan.Blu && (!BlueEvents || !ev.Info.ForBlue(f.Level, Cautious(f)) ||
                f.Zone == LimitedPlan.Tempest.Territory || AvoidBlueZone(f, f.Zone))) continue;
            var value = ev.Info.Score(f.Level);
            if (value > score) { best = ev; score = value; }
        }
        return best;
    }

    private bool StartFate(FieldState f) {
        if (BestFate(f) is { } match) {
            _nav.Cancel();
            // 等进入圈内再召唤可能落地即接敌。起飞前在安全地点完成，进圈后仍会复查。
            if (_options.Chocobo && !f.Combat && !f.Flying && f.InsideFate != match.Info.Id &&
                f.Zone != LimitedPlan.Tempest.Territory) {
                if (f.Mounted && _bird.Due(f) && Dismount(f)) return true;
                if (PrepareCompanion(f, beforeTrip:true)) return true;
            }
            _nextFateNote = _emptySince = 0;
            _fate = match.Info.Id;
            _tripTried = false;
            _fateAt = f.Now;
            _participated = _syncRequested = _closeFate = false;
            _reposition = null;
            _fateTargets.Clear();
            _nudgedTargets.Clear();
            _regroupUntil = 0;
            _fateProgress = _regroupProgress = -1;
            _settleAt = _withoutEnemy = 0;
            _preferred = 0;
            _game.Note($"前往临危受命 {_fate} · {match.Name}");
            ContinueFate(f);
            return true;
        }
        return false;
    }

    private void RunBeast(FieldState f) {
        if (StartFate(f)) return;
        var camp = BeastDestination(f);
        if (ScoutForFate(f, camp)) return;

        if (_options.Boards && !_nav.Owned && f.Level >= 30) {
            bool Eligible(Board b, bool unlocked) => b.Missing(f.Level, f.ItemLevel, f.Pets, unlocked) == null;
            var candidate = _rates.Choose(Eligible(Board.First, f.CanFirst), Eligible(Board.Second, f.CanSecond));
            if (candidate is { } board && (f.Zone == 148 || TravelAvailable && !TravelCooling(f.Now) && _game.Unlocked(3))) {
                // 先检查 AD 路径，再由本次练级负责跨图和传送计数。只在中央林区交给 AD。
                if (f.Zone != 148) {
                    if (_board.CanPrepare(board))
                        InCampZone(f, LimitedPlan.CentralShroud);
                    else {
                        _rates.Exclude(board.Territory);
                        Detail = "AD 单盘接口或路径不可用，继续野外";
                    }
                    return;
                }
                if (Dismount(f)) return;
                if (!_board.Start(board, f.Now)) {
                    _rates.Exclude(board.Territory);
                    Detail = "AD 单盘接口或路径不可用，继续野外";
                } else {
                    Status = $"等待进入斗兽奇弈 · {board.Name}";
                    _game.Note(Status);
                }
                return;
            }
        }

        camp = NearbyHunt(f, camp) ?? camp;
        if (WaitForFates(f)) {
            WaitForEvent(f, camp);
            return;
        }
        if (_options.ScoutFates && f.Zone == camp.Territory && f.Now >= _nextFateNote) {
            _nextFateNote = f.Now + 120000;
            _game.Note($"{camp.Name}无适级 FATE · 空档打怪 · Lv{f.Level} · 背包余 {f.FreeBagSlots} 格");
        }
        // 同图有可捕获的新种类就先拿下，异图不专程去抓一只已经收录的怪。
        if (_options.Capture && f.Pets >= 0 && f.Pets < 20 && VisitSpecies(f)) return;
        if (!InCampZone(f, camp)) return;
        if (!Fight(f, 0)) Patrol(f, camp);
    }

    private void EndFate(FieldState f, bool settled) {
        _nav.Cancel();
        _game.Note($"临危受命 {_fate} · 最后采样 {_fateProgress}% · 观察到选中 {_fateTargets.Count} 个不同目标");
        _badFates[_fate] = f.Now + (settled ? 30000 : 120000);
        _fate = 0;
        _settleAt = _withoutEnemy = 0;
        ClearTarget();
        if (settled) Finish(f);
    }

    private void ContinueFate(FieldState f) {
        EventSite? found = null;
        foreach (var ev in f.Events) if (ev.Info.Id == _fate) { found = ev; break; }
        if (found is not { } site || site.Info.Seconds <= 0) {
            if (f.Combat) { DelegateEngagement(f); return; }
            _nav.Cancel();
            if (!Control(BattleMode.Idle)) return;
            if (!_participated) { EndFate(f, false); return; }
            if (_settleAt == 0) _settleAt = f.Now;
            Status = "等待临危受命结算";
            if (f.Now - _settleAt >= 5500) EndFate(f, true);
            return;
        }
        _settleAt = 0;
        Status = $"{site.Name} · {site.Info.Progress}%";
        if (f.Now - _fateAt > 1200000) { EndFate(f, false); return; }
        if (f.InsideFate != _fate) {
            if (_reposition != null || _regroupUntil != 0) {
                _nav.Cancel();
                _reposition = null;
                _regroupUntil = 0;
            }
            if (InFateBattle && !Control(BattleMode.Idle)) return;
            if (f.Combat) {
                if (!Fight(f, 0)) {
                    // 战斗中不拦着：交给 Fight / BossMod 处理，脱战后重新判断。
                    if (!f.Busy) DelegateEngagement(f);
                }
                return;
            }
            if (site.Info.Seconds < 20 + site.Info.Distance / 7 ||
                Approach(f, site.Center, Math.Clamp(site.Radius * .25f, 3, 15)) == MoveResult.Failed) {
                EndFate(f, false);
                return;
            }
            if (site.Info.Distance < Math.Clamp(site.Radius * .25f, 3, 15) && f.Now - _fateAt > 120000)
                EndFate(f, false);
            return;
        }
        if (Dismount(f)) return;
        if (f.Effective > site.Info.MaxLevel) {
            if (!Control(BattleMode.Idle)) return;
            _nav.Cancel();
            if (!_syncRequested) {
                _syncRequested = true;
                _syncAt = f.Now;
                _game.Sync(_fate);
            }
            Status = $"等级同步 · {site.Name}";
            if (f.Now - _syncAt > 5000) EndFate(f, false);
            return;
        }
        if (_enemy != 0) ClearTarget();
        if (_reposition != null && Reposition(f, site)) return;
        if (!f.Combat && PrepareCompanion(f)) return;
        if (_fateProgress != site.Info.Progress) {
            _fateProgress = site.Info.Progress;
            _withoutEnemy = f.Now;
        }
        if (Job == LimitedPlan.Blu && !f.Combat && f.Hp < .72f) {
            _nav.Cancel();
            if (Control(BattleMode.Idle)) Status = "青魔 · 等待恢复体力";
            return;
        }
        if (Regroup(f, site)) return;
        // 踏入圈边但未看到本场目标时，只走向会场。入场后的选怪、换怪、追击、
        // 输出和避险均由 BossMod 处理，不能与 vnavmesh 同时发移动指令。
        if (!InFateBattle && !_closeFate && !f.Combat && site.Info.Distance > 12 &&
            !HasFateTarget(f, Job == LimitedPlan.Blu ? 21 : 30)) {
            if (Approach(f, site.Center, 10, false) == MoveResult.Failed) EndFate(f, false);
            return;
        }
        _nav.Cancel();
        bool start = !InFateBattle;
        // CBT 的单场预设绑定驯兽师。青魔重用 BossMod 的场内选敌和走位，输出由原青魔循环处理。
        if (!Control(Job == LimitedPlan.Blu ? BlueMode(f, f.Get(f.Selected), true) :
            _closeFate ? BattleMode.FateClose : BattleMode.Fate)) return;
        if (start) _game.Note(Assist.CbtActive
            ? $"临危受命 {_fate} · 已交给 CBT 自动打本场，结算或停止时关闭"
            : Job == LimitedPlan.Blu ? $"临危受命 {_fate} · 青魔循环，BossMod 选敌和移动"
            : $"临危受命 {_fate} · 已交给 BossMod 选敌、循环和移动");
        if (Job == LimitedPlan.Blu) CheckBlueCast(f);
        if (Assist.CbtActive) Status = $"CBT · {site.Name} · {site.Info.Progress}%";
        if (f.Combat || f.Progress.AdvancedFrom(_roundBase)) _participated = true;
        if (f.Combat) _withoutEnemy = f.Now;
        if (f.Get(f.Selected) is { } mob && mob.Fate == _fate) {
            if (_fateTargets.Add(mob.Id)) {
                _withoutEnemy = f.Now;
                _game.Note($"临危受命 {_fate} · BossMod 目标 {_fateTargets.Count} · 名称编号 {mob.Name} · 距离 {mob.Range(f.Position):F1}m · 进度 {_fateProgress}%");
            }
            // 只在第一次停滞时从 CBT 交给 BossMod。此后换了怪仍允许脱战补位，每个目标限一次。
            if ((_mode == BattleMode.Fate || (_mode == BattleMode.FateClose && !f.Combat &&
                mob.Range(f.Position) is > 1.5f and <= 30 && !_nudgedTargets.Contains(mob.Id))) && PursuitStalled(f, mob)) {
                _closeFate = true;
                if (!f.Combat && mob.Range(f.Position) > 1.5f && mob.Range(f.Position) <= 30) {
                    if (!Control(BattleMode.Idle)) return;
                    _nudgedTargets.Add(mob.Id);
                    _reposition = (mob.Id, f.Now + 4500);
                    _game.Note($"临危受命 {_fate} · 静止未接敌，委托 vnavmesh 补位 · 距离 {mob.Range(f.Position):F1}m");
                    if (Reposition(f, site)) return;
                }
                if (!Control(BattleMode.FateClose)) return;
                _game.Note($"临危受命 {_fate} · BossMod 接手贴近 · 距离 {mob.Range(f.Position):F1}m");
            }
        } else _approachTarget = 0;
        if (!f.Combat && f.Now - _withoutEnemy > 35000) {
            _game.Note($"临危受命 {_fate} · 持续未接敌，暂时跳过");
            EndFate(f, false);
        }
    }

    // 追到圈边并清完一波后，下一波可能已在 BossMod 的选敌范围外。
    // 只在脱战时回场内。相同进度只试一次，不自行选怪，不重开 CBT 单场任务。
    private bool Regroup(FieldState f, EventSite site) {
        if (_regroupUntil == 0) {
            if (!InFateBattle || f.Combat || f.Jumping || site.Info.Distance <= 12 ||
                _regroupProgress == _fateProgress || f.Now - _withoutEnemy < 6000 ||
                (HasFateTarget(f) && f.Now - _withoutEnemy < 11000)) return false;
            if (!Control(BattleMode.Idle)) return true;
            _closeFate = true;
            _regroupProgress = _fateProgress;
            // 近处仍有怪但 11 秒未接敌时，可能隔着台阶，不能被同一批近处目标立即打断。
            _regroupPastBlocked = HasFateTarget(f, 12);
            _regroupUntil = f.Now + 15000;
            _game.Note($"临危受命 {_fate} · 脱战后回到场内 · 距中心 {site.Info.Distance:F1}m · 进度 {_fateProgress}%");
        }
        if (!f.Combat && !f.Jumping && f.Now < _regroupUntil && site.Info.Distance > 10 &&
            (_regroupPastBlocked || !HasFateTarget(f, 12))) {
            Status = "回到临危受命场内";
            var move = _nav.Move(f.Position, site.Center, 9, f.Now,
                allowed: (from, to) => Vector3.Distance(to, site.Center) <= site.Radius &&
                    (f.Zone != 154 || FieldFlight.Clear(from, to)));
            if (move == MoveResult.Waiting) return true;
            if (move == MoveResult.TakenOver) { YieldRoute(f); return true; }
        }
        _nav.Cancel();
        _regroupUntil = 0;
        _withoutEnemy = f.Now;
        return false;
    }

    // 远程怪会停在射程内持续施法。宠物即使还在造成伤害也不能证明角色追上了。
    private bool PursuitStalled(FieldState f, Target mob) {
        if (f.Mounted || f.Flying || f.Casting || f.Jumping) {
            _approachTarget = 0;
            return false;
        }
        if (_approachTarget != mob.Id || _approachCombat != f.Combat || f.Now - _approachSample > 1000 ||
            Vector3.DistanceSquared(f.Position, _approachAnchor) > .75f * .75f) {
            _approachTarget = mob.Id;
            _approachCombat = f.Combat;
            _approachAnchor = f.Position;
            _approachSince = f.Now;
        }
        _approachSample = f.Now;
        // 大碰撞圈与斜坡会让地面投影看似已到。脱战后长时间未开战也要恢复接敌。
        if (!f.Combat) return f.Now - _approachSince >= 6000;
        if (f.Now - _approachSince < 3000) return false;
        if (!_game.InActionRange(44879, mob.Id)) return true;
        _approachSince = f.Now;
        return false;
    }

    private bool Reposition(FieldState f, EventSite site) {
        if (_reposition is not { } retry) return false;
        // 只跟随 BossMod 刚才选定的同一只怪。脱战、在圈内、限定时间，不能与战斗走位并行。
        if (!f.Combat && !f.Mounted && !f.Flying && !f.Jumping && f.Now < retry.Until &&
            f.Selected == retry.Target && f.Get(retry.Target) is { } mob && mob.Fate == _fate &&
            mob.Range(f.Position) <= 30 && Vector3.Distance(mob.Position, site.Center) < site.Radius) {
            Status = "重新靠近临危受命目标";
            var move = _nav.Move(f.Position, mob.Position, mob.Radius + 1.5f, f.Now, chase: true,
                allowed: (from, to) => Vector3.Distance(to, site.Center) <= site.Radius &&
                    (f.Zone != 154 || FieldFlight.Clear(from, to)));
            if (move == MoveResult.Waiting) return true;
            if (move == MoveResult.TakenOver) { YieldRoute(f); return true; }
        }
        _nav.Cancel();
        _reposition = null;
        return false;
    }

    private static bool HasFateTarget(FieldState f, float range = 30) {
        foreach (var mob in f.Targets)
            if (mob.Fate == f.InsideFate && mob.Range(f.Position) <= range) return true;
        return false;
    }

    private void ClearTarget() {
        Control(BattleMode.Idle);
        _enemy = 0;
        _confirmed = false;
        _collecting = _wanted = _struck = false;
        _marks = 0;
        _markedAt = _captureDeadline = 0;
    }

    private bool Fight(FieldState f, ushort fate) {
        bool bst = Job == LimitedPlan.Bst;
        if (fate == 0 && WaitForFates(f)) {
            if (_enemy != 0) { _nav.Cancel(); ClearTarget(); }
            if (Running && f.Combat) DelegateEngagement(f);
            return true;
        }
        if (_enemy == 0 && PrepareCompanion(f)) return true;
        if (_enemy != 0) {
            var prev = f.Get(_enemy);
            if (prev == null || prev.Value.Fate != fate) {
                _nav.Cancel();
                if (!Control(BattleMode.Idle)) return true;
                if (_struck && fate == 0) {
                    // 敌人消失、战斗旗标解除、角色经验和图鉴分帧到达。不要在这几帧里误停或引下一只。
                    bool threatened = false;
                    if (f.Combat) {
                        foreach (var t in f.Targets)
                            if (t.Fate == 0 && t.Threat) { threatened = true; break; }
                    }
                    bool gain = f.Progress.AdvancedFrom(_beforeEnemy);
                    bool captured = _collecting && f.Pets > _bookBefore;
                    long delay = f.Combat ? 6000 : gain && (!_collecting || captured) ? 650 : 3500;
                    if (!threatened && f.Now - _lastSeen < delay) {
                        Status = "核对角色经验和图鉴";
                        return true;
                    }
                    if (captured) {
                        Detail = $"已确认收录，图鉴 {f.Pets}/50";
                        _game.Note(Detail);
                    }
                    else if (_collecting) {
                        Detail = "图鉴尚未新增，继续练级";
                        _game.Note($"捕获请求 {_marks} 次 · 待捕获状态 {_confirmed} · {Detail}");
                    }
                    // 标记失败或已恢复输出，仍属于本轮图鉴目标。等级差大时可能无经验。
                    if (_options.Trial || !_collecting || gain) Finish(f);
                }
                ClearTarget();
                return true;
            }
        }

        var candidate = f.SelectTarget(fate, _preferred, f.Combat && !_struck ? 0 : _enemy, id => _ignore.GetValueOrDefault(id) > f.Now,
            bst && _options.Capture, _strain.PreferEasy || !bst && Cautious(f));
        if (candidate is not { } mob) {
            if (_enemy != 0) { _nav.Cancel(); ClearTarget(); }
            if (f.Combat && fate == 0) {
                _nav.Cancel();
                _noVictimSince = _noVictimSince == 0 ? f.Now : _noVictimSince;
                Status = "等待脱战或确认攻击者";
                if (f.Now - _noVictimSince >= 900) {
                    if (Job != LimitedPlan.Blu || f.Zone != LimitedPlan.Tempest.Territory)
                        DelegateEngagement(f);
                    else Status = "黑风海等待脱战";
                }
                return true;
            }
            return false;
        }
        _noVictimSince = 0;
        if (_enemy != mob.Id) {
            _nav.Cancel();
            ClearTarget();
            _enemy = mob.Id;
            _enemyAt = _damageAt = f.Now;
            _enemyHp = mob.Hp;
            _bookBefore = f.Pets;
            _beforeEnemy = f.Progress;
            _collecting = _wanted = bst && _options.Capture && f.Pets >= 0 &&
                LimitedPlan.CanMark(LimitedPlan.Species(f.Zone, mob.Name), f.Known, f.Effective, mob.Level, fate != 0, mob.Marked);
        }
        _lastSeen = f.Now;
        if (mob.Hp < _enemyHp) { _enemyHp = mob.Hp; _damageAt = f.Now; }
        if (f.Now - _enemyAt > 115000 || f.Now - _damageAt > 22000) {
            _ignore[mob.Id] = f.Now + 60000;
            _nav.Cancel();
            if (f.Combat && (bst || f.Zone != LimitedPlan.Tempest.Territory)) {
                // 目标超时不等于脱战。交还现有战斗插件，只处理已接敌目标，保留倒地返回。
                ClearTarget();
                if (Running) DelegateEngagement(f);
                return true;
            }
            if (!bst && !_struck) {
                // 尚未进入射程不能断定技能没设置。正式练级换点，不重复追同一只怪。
                if (_options.Trial) Stop("未能接近目标，请检查路线");
                else if (++_noDamageTries >= 3) {
                    _noDamageTries = 0;
                    if (AutoReturn) BeginEscape(f, "多次未能接近青魔目标");
                    else _game.Note("多次未能接近青魔目标，改找其他目标");
                }
            } else {
                _noDamageTries = 0;
                _game.Note("目标长时间没有进展，已忽略，改为寻找其他目标");
            }
            ClearTarget();
            return true;
        }
        if (mob.Marked) _confirmed = true;
        if (_wanted && (f.Pets < 0 || f.Pets > _bookBefore)) _wanted = false;
        // 已掌握的攻击由 BossMod/RSR 决定。仅在需要补图鉴时暂时让出一个收录动作。
        bool collect = _wanted && !_confirmed && (_marks > 0 || mob.Hp < .95f || f.Effective - mob.Level >= 4);
        if (!_struck && !f.Combat) {
            float range = bst ? collect ? 8 : 2.5f : Math.Clamp(BlueActions.Ranged(f).Range - 2, 2, 21);
            var move = Approach(f, mob.Position, range + mob.Radius, false, chase: true);
            if (move != MoveResult.Arrived) {
                if (move == MoveResult.Failed) { _ignore[mob.Id] = f.Now + 20000; ClearTarget(); }
                return true;
            }
        }
        _nav.Cancel();
        if (Dismount(f) || PrepareCompanion(f)) return true;
        if (!_game.Select(mob.Id)) { ClearTarget(); return true; }
        // 捕获与斧技共用 2.5 秒冷却。只让出一轮冷却和少量网络余量，
        // 整个目标共用一个期限，宠物伤害、自动攻击和暂时失去视线都不延长它。
        if (collect && _captureDeadline != 0 && f.Now >= _captureDeadline) {
            collect = _wanted = false;
            Detail = _marks == 0 ? "暂时无法捕获，恢复战斗" : "未确认捕获标记，恢复战斗";
            _game.Note(Detail);
        }
        if (collect && _game.InActionRange(44880, mob.Id)) {
            if (_captureDeadline == 0) _captureDeadline = f.Now + 3200;
            Status = "等待收录魔兽";
            if (!Control(BattleMode.Capture)) return true;
            if (_marks < 2 && (_marks == 0 || f.Now - _markedAt >= 2000) && _game.Cast(44880, mob.Id)) {
                _marks++;
                _markedAt = f.Now;
                _struck = true;
                _game.Note($"捕获 · 名称编号 {mob.Name} · 剩余体力 {mob.Hp:P0} · 第 {_marks} 次");
                _nextAction = Math.Min(_captureDeadline, f.Now + 650);
            }
            return true;
        }
        var mode = bst ? BattleMode.Beast : BlueMode(f, mob);
        Status = _wanted ? "图鉴收录 · BossMod 战斗" : $"野外练级 · Lv{mob.Level} · 自动战斗";
        if (_mode != mode) _game.Note($"委托战斗 {mode} · 名称编号 {mob.Name} · 已标记 {_confirmed}");
        if (Control(mode)) {
            _struck = true;
            if (!bst) CheckBlueCast(f);
        }
        return true;
    }
}
