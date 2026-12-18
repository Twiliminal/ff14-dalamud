using System;
using System.Collections.Generic;

namespace AutoCollect.LimitedJobs;

internal interface IBoardService {
    bool AdActive { get; }
    bool HasBoard(uint zone);
    bool Push(Dictionary<string, string> settings);
    bool BoardMode { get; }
    void Pop();
    void Run(uint zone);
    void StopBoard();
}

internal enum BoardResult { Waiting, Settled, Failed, Interrupted, ForeignDuty }

// 仅托管明确发起且处于单盘模式的一轮。AD 在 Stopped 时自身会 Pop，其他路径由这里兜底。
internal sealed class BoardRun(IBoardService ad) {
    private bool _overrides;
    private bool _issued;
    private bool _entered, _observedActive;
    private long _began, _stoppedAt;
    public Board? Current { get; private set; }
    public bool Active => Current != null;

    public bool CanPrepare(Board board) => !Active && ad.HasBoard(board.Territory) && !ad.AdActive;

    public bool Start(Board board, long now) {
        if (!CanPrepare(board)) return false;
        try {
            // 顺序有意义，先退出列表视图再取 DutyMode，避免保存为某个队列条目的模式。
            _overrides = ad.Push(new() {
                ["Meta.AutoDutyModeEnum"] = "Looping",
                ["Meta.DutyModeEnum"] = "Crucible",
                ["Meta.LoopTimes"] = "1"
            });
            if (!_overrides || !ad.BoardMode || ad.AdActive) { Cancel(); return false; }
            Current = board;
            _entered = false;
            _began = now;
            _stoppedAt = 0;
            _issued = true;
            ad.Run(board.Territory);
            _observedActive = ad.AdActive;
            return true;
        } catch {
            Cancel();
            throw;
        }
    }

    public BoardResult Poll(uint zone, bool bound, long now) {
        if (Current is not { } board) return BoardResult.Interrupted;
        if (zone == board.Territory) _entered = true;
        if (bound && zone != board.Territory && zone != 148) {
            Cancel();
            return BoardResult.ForeignDuty;
        }
        if (ad.AdActive) {
            _observedActive = true;
            _stoppedAt = 0;
            if (!ad.BoardMode) {
                Release();
                return BoardResult.Interrupted;
            }
            if (now - _began < (_entered ? 2700000 : 300000)) return BoardResult.Waiting;
            Cancel();
            return _entered || bound ? BoardResult.Interrupted : BoardResult.Failed;
        }
        // 结束后等结算和读图落稳。人在副本内或玩家主动停掉 AD 时不再操作。
        if (_stoppedAt == 0) _stoppedAt = now;
        if (now - _stoppedAt < 5000) return BoardResult.Waiting;
        var result = !_entered
            ? (_observedActive || bound ? BoardResult.Interrupted : BoardResult.Failed)
            : (bound || zone == board.Territory ? BoardResult.Interrupted : BoardResult.Settled);
        Cancel();
        return result;
    }

    private void Release() { Current = null; _overrides = _issued = false; }

    public void Cancel() {
        bool issued = _issued, restore = _overrides;
        Release();
        if (!restore) return;
        try {
            if (issued && ad.AdActive && ad.BoardMode) ad.StopBoard();
        } finally {
            // 一般 AD 已自动恢复。外部接手时不弹出其他使用者的设置。
            if (!issued || !ad.AdActive && ad.BoardMode) ad.Pop();
        }
    }
}
