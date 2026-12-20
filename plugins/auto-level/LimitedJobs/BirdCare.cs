namespace AutoLevel.LimitedJobs;

internal enum BirdAction { Feed, Free, Dismiss }
internal enum BirdResult { Sent, Busy, Empty, Locked, Unsupported }
internal enum Recall { Clear, Waiting, Failed }

// 每段练级单独计时，停止、注销或交接后不留后台定时器。
internal sealed class BirdCare {
    internal const uint Greens = 4868, UnlockQuest = 66698;
    internal const byte Leave = 2, Free = 4;
    internal const int RenewAt = 30;
    private long _nextFeed, _nextFree, _feedWait, _stanceWait;
    private long _nextRecall, _recallDeadline, _clearSince;
    private int _recalls, _freeTries;
    private bool _notifiedEmpty;
    private long _feedRetryUntil;
    public bool Due(FieldState f) => f.CompanionSeconds <= RenewAt && f.Now >= _nextFeed;
    public string Notice { get; private set; } = "";
    public bool Recalling => _recallDeadline != 0;

    private static bool Safe(FieldState f) => LimitedPlan.Supports(f.Job) && f.Character != 0 &&
        !f.Combat && !f.Busy && !f.Dead && !f.Casting && !f.Bound && !f.WaitingDuty &&
        !f.Diving && !f.Flying && f.Hp > 0 && float.IsFinite(f.CompanionSeconds);

    // 只在野外准备打怪时调用。下达指令后等真实计时回读，防止连续吃掉两棵野菜。
    public bool Assist(FieldState f, IFieldGame game, bool prepare = false) {
        if (!Safe(f) || f.Mounted || f.Zone == LimitedPlan.Tempest.Territory || Recalling) return false;
        if (f.CompanionSeconds > RenewAt) {
            if (_feedWait != 0) game.Note("已确认陆行鸟搭档计时");
            _feedRetryUntil = _feedWait = 0;
            _notifiedEmpty = false;
            Notice = "";
        } else if (f.Now < _feedWait) return true;
        else if (f.Now >= _nextFeed) {
            var result = game.OrderBird(BirdAction.Feed);
            if (result != BirdResult.Busy) _feedRetryUntil = 0;
            switch (result) {
                case BirdResult.Sent:
                    _feedWait = f.Now + 3500;
                    _nextFeed = f.Now + 60000;
                    _notifiedEmpty = false;
                    _nextFree = _freeTries = 0;
                    Notice = f.Companion ? "正在为陆行鸟续时" : "正在召唤陆行鸟";
                    game.Note(Notice);
                    return true;
                case BirdResult.Empty:
                    _nextFeed = f.Now + 30000;
                    Notice = "没有基萨尔野菜，继续练级";
                    if (!_notifiedEmpty) game.Note(Notice);
                    _notifiedEmpty = true;
                    break;
                case BirdResult.Locked:
                case BirdResult.Unsupported:
                    _nextFeed = long.MaxValue;
                    Notice = result == BirdResult.Locked ? "搭档尚未解锁，继续练级" : "搭档指令不可用，继续练级";
                    game.Note(Notice);
                    break;
                default:
                    // 传送、换装或下坐骑刚结束时物品可能还在锁定。只在尚未发出使用请求时短暂重试。
                    if (prepare) {
                        if (_feedRetryUntil == 0) {
                            _feedRetryUntil = f.Now + 4500;
                            Notice = "等待使用基萨尔野菜";
                            game.Note(Notice);
                        }
                        if (f.Now < _feedRetryUntil) {
                            _nextFeed = f.Now + 500;
                            return true;
                        }
                        _feedRetryUntil = 0;
                        Notice = "暂时不能使用野菜，脱战后再试";
                        game.Note(Notice);
                    }
                    _nextFeed = f.Now + 3500;
                    break;
            }
        } else if (prepare && _feedRetryUntil != 0) return true;
        if (_feedWait != 0 && f.Now >= _feedWait) {
            _feedWait = 0;
            Notice = "未确认陆行鸟计时，稍后再检查";
            game.Note(Notice);
        }
        if (!f.Companion || f.CompanionCommand == Free) {
            _freeTries = 0;
            _stanceWait = _nextFree = 0;
            return false;
        }
        if (f.Now < _nextFree) return f.Now < _stanceWait;
        var order = game.OrderBird(BirdAction.Free);
        _nextFree = f.Now + (++_freeTries >= 3 ? 60000 : 2500);
        if (order != BirdResult.Sent) return false;
        Notice = "陆行鸟切换自由战术";
        game.Note(Notice);
        _stanceWait = f.Now + 900;
        return true;
    }

    private Recall FinishRecall(Recall result) {
        _recallDeadline = _clearSince = _nextRecall = 0;
        _recalls = 0;
        return result;
    }

    // 先落地、脱战，再发离开。至少两次确认计时已归零才放行黑风海。
    public Recall Withdraw(FieldState f, IFieldGame game) {
        if (!Safe(f)) return Recall.Waiting;
        if (!f.Companion && !f.Mounted) {
            if (!Recalling) return Recall.Clear;
            if (_clearSince == 0) _clearSince = f.Now;
            if (f.Now - _clearSince < 350) return Recall.Waiting;
            game.Note("已确认陆行鸟离开");
            return FinishRecall(Recall.Clear);
        }
        _clearSince = 0;
        if (_recallDeadline == 0) _recallDeadline = f.Now + 12000;
        if (f.Now >= _recallDeadline) return FinishRecall(Recall.Failed);
        if (f.Now < _nextRecall) return Recall.Waiting;
        if (f.Mounted) {
            _nextRecall = f.Now + 1800;
            game.Ride(false);
            return Recall.Waiting;
        }
        if (_recalls >= 3) return FinishRecall(Recall.Failed);
        var response = game.OrderBird(BirdAction.Dismiss);
        if (response == BirdResult.Unsupported) return FinishRecall(Recall.Failed);
        if (response == BirdResult.Sent) ++_recalls;
        _nextRecall = f.Now + (response == BirdResult.Sent ? 2600 : 1000);
        return Recall.Waiting;
    }
}
