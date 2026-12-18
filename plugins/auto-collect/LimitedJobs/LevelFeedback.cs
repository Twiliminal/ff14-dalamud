namespace AutoCollect.LimitedJobs;

// 面板持续保留结果。相同错误短时间内只向聊天框发送一次，不在绘制循环重复发送。
internal sealed class LevelFeedback {
    public string Text { get; private set; } = "";
    public bool Error { get; private set; }
    private string _lastError = "";
    private long _nextAlert;

    public bool Set(string text, bool error, long now) {
        Text = text;
        Error = error && text.Length != 0;
        if (!Error || text == _lastError && now < _nextAlert) return false;
        _lastError = text;
        _nextAlert = now + 5000;
        return true;
    }

    public void Clear() {
        Text = "";
        Error = false;
    }
}
