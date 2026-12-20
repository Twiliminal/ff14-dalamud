using System;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

internal sealed partial class LimitedSession {
    private enum EscapeStage { Ready, Recall, Teleport }
    private sealed class Escape(FieldState f) {
        public readonly uint Zone = f.Zone;
        public readonly Vector3 From = f.Position;
        public readonly long Started = f.Now;
        public EscapeStage Stage;
        public Vector3? PendingEnd;
        public long Submitted, RetryAt;
        public bool Confirmed, Loading, TryCrystal;
    }

    private Escape? _escape;
    private long _nextEscape, _motionSince;
    private Vector3 _motionAnchor;
    private bool AutoReturn => _options.ReturnHome && !Trial;

    // 只看自己的移动，原地轻微抖动不算脱困。寻路未算完、战斗、补给及正常等场不计时。
    private bool WatchMovement(FieldState f) {
        if (!AutoReturn || f.Combat || f.Busy || f.Casting || _trip != null || _nav.Planning ||
            !f.Flying && !_waitingForDismount && (_reposition != null || _regroupUntil != 0) ||
            !(_nav.Owned || f.Flying || _waitingForDismount)) {
            _motionSince = 0;
            return false;
        }
        if (_motionSince == 0 || Vector3.DistanceSquared(f.Position,_motionAnchor) > 16) {
            _motionAnchor = f.Position;
            _motionSince = f.Now;
        }
        if (!_waitingForDismount && f.Now-_motionSince < 8500) return false;
        BeginEscape(f,_waitingForDismount ? "无法下坐骑" : "移动受阻");
        return true;
    }

    private void YieldRoute(FieldState f) {
        if (!AutoReturn) { Stop("其他脚本接管寻路"); return; }
        _motionSince = 0;
        Hold(f.Now, "等待其他导航释放后继续");
    }

    private void RecoverRoute(FieldState f, string cause) {
        if (AutoReturn) BeginEscape(f,cause);
        else Stop(cause);
    }

    private void BeginEscape(FieldState f, string cause) {
        if (_escape != null || !Running || OnBoard || Servicing) return;
        if (Job == LimitedPlan.Blu && f.Zone == LimitedPlan.Tempest.Territory) RetireSea(cause);
        _nav.Cancel();
        ClearFlight();
        if (_fate != 0) _badFates[_fate] = f.Now + 600000;
        if (_enemy != 0) _ignore[_enemy] = f.Now + 120000;
        if (_specimen is { } specimen) _visited.Add(specimen.Species);
        _fate = 0;
        _pair = null;
        _specimen = null;
        _preferred = 0;
        _reposition = null;
        _regroupUntil = 0;
        _blueFailures = 0;
        _departure = null;
        _settleAt = _withoutEnemy = _searchSince = _searchAt = _atCamp = _seaInterrupted = 0;
        _motionSince = 0;
        ClearTarget();
        if (!Running) return;
        _escape = new(f);
        Status = $"{cause}，准备返回后换路线";
        _game.Note(Status);
    }

    private void ResumeField(FieldState f, string message) {
        _escape = null;
        _zone = f.Zone;
        _waitingCamp = _travelZone = _emptyZone = 0;
        _travelPaused = _travelWait = _scoutPending = false;
        _floors.Clear();
        _currentCamp = _nearby = _return = null;
        _nextAction = f.Now + 600;
        _mountReadyAt = f.Now + 1500;
        _nextMount = _blockedSince = _emptySince = _motionSince = _noVictimSince = 0;
        _badPaths = 0;
        _lastGain = _roundAt = f.Now;
        _roundBase = f.Progress;
        _rates.ResetDryRounds();
        Status = message;
        _game.Note(message);
    }

    // 已提交才允许确认自己的返回窗口。传送和返回都等待读图、换区或实际位移，不重复付款。
    private void ContinueEscape(FieldState f, Escape e) {
        if (e.PendingEnd is { } end && !_path.Busy) {
            e.PendingEnd = null;
            if (!e.Loading && f.Zone == e.Zone && _path.Walking && _path.LastPoint() is { } last &&
                Vector3.DistanceSquared(end,last) < .5f) _path.Stop();
        }
        if (e.Stage != EscapeStage.Ready && (e.Loading || f.Zone!=e.Zone ||
            Vector3.DistanceSquared(e.From,f.Position)>20*20) && !f.Busy && !f.Casting) {
            ResumeField(f,"已返回，重新选择练级目标");
            return;
        }
        if (f.Combat) {
            if (!f.Busy) DelegateEngagement(f);
            Status = "遇敌，脱战后继续返回";
            return;
        }
        if (Engaged && !Control(BattleMode.Idle)) return;
        if (e.Stage != EscapeStage.Ready) {
            Status = "等待返回完成";
            long elapsed = f.Now-e.Submitted;
            if (e.Stage==EscapeStage.Recall && !e.Confirmed && !f.Casting && elapsed <= 5000) {
                var reply = _game.ConfirmRecall();
                if (reply == ReturnRequest.Sent) e.Confirmed = true;
                if (reply == ReturnRequest.OtherDialog) Status = "等待其他对话框关闭";
            }
            if (f.Casting || f.Busy || elapsed < 20000) return;
            if (e.Stage == EscapeStage.Teleport) {
                ResumeField(f,"传送未确认，保留本次额度记录并在本图换路");
                return;
            }
            e.Stage = EscapeStage.Ready;
            e.TryCrystal = true;
        }
        if (f.Busy || f.Casting || f.Now < e.RetryAt) return;
        if (_path.Walking || _path.Busy && !e.PendingEnd.HasValue) {
            Status = "等待寻路释放后返回";
            return;
        }
        if (f.Now < _nextEscape && !e.TryCrystal && !f.Flying && !f.Mounted) {
            ResumeField(f,"短时间再次遇阻，跳过原目标并在本图换路");
            return;
        }
        if (!e.TryCrystal && f.Now >= _nextEscape) {
            switch (_game.RecallHome()) {
                case RecallRequest.Sent:
                    e.Stage = EscapeStage.Recall;
                    e.Submitted = f.Now;
                    _nextEscape = f.Now+45000;
                    Status = "已使用返回，等待到达";
                    _game.Note(Status);
                    return;
                case RecallRequest.Busy:
                    Status = "等待角色空闲后返回";
                    e.RetryAt = f.Now + 1000;
                    return;
            }
        }
        var camp = FieldCamp(f);
        if (TravelAvailable && (e.TryCrystal || f.Now >= _nextEscape) && !TravelCooling(f.Now) && f.Wear.Gil > 3000 &&
            _game.Unlocked(camp.Aetheryte) && _game.Teleport(camp.Aetheryte)) {
            _teleports++;
            _travelAt = e.Submitted = f.Now;
            e.Stage = EscapeStage.Teleport;
            _nextEscape = f.Now+45000;
            Status = $"返回暂不可用，传送至{camp.Name}后继续";
            _game.Note(Status);
            return;
        }
        e.RetryAt = f.Now + 2000;
        if (f.Flying) _game.Land();
        else if (f.Mounted) _game.Ride(false);
        else if (f.Now - e.Started > 6000) {
            ResumeField(f,"返回与传送暂不可用，在本图换路继续");
            return;
        }
        Status = "等待返回可用，尝试就地脱困";
    }
}
