using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace KeyboundAuto.UI;

internal sealed class MainWindow : Window
{
    private readonly Plugin plugin;
    private string filter = "KTG";
    private string selectedAddon = "";

    public MainWindow(Plugin plugin) : base("KeyboundAuto — 魔光键影 0.2.1 功能版###KeyboundAuto")
    {
        this.plugin = plugin;
        Size = new Vector2(820, 650);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(640, 440),
            MaximumSize = new Vector2(float.MaxValue),
        };
    }

    public override void Draw()
    {
        ImGui.TextUnformatted("整词填入 · Enter 提交");
        if (!ImGui.BeginTabBar("tabs")) return;
        if (ImGui.BeginTabItem("整词辅助")) { DrawControl(); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem("高级 UI 观察")) { DrawProbe(); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem("跨平台诊断")) { DrawDiagnostics(); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem("本机日志")) { DrawLog(); ImGui.EndTabItem(); }
        ImGui.EndTabBar();
    }

    private void DrawControl()
    {
        var controller = plugin.Controller;
        var enabled = plugin.TypingRequested;
        if (ImGui.Checkbox("启用打字辅助", ref enabled))
        {
            var value = enabled;
            plugin.Queue(() => plugin.EnableTyping(value));
        }
        ImGui.SameLine();
        if (ImGui.Button("暂停")) plugin.Queue(() => plugin.Pause());
        ImGui.SameLine();
        if (ImGui.Button("继续")) plugin.Queue(() => plugin.Resume());
        ImGui.SameLine();
        if (ImGui.Button("停止")) plugin.Queue(() => { plugin.Stop(); });

        ImGui.TextWrapped(plugin.RuntimeStatus);
        ImGui.TextWrapped($"状态：{controller.State}；{controller.Status}");
        ImGui.TextWrapped($"当前词：{controller.CurrentWord ?? "等待词条"}");
        ImGui.TextUnformatted($"已发送提交：{controller.SubmissionAttempts} 次（不是命中数）");
        if (controller.LastSnapshot is { } state)
        {
            ImGui.TextWrapped($"输入框：{state.EvaluatedInputText}");
            ImGui.TextUnformatted($"游戏焦点：{YesNo(state.HasGameFocus)}；输入控件焦点：{YesNo(state.HasInputFocus)}");
            if (state.CompositionActive) ImGui.TextUnformatted("输入法正在组字；完成后点击“继续”。");
        }
        if (plugin.GameObservation is { } observation)
            ImGui.TextWrapped($"可见词条：{(observation.Candidates.IsEmpty ? "等待小游戏" : string.Join("、", observation.Candidates.Select(c => c.Text)))}");

        ImGui.Separator();
        var interval = plugin.Configuration.WordIntervalMs;
        if (ImGui.SliderInt("整词间隔（毫秒）", ref interval, 200, 10_000))
        {
            var value = interval;
            plugin.Queue(() => { plugin.Configuration.WordIntervalMs = value; plugin.SaveSettings(); });
        }
        var fluctuation = plugin.Configuration.IntervalFluctuationPercent;
        if (ImGui.SliderInt("间隔浮动（%）", ref fluctuation, 0, 100))
        {
            var value = fluctuation;
            plugin.Queue(() => { plugin.Configuration.IntervalFluctuationPercent = value; plugin.SaveSettings(); });
        }
        if (!string.IsNullOrWhiteSpace(plugin.MigrationStatus)) ImGui.TextWrapped(plugin.MigrationStatus);

        ImGui.Separator();
        var antiAfk = plugin.Configuration.AntiAfkEnabled;
        if (ImGui.Checkbox("防暂离", ref antiAfk))
        {
            var value = antiAfk;
            plugin.Queue(() => plugin.SetAntiAfk(value));
        }
        if (antiAfk)
        {
            var seconds = plugin.Configuration.AntiAfkIntervalSeconds;
            if (ImGui.SliderInt("防暂离间隔（秒）", ref seconds, 15, 600))
            {
                var value = seconds;
                plugin.Queue(() => { plugin.Configuration.AntiAfkIntervalSeconds = value; plugin.SaveSettings(); });
            }
        }
        var duty = plugin.Configuration.AutoDutyEnabled;
        if (ImGui.Checkbox("自动排本", ref duty))
        {
            var value = duty;
            plugin.Queue(() => plugin.SetAutoDuty(value));
        }
        ImGui.TextWrapped(plugin.DutyStatus);
        if (plugin.SecondaryPaused) ImGui.TextUnformatted("防暂离与自动排本已暂停；点击“继续”恢复。");

        ImGui.Separator();
        ImGui.TextWrapped(plugin.BackendStatus);
        ImGui.TextWrapped("游戏失去前台焦点时会暂停。每次重新加载插件后，需重新启用打字辅助。");
    }

    private void DrawProbe()
    {
        if (ImGui.Button("查看魔光键影 UI"))
        { filter = "KTG"; plugin.Queue(plugin.StartKeyboundProbe); }
        ImGui.TextWrapped(plugin.Detector.Status);
        ImGui.TextWrapped("此页供查看当前节点与读取状态；正常使用无需手动采集或导出。");
        if (ImGui.InputText("Addon 名称过滤", ref filter, 128))
        {
            var value = filter;
            plugin.Queue(() => plugin.Detector.Filter = value);
        }
        ImGui.TextUnformatted($"当前过滤：{plugin.Detector.Filter}");
        if (ImGui.BeginCombo("Addon", selectedAddon))
        {
            foreach (var name in plugin.Detector.Names)
                if (ImGui.Selectable(name, name == selectedAddon)) selectedAddon = name;
            ImGui.EndCombo();
        }
        var data = plugin.Detector.Find(selectedAddon);
        if (data is null) { ImGui.TextUnformatted("选择一个已捕获的 Addon 查看。"); return; }
        ImGui.TextUnformatted($"{data.Addon} / Id {data.AddonId} / 世代 {data.Generation} / 可见 {YesNo(data.Visible)}");
        ImGui.TextUnformatted($"采样 {data.ObservedAt.ToUniversalTime():HH:mm:ss.fff} UTC / 截断 {YesNo(data.Truncated)}");
        ImGui.TextUnformatted($"来源：{data.SourceEvent}");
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
        var runtime = plugin.Diagnostics.Runtime;
        var input = plugin.RuntimeInput;
        ImGui.TextWrapped(plugin.RuntimeStatus);
        ImGui.TextWrapped(plugin.BackendStatus);
        ImGui.TextWrapped($"宿主：{input.RuntimeOs} / {input.Architecture}；进程 {input.ProcessName}");
        ImGui.TextWrapped($"Wine：{input.IsWine} / {input.WineVersion}");
        ImGui.TextWrapped("macOS 通过 Wine 运行时，插件宿主会显示 Windows / X64。");
        ImGui.TextWrapped($"游戏：{runtime.GameVersion}；区服 {runtime.Region}；语言 {runtime.ClientLanguage}");
        ImGui.TextWrapped($"Dalamud：{runtime.DalamudVersion} / {runtime.DalamudMvid}");
        ImGui.TextWrapped($"ClientStructs：{runtime.ClientStructsVersion} / {runtime.ClientStructsMvid}");
        ImGui.TextWrapped($".NET：{Environment.Version}；输入 API：{YesNo(input.NativeApiAvailable)}");
        ImGui.TextWrapped($"键盘布局：{input.KeyboardLayout}；IME：{input.ImeState}；游戏焦点：{YesNo(plugin.HasGameFocus)}");
        ImGui.TextWrapped($"配置目录：{plugin.ConfigDirectory}");
    }

    private void DrawLog()
    {
        var automatic = plugin.Configuration.AutomaticDiagnostics;
        if (ImGui.Checkbox("自动保存小游戏诊断（仅本机）", ref automatic))
        {
            var value = automatic;
            plugin.Queue(() => plugin.SetAutomaticDiagnostics(value));
        }
        if (ImGui.Button("导出本机 JSON 日志")) plugin.Queue(plugin.Export);
        ImGui.TextWrapped(plugin.Diagnostics.Exporting ? "正在后台导出…" : plugin.Diagnostics.LastExport);
        ImGui.TextWrapped("日志自动保存在本机，不上传；自动报告最多保留12份，手动导出单独保留。");
        if (ImGui.BeginChild("log", new Vector2(0, 0), true))
            foreach (var record in plugin.Diagnostics.Recent().TakeLast(80).Reverse())
                ImGui.TextWrapped($"{record.Time.ToUniversalTime():HH:mm:ss.fff} UTC [{record.Kind}] {LogSummary(record.Data)}");
        ImGui.EndChild();
    }

    private static string YesNo(bool value) => value ? "是" : "否";

    private static string LogSummary(object data)
    {
        var value = data is Detection.UiSnapshot snapshot
            ? $"{snapshot.Addon}: {snapshot.Texts.Count} texts, {snapshot.Values.Count} values {snapshot.Error}"
            : data.ToString() ?? "";
        return value.Length > 500 ? value[..500] + "…" : value;
    }
}
