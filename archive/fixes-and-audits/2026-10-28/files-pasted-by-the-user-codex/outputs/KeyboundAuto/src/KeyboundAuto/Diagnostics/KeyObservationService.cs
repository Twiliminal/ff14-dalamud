using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;
using KeyboundAuto.Detection;

namespace KeyboundAuto.Diagnostics;

/// <summary>Reads three existing game-key states. Never sets, clears, or injects a key.</summary>
internal sealed class KeyObservationService(IKeyState keys, DiagnosticService diagnostics, Func<bool> focused)
{
    private readonly Dictionary<VirtualKey, bool> previous = new();
    private bool failed;
    public string Status { get; private set; } = "等待小游戏输入界面；只读 Enter/Esc/Backspace。";

    public void Update(UiSnapshot? input, DateTimeOffset now)
    {
        if (failed) return;
        if (input == null || !input.Visible || input.Truncated || input.Error.Length > 0 ||
            input.ObservedAt > now || now - input.ObservedAt > TimeSpan.FromMilliseconds(500))
        { previous.Clear(); Status = "等待小游戏输入界面；只读 Enter/Esc/Backspace。"; return; }
        try
        {
            var display = input.Texts.FirstOrDefault(t => t.Path == "root/7/16");
            var editor = input.TextInputs?.FirstOrDefault(t => t.Path == "root/7" && t.OwnerNodeMatch && t.OwnerAddonMatch);
            foreach (var key in new[] { VirtualKey.RETURN, VirtualKey.ESCAPE, VirtualKey.BACK })
            {
                if (!keys.IsVirtualKeyValid(key)) continue;
                var down = keys[key]; // Read-only indexer; no setter or SetRawValue anywhere in this service.
                var known = previous.TryGetValue(key, out var before);
                previous[key] = down;
                if ((known && down == before) || (!known && !down)) continue;
                diagnostics.Record("key-observation", new
                {
                    Key = key.ToString(), Down = down, Phase = known ? "observed-state-change" : "held-at-first-observation",
                    RawValue = keys.GetRawValue(key), GameHasFocus = focused(), InputObservedAt = input.ObservedAt,
                    input.Generation, DisplayText = display?.Text, DisplayPlain = display?.PlainText,
                    DisplayVisible = display?.Visible,
                    EditorRaw = editor?.RawText, EditorEvaluated = editor?.EvaluatedText,
                    EditorActiveCandidate = editor?.IsActiveCandidate,
                    Source = "Read-only IKeyState; not proof of physical key, IME confirmation or game submission",
                });
            }
            Status = "只读监听中；不会把 Enter 状态或清空当作命中成功。";
        }
        catch (Exception ex)
        {
            failed = true;
            Status = "只读键状态不可用，本会话已停止该项观察。";
            diagnostics.Record("key-read-error", new { Error = ex.ToString() });
        }
    }
}
