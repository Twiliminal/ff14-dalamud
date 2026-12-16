#nullable disable
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace KeyboundAuto;

public sealed class ConfigWindow : Window
{
    private readonly Plugin plugin;
    private string filter = "KTG";
    private string selectedAddon = "";
    private bool captureNeedsFocus;
    private int captureStartedFrame;
    private string captureBuffer = "";
    private string captureHint = "";
    private bool captureDrawExecuted;
    internal bool IsCapturingKey { get; private set; }

    public ConfigWindow(Plugin plugin)
        : base("KeyboundAuto — 狒山词霸 0.2.4###KeyboundAuto")
    {
        this.plugin = plugin;
        Size = new Vector2(840, 650);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(640, 440),
            MaximumSize = new Vector2(float.MaxValue),
        };
    }

    public override void Draw()
    {
        captureDrawExecuted = true;
        if (IsCapturingKey && (ImGui.GetIO().AppFocusLost
            || !ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)))
            CancelKeyCapture("已取消按键设置：窗口失去焦点。");
        if (!ImGui.BeginTabBar("KeyboundAutoTabs"))
        { CancelKeyCapture(); return; }
        var controlShown = false;
        if (ImGui.BeginTabItem("控制")) { controlShown = true; DrawControl(); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem("UI 数据探测")) { DrawProbe(); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem("跨平台诊断")) { DrawDiagnostics(); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem("日志与导出")) { DrawLog(); ImGui.EndTabItem(); }
        ImGui.EndTabBar();
        if (IsCapturingKey && !controlShown) CancelKeyCapture("已取消按键设置：已切换页面。");
    }

    public override void OnClose()
    {
        CancelKeyCapture();
        base.OnClose();
    }

    public override void PreDraw()
    {
        captureDrawExecuted = false;
        base.PreDraw();
    }

    public override void PostDraw()
    {
        if (IsCapturingKey && !captureDrawExecuted)
            CancelKeyCapture("已取消按键设置：窗口已折叠或隐藏。");
        base.PostDraw();
    }

    private void DrawControl()
    {
        // These five controls retain the direct-copy configuration writes and Save calls.
        bool enabled = Service.Configuration.Enabled;
        if (ImGui.Checkbox("启用打字辅助", ref enabled))
        {
            Service.Configuration.Enabled = enabled;
            Service.Configuration.Save();
        }
        ImGui.Spacing();
        int interval = Service.Configuration.Interval;
        if (ImGui.SliderInt("输入间隔(毫秒)", ref interval, 200, 10000))
        {
            Service.Configuration.Interval = interval;
            Service.Configuration.Save();
        }
        ImGui.Spacing();
        int fluct = Service.Configuration.IntervalFluctuation;
        if (ImGui.SliderInt("间隔浮动(%)", ref fluct, 0, 100))
        {
            Service.Configuration.IntervalFluctuation = fluct;
            Service.Configuration.Save();
        }
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        bool afkEnabled = Service.Configuration.AntiAfkEnabled;
        if (ImGui.Checkbox("防暂离", ref afkEnabled))
        {
            Service.Configuration.AntiAfkEnabled = afkEnabled;
            Service.Configuration.Save();
        }
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        bool autoDuty = Service.Configuration.AutoDutyEnabled;
        if (ImGui.Checkbox("自动排本", ref autoDuty))
        {
            Service.Configuration.AutoDutyEnabled = autoDuty;
            Service.Configuration.Save();
        }
        if (ImGui.Button($"NPC 交互确认键：{RegistrationConfirmKey.Describe(Service.Configuration.RegistrationConfirmVirtualKey)}（点击设置）"))
        {
            IsCapturingKey = true;
            captureNeedsFocus = true;
            captureStartedFrame = ImGui.GetFrameCount();
            captureBuffer = "";
            captureHint = "请按一个确认键；Esc 取消。设置期间自动操作暂时等待。";
        }
        if (IsCapturingKey) DrawKeyCapture();
        if (captureHint.Length > 0) ImGui.TextWrapped(captureHint);
        ImGui.TextWrapped("与游戏中的‘确认’键保持一致；仅支持单个按键，不影响打字的 Enter 提交。");
        ImGui.Spacing();
        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.5f, 0.5f, 0.5f, 1f));
        ImGui.Text("队长/单人:自动排本并确定出发,结束后自动退本.");
        ImGui.Text("队员:自动确定出发,结束后自动退本.");
        ImGui.PopStyleColor();

        ImGui.Separator();
        if (ImGui.Button("继续")) Service.CommandManager.ProcessCommand("/keyboundauto resume");
        ImGui.SameLine();
        if (ImGui.Button("停止")) Service.CommandManager.ProcessCommand("/keyboundauto stop");
        ImGui.TextUnformatted($"打字辅助：{(Service.Configuration.Enabled ? "已启用" : "已关闭")}");
        ImGui.TextWrapped($"当前阶段：{plugin.TypingStage} / {StageText(plugin.TypingStage)}");
        ImGui.TextWrapped($"当前目标：{(string.IsNullOrEmpty(plugin.TargetWord) ? "等待词条" : plugin.TargetWord)}");
        ImGui.TextUnformatted($"词条流程：{(plugin.KeyboundActive ? "活动中" : "等待中")}");

        var session = plugin.DiagnosticsSession;
        if (session == null)
        {
            ImGui.TextWrapped("诊断暂不可用；上方功能开关仍可正常设置。");
            return;
        }
        var inputSnapshot = session.Detector.Find("KTGInput");
        var input = inputSnapshot?.TextInputs?.FirstOrDefault();
        if (input?.EvaluatedText != null)
            ImGui.TextWrapped($"输入框（只读采样）：{input.EvaluatedText}");
        else if (session.GameObservation is { } observedInput)
            ImGui.TextWrapped($"输入框显示（只读采样）：{observedInput.InputDisplayRawText}");
        else ImGui.TextUnformatted("输入框：等待采样");
        if (session.GameObservation is { } observation)
            ImGui.TextWrapped($"检测候选：{(observation.Candidates.IsDefaultOrEmpty ? "等待词条" : string.Join("、", observation.Candidates.Select(c => c.Text)))}");
        ImGui.TextWrapped(session.Status);
    }

    private void DrawKeyCapture()
    {
        if (captureNeedsFocus)
        {
            ImGui.SetKeyboardFocusHere();
            captureNeedsFocus = false;
        }
        // An editable InputText owns keyboard focus/WantTextInput, so the UI backend
        // consumes this physical key instead of forwarding it into the game.
        ImGui.InputTextWithHint("##RegistrationConfirmCapture", "在这里按下确认键（Esc 取消）", ref captureBuffer, 64, ImGuiInputTextFlags.AllowTabInput);
        var inputFocused = ImGui.IsItemActive() || ImGui.IsItemFocused();
        if (ImGui.GetFrameCount() <= captureStartedFrame) return;
        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        { CancelKeyCapture("已取消按键设置。"); return; }
        if (!inputFocused && !ImGui.IsKeyPressed(ImGuiKey.Enter, false)
            && !ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false))
        { CancelKeyCapture("已取消按键设置：输入框失去焦点。"); return; }
        var io = ImGui.GetIO();
        if (io.KeyCtrl || io.KeyAlt || io.KeyShift || io.KeySuper)
            captureHint = "仅支持单个按键，请松开 Ctrl、Alt、Shift、Windows/Command 后重试。";
        else
        {
            RegistrationKeyOption? pressed = null;
            var multiple = false;
            foreach (var option in RegistrationConfirmKey.Options)
            {
                var key = ToImGuiKey(option.VirtualKey);
                if (key == ImGuiKey.None || !(ImGui.IsKeyPressed(key, false)
                    || (option.VirtualKey == 0x0D && ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false)))) continue;
                if (pressed.HasValue) { multiple = true; break; }
                pressed = option;
            }
            if (multiple) captureHint = "仅支持单个按键，请松开所有按键后重试。";
            else if (pressed is { } selected)
            {
                Service.Configuration.RegistrationConfirmVirtualKey = selected.VirtualKey;
                try { Service.Configuration.Save(); }
                finally { CancelKeyCapture($"NPC 交互确认键已设置为：{selected.Label}"); }
                return;
            }
            else captureHint = "请按一个支持的确认键（如 Insert、小键盘 0、F1）；Esc 取消。";
        }
        // Enter and Tab may deactivate InputText themselves; recognize them above
        // before treating deactivation as cancellation.
        if (!inputFocused) CancelKeyCapture("已取消按键设置：输入框失去焦点。");
    }

    private void CancelKeyCapture(string message = "")
    {
        IsCapturingKey = false;
        captureNeedsFocus = false;
        captureBuffer = "";
        captureHint = message;
    }

    private static ImGuiKey ToImGuiKey(int virtualKey)
    {
        if (virtualKey is >= 0x60 and <= 0x69) return (ImGuiKey)((int)ImGuiKey.Keypad0 + virtualKey - 0x60);
        if (virtualKey is >= 0x70 and <= 0x7B) return (ImGuiKey)((int)ImGuiKey.F1 + virtualKey - 0x70);
        if (virtualKey is >= 0x41 and <= 0x5A) return (ImGuiKey)((int)ImGuiKey.A + virtualKey - 0x41);
        if (virtualKey is >= 0x30 and <= 0x39) return (ImGuiKey)((int)ImGuiKey.Key0 + virtualKey - 0x30);
        return virtualKey switch
        {
            0x20 => ImGuiKey.Space, 0x0D => ImGuiKey.Enter, 0x09 => ImGuiKey.Tab, 0x08 => ImGuiKey.Backspace,
            0x2D => ImGuiKey.Insert, 0x2E => ImGuiKey.Delete, 0x24 => ImGuiKey.Home, 0x23 => ImGuiKey.End,
            0x21 => ImGuiKey.PageUp, 0x22 => ImGuiKey.PageDown,
            0x26 => ImGuiKey.UpArrow, 0x28 => ImGuiKey.DownArrow,
            0x25 => ImGuiKey.LeftArrow, 0x27 => ImGuiKey.RightArrow,
            _ => ImGuiKey.None,
        };
    }

    private void DrawProbe()
    {
        var session = plugin.DiagnosticsSession;
        if (session == null) { DrawUnavailable(); return; }
        if (ImGui.Button("开始魔光键影专项观察"))
        {
            filter = "KTG";
            session.Queue(session.StartKeyboundProbe);
        }
        var probe = session.Detector.ProbeEnabled;
        if (ImGui.Checkbox("UI 数据探测模式", ref probe))
        {
            var value = probe;
            session.Queue(() => session.SetProbe(value));
        }
        ImGui.SameLine();
        if (ImGui.Button("记录当前基线")) session.Queue(session.Detector.MarkBaseline);
        ImGui.TextWrapped(session.Detector.Status);
        ImGui.TextWrapped("此页只观察现有 UI，不控制打字流程；正常使用无需手动采集或导出。");
        if (ImGui.InputText("Addon 名称过滤（忽略大小写）", ref filter, 128))
        {
            var value = filter;
            session.Queue(() => session.Detector.Filter = value);
        }
        ImGui.TextUnformatted($"当前实际采样过滤：{session.Detector.Filter}");
        var names = session.Detector.Names;
        if (selectedAddon.Length == 0 && names.Length > 0)
            selectedAddon = names.Contains("KTGEWord") ? "KTGEWord" : names[0];
        if (ImGui.BeginCombo("候选 Addon", selectedAddon))
        {
            foreach (var name in names)
                if (ImGui.Selectable(name, name == selectedAddon)) selectedAddon = name;
            ImGui.EndCombo();
        }
        var data = session.Detector.Find(selectedAddon);
        if (data == null) { ImGui.TextUnformatted("等待捕获，或从候选列表选择 Addon。"); return; }
        ImGui.TextUnformatted($"{data.Addon} / Id {data.AddonId} / 世代 {data.Generation} / 可见 {YesNo(data.Visible)}");
        ImGui.TextUnformatted($"采样 {data.ObservedAt.ToUniversalTime():HH:mm:ss.fff} UTC / 截断 {YesNo(data.Truncated)}");
        ImGui.TextUnformatted($"来源事件：{data.SourceEvent}");
        if (data.Metrics is { } metrics)
            ImGui.TextWrapped($"节点 {metrics.VisitedNodes}/256；跳过隐藏组件 {metrics.SkippedHiddenComponents}；读取 {metrics.BytesRead} 字节；限制：{string.Join(", ", metrics.CapReasons)}");
        if (!string.IsNullOrEmpty(data.Error)) ImGui.TextWrapped(data.Error);
        if (ImGui.BeginChild("snapshot", new Vector2(0, 0), true))
        {
            foreach (var text in data.Texts)
            {
                ImGui.TextWrapped($"[{text.Path}] visible={text.Visible} plain={text.PlainText}  {text.Text}");
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"UTF-8/SeString hex: {text.RawHex}");
            }
            ImGui.Separator();
            foreach (var value in data.Values)
                ImGui.TextWrapped($"AtkValue[{value.Index}] {value.Type} = {value.Text ?? value.Integer?.ToString() ?? value.Number?.ToString() ?? "<未解引用>"}");
            foreach (var input in data.TextInputs ?? [])
            {
                ImGui.Separator();
                ImGui.TextWrapped($"输入组件 {input.Path} / {input.Type}；OwnerNode {input.OwnerNodeMatch}；OwnerAddon {input.OwnerAddonMatch}");
                ImGui.TextWrapped($"Raw：{input.RawText} / Evaluated：{input.EvaluatedText}");
                ImGui.TextWrapped(input.ReadingStatus);
            }
        }
        ImGui.EndChild();
    }

    private void DrawDiagnostics()
    {
        var session = plugin.DiagnosticsSession;
        if (session == null) { DrawUnavailable(); return; }
        var runtime = session.Diagnostics.Runtime;
        var input = session.RuntimeInput;
        ImGui.TextWrapped($"插件进程操作系统：{input.RuntimeOs} / {input.Architecture}");
        ImGui.TextWrapped($"Wine：{input.IsWine} / {input.WineVersion}；进程 {input.ProcessName}");
        ImGui.TextWrapped("Mac 通过 Wine 运行时，插件宿主通常显示 Windows / X64。");
        ImGui.TextWrapped($"游戏：{runtime.GameVersion}；区服 {runtime.Region}；语言 {runtime.ClientLanguage}");
        ImGui.TextWrapped($"Dalamud：{runtime.DalamudVersion} / {runtime.DalamudMvid}");
        ImGui.TextWrapped($"ClientStructs：{runtime.ClientStructsVersion} / {runtime.ClientStructsMvid}");
        ImGui.TextWrapped($".NET：{Environment.Version}；输入 API 可用：{YesNo(input.NativeApiAvailable)}");
        ImGui.TextWrapped($"键盘布局：{input.KeyboardLayout}；IME：{input.ImeState}；游戏焦点：{YesNo(session.HasGameFocus)}");
        ImGui.TextWrapped($"Addon：{session.Detector.Status}");
        ImGui.TextWrapped(session.Status);
        ImGui.TextWrapped($"配置目录：{plugin.ConfigDirectory}");
    }

    private void DrawLog()
    {
        var session = plugin.DiagnosticsSession;
        if (session == null) { DrawUnavailable(); return; }
        var automatic = session.AutomaticDiagnostics;
        if (ImGui.Checkbox("自动保存小游戏诊断（仅本机）", ref automatic))
        {
            var value = automatic;
            session.Queue(() => session.SetAutomaticDiagnostics(value));
        }
        if (ImGui.Button("导出结构化 JSON 调试日志")) session.Queue(session.Export);
        ImGui.TextWrapped(session.Diagnostics.Exporting ? "正在后台导出…" : session.Diagnostics.LastExport);
        ImGui.TextWrapped("关键快照、事件与控制日志分区保留，合计最多600条。自动报告最多12份；手动导出单独保留。数据不上传。");
        if (ImGui.BeginChild("log", new Vector2(0, 0), true))
            foreach (var record in session.Diagnostics.Recent().TakeLast(80).Reverse())
                ImGui.TextWrapped($"{record.Time.ToUniversalTime():HH:mm:ss.fff} UTC [{record.Kind}] {LogSummary(record.Data)}");
        ImGui.EndChild();
    }

    private static void DrawUnavailable() => ImGui.TextWrapped("诊断暂不可用；不影响控制页原有功能开关。");
    private static string YesNo(bool value) => value ? "是" : "否";
    private static string StageText(int stage) => stage switch
    {
        0 => "等待词条或下一轮间隔",
        1 => "已打开输入，等待填入整词",
        2 => "已填入整词，等待 Enter 提交",
        3 => "已发送提交，等待冷却",
        _ => "未知阶段",
    };
    private static string LogSummary(object data)
    {
        var value = data is Detection.UiSnapshot snapshot
            ? $"{snapshot.Addon}: {snapshot.Texts.Count} texts, {snapshot.Values.Count} values {snapshot.Error}"
            : data?.ToString() ?? "";
        return value.Length > 500 ? value[..500] + "…" : value;
    }
}
