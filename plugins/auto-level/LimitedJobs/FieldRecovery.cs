using System;

namespace AutoLevel.LimitedJobs;

internal enum ReturnRequest { Waiting, Sent, OtherDialog, RaiseOffered }

internal enum RecallRequest { Sent, Unavailable, Busy }

internal static class ReturnPrompt {
    // 国服 Addon 117、196。仅在本轮已成功请求返回且起初没有对话框时调用。
    internal static bool MatchesRecall(string prompt, string? home) {
        var text = prompt.Replace("\r","").Replace("\n","").Trim();
        return text == "要返回吗？" || !string.IsNullOrWhiteSpace(home) &&
            (text == $"要返回到{home}吗？" || text == $"要返回到「{home}」吗？");
    }

    // 国服 Addon 111。确认整段和动态返回点，不能误点复活邀请、设置返回点或普通旅行窗口。
    public static bool Matches(string text) {
        const string prefix = "陷入无法战斗状态。要传送到返回点吗？当前返回点：";
        var content = text.Replace("\n","").Replace("\r","").Replace(" ","").Replace("　","").Trim();
        return content.StartsWith(prefix,StringComparison.Ordinal) && content.Length > prefix.Length &&
            content.Length < prefix.Length + 80 && !content.AsSpan(prefix.Length).Contains('？');
    }
}

internal sealed partial class LimitedSession {
    private long _downSince, _recentDeath, _sentReviveAt;
    private int _deaths;
    private bool _requestedReturn;
    private bool Recover(FieldState f) {
        if (!f.Dead && f.Hp > 0) {
            if (_downSince == 0) return false;
            if (f.Bound || f.WaitingDuty) { Stop("返回时已有其他任务接管"); return true; }
            if (_nav.External) { Status="复活后等待其他寻路释放"; return true; }
            if (f.Busy || f.Casting || !f.Combat && f.Hp < .72f) { Status = "复活后恢复体力"; return true; }
            _downSince = _blockedSince = _nextAction = _travelAt = _noVictimSince = 0;
            _zone = f.Zone;
            _waitingCamp = _travelZone = 0;
            _scoutPending = false;
            _travelWait = false;
            _travelPaused = false;
            _nextMount = 0;
            _currentCamp = _return = null;
            // 倒地可能打断逐栏换装，复活后从头核对。计数按倒地事件，不按等待复活的帧数。
            _game.ResetGear();
            _gearLevel = 0;
            if (_deaths == 2) QueueDeathReview(f);
            if (_deaths >= 3 || _pauseOnReturn) {
                _deaths = 0;
                _recentDeath = 0;
                _nextAction = f.Now + 10000;
                _nextScout = 0;
                _pauseOnReturn = false;
                _game.Note("近期多次倒地，恢复后重新选目标，保留练级会话");
            }
            _specimen = null;
            _preferred = 0;
            _searchSince = _searchAt = _atCamp = 0;
            _roundBase = f.Progress;
            _roundAt = f.Now;
            _floors.Clear();
            _ignore.Clear();
            _fed.Clear();
            _badPaths = 0;
            _requestedReturn = false;
            _serviceWait = _serviceResume = false;
            Status = DeathGearPending ? "10 分钟内倒地两次，优先核对已有装备，再检查防具缺口" :
                "已复活，重新检查装备和耐久";
            _game.Note(Status);
            return true;
        }

        if (!_options.ReturnHome || OnBoard || f.Bound || f.WaitingDuty) {
            Stop("角色已倒下，已停止");
            return true;
        }
        if (Servicing || _serviceWait || _serviceResume || _buyRetry) {
            // 倒地优先走返回点：只收尾本次补给，不清除练级会话。采购单保留，复活后按背包核对，不重复下单。
            try { _supply?.Cancel(); }
            catch (Exception ex) { _game.Note($"补给收尾失败。{ex.Message}"); }
            Servicing = false;
            _serviceWait = _serviceResume = _buyRetry = false;
            if (_order != null) _buyWait = true;
            if (_downSince == 0) _game.Note("倒地，已取消本次补给");
        }
        if (_downSince == 0) {
            _escape = null;
            _motionSince = 0;
            _nav.Cancel();
            if (_fate != 0) _badFates[_fate] = f.Now + 600000;
            _fate = 0;
            ClearFlight();
            _departure = null;
            _blockedSince = 0;
            if (_specimen is { } specimen) _visited.Add(specimen.Species);
            _pair = null;
            if (f.Zone == LimitedPlan.Tempest.Territory && Job == LimitedPlan.Blu) ResetSeaAfterDeath(f);
            ClearTarget();
            _strain.Reset();
            _requestedReturn = false;
            _downSince = f.Now;
            _deaths = _recentDeath != 0 && f.Now - _recentDeath < 600000 ? _deaths + 1 : 1;
            _recentDeath = f.Now;
            _game.Note($"野外倒地 · 等待返回点确认，近期第 {_deaths} 次");
        }
        // 已发出但仍倒地时只在 30 秒后重查同一个国服返回点窗口；读图、复活邀请和其他确认均跳过。
        if (_requestedReturn && f.Now - _sentReviveAt < 30000) { Status = "等待返回点载入"; return true; }
        Status = "倒地 · 等待返回点确认";
        if (f.Now - _downSince < 1600) return true;
        switch (_game.ReturnHome()) {
            case ReturnRequest.Sent:
                _requestedReturn = true;
                _sentReviveAt = f.Now;
                _game.Note("已确认返回点");
                break;
            case ReturnRequest.OtherDialog:
                Status = "等待返回点窗口，已跳过其他确认";
                break;
            case ReturnRequest.RaiseOffered:
                Status = "有复活邀请，等待处理";
                break;
        }
        return true;
    }
}
