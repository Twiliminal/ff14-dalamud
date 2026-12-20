using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

// 单次运行，只有按下开始才创建。注销、切职、用户停止和插件卸载共用同一套收尾。
internal sealed partial class LimitedSession {
    private readonly IFieldGame _game;
    private readonly IFieldPath _path;
    private readonly FieldNavigation _nav;
    private readonly BoardRun _board;
    private readonly Options _options;
    private readonly ulong _character;
    private readonly RunRates _rates = new();
    private readonly BirdCare _bird = new();
    private ProgressPoint _last, _roundBase;
    private long _lastGain, _roundAt, _nextAction, _nextMount, _blockedSince, _started;
    private uint _zone;
    private uint _travelZone;
    private long _travelAt;
    private bool _travelWait;
    // 传送中遇到战斗标记：先挂起观察，可能已经传走（标记抖动）；稳定脱战后仍在原地才作废重试。
    private bool _travelPaused;
    private const int MaxTeleports = 24;
    private uint _waitingCamp;
    private int _gearLevel, _teleports;
    private bool TravelAvailable => _options.Travel && _teleports < MaxTeleports;
    private bool TravelCooling(long now) => _travelAt != 0 && now - _travelAt < 45000;
    private int _badPaths;
    private Vector3? _landing, _transit;
    private long _flightInterrupted, _mountReadyAt, _lastJump;
    private long _retryFlightAt;
    private Vector3 _failedFlight, _flightFrom;
    internal bool WaitingForLanding { get; private set; }
    private int _dismountAttempts;
    private bool _waitingForDismount;
    internal bool MountWarning => WaitingForLanding || _waitingForDismount;
    internal bool NeedsAttention => MountWarning || WaitingForBag;
    private const int ReserveSlots = 5;
    private static bool LowBag(FieldState f) => f.FreeBagSlots is >= 0 and <= ReserveSlots;
    private long _landingSince;
    // 未能落地时继续确认真实骑乘状态。
    private long _waitRetryAt;
    private int _waitRetries;
    private const int SlowRetryAfter = 3;
    private const long WaitRetryMs = 6000;
    private bool _retriedLanding, _changedLanding;
    private readonly Dictionary<ulong, long> _ignore = [];
    private readonly Dictionary<ushort, long> _badFates = [];
    private readonly Dictionary<Camp, Vector3> _floors = [];
    private Camp? _currentCamp;
    private Vector3 _campPosition;
    private long _atCamp;
    private int _patrol;
    public ulong Character => _character;
    public uint Job { get; }
    public bool Capped { get; private set; }
    public bool Completed { get; private set; }
    public bool Trial => _options.Trial;
    public int Cap => LimitedPlan.Cap(Job);
    public bool Running { get; private set; } = true;
    public bool OnBoard => _board.Active;
    public string Status { get; private set; } = "正在检查";
    public string Detail { get; private set; } = "";
    public long TotalXp { get; private set; }
    public ProgressPoint Last => _last;
    public int Rounds { get; private set; }
    public double XpPerMinute(long now) => TotalXp * 60000d / Math.Max(1000, now - _started);

    public LimitedSession(IFieldGame game, IFieldPath path, IBoardService boards, FieldState start, Options options, PurchaseBudget? budget = null) {
        _game = game;
        _path = path;
        _nav = new(path);
        _board = new(boards);
        _character = start.Character;
        _zone = start.Zone;
        Job = start.Job;
        _options = options;
        _budget = budget ?? new(options.Budget);
        _last = _roundBase = start.Progress;
        _lastGain = _roundAt = _started = start.Now;
        if (StartIssue(start, options, game, path) is { } reason) Stop(reason, start.Level >= Cap);
        else {
            _game.Note($"开始职业 {Job}，Lv{start.Level} → {Cap}");
            if (start.Flying && !start.Dead) BeginEscape(start,"启动时仍在空中");
        }
    }

    internal static string? StartIssue(FieldState start, Options options, IFieldGame game, IFieldPath path) {
        if (!LimitedPlan.Supports(start.Job) || start.Level < 1 || start.Character == 0) return "尚未取得角色信息";
        if (start.Level >= LimitedPlan.Cap(start.Job)) return "已达等级上限";
        bool returnOnly = start.Dead && start.Hp == 0 && options.ReturnHome && !options.Trial;
        if (start.Bound || start.WaitingDuty || start.Flying && (!options.ReturnHome || options.Trial) || start.Diving || start.Casting ||
            !returnOnly && (start.Combat || start.Busy || start.Dead)) return "请在副本外、脱战并落地后开始";
        if (start.Job == LimitedPlan.Blu && start.Companion && !options.Chocobo &&
            LimitedPlan.DeepSea(start.Level, options.DeepSea,
                start.Zone == LimitedPlan.Tempest.Territory || game.Unlocked(LimitedPlan.Tempest.Aetheryte)))
            return "请先收回战斗陆行鸟，避免打醒目标";
        return path.Walking || path.Busy ? "其他脚本正在寻路" : null;
    }

    public void Stop(string reason, bool completed = false) {
        if (!Running) return;
        Completed = completed;
        Running = false;
        Status = reason;
        try { ReleaseTrip(); }
        catch (Exception ex) { _game.Note($"取消本次 CBT 移动失败。{ex.Message}"); }
        try { ReleaseAssist(); }
        catch (Exception ex) { _game.Note($"解除战斗托管失败。{ex.Message}"); }
        try { _nav.Cancel(); }
        catch (Exception ex) { _game.Note($"停止寻路时接口不可用。{ex.Message}"); }
        try { if (Servicing || ServicePaused) _supply?.Cancel(); }
        catch (Exception ex) { _game.Note($"补给收尾失败。{ex.Message}"); }
        Servicing = false;
        _serviceWait = _serviceResume = _buyWait = _buyRetry = false;
        try { _board.Cancel(); }
        catch (Exception ex) { _game.Note($"AD 收尾失败。{ex.Message}"); }
        _game.Note($"{reason}，角色 Lv{Last.Level}，本次 +{TotalXp} 经验");
    }

    public void Loading(long now) {
        if (!Running) return;
        if (_escape is { Stage: not EscapeStage.Ready } e) e.Loading = true;
        _motionSince = 0;
        LeaveCbtEvent();
        if (_defending != 0 && !EndDefense()) return;
        ReleaseTrip();
        if (_nav.Owned) _nav.Cancel();
        Hold(now, "正在切换地图", 90000, notify: false);
    }

    private void Hold(long now, string reason, long timeout = 30000, bool notify = true) {
        if (_blockedSince == 0) _blockedSince = now;
        if (now - _blockedSince >= timeout) {
            // 等待类中断（角色忙、寻路地图未就绪、切图读条）超时只重新计时并提示，不结束练级。
            _blockedSince = now;
            if (notify) _game.Note($"{reason}（继续等待）");
        }
        Status = reason;
    }

    public void Tick(FieldState f) {
        if (!Running) return;
        if (f.Combat) _calmSince = 0;
        else if (_calmSince == 0) _calmSince = f.Now;
        if (f.Character != _character || f.Job != Job) { Stop("已切换角色或职业"); return; }
        if (CbtEvent != 0 && (f.Dead || f.Hp <= 0 || !f.Busy && (f.InsideFate != _fate ||
            !f.Events.Any(e => e.Info.Id == _fate && e.Info.Progress < 100 && e.Info.Seconds > 0)))) {
            LeaveCbtEvent();
            if (!Running) return;
        }
        WaitingForBag = false;
        if (Job == LimitedPlan.Blu) {
            ObserveBlueMovement(f);
            ObserveBlueCast(f);
        }
        if (Recover(f)) return;
        if (_defending != 0 && (!f.Combat || f.Zone != _zone || f.Bound || f.WaitingDuty) && !EndDefense()) return;
        if (!f.Mounted && !f.Flying) { _dismountAttempts = 0; _waitingForDismount = false; }
        if (f.Level < 1 || f.Level < _last.Level || f.Progress.Xp < 0) { Stop("角色经验数据异常"); return; }
        if (f.Progress.AdvancedFrom(_last)) {
            TotalXp += f.Progress.GainedFrom(_last, _game.XpToNext);
            if (f.Level > _last.Level) _game.Note($"角色已升至 Lv{f.Level}");
            _lastGain = f.Now;
            _last = f.Progress;
        }

        if (_board.Current is { } board) {
            Status = $"斗兽奇弈 · {board.Name}，等待 AD 结算";
            var outcome = _board.Poll(f.Zone, f.Bound, f.Now);
            if (outcome == BoardResult.Waiting) return;
            if (outcome is BoardResult.Interrupted or BoardResult.ForeignDuty) { Stop("奇盘中断，请检查 AutoDuty"); return; }
            if (outcome == BoardResult.Failed) {
                _rates.Exclude(board.Territory);
                Detail = $"{board.Name} 未进入，本次改走野外";
                _game.Note(Detail);
            } else {
                Finish(f, board.Territory);
            }
            _zone = f.Zone;
            _blockedSince = 0;
            return;
        }
        if (_escape != null && !f.Bound && !f.WaitingDuty && f.Level < Cap) {
            ContinueEscape(f, _escape);
            return;
        }
        if (Engaged) {
            if (f.Combat) {
                if (f.Bound || f.WaitingDuty) { Stop("正在排本或已进入其他副本"); return; }
                if (!AutoReturn && f.Now - _lastGain > 900000) { Stop("持续战斗且未获得经验，已停止"); return; }
                if (!f.Busy) DelegateEngagement(f);
                return;
            }
            if (!Control(BattleMode.Idle)) return;
            _game.Note("已脱战 · 释放临时战斗控制");
        }
        if (!f.Combat) _noVictimSince = 0;
        if (_seaInterrupted != 0) {
            if (f.Bound || f.WaitingDuty || _nav.External && !AutoReturn) { Stop("黑风海已交还控制"); return; }
            if (_nav.External) { Status = "等待其他导航释放后继续"; return; }
            if (f.Combat) {
                if (f.Now - _seaInterrupted > 90000) {
                    if (AutoReturn) Status = "等待脱战或倒地返回";
                    else Stop("黑风海未能脱战，已停止引怪");
                }
                return;
            }
            _seaInterrupted = 0;
            _nextAction = f.Now + 1800;
            Status = "已脱战，重新寻找安全目标";
        }
        if (f.Level >= Cap && f.Combat && !f.Bound && !f.WaitingDuty) {
            if (!f.Busy) DelegateEngagement(f);
            return;
        }
        if (f.Level >= Cap) { Complete(); return; }
        if (f.Bound || f.WaitingDuty) { Stop("正在排本或已进入其他副本"); return; }
        if (Servicing) { PollService(f); return; }
        if (f.Diving && ServicePaused) {
            // 补给在水下被打断：先交给 BossMod 处理接敌，等上岸后再恢复补给。
            if (f.Combat && !f.Busy) DelegateEngagement(f);
            Hold(f.Now, "补给暂停中，等待上岸", DiveLimitMs);
            return;
        }
        if (f.Diving) {
            if (_nav.Owned) _nav.Cancel();
            Hold(f.Now, "角色在水下，等待上岸后继续", DiveLimitMs, notify: false);
            return;
        }
        if (f.Flying && _landing == null) {
            // 角色处于飞行状态但本插件没有进行中的降落（例如 CBT 交还控制、飞行状态晚到或残留）：
            // 不再停止练级，直接原地发起降落，之后交给 ContinueFlight / CheckLanding 确认与备用落点。
            _nav.Cancel();
            WaitingForLanding = false;
            _landing = f.Position;
            _flightFrom = f.Position;
            _transit = null;
            _flightInterrupted = 0;
            _changedLanding = _retriedLanding = _waitingForDismount = false;
            _landingSince = f.Now;
            if (!f.Busy && !f.Casting) _game.Land();
            Status = "确认飞行状态，正在请求降落";
            return;
        }
        if (_departure != null && !_departure.Nearby(f)) {
            _departure = null;
            _nav.Cancel();
        }
        if (f.Zone != _zone) {
            if (_travelZone != f.Zone && _waitingCamp != f.Zone) {
                // 补给挂起时，GBR 已发出的传送可能在挂起后才落地：接受新地图，稍后返回练级营地。
                if (!ServicePaused) { Stop("已手动切换地图"); return; }
                LeaveServiceZone(f);
            }
            _zone = f.Zone;
            _waitingCamp = _travelZone = 0;
            _travelPaused = false;
            _travelWait = false;
            if (_scoutPending) _huntZone = f.Zone;
            _scoutPending = false;
            _nextMount = _retryFlightAt = 0;
            _mountReadyAt = f.Now + 1600;
            _blockedSince = 0;
            _currentCamp = null;
            _floors.Clear();
            _ignore.Clear();
            _badPaths = 0;
        }
        if (_travelZone != 0) {
            if (_travelPaused) {
                // 传送被战斗标记打断后继续等待：真的传走会在上面的换图分支被接受；
                // 还在原地且稳定脱战，才作废本次并交给 InCampZone 重试。战斗中不拦着，让 Fight 处理已接敌目标。
                Status = _scoutPending ? "查找 FATE 的传送被打断，脱战后回本图练级" : "传送被战斗打断，脱战后重新传送";
                if (!f.Combat && Calm(f)) {
                    _travelZone = 0;
                    _travelPaused = false;
                    if (_scoutPending) {
                        _scoutPending = false;
                        _game.Note("查找 FATE 的传送被中断，继续本图练级");
                    } else if (_teleports > 0) _teleports--;
                }
                if (!f.Combat) return;
            } else if (f.Combat) {
                _travelPaused = true;
                _travelAt = 0;
                _travelWait = true;
                Status = _scoutPending ? "查找 FATE 的传送被打断，脱战后回本图练级" : "传送被战斗打断，脱战后重新传送";
                _game.Note(Status);
                return;
            } else {
                Status = "等待传送完成";
                if (f.Now - _travelAt > 30000) {
                    bool scout = _scoutPending;
                    _travelZone = 0;
                    _scoutPending = false;
                    if (!scout && _teleports > 0) _teleports--;
                    _travelAt = 0;
                    _travelWait = true;
                    _game.Note(scout ? "查找 FATE 的传送被中断，继续本图练级" : "传送未完成，放弃本次后继续练级");
                    return;
                }
                return;
            }
        }
        if (ObserveTrip(f)) return;
        if (_nav.External) {
            if (_defending != 0 && !EndDefense()) return;
            YieldRoute(f);
            return;
        }
        if (AutoReturn && !f.Combat && !f.Busy && !f.Casting && _nav.PendingRetry is { } retry) {
            BeginEscape(f,"寻路受阻并反复重算");
            if (_escape != null) _escape.PendingEnd = retry;
            return;
        }
        if (WatchMovement(f)) return;
        if (_waitingForDismount) {
            if (f.Combat && AutoReturn && !f.Busy && !f.Casting && f.Now >= _nextAction) {
                _game.Ride(false);
                _nextAction = f.Now + 3000;
            }
            return;
        }
        if (_landing != null && (WaitingForLanding || _path.Ready)) { ContinueFlight(f); return; }
        if (_lastJump != 0 && f.Now - _lastJump < 1400 && f.Jumping && _nav.Owned && _path.Ready && !f.Combat)
            return;
        // 地面遇敌先自卫，不等新地图的导航网格、换装或上一段移动的冷却。
        if (!f.Busy && f.Combat && Defend(f)) return;
        if (f.Busy || !_path.Ready) {
            if (_nav.Owned) _nav.Cancel();
            Hold(f.Now, f.Busy ? "等待角色空闲" : "等待 vnavmesh 地图就绪", f.Busy ? 60000 : 180000);
            return;
        }
        if (!f.Combat && Job == LimitedPlan.Blu && !float.IsFinite(f.CompanionSeconds) && DeepRoute(f)) {
            _nav.Cancel();
            Hold(f.Now, "等待陆行鸟状态更新");
            return;
        }
        _blockedSince = 0;
        if (f.Now - _lastGain > 900000) {
            if (!AutoReturn) { Stop("15 分钟没有角色经验，已停止"); return; }
            if (f.Combat) DelegateEngagement(f);
            else BeginEscape(f,"长时间没有获得经验");
            return;
        }
        _strain.Observe(f, _wanted || (Job == LimitedPlan.Blu && DeepRoute(f)),
            _struck && _enemy != 0 ? f.Get(_enemy) : null);
        if (f.Casting || f.Now < _nextAction) return;
        if ((f.Combat || _dismountAttempts > 0) && Dismount(f)) return;
        if (Job == LimitedPlan.Blu) {
            if (WaitForBag(f)) return;
            if (PrepareTempest(f)) return;
            if (HandleBlueAttempt(f)) return;
        }
        if (!f.Combat && Job == LimitedPlan.Blu && (DeepRoute(f) ? !f.Water && !f.Sardine : BlueActions.Ranged(f).Id == 0)) {
            Stop(DeepRoute(f) ? "请先在青魔法书设置水炮或投掷沙丁鱼" : "请装备一种可持续攻击的青魔法，例如水炮");
            return;
        }
        // 开始时或恰好有库存解锁时，先换现成装备，避免为马上换下的装备支付修理费。
        if (!f.Combat && ResumePurchase(f)) return;
        if (!f.Combat && _enemy == 0 && _fate == 0 && _options.Gear && _options.Repair && !Trial &&
            f.Wear.Raw >= 0 && f.Wear.Low(_options.Threshold) && OwnedDue(f) && PrepareEquipment(f, true)) return;
        if (!f.Combat && CheckWear(f)) return;
        if (_fate != 0) { ContinueFate(f); return; }
        if ((Job == LimitedPlan.Bst || BlueEvents) && _enemy != 0 && !_struck && !f.Combat && BestFate(f) != null) {
            // 尚未开战时可以直接改道；已经开战则等脱战和经验结算。
            _nav.Cancel();
            ClearTarget();
            if (!Running) return;
        }
        if (_enemy != 0 || f.Combat) { Fight(f, 0); return; }
        if (f.Hp < 0.72f) { _nav.Cancel(); Status = "脱战恢复体力"; return; }

        if (PrepareEquipment(f)) return;

        if (Job == LimitedPlan.Bst) RunBeast(f);
        else RunBlue(f);
    }

    private bool PrepareCompanion(FieldState f, bool beforeTrip = false) {
        if (!_options.Chocobo || _struck || f.Combat || f.Mounted || f.Zone == LimitedPlan.Tempest.Territory ||
            Job == LimitedPlan.Blu && DeepRoute(f)) return false;
        var previous = _bird.Notice;
        bool wait = _bird.Assist(f, _game, beforeTrip || Job == LimitedPlan.Blu);
        if (wait) { _nav.Cancel(); Status = _bird.Notice; }
        else if (_bird.Notice != previous && (_bird.Notice.Length > 0 || Detail == previous)) Detail = _bird.Notice;
        return wait;
    }

    private void Complete() {
        Capped = true;
        Stop($"已练到 {Cap} 级", completed: true);
    }

    private void Finish(FieldState f, uint route = 0) {
        var amount = f.Progress.GainedFrom(_roundBase, _game.XpToNext);
        var elapsed = f.Now - _roundAt;
        _rates.Record(route, amount, elapsed);
        _game.Note($"{(route == 0 ? "野外" : $"奇盘 {route}")} 用时 {elapsed / 1000}s，角色 +{amount} 经验");
        _roundBase = f.Progress;
        _roundAt = f.Now;
        Rounds++;
        if (_rates.DryRounds >= 2) {
            if (AutoReturn) BeginEscape(f,"连续两轮未获得经验");
            else Stop("连续两轮未获得角色经验，已停止");
        }
        else if (f.Level >= Cap) Complete();
        else if (_options.Trial) Stop($"试跑结束，角色获得 {amount:N0} 经验", completed: true);
    }

    private bool InCampZone(FieldState f, Camp camp) {
        if (f.Zone == camp.Territory) return true;
        _nav.Cancel();
        if (!_options.Travel || !_game.Unlocked(camp.Aetheryte)) {
            var reason = $"请前往{camp.Label}，或开启已解锁地点的传送";
            if (AutoReturn) { _waitingCamp = camp.Territory; Hold(f.Now,reason); }
            else Stop(reason);
            return false;
        }
        if (_teleports >= MaxTeleports) {
            if (AutoReturn) {
                _waitingCamp = camp.Territory;
                Hold(f.Now,$"已用完 {MaxTeleports} 次传送额度，抵达{camp.Label}后继续");
            } else Stop($"本次已用完 {MaxTeleports} 次传送额度");
            return false;
        }
        _waitingCamp = 0;
        if (_travelWait) {
            if (!Calm(f)) {
                Status = "已脱战，确认稳定后继续传送";
                return false;
            }
            _travelWait = false;
        }
        if (TravelCooling(f.Now)) {
            Status = $"等待下一次传送 · {camp.Name}";
            return false;
        }
        if (Dismount(f)) return false;
        if (!BeginTravel(f, camp)) {
            _travelWait = true;
            _calmSince = 0;
            Status = $"暂时无法传送，稍后重试 · {camp.Name}";
        }
        return false;
    }

    private bool BeginTravel(FieldState f, Camp camp) {
        if (!_game.Teleport(camp.Aetheryte)) return false;
        _teleports++;
        _travelZone = camp.Territory;
        _travelAt = f.Now;
        Status = $"前往{camp.Name}";
        return true;
    }

    private bool Dismount(FieldState f) {
        if (!f.Mounted) return false;
        _nav.Cancel();
        // 受击、落地、动作解锁分帧到达。只看下一帧起的骑乘状态，拒绝或未生效都有限次重试。
        if (_dismountAttempts >= 3) {
            if (_enemy != 0) ClearTarget();
            _waitingForDismount = true;
            Status = AutoReturn ? "下坐骑受阻，准备返回" : "无法自动下坐骑，手动下坐骑后继续练级";
            return true;
        }
        _dismountAttempts++;
        bool sent = _game.Ride(false);
        _nextAction = f.Now + (sent ? 1000 : 1200);
        Status = "等待下坐骑";
        return true;
    }

    private MoveResult Approach(FieldState f, Vector3 point, float radius, bool allowMount = true, bool chase = false) {
        float distance = Vector3.Distance(f.Position, point);
        if (distance <= radius) { _nav.Cancel(); _badPaths = 0; return MoveResult.Arrived; }
        bool travel = !f.Combat && !f.Casting && !f.Busy && (allowMount || chase) && _mode == BattleMode.Idle;
        if (_departure != null && travel) {
            if (Dismount(f)) return MoveResult.Waiting;
            Status = "沿地面离开后继续赶路";
            var exit = _departure.Move(f, point, radius, _path, _nav);
            if (exit == MoveResult.TakenOver) YieldRoute(f);
            return exit;
        }
        bool stuck = travel && _nav.Stalled(f.Position, f.Now);
        bool fly = travel && f.CanFly && (!_nav.Owned || stuck) &&
            (f.Now >= _retryFlightAt || Vector3.DistanceSquared(_failedFlight, point) > 100) &&
            (distance >= (f.Mounted ? 12 : 30) || Math.Abs(f.Position.Y - point.Y) >= 3 || stuck);
        // 仅接管自己脱战时的路线。对空中或高低差大的目标，采用 vnavmesh 给出的可达地面。
        Vector3 destination = point;
        if (fly) {
            if (_path.NearestGround(point, 3, 5) is { } floor && Vector3.DistanceSquared(point, floor) <= 36)
                destination = floor;
            else fly = false;
        }
        if (fly && stuck && (f.Mounted || f.Now >= _nextMount)) _nav.Cancel();
        if (travel && !_nav.Owned && !f.Mounted && f.Now >= _nextMount &&
            (fly || allowMount && distance > 80)) {
            if (f.Now < _mountReadyAt) return MoveResult.Waiting;
            _nextMount = f.Now + 4500;
            if (_game.Ride(true)) { _nextAction = f.Now + 2350; return MoveResult.Waiting; }
        }
        if (fly && !_nav.Owned && f.Mounted) {
            point = destination;
            _flightFrom = f.Position;
            _landing = point;
            _transit = FieldFlight.Crossing(f, point);
            _flightInterrupted = _landingSince = 0;
            _retriedLanding = _changedLanding = false;
            if (allowMount && !chase && TryCbtFlight(f, point)) return MoveResult.Waiting;
            if (_transit != null) _game.Note("北部林区 · 高空越过高级怪区域");
            ContinueFlight(f);
            return Running ? MoveResult.Waiting : MoveResult.Failed;
        }
        if (FieldFlight.Crossing(f,point) != null) {
            _nav.Cancel();
            return MoveResult.Failed;
        }
        if (stuck && !f.Mounted && (_lastJump == 0 || f.Now - _lastJump >= 6000) && _nav.Owned) {
            _lastJump = f.Now;
            if (_game.Jump()) {
                _game.Note("地面行进受阻，跳跃一次后继续 vnavmesh 路线");
                return MoveResult.Waiting;
            }
        }
        var result = _nav.Move(f.Position, point, radius, f.Now, chase: chase);
        if (result == MoveResult.TakenOver) YieldRoute(f);
        if (result == MoveResult.Failed && ++_badPaths >= 3) {
            // vnavmesh 暂时给不出路径：清零后短暂等待再试，不算终止。
            if (_badPaths == 3) _game.Note("暂时找不到路径，稍后重试");
            if (_badPaths >= 6) {
                _badPaths = 0;
                if (AutoReturn && !f.Combat) {
                    BeginEscape(f,"连续寻路失败");
                    return MoveResult.Waiting;
                }
            }
            _nextAction = f.Now + 1500;
        }
        if (result == MoveResult.Arrived) _badPaths = 0;
        return result;
    }

    private void ClearFlight() {
        ReleaseTrip();
        _landing = _transit = null;
        _flightInterrupted = _landingSince = 0;
        _changedLanding = _retriedLanding = WaitingForLanding = false;
        _waitRetryAt = 0;
        _waitRetries = 0;
        _dismountAttempts = 0;
        _waitingForDismount = false;
    }

    // 停止主动飞行，但仍属于同一次练级。等待期间不发移动或技能，倒地仍优先走 Recover。
    private void WaitForLanding(string reason) {
        _nav.Cancel();
        // 原目标的无伤害计时不跨越滞空期，落地后重新选择实际攻击者。
        if (_enemy != 0) ClearTarget();
        WaitingForLanding = true;
        _waitRetryAt = 0;
        _waitRetries = 0;
        Status = $"{reason}，稍后自动重新降落";
    }

    // 飞行时只能请求降落。未开启返回或角色仍在战斗中时，逐渐放慢重试。
    private void RetryLanding(FieldState f) {
        if (f.Now < _waitRetryAt) return;
        if (f.Busy || f.Casting) { _waitRetryAt = f.Now + 1000; return; }
        _waitRetryAt = f.Now + (_waitRetries >= SlowRetryAfter ? WaitRetryMs * 2 : WaitRetryMs);
        _waitRetries++;
        _landing = f.Position;
        _flightFrom = f.Position;
        _transit = null;
        _changedLanding = _retriedLanding = false;
        _landingSince = f.Now;
        _game.Land();
        Status = $"重新请求降落（第 {_waitRetries} 次）";
    }

    private void ContinueFlight(FieldState f) {
        if (_landing is not { } point) return;
        if (WaitingForLanding && f.Flying) { RetryLanding(f); return; }
        if (!f.Flying && (WaitingForLanding || !f.Mounted || f.Combat || _landingSince != 0 || _changedLanding)) {
            _nav.Cancel();
            if (WaitingForLanding || _changedLanding) {
                _failedFlight = point;
                _retryFlightAt = f.Now + 8000;
                _game.Note("已确认落地，继续练级");
            }
            ClearFlight();
            Status = "已落地";
            return;
        }
        if (!f.Mounted) {
            if (_flightInterrupted == 0) _flightInterrupted = f.Now;
            if (f.Now - _flightInterrupted < 2500) { Status = "确认飞行状态"; return; }
            WaitForLanding("飞行中断");
            return;
        }
        _flightInterrupted = 0;
        if (f.Combat && _changedLanding && _landingSince == 0 && !_path.Walking) {
            WaitForLanding("遇敌，已取消备用航路");
            return;
        }
        // 暂停跟随以后只看实际飞行状态，不因降落时的少量漂移重复飞整段航路。
        if (_landingSince != 0) { CheckLanding(f, point); return; }
        if (_nav.Stalled(f.Position, f.Now)) {
            if (NearTakeoff(f)) { RecoverTakeoff(f); return; }
            if (_departure != null && _changedLanding) { WaitForLanding("返回起飞点受阻"); return; }
            if (AutoReturn && f.Flying && !f.Combat && !f.Busy && !f.Casting &&
                Vector3.DistanceSquared(point, f.Position) > 4*4) {
                BeginEscape(f,"飞行受阻");
                return;
            }
        }
        Status = "飞往目标附近";
        var result = _nav.Move(f.Position, point, 2.1f, f.Now, true, via: _transit,
            allowed: _transit.HasValue ? FieldFlight.Clear : null);
        if (result == MoveResult.TakenOver) { YieldRoute(f); return; }
        if (result == MoveResult.Waiting) return;
        if (!f.Flying) {
            if (result == MoveResult.Failed && _transit.HasValue) {
                _landing = _transit = null;
                if (_specimen is { } specimen) {
                    _visited.Add(specimen.Species);
                    _specimen = null;
                    _preferred = 0;
                    _searchSince = 0;
                    _game.Note("未找到高空航路，跳过当前图鉴点");
                }
                if (_fate != 0) EndFate(f,false);
                return;
            }
            if (result == MoveResult.Failed) {
                // 仅本次终点短暂改走地面，不能因一次失败放弃整张地图的飞行。
                _failedFlight = point;
                _retryFlightAt = f.Now + 8000;
                _game.Note("vnavmesh 暂无可用航路，本处短暂改走地面");
            }
            _landing = null;
            return;
        }
        // 只在地表终点附近请求下降。高空或不完整路径不尝试下坐骑。
        if (!(Vector3.Distance(f.Position, point) <= 2.2f)) { WaitForLanding("航路未到达目标"); return; }
        _landingSince = f.Now;
        if (!f.Busy && !f.Casting) _game.Land();
    }

    private void CheckLanding(FieldState f, Vector3 point) {
        Status = "确认降落";
        var elapsed = f.Now - _landingSince;
        if (elapsed < 1800) return;
        var distance = Vector3.Distance(f.Position, point);
        if (!(distance <= 4) || elapsed > 8000) { WaitForLanding("未能确认降落位置"); return; }
        if (f.Busy || f.Casting) return;
        if (!_retriedLanding && distance <= 2.2f && elapsed < 3300) {
            _retriedLanding = true;
            _game.Land();
            return;
        }
        if (elapsed < 4000) return;
        if (!_changedLanding && !f.Combat && _transit == null && !(f.Zone == 154 && f.Level < 46) &&
            FieldFlight.Alternate(f.Position, _flightFrom, _path.FloorBelow, p => _path.NearestGround(p, 1, 1)) is { } ground) {
            _landing = ground;
            _changedLanding = true;
            _retriedLanding = false;
            _landingSince = 0;
            _game.Note("降落延迟，改用 vnavmesh 备用落点");
            return;
        }
        WaitForLanding("未能安全落地");
    }

    private bool Ground(Camp camp, out Vector3 pos) {
        if (_floors.TryGetValue(camp, out pos)) return true;
        if (_path.NearestGround(camp.Position) is not { } floor || !camp.Accepts(floor)) return false;
        _floors[camp] = pos = floor;
        return true;
    }

    private void Patrol(FieldState f, Camp camp) {
        if (_currentCamp != camp) {
            _currentCamp = camp;
            _atCamp = 0;
            _patrol = 0;
            if (!Ground(camp, out _campPosition)) {
                _floors.Clear();
                if (_badPaths++ == 0) _game.Note($"暂时无法定位{camp.Label}营地，稍后重试");
                if (_badPaths >= 6) {
                    _badPaths = 0;
                    if (AutoReturn) { BeginEscape(f,"无法定位练级营地"); return; }
                }
                _nextAction = f.Now + 1500;
                _currentCamp = null;
                Hold(f.Now, "等待可到达的营地位置", 5000);
                return;
            }
        }
        Status = $"搜索目标 · {camp.Label}";
        if (Approach(f, _campPosition, 12) is MoveResult.Failed or MoveResult.Arrived && Running) {
            if (_atCamp == 0) _atCamp = f.Now;
            if (f.Now - _atCamp < 6000) return;
            var center = _floors[camp];
            float a = ++_patrol * 2.4f;
            var probe = center + new Vector3(MathF.Cos(a) * 34, 0, MathF.Sin(a) * 34);
            _campPosition = _path.NearestGround(probe, 4, 9) is { } floor &&
                Vector3.DistanceSquared(floor, probe) < 100 ? floor : center;
            _atCamp = 0;
        }
    }
}
