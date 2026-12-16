using System.Collections.Concurrent;
using System.Text.Json;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using KeyboundAuto.Automation;
using KeyboundAuto.Detection;
using KeyboundAuto.Diagnostics;
using KeyboundAuto.Input;
using KeyboundAuto.Reading;

namespace KeyboundAuto;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle Lifecycle { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IKeyState KeyState { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static ITargetManager TargetManager { get; private set; } = null!;
    [PluginService] internal static IPartyList PartyList { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly ConcurrentQueue<Action> actions = new();
    private readonly object executionLock = new();
    private readonly WindowSystem windows = new("KeyboundAuto");
    private readonly Win32InputApi runtimeApi = new();
    private readonly AutomaticReportState automaticReports = new();
    private readonly KeyObservationService keyObservation;
    private readonly AutoDutyController duty;
    private readonly List<Action> pendingStarts = [];
    private DateTimeOffset pendingSince;
    private DateTimeOffset? competitorAbsentSince;
    private DateTimeOffset nextAntiAfk;
    private WordFillStage lastState;
    private bool pendingTyping;
    private bool probeRequested;
    private bool disposed;

    internal Configuration Configuration { get; }
    internal DiagnosticService Diagnostics { get; }
    internal AddonDetector Detector { get; }
    internal KeyboundObservationReader ObservationReader { get; }
    internal KeyboundObservation? GameObservation { get; private set; }
    internal KeyboundGameInput GameInput { get; }
    internal WordFillController Controller { get; }
    internal string ConfigDirectory { get; }
    internal string RuntimeStatus { get; private set; } = "整词辅助已准备；每次加载默认关闭";
    internal string MigrationStatus { get; private set; } = "";
    internal bool SecondaryPaused { get; private set; } = true;
    internal bool TypingRequested => pendingTyping || Controller.Enabled;
    internal InputRuntimeDiagnostics RuntimeInput => runtimeApi.Diagnose();
    internal bool HasGameFocus => GameInput.IsGameFocused;
    internal string BackendStatus => GameInput.LastStatus;
    internal string DutyStatus => duty.Status;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new();
        ConfigDirectory = PluginInterface.GetPluginConfigDirectory();
        MigrateTiming();
        Diagnostics = new(Configuration.Region, ClientState.ClientLanguage.ToString());
        Detector = new(Lifecycle, GameGui, Diagnostics) { Filter = "KTG" };
        ObservationReader = new(Detector, Diagnostics.Runtime);
        GameInput = new(GameGui, Framework, () => PluginInterface.UiBuilder.WindowHandlePtr, () => GameObservation, Diagnostics.Runtime);
        Controller = new(GameInput);
        Controller.Configure(Configuration.WordIntervalMs, Configuration.IntervalFluctuationPercent);
        duty = new(GameGui, ObjectTable, TargetManager, PartyList, ClientState, Framework,
            () => GameInput.IsGameFocused, () => GameInput.TryInteract(out _),
            message => { Diagnostics.Record("duty-state", new { Status = message }); Log.Information("{Status}", message); });
        keyObservation = new(KeyState, Diagnostics, () => GameInput.IsGameFocused);
        windows.AddWindow(new UI.MainWindow(this));
        Commands.AddHandler("/keyboundauto", new CommandInfo(OnCommand)
        { HelpMessage = "打开魔光键影辅助；start 启用，pause 暂停，resume 继续，stop 停止，export 导出诊断。" });
        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += Open;
        PluginInterface.UiBuilder.OpenConfigUi += Open;
        Framework.Update += OnUpdate;
        nextAntiAfk = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(Configuration.AntiAfkIntervalSeconds);
        ConfigureProbe();
        Diagnostics.Record("plugin-loaded", new { Version = "0.2.1", AutomaticInput = false, MigrationStatus, Diagnostics.Runtime });
        Log.Information("KeyboundAuto 0.2.1 loaded. Whole-word buffer fill + Enter workflow ready; typing OFF until explicit start.");
        SaveSettings();
    }

    internal void Queue(Action action) { if (!disposed) actions.Enqueue(action); }
    internal void Open() { foreach (var window in windows.Windows) window.IsOpen = true; }
    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "start": Queue(() => EnableTyping(true)); break;
            case "stop": Queue(() => Stop()); break;
            case "pause": Queue(Pause); break;
            case "resume": Queue(Resume); break;
            case "probe": Queue(StartKeyboundProbe); break;
            case "export": Queue(Export); break;
            default: Open(); break;
        }
    }

    internal void EnableTyping(bool enabled)
    {
        if (!enabled) { Stop(); return; }
        pendingTyping = true;
        RequestExclusiveStart(() =>
        {
            pendingTyping = false;
            SecondaryPaused = false;
            Controller.Configure(Configuration.WordIntervalMs, Configuration.IntervalFluctuationPercent);
            Controller.Enable();
            ConfigureProbe();
            RuntimeStatus = "整词辅助已启用";
        });
    }

    private bool KeyKingLoaded => PluginInterface.InstalledPlugins.Any(p =>
        p.InternalName.Equals("KeyKing", StringComparison.OrdinalIgnoreCase) && p.IsLoaded);

    private void RequestExclusiveStart(Action start)
    {
        if (!KeyKingLoaded && pendingStarts.Count == 0) { start(); return; }
        SecondaryPaused = true;
        if (pendingStarts.Count == 0)
        {
            pendingSince = DateTimeOffset.UtcNow;
            competitorAbsentSince = null;
            if (!Commands.ProcessCommand("/xldisableplugin KeyKing"))
            { pendingTyping = false; RuntimeStatus = "请先在卫月停用 Key King，再启用本插件"; return; }
        }
        pendingStarts.Add(start);
        RuntimeStatus = "正在停用 Key King，完成后启用本插件，避免同时发送输入";
    }

    private void FinishPendingStarts(DateTimeOffset now)
    {
        if (pendingStarts.Count == 0) return;
        if (now - pendingSince > TimeSpan.FromSeconds(5))
        { pendingStarts.Clear(); pendingTyping = false; RuntimeStatus = "停用 Key King 尚未完成；请检查卫月插件列表后重新启用"; return; }
        if (KeyKingLoaded) { competitorAbsentSince = null; return; }
        competitorAbsentSince ??= now;
        if (now - competitorAbsentSince < TimeSpan.FromMilliseconds(300)) return;
        var starts = pendingStarts.ToArray(); pendingStarts.Clear();
        foreach (var start in starts) start();
    }

    internal bool Stop()
    {
        pendingStarts.Clear(); pendingTyping = false; SecondaryPaused = true;
        Controller.Stop(); duty.Stop(); ConfigureProbe();
        RuntimeStatus = "自动操作已停止；待发动作已取消";
        return Controller.State != WordFillStage.Error;
    }
    internal void Pause()
    {
        pendingStarts.Clear(); pendingTyping = false;
        Controller.Pause(); duty.Stop(); SecondaryPaused = true; RuntimeStatus = "自动操作已暂停";
    }
    internal void Resume() => RequestExclusiveStart(() =>
    {
        SecondaryPaused = false;
        if (Controller.State == WordFillStage.Paused) Controller.Resume();
        ConfigureProbe(); RuntimeStatus = "已恢复先前启用的自动操作";
    });
    internal void SetAntiAfk(bool enabled)
    {
        Configuration.AntiAfkEnabled = enabled;
        if (enabled) RequestExclusiveStart(() => { SecondaryPaused = false; nextAntiAfk = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(Configuration.AntiAfkIntervalSeconds); });
        SaveSettings();
    }
    internal void SetAutoDuty(bool enabled)
    {
        Configuration.AutoDutyEnabled = enabled;
        if (enabled) RequestExclusiveStart(() => SecondaryPaused = false); else duty.Stop();
        SaveSettings();
    }
    internal void SaveSettings()
    {
        Configuration.WordIntervalMs = Math.Clamp(Configuration.WordIntervalMs, 200, 10_000);
        Configuration.IntervalFluctuationPercent = Math.Clamp(Configuration.IntervalFluctuationPercent, 0, 100);
        Configuration.AntiAfkIntervalSeconds = Math.Clamp(Configuration.AntiAfkIntervalSeconds, 15, 600);
        Controller.Configure(Configuration.WordIntervalMs, Configuration.IntervalFluctuationPercent);
        PluginInterface.SavePluginConfig(Configuration);
    }
    internal void SetAutomaticDiagnostics(bool enabled) { Configuration.AutomaticDiagnostics = enabled; ConfigureProbe(); SaveSettings(); }
    internal void StartKeyboundProbe() { Detector.Filter = "KTG"; Detector.Configure(true, ""); probeRequested = true; }
    private void ConfigureProbe()
    {
        var desired = Configuration.AutomaticDiagnostics || Controller.Enabled;
        if (desired == probeRequested) return;
        probeRequested = desired; Detector.Filter = "KTG"; Detector.Configure(desired, "");
    }

    private void OnUpdate(IFramework framework)
    {
        lock (executionLock)
        {
            if (disposed) return;
            Detector.BeginFrame();
            try
            {
                for (var i = 0; i < 16 && actions.TryDequeue(out var action); ++i) action();
                GameInput.Update();
                FinishPendingStarts(DateTimeOffset.UtcNow);
                if (KeyKingLoaded && (Controller.Enabled || (!SecondaryPaused && (Configuration.AntiAfkEnabled || Configuration.AutoDutyEnabled))))
                { Stop(); RuntimeStatus = "Key King 已启动，本插件已停止自动操作"; }
                GameObservation = ObservationReader.Read();
                Controller.Tick();
                var now = DateTimeOffset.UtcNow;
                var wordBusy = Controller.State is WordFillStage.OpeningInput or WordFillStage.WaitingToSubmit or WordFillStage.Cooldown;
                duty.Update(Configuration.AutoDutyEnabled && !SecondaryPaused && !wordBusy && !GameInput.IsBusy, now);
                if (Controller.LastSnapshot?.IsActive == true || wordBusy)
                    nextAntiAfk = now + TimeSpan.FromSeconds(Configuration.AntiAfkIntervalSeconds);
                else if (Configuration.AntiAfkEnabled && ClientState.IsLoggedIn && !SecondaryPaused && !GameInput.IsBusy && !duty.IsBusy && now >= nextAntiAfk)
                {
                    if (GameInput.TryAntiAfk(out _)) nextAntiAfk = now + TimeSpan.FromSeconds(Configuration.AntiAfkIntervalSeconds);
                    else nextAntiAfk = now + TimeSpan.FromSeconds(1);
                }
                keyObservation.Update(Detector.ProbeEnabled ? Detector.Find("KTGInput") : null, now);
                if (lastState != Controller.State)
                {
                    lastState = Controller.State;
                    Diagnostics.Record("automation-state", new { State = lastState.ToString(), Controller.Status, Controller.CurrentWord, Controller.SubmissionAttempts });
                }
                ConfigureProbe();
            }
            catch (Exception ex)
            {
                Stop(); Diagnostics.Record("framework-error", new { Error = ex.ToString() });
                Log.Error(ex, "KeyboundAuto stopped after an update exception.");
            }
            SaveAutomaticDiagnostics(DateTimeOffset.UtcNow);
        }
    }

    private object ExportSnapshot(bool automatic) => new
    {
        CaptureVersion = "0.2.1", Backend = RuntimeInput, BackendStatus,
        State = Controller.State.ToString(), Controller.Status, Controller.CurrentWord, Controller.SubmissionAttempts,
        LastGameState = Controller.LastSnapshot, Observation = GameObservation,
        DutyStatus, SecondaryPaused, RuntimeStatus, MigrationStatus,
        Probe = new { Detector.ProbeEnabled, Detector.Filter, Detector.EventStatistics },
        Addons = automatic ? Detector.Snapshots.Where(s => s.Addon.Contains("KTG", StringComparison.OrdinalIgnoreCase)).ToArray() : Detector.Snapshots,
    };
    internal void Export() => Diagnostics.Export(Path.Combine(ConfigDirectory, "exports"), ExportSnapshot(false));
    private void SaveAutomaticDiagnostics(DateTimeOffset now)
    {
        var active = Detector.ProbeEnabled && Detector.Snapshots.Any(s => s.Addon.Contains("KTG", StringComparison.OrdinalIgnoreCase)
            && s.Visible && s.ObservedAt <= now && now - s.ObservedAt <= TimeSpan.FromMilliseconds(500));
        automaticReports.Observe(Configuration.AutomaticDiagnostics, active, Diagnostics.FaultRevision, now);
        if (!automaticReports.ShouldStart(now)) return;
        if (Diagnostics.Exporting) { automaticReports.DeferBusy(now); return; }
        try
        {
            var ticket = Diagnostics.BeginExport(Path.Combine(ConfigDirectory, "exports"), ExportSnapshot(true), true);
            if (ticket == null) automaticReports.DeferBusy(now); else automaticReports.Track(ticket);
        }
        catch (Exception ex) { automaticReports.DeferFailure(now); Diagnostics.Record("auto-snapshot-error", new { Error = ex.ToString() }); }
    }

    private void MigrateTiming()
    {
        if (!Configuration.KeyKingTimingImported)
        {
            try
            {
                var parent = Directory.GetParent(ConfigDirectory)?.FullName;
                var path = parent == null ? "" : Path.Combine(parent, "KeyKing.json");
                if (File.Exists(path))
                {
                    using var json = JsonDocument.Parse(File.ReadAllText(path));
                    if (json.RootElement.TryGetProperty("Interval", out var interval) && interval.TryGetInt32(out var ms)) Configuration.WordIntervalMs = Math.Clamp(ms, 200, 10_000);
                    if (json.RootElement.TryGetProperty("IntervalFluctuation", out var fluct) && fluct.TryGetInt32(out var pct)) Configuration.IntervalFluctuationPercent = Math.Clamp(pct, 0, 100);
                    MigrationStatus = $"已迁入 Key King 间隔：{Configuration.WordIntervalMs} 毫秒，浮动 {Configuration.IntervalFluctuationPercent}%";
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            { MigrationStatus = "未能读取 Key King 设置，使用当前整词间隔"; }
            Configuration.KeyKingTimingImported = true;
        }
        Configuration.Version = 2;
        Configuration.WordIntervalMs = Math.Clamp(Configuration.WordIntervalMs, 200, 10_000);
        Configuration.IntervalFluctuationPercent = Math.Clamp(Configuration.IntervalFluctuationPercent, 0, 100);
        Configuration.AntiAfkIntervalSeconds = Math.Clamp(Configuration.AntiAfkIntervalSeconds, 15, 600);
    }

    public void Dispose()
    {
        lock (executionLock)
        {
            disposed = true; Framework.Update -= OnUpdate;
            var cleaned = Stop(); duty.Dispose(); Detector.Dispose();
            PluginInterface.UiBuilder.Draw -= windows.Draw;
            PluginInterface.UiBuilder.OpenMainUi -= Open;
            PluginInterface.UiBuilder.OpenConfigUi -= Open;
            Commands.RemoveHandler("/keyboundauto"); windows.RemoveAllWindows();
            PluginInterface.SavePluginConfig(Configuration);
            if (cleaned) Log.Information("KeyboundAuto unloaded; pending input cancelled.");
            else Log.Warning("KeyboundAuto unloaded after input cleanup failure; retain the diagnostic log.");
        }
    }
}
