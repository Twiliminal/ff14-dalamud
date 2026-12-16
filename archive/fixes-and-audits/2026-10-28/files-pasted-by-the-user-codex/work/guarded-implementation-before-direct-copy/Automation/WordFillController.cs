using System.Buffers;
using System.Collections.Immutable;
using System.Text;

namespace KeyboundAuto.Automation;

/// <summary>A currently visible display slot. SlotKey detects replacement; it is not a game entity identity.</summary>
public sealed record WordFillCandidate(string Text, string SlotKey);

/// <summary>
/// A detached, current game/editor observation. DataValid describes the bounded target read;
/// InputBufferReadable describes the actual editor strings, never its rendered text node.
/// CompositionActive means unresolved editor text was detected; it need not describe every OS IME state.
/// </summary>
public sealed record KeyboundGameState(DateTimeOffset ObservedAt, bool IsActive, bool HasGameFocus,
    bool HasInputFocus, bool DataValid, ImmutableArray<WordFillCandidate> Candidates,
    bool InputBufferReadable, string RawInputText, string EvaluatedInputText,
    bool CompositionActive = false, string Detail = "");

/// <summary>
/// Immediate, non-blocking game actions. The adapter advances/releases its key transport before Tick.
/// Every action must recheck the live game and control focus before touching the game.
/// TryOpenInput safely succeeds without Enter when the editor is already open and focused.
/// TrySubmit must recheck both editor strings against expectedText immediately before sending Enter.
/// Cancel releases pending keys/actions and must not send Escape or submit text.
/// </summary>
public interface IKeyboundGameActions
{
    KeyboundGameState ReadState();
    bool TryOpenInput(out string error);
    bool TryFillWord(string text, out string error);
    bool TrySubmit(string expectedText, out string error);
    void Cancel();
}

public enum WordFillStage { Stopped, Waiting, OpeningInput, WaitingToSubmit, Cooldown, Paused, Error }
public enum WordFillPauseReason { None, User, GameFocus, DataUnavailable, InputFocus, EditorUnavailable, Fault }

/// <summary>
/// Practical whole-word timing protocol: interval, open, 150ms, fill, 100ms, submit, 300ms cooldown.
/// An attempted submission is never reported as a confirmed game hit. No game acceptance ACK is inferred.
/// </summary>
public sealed class WordFillController(IKeyboundGameActions actions, Func<DateTimeOffset>? clock = null,
    Func<double>? random = null)
{
    private static readonly TimeSpan MaxSampleAge = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan OpenDelay = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan FillDelay = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan SubmitCooldown = TimeSpan.FromMilliseconds(300);
    private DateTimeOffset? freshAfter;
    private DateTimeOffset? lastTick;
    private DateTimeOffset? dueAt;
    private DateTimeOffset? nextOpenAt;
    private DateTimeOffset? filledAt;
    private WordFillCandidate? selected;

    public WordFillStage State { get; private set; } = WordFillStage.Stopped;
    public WordFillPauseReason PauseReason { get; private set; }
    public bool IsFocusPaused => State == WordFillStage.Paused && PauseReason == WordFillPauseReason.GameFocus;
    public string Status { get; private set; } = "整词辅助已停止";
    public bool Enabled { get; private set; }
    public string? CurrentWord => selected?.Text;
    public KeyboundGameState? LastSnapshot { get; private set; }
    public long SubmissionAttempts { get; private set; }
    public int IntervalMilliseconds { get; private set; } = 800;
    public int FluctuationPercent { get; private set; } = 10;
    public DateTimeOffset? NextActionAt => dueAt ?? nextOpenAt;

    public void Configure(int intervalMilliseconds, int fluctuationPercent)
    {
        IntervalMilliseconds = Math.Clamp(intervalMilliseconds, 200, 10_000);
        FluctuationPercent = Math.Clamp(fluctuationPercent, 0, 100);
    }

    public void Enable(DateTimeOffset? now = null) => Start(now ?? Now());
    public void Resume(DateTimeOffset? now = null) => Start(now ?? Now());

    public void Pause()
    {
        if (!Enabled && State != WordFillStage.Error) return;
        if (!CancelAndClear()) return;
        State = WordFillStage.Paused;
        PauseReason = WordFillPauseReason.User;
        Status = "整词辅助已暂停；恢复后重新等待候选和输入间隔";
    }

    public void Stop()
    {
        Enabled = false;
        if (!CancelAndClear()) return;
        State = WordFillStage.Stopped;
        Status = "整词辅助已停止";
    }

    public void Tick(DateTimeOffset? timestamp = null)
    {
        if (!Enabled || State is WordFillStage.Error or WordFillStage.Stopped
            || (State == WordFillStage.Paused && !IsFocusPaused)) return;
        var now = timestamp ?? Now();
        try
        {
            var sample = actions.ReadState();
            // A live adapter timestamps its capture during ReadState. Compare against the time
            // after that read; an explicit test/frame timestamp remains deliberately strict.
            if (timestamp is null) now = Now();
            if (lastTick is { } previous && now < previous)
            { Fail("时间倒退，已停止本轮"); return; }
            lastTick = now;
            LastSnapshot = sample;
            if (sample is null || sample.ObservedAt > now || now - sample.ObservedAt > MaxSampleAge)
            { PauseFor("游戏数据暂不可用或已过期，已暂停"); return; }
            if (freshAfter is { } barrier && sample.ObservedAt <= barrier)
            { Status = "等待启用/恢复后的新采样"; return; }
            freshAfter = null;
            // Outside the minigame there is no input to protect. Queue/zone transitions can
            // briefly lose foreground ownership without permanently stopping the next game.
            if (!sample.IsActive)
            { ResetWaiting("等待魔光键影活动词条"); return; }
            if (!sample.HasGameFocus)
            {
                if (!IsFocusPaused)
                    PauseFor("游戏失去前台焦点；已取消当前词，回到前台后重新等待", WordFillPauseReason.GameFocus);
                return;
            }
            if (!sample.DataValid || sample.Candidates.IsDefault || sample.Candidates.Length > 256)
            {
                // Initial capture/JIT can temporarily exhaust the bounded reader. With no
                // input underway, discard only the interval and wait for a usable capture.
                if (State == WordFillStage.Waiting)
                { nextOpenAt = null; Status = "等待有效词条数据；尚未开始输入"; return; }
                PauseFor("游戏词条数据暂不可用，已暂停"); return;
            }
            if (IsFocusPaused)
            {
                // Consume neither the recovery sample nor any pre-pause word. Start adds a
                // fresh-sample barrier, and the next valid sample begins a complete interval.
                Start(now);
                if (State == WordFillStage.Waiting) Status = "游戏前台焦点已恢复；等待新采样及完整输入间隔";
                return;
            }

            if (State is WordFillStage.OpeningInput or WordFillStage.WaitingToSubmit)
            {
                if (selected is null || !sample.Candidates.Any(c => c is not null && c == selected))
                { ResetWaiting("所选显示词条已替换；重新等待本轮间隔"); return; }
                if (!sample.HasInputFocus && (State == WordFillStage.WaitingToSubmit || dueAt is null || now >= dueAt))
                { PauseFor("游戏输入控件没有焦点，已暂停", WordFillPauseReason.InputFocus); return; }
            }

            switch (State)
            {
                case WordFillStage.Waiting:
                    WaitForWord(sample, now);
                    break;
                case WordFillStage.OpeningInput when now >= dueAt:
                    if (!sample.InputBufferReadable || sample.CompositionActive)
                    { PauseFor("编辑缓冲区不可读或存在未决编辑文本，已暂停", WordFillPauseReason.EditorUnavailable); return; }
                    if (!actions.TryFillWord(selected!.Text, out var fillError))
                    { Fail("填入整词失败：" + fillError); return; }
                    filledAt = now;
                    dueAt = now + FillDelay;
                    State = WordFillStage.WaitingToSubmit;
                    Status = "已填入整词，等待编辑缓冲区核对";
                    break;
                case WordFillStage.WaitingToSubmit when now >= dueAt:
                    if (filledAt is { } fillTime && sample.ObservedAt <= fillTime)
                    { Fail("填词后没有取得新的编辑缓冲区采样"); return; }
                    if (!sample.InputBufferReadable || sample.CompositionActive
                        || !string.Equals(sample.RawInputText, selected!.Text, StringComparison.Ordinal)
                        || !string.Equals(sample.EvaluatedInputText, selected.Text, StringComparison.Ordinal))
                    { Fail("编辑缓冲区与整词不一致，已停止提交"); return; }
                    if (!actions.TrySubmit(selected.Text, out var submitError))
                    { Fail("发送提交失败：" + submitError); return; }
                    SubmissionAttempts++;
                    dueAt = now + SubmitCooldown;
                    State = WordFillStage.Cooldown;
                    Status = "已发送提交，等待下轮；未判定游戏命中结果";
                    break;
                case WordFillStage.Cooldown when now >= dueAt:
                    selected = null;
                    dueAt = null;
                    filledAt = null;
                    State = WordFillStage.Waiting;
                    Status = "等待下一轮输入间隔";
                    break;
            }
        }
        catch (Exception ex)
        { Fail("整词流程异常：" + ex.GetType().Name); }
    }

    private void WaitForWord(KeyboundGameState sample, DateTimeOffset now)
    {
        var candidates = sample.Candidates.Where(c => c is not null && ValidWord(c.Text)
            && !string.IsNullOrWhiteSpace(c.SlotKey) && c.SlotKey.Length <= 256).ToArray();
        if (candidates.Length == 0)
        { nextOpenAt = null; Status = "等待可见的有效词条"; return; }
        if (candidates.Select(c => c.SlotKey).Distinct(StringComparer.Ordinal).Count() != candidates.Length)
        { PauseFor("显示词条槽位重复，已暂停"); return; }
        if (nextOpenAt is null)
        { nextOpenAt = now + RandomInterval(); Status = "等待本轮输入间隔"; return; }
        if (now < nextOpenAt) return;
        selected = candidates[0];
        if (!actions.TryOpenInput(out var error))
        { Fail("打开输入失败：" + error); return; }
        nextOpenAt = now + RandomInterval();
        dueAt = now + OpenDelay;
        State = WordFillStage.OpeningInput;
        Status = "已请求打开输入，等待填入整词";
    }

    private void Start(DateTimeOffset now)
    {
        Enabled = false;
        if (!CancelAndClear()) return;
        Enabled = true;
        State = WordFillStage.Waiting;
        freshAfter = now;
        lastTick = null;
        Status = "等待启用/恢复后的新采样";
    }

    private void ResetWaiting(string status)
    {
        if (!CancelAndClear()) return;
        State = WordFillStage.Waiting;
        Status = status;
    }

    private void PauseFor(string status, WordFillPauseReason reason = WordFillPauseReason.DataUnavailable)
    {
        if (!CancelAndClear()) return;
        State = WordFillStage.Paused;
        PauseReason = reason;
        Status = status;
    }

    private bool CancelAndClear()
    {
        selected = null;
        dueAt = null;
        nextOpenAt = null;
        filledAt = null;
        freshAfter = null;
        PauseReason = WordFillPauseReason.None;
        try { actions.Cancel(); return true; }
        catch (Exception ex)
        {
            Enabled = false;
            State = WordFillStage.Error;
            PauseReason = WordFillPauseReason.Fault;
            Status = "取消输入失败：" + ex.GetType().Name;
            return false;
        }
    }

    private void Fail(string status)
    {
        Enabled = false;
        if (!CancelAndClear()) return;
        State = WordFillStage.Error;
        PauseReason = WordFillPauseReason.Fault;
        Status = status;
    }

    private TimeSpan RandomInterval()
    {
        var value = random?.Invoke() ?? Random.Shared.NextDouble();
        if (!double.IsFinite(value) || value < 0 || value > 1)
            throw new InvalidOperationException("Random source must return a value between zero and one.");
        return TimeSpan.FromMilliseconds(IntervalMilliseconds
            * (1 + (value * 2 - 1) * FluctuationPercent / 100d));
    }

    private DateTimeOffset Now() => clock?.Invoke() ?? DateTimeOffset.UtcNow;

    private static bool ValidWord(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 512 || Encoding.UTF8.GetByteCount(text) > 512) return false;
        var span = text.AsSpan();
        while (!span.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(span, out var rune, out var consumed) != OperationStatus.Done || Rune.IsControl(rune))
                return false;
            span = span[consumed..];
        }
        return true;
    }
}
