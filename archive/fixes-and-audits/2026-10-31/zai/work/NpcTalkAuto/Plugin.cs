using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Chat;
using Dalamud.Game.Command;
using Dalamud.Memory;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using NpcTalkAuto.Core;
using Lumina.Excel.Sheets;
using GameFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace NpcTalkAuto;

public sealed class Plugin : IDalamudPlugin
{
    private static readonly string[] ChoiceAddons = ["CutSceneSelectString", "SelectString", "SelectIconString"];
    private static readonly string[] NonChoiceBlockers =
        ["SelectYesno", "JournalAccept", "JournalResult", "Request", "InputString",
         "Shop", "ShopExchangeItem", "ShopExchangeCurrency", "InclusionShop", "CollectablesShop",
         "TalkAutoMessageSetting", "TalkAutoMessageSelector"];
    private static readonly string[] BlockingAddons =
        [.. ChoiceAddons, .. NonChoiceBlockers];
    private readonly Configuration configuration;
    private readonly string configurationPath;
    private readonly bool originalCutsceneUiHide;
    private readonly DialogueAdvanceScheduler talkScheduler = new();
    private readonly ChoiceScheduler choiceScheduler = new();
    private readonly ConfirmationScheduler confirmationScheduler = new();
    private readonly NativeCutsceneAutoPlay cutsceneAutoPlay;
    private readonly ICallGateSubscriber<bool> questIsRunning;
    private readonly ICallGateSubscriber<QuestStepSnapshot?> questStep;
    private readonly QuestDialogueHints questHints = new();
    private readonly Dictionary<string, long> revisions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> popupGenerations = new(StringComparer.Ordinal);
    private string? lastChoiceAddon;
    private HashSet<string>? questTitles;
    private bool windowOpen = true;
    private bool editingSettings;
    private double settingsObservedAt = double.NaN;
    private bool disposed;
    private bool? lastCutsceneContext;
    private bool? lastBackgroundState;
    private double nextBackgroundDiagnosticAt;
    private double lastBackgroundDiagnosticAt;
    private string lastBackgroundDiagnostic = string.Empty;
    private string status = "等待对话";
    private int dialogueAdvances;
    private int choicesSelected;
    private int confirmationsAccepted;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Services>();
        if (Services.Commands.Commands.ContainsKey("/npctalk"))
            throw new InvalidOperationException("NPC 对话扩展已经加载，请勿同时启用独立版和 TextAdvance 扩展版。");
        var root = pluginInterface.ConfigDirectory.Parent
            ?? throw new InvalidOperationException("Plugin configuration directory is unavailable.");
        configurationPath = Path.Combine(root.FullName, "NpcTalkAuto.json");
        try
        {
            configuration = File.Exists(configurationPath)
                ? JsonSerializer.Deserialize<Configuration>(File.ReadAllText(configurationPath)) ?? new Configuration()
                : new Configuration();
        }
        catch (Exception ex)
        {
            Services.Log.Warning(ex, "Could not read NPC dialogue configuration; using defaults");
            configuration = new Configuration();
        }
        configuration.Normalize();
        questIsRunning = pluginInterface.GetIpcSubscriber<bool>("Questionable.IsRunning");
        questStep = pluginInterface.GetIpcSubscriber<QuestStepSnapshot?>("Questionable.GetCurrentStepData");
        cutsceneAutoPlay = new NativeCutsceneAutoPlay();
        if (!cutsceneAutoPlay.IsAvailable) configuration.SetCutsceneEnabled(false);
        originalCutsceneUiHide = pluginInterface.UiBuilder.DisableCutsceneUiHide;
        pluginInterface.UiBuilder.DisableCutsceneUiHide = configuration.ShowDuringCutscenes;
        Services.Commands.AddHandler("/npctalk", new CommandInfo(OnCommand)
        {
            HelpMessage = "打开 NPC 对话自动播放设置；on/off 开关全部自动功能；delay 1.5 调整间隔（秒）。",
        });
        foreach (var addon in ChoiceAddons.Prepend("Talk").Append("SelectYesno"))
        {
            Services.AddonLifecycle.RegisterListener(AddonEvent.PostSetup, addon, OnAddonChanged);
            Services.AddonLifecycle.RegisterListener(AddonEvent.PostRefresh, addon, OnAddonChanged);
            Services.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, addon, OnAddonChanged);
        }
        Services.PluginInterface.UiBuilder.Draw += Draw;
        Services.PluginInterface.UiBuilder.OpenConfigUi += OpenWindow;
        Services.PluginInterface.UiBuilder.OpenMainUi += OpenWindow;
        Services.Framework.Update += OnUpdate;
        Services.Chat.ChatMessage += OnChatMessage;
        Save();
        Services.Log.Information("NpcTalkAuto 0.1.8 loaded; interval={Interval}s, NPC={Npc}, cutscene={Cutscene}, native control={Native}, quest decision bridge=true",
            configuration.IntervalSeconds, configuration.NpcEnabled, configuration.CutsceneEnabled, cutsceneAutoPlay.IsAvailable);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Services.Framework.Update -= OnUpdate;
        Services.Chat.ChatMessage -= OnChatMessage;
        Services.PluginInterface.UiBuilder.Draw -= Draw;
        Services.PluginInterface.UiBuilder.OpenConfigUi -= OpenWindow;
        Services.PluginInterface.UiBuilder.OpenMainUi -= OpenWindow;
        Services.AddonLifecycle.UnregisterListener(OnAddonChanged);
        Services.Commands.RemoveHandler("/npctalk");
        Services.PluginInterface.UiBuilder.DisableCutsceneUiHide = originalCutsceneUiHide;
        ResetTimers();
        questHints.Clear();
    }

    private void OnAddonChanged(AddonEvent type, AddonArgs args)
    {
        // Each fresh page or popup is distinct, including consecutive identical lines.
        revisions[args.AddonName] = revisions.GetValueOrDefault(args.AddonName) + 1;
        if (type != AddonEvent.PostRefresh)
            popupGenerations[args.AddonName] = popupGenerations.GetValueOrDefault(args.AddonName) + 1;
        if (type == AddonEvent.PostSetup && ChoiceAddons.Contains(args.AddonName)) lastChoiceAddon = args.AddonName;
    }

    private string QuestScope()
    {
        try
        {
            if (!Services.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "Questionable" && p.IsLoaded) ||
                !questIsRunning.InvokeFunc()) return string.Empty;
            var step = questStep.InvokeFunc();
            return string.IsNullOrEmpty(step?.QuestId) ? string.Empty :
                $"{step.QuestId}:{step.Sequence}:{step.Step}:{step.InteractionType}:{step.TerritoryId}";
        }
        catch { return string.Empty; }
    }

    private unsafe string PopupKey(string name, AtkUnitBase* addon) => addon == null ? string.Empty :
        $"{name}:{(nint)addon:X}:{popupGenerations.GetValueOrDefault(name)}";

    private unsafe void OnChatMessage(IHandleableChatMessage message)
    {
        try
        {
            if (disposed || !Services.Framework.IsInFrameworkUpdateThread ||
                message.LogKind != Services.PluginInterface.GeneralChatType ||
                !string.IsNullOrWhiteSpace(message.Sender.TextValue)) return;
            var plugin = Services.PluginInterface.InstalledPlugins.FirstOrDefault(p => p.InternalName == "Questionable" && p.IsLoaded);
            if (plugin == null || !QuestDialogueHint.TryParse(message.Message.TextValue, $"QST v{plugin.Version}", out var hint) || hint == null) return;
            var scope = QuestScope();
            if (string.IsNullOrEmpty(scope)) return;
            var name = FindHintAddon(hint);
            if (name == null) return;
            var addon = Services.GameGui.GetAddonByName<AtkUnitBase>(name);
            if (addon == null) return;
            // Capture before readiness: QST can print its answer during PostSetup.
            // The full prompt and selectable target are verified once ready.
            questHints.Remember(hint, scope, PopupKey(name, addon), Now);
            Services.Log.Information("Captured quest {Kind} decision for {Addon}", hint.Kind, name);
        }
        catch (Exception ex) { Services.Log.Warning(ex, "Could not capture quest dialogue decision"); }
    }

    private unsafe string? FindHintAddon(QuestDialogueHint hint)
    {
        if (hint.Kind == QuestAnswerKind.YesNo)
            return Services.GameGui.GetAddonByName<AtkUnitBase>("SelectYesno") != null ? "SelectYesno" : null;
        var visible = new List<string>();
        foreach (var name in ChoiceAddons)
        {
            var addon = Services.GameGui.GetAddonByName<AtkUnitBase>(name);
            if (addon == null || !addon->IsVisible) continue;
            visible.Add(name);
            var snapshot = ReadChoice(name, addon);
            if (snapshot != null && snapshot.Prompt.Trim() == hint.Prompt.Trim() &&
                FindUniqueAnswer(snapshot.Labels, hint.Answer) >= 0) return name;
        }
        if (lastChoiceAddon != null && visible.Contains(lastChoiceAddon)) return lastChoiceAddon;
        if (visible.Count == 1) return visible[0];
        return lastChoiceAddon != null && Services.GameGui.GetAddonByName<AtkUnitBase>(lastChoiceAddon) != null
            ? lastChoiceAddon : null;
    }

    private unsafe QuestDialogueHint? CurrentQuestHint(string name, AtkUnitBase* addon, string prompt, string scope)
    {
        return questHints.TryGet(scope, PopupKey(name, addon), prompt, Now, out var hint) ? hint : null;
    }

    private static int FindUniqueAnswer(IReadOnlyList<string> labels, string? answer)
    {
        if (string.IsNullOrEmpty(answer)) return -1;
        var found = -1;
        for (var i = 0; i < labels.Count; i++)
        {
            if (!string.Equals(labels[i].Trim(), answer.Trim(), StringComparison.Ordinal)) continue;
            if (found >= 0) return -1;
            found = i;
        }
        return found;
    }

    private void OnCommand(string command, string arguments)
    {
        var parts = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) { windowOpen = true; return; }
        if (parts[0].Equals("on", StringComparison.OrdinalIgnoreCase) || parts[0].Equals("off", StringComparison.OrdinalIgnoreCase))
        {
            var enabled = parts[0].Equals("on", StringComparison.OrdinalIgnoreCase);
            configuration.SetAutomationEnabled(enabled);
            if (!cutsceneAutoPlay.IsAvailable) configuration.SetCutsceneEnabled(false);
            ResetTimers();
            Save();
            Services.Chat.Print($"NPC 对话自动播放：{(enabled ? "已开启" : "已关闭")}。");
            return;
        }
        if (parts.Length == 2 && parts[0].Equals("delay", StringComparison.OrdinalIgnoreCase) &&
            float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var interval) &&
            float.IsFinite(interval) && interval is >= 0.1f and <= 60f)
        {
            configuration.IntervalSeconds = interval;
            ResetTimers();
            Save();
            Services.Chat.Print($"NPC 对话自动播放：间隔 {interval:0.##} 秒。");
            return;
        }
        Services.Chat.Print("用法：/npctalk、/npctalk on、/npctalk off、/npctalk delay 1.5（0.1–60 秒）。");
    }

    private void OpenWindow() => windowOpen = true;
    private void Save()
    {
        var temporary = configurationPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(configuration, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, configurationPath, overwrite: true);
    }
    private void ResetTimers() { talkScheduler.Reset(); choiceScheduler.Reset(); confirmationScheduler.Reset(); }
    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    private static unsafe bool IsGameInBackground
    {
        get
        {
            var game = GameFramework.Instance();
            return game != null && game->WindowInactive;
        }
    }
    private bool IsEditingSettings => SettingsEditingGate.ShouldBlock(
        windowOpen, editingSettings, IsGameInBackground, settingsObservedAt, Now);

    private void Draw()
    {
        editingSettings = false;
        settingsObservedAt = Now;
        if (!windowOpen) return;
        ImGui.SetNextWindowSize(new System.Numerics.Vector2(400, 0), ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(new System.Numerics.Vector2(320, 0), new System.Numerics.Vector2(600, 360));
        if (ImGui.Begin("自动对话###NpcTalkAuto", ref windowOpen, ImGuiWindowFlags.AlwaysAutoResize))
        {
            var interval = configuration.IntervalSeconds;
            var npcChanged = ImGui.Button($"普通对话：{(configuration.NpcEnabled ? "开" : "关")}###NpcEnabled");
            if (npcChanged) configuration.SetNpcEnabled(!configuration.NpcEnabled);
            ImGui.SameLine();
            ImGui.BeginDisabled(!cutsceneAutoPlay.IsAvailable);
            var cutsceneLabel = !cutsceneAutoPlay.IsAvailable ? "不可用" : configuration.CutsceneEnabled ? "开" : "关";
            var cutsceneChanged = ImGui.Button($"剧情动画：{cutsceneLabel}###CutsceneEnabled");
            if (cutsceneChanged) configuration.SetCutsceneEnabled(!configuration.CutsceneEnabled);
            ImGui.EndDisabled();
            ImGui.SetNextItemWidth(150);
            var intervalChanged = ImGui.InputFloat("间隔（秒）", ref interval, 0.5f, 0.5f, "%.2f");
            editingSettings = ImGui.IsItemActive();
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("普通对话和动画对话使用同一间隔。");
            if (npcChanged || cutsceneChanged || intervalChanged)
            {
                configuration.IntervalSeconds = interval;
                configuration.Normalize();
                ResetTimers();
                lastCutsceneContext = null;
                Save();
            }
            ImGui.Separator();
            ImGui.TextWrapped(status);
        }
        ImGui.End();
    }

    private unsafe void OnUpdate(IFramework framework)
    {
        if (disposed || !framework.IsInFrameworkUpdateThread) return;
        try
        {
            if (!Services.ClientState.IsLoggedIn)
            {
                ResetTimers();
                questHints.Clear();
                status = "等待登录";
                return;
            }
            var cutscene35 = Services.Condition[ConditionFlag.OccupiedInCutSceneEvent];
            var cutscene58 = Services.Condition[ConditionFlag.WatchingCutscene];
            var cutscene78 = Services.Condition[ConditionFlag.WatchingCutscene78];
            var inCutscene = cutscene35 || cutscene58 || cutscene78;
            var background = IsGameInBackground;
            if (lastBackgroundState != background)
            {
                lastBackgroundState = background;
                Services.Log.Information("Dialogue background mode: {Background}", background);
            }
            if (lastCutsceneContext != inCutscene)
            {
                ResetTimers();
                lastCutsceneContext = inCutscene;
            }
            // A visible confirmation always blocks the menus and Talk underneath,
            // including unsupported prompts and disabled confirmation automation.
            if (HandleConfirmation(inCutscene))
            {
                talkScheduler.Reset();
                choiceScheduler.Reset();
                return;
            }
            // Handle menus first, independently of the normal-text toggle. Never
            // advance a Talk window underneath a choice, including disabled menus.
            if (HandleChoice(inCutscene))
            {
                talkScheduler.Reset();
                return;
            }
            if (!(inCutscene ? configuration.CutsceneEnabled : configuration.NpcEnabled))
            {
                talkScheduler.Reset();
                status = "已关闭";
                return;
            }
            if (IsEditingSettings || BlockingAddons.Any(IsAddonVisible))
            {
                talkScheduler.Reset();
                status = IsEditingSettings ? "设置中，暂停操作" : "等待其他窗口关闭";
                return;
            }
            var talk = Services.GameGui.GetAddonByName<AtkUnitBase>("Talk");
            if (inCutscene && IsVisibleAndReady(talk))
            {
                var sync = DisableNativeAutoPlay();
                if (sync is PlaybackSyncResult.Waiting or PlaybackSyncResult.Failed)
                { talkScheduler.Reset(); return; }
                if (sync == PlaybackSyncResult.Changed) talkScheduler.Reset();
            }
            var identity = TalkIdentity(talk, inCutscene);
            var observation = new DialogueObservation(inCutscene, configuration.NpcEnabled,
                configuration.CutsceneEnabled, true, talk != null && talk->IsVisible,
                talk != null && talk->IsReady, false, identity, background);
            if (talkScheduler.ShouldAdvance(observation, Now, configuration.IntervalSeconds))
            {
                // No delayed pointer survives a frame; re-fetch and check immediately before native dispatch.
                var current = Services.GameGui.GetAddonByName<AtkUnitBase>("Talk");
                if (IsInCutscene() != inCutscene || IsEditingSettings || BlockingAddons.Any(IsAddonVisible) || !IsVisibleAndReady(current) ||
                    TalkIdentity(current, inCutscene) != identity) { talkScheduler.Reset(); return; }
                if (inCutscene && DisableNativeAutoPlay() != PlaybackSyncResult.Unchanged)
                { talkScheduler.Reset(); return; }
                if (ClickTalk(current))
                {
                    dialogueAdvances++;
                    status = talkScheduler.AttemptNumber > 1 ? "再次点击对话" : "已点击对话";
                    Services.Log.Information("Dispatched {Context} dialogue attempt {Attempt}; background={Background}; count={Count}",
                        inCutscene ? "cutscene" : "npc", talkScheduler.AttemptNumber, background, dialogueAdvances);
                }
                else
                {
                    talkScheduler.Reset();
                    status = "等待界面就绪";
                }
            }
            else status = string.IsNullOrEmpty(identity) ? "等待对话" :
                talkScheduler.RetryLimitReached ? "等待对话响应" : inCutscene ? "等待动画下一句" : "等待翻页";
        }
        catch (Exception ex)
        {
            configuration.SetAutomationEnabled(false);
            ResetTimers();
            Save();
            status = "发生错误，已关闭";
            Services.Log.Error(ex, "NpcTalkAuto paused after an error");
        }
        finally { TraceBackgroundState(); }
    }

    private unsafe void TraceBackgroundState()
    {
        try
        {
            var now = Now;
            if (disposed || !Services.ClientState.IsLoggedIn || !IsGameInBackground || now < nextBackgroundDiagnosticAt) return;
            nextBackgroundDiagnosticAt = now + 2;
            var visible = BlockingAddons.Where(IsAddonVisible).ToArray();
            var talk = Services.GameGui.GetAddonByName<AtkUnitBase>("Talk");
            var talkVisible = talk != null && talk->IsVisible;
            var talkReady = talk != null && talk->IsReady;
            var occupied = Services.Condition[ConditionFlag.OccupiedInQuestEvent];
            if (!talkVisible && visible.Length == 0 && !IsInCutscene() && !occupied) return;
            var state = $"{status}|talk={talk != null}/{talkVisible}/{talkReady}|event={occupied}|attempt={talkScheduler.AttemptNumber}|addons={string.Join(',', visible)}";
            if (state == lastBackgroundDiagnostic && now - lastBackgroundDiagnosticAt < 15) return;
            lastBackgroundDiagnostic = state;
            lastBackgroundDiagnosticAt = now;
            Services.Log.Information("Background dialogue state: {Status}; Talk present={Present}, visible={Visible}, ready={Ready}; quest event={Event}; attempt={Attempt}; blockers={Blockers}",
                status, talk != null, talkVisible, talkReady, occupied, talkScheduler.AttemptNumber, string.Join(',', visible));
        }
        catch (Exception ex) { Services.Log.Debug(ex, "Could not record background dialogue state"); }
    }

    private bool IsInCutscene() => Services.Condition[ConditionFlag.OccupiedInCutSceneEvent] ||
        Services.Condition[ConditionFlag.WatchingCutscene] || Services.Condition[ConditionFlag.WatchingCutscene78];

    private static unsafe bool IsVisibleAndReady(AtkUnitBase* addon) => addon != null && addon->IsReady && addon->IsVisible;
    private static unsafe bool IsAddonVisible(string name)
    {
        var addon = Services.GameGui.GetAddonByName<AtkUnitBase>(name);
        return addon != null && addon->IsVisible;
    }

    private unsafe string TalkIdentity(AtkUnitBase* talk, bool inCutscene)
    {
        if (!IsVisibleAndReady(talk)) return string.Empty;
        var text = string.Empty;
        var speaker = string.Empty;
        if (inCutscene)
        {
            var agent = AgentCutscene.Instance();
            if (agent != null)
            {
                text = agent->TalkText.ToString();
                speaker = agent->TalkName.ToString();
            }
        }
        if (string.IsNullOrWhiteSpace(text))
        {
            var ui = UIModule.Instance();
            if (ui == null) return string.Empty;
            text = ui->LastTalkText.ToString();
            speaker = ui->LastTalkName.ToString();
        }
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        return $"{(nint)talk:X}:{revisions.GetValueOrDefault("Talk")}:{speaker}:{text}";
    }

    private static unsafe bool ClickTalk(AtkUnitBase* talk)
    {
        var stage = AtkStage.Instance();
        if (stage == null) return false;
        // Same Talk event sequence used by the supplied, running TextAdvance build.
        var evt = new AtkEvent
        {
            Listener = (AtkEventListener*)talk,
            Target = &stage->AtkEventTarget,
            State = new AtkEventState { StateFlags = (AtkEventStateFlags)132 },
        };
        var data = new AtkEventData();
        talk->ReceiveEvent(AtkEventType.MouseDown, 0, &evt, &data);
        talk->ReceiveEvent(AtkEventType.MouseClick, 0, &evt, &data);
        talk->ReceiveEvent(AtkEventType.MouseUp, 0, &evt, &data);
        return true;
    }

    private unsafe bool HandleChoice(bool inCutscene)
    {
        foreach (var name in ChoiceAddons)
        {
            if (!inCutscene && name == "CutSceneSelectString") continue;
            var addon = Services.GameGui.GetAddonByName<AtkUnitBase>(name);
            if (addon == null || !addon->IsVisible) continue;
            var contextEnabled = inCutscene ? configuration.CutsceneEnabled : configuration.NpcEnabled;
            if (!contextEnabled || ChoiceBlocked())
            {
                choiceScheduler.Reset();
                status = contextEnabled ? "等待其他窗口关闭" : "已关闭";
                return true;
            }
            if (!addon->IsReady)
            {
                choiceScheduler.Reset();
                status = "等待选项就绪";
                return true;
            }
            if (!inCutscene && IsQuestSelectionMenu(name, addon))
            {
                choiceScheduler.Reset();
                status = "任务列表由主线插件处理";
                return true;
            }
            var snapshot = ReadChoice(name, addon);
            if (snapshot == null)
            {
                choiceScheduler.Reset();
                status = "等待选项可用";
                return true;
            }
            var scope = QuestScope();
            var hint = CurrentQuestHint(name, addon, snapshot.Prompt, scope);
            var scripted = hint?.Kind == QuestAnswerKind.List;
            var selected = scripted ? FindUniqueAnswer(snapshot.Labels, hint!.Answer) : 0;
            if (selected < 0 || snapshot.Disabled[selected] || string.IsNullOrWhiteSpace(snapshot.Labels[selected]))
            {
                choiceScheduler.Reset();
                status = "等待目标选项可用";
                return true;
            }
            var identity = snapshot.Identity + $":pick:{selected}:{scripted}";
            var observation = new ChoiceObservation(inCutscene, configuration.NpcEnabled,
                configuration.CutsceneEnabled, Services.ClientState.IsLoggedIn, true, false, name, identity, IsGameInBackground);
            if (choiceScheduler.ShouldSelect(observation, Now, configuration.IntervalSeconds))
            {
                var current = Services.GameGui.GetAddonByName<AtkUnitBase>(name);
                var fresh = ReadChoice(name, current);
                if (IsInCutscene() != inCutscene || ChoiceBlocked() || !IsVisibleAndReady(current) ||
                    (!inCutscene && IsQuestSelectionMenu(name, current)) || fresh == null ||
                    fresh.Identity != snapshot.Identity || fresh.Disabled[selected])
                { choiceScheduler.Reset(); return true; }
                if (scripted)
                {
                    var freshScope = QuestScope();
                    var freshHint = CurrentQuestHint(name, current, fresh.Prompt, freshScope);
                    if (freshScope != scope || freshHint != hint || FindUniqueAnswer(fresh.Labels, freshHint?.Answer) != selected)
                    { choiceScheduler.Reset(); return true; }
                }
                if (current->FireCallbackInt(selected))
                {
                    choicesSelected++;
                    status = scripted ? "已选择主线答案" : "已点击第一项";
                    Services.Log.Information("Selected {Source} {Context} choice {Index} in {Addon}; count={Count}",
                        scripted ? "quest" : "first", inCutscene ? "cutscene" : "npc", selected, name, choicesSelected);
                }
                else
                {
                    PauseContext(inCutscene);
                    ResetTimers();
                    Save();
                    status = "选择失败，已关闭";
                    Services.Log.Warning("First choice callback was not confirmed in {Addon}; auto-choice paused", name);
                }
            }
            else status = scripted ? "等待选择主线答案" : "等待选择第一项";
            return true;
        }
        choiceScheduler.Reset();
        return false;
    }

    private bool ChoiceBlocked() => IsEditingSettings || NonChoiceBlockers.Any(IsAddonVisible);

    private bool ConfirmationBlocked() => IsEditingSettings ||
        NonChoiceBlockers.Any(name => name != "SelectYesno" && IsAddonVisible(name));

    private unsafe bool HandleConfirmation(bool inCutscene)
    {
        var addon = Services.GameGui.GetAddonByName<AtkUnitBase>("SelectYesno");
        if (addon == null || !addon->IsVisible)
        {
            confirmationScheduler.Reset();
            return false;
        }
        var snapshot = ReadConfirmation(addon);
        var enabled = inCutscene ? configuration.CutsceneEnabled : configuration.NpcEnabled;
        var scope = QuestScope();
        var hint = CurrentQuestHint("SelectYesno", addon, snapshot.Prompt, scope);
        var scripted = hint?.Kind == QuestAnswerKind.YesNo;
        var yes = scripted ? hint!.Yes!.Value : true;
        var buttonEnabled = yes ? snapshot.YesEnabled : snapshot.NoEnabled;
        if (!enabled || ConfirmationBlocked() ||
            !(scripted || ConfirmationPolicy.IsSupportedPrompt(snapshot.Prompt)))
        {
            confirmationScheduler.Reset();
            status = !enabled ? "已关闭" :
                ConfirmationBlocked() ? "等待其他窗口关闭" : "此确认由主线插件或手动处理";
            return true;
        }
        var observation = new ConfirmationObservation(enabled,
            Services.ClientState.IsLoggedIn, true, addon->IsReady, buttonEnabled,
            false, snapshot.Prompt, snapshot.Identity + $":pick:{yes}:{scripted}", scripted, IsGameInBackground);
        if (confirmationScheduler.ShouldConfirm(observation, Now, configuration.IntervalSeconds))
        {
            // Re-read the live popup immediately before dispatch; never retain its
            // native pointers across frames or click a changed/disabled prompt.
            var current = Services.GameGui.GetAddonByName<AtkUnitBase>("SelectYesno");
            var fresh = ReadConfirmation(current);
            if (IsInCutscene() != inCutscene || ConfirmationBlocked() || !IsVisibleAndReady(current) ||
                !(yes ? fresh.YesEnabled : fresh.NoEnabled) || fresh.Identity != snapshot.Identity)
            { confirmationScheduler.Reset(); return true; }
            if (scripted)
            {
                var freshScope = QuestScope();
                if (freshScope != scope || CurrentQuestHint("SelectYesno", current, fresh.Prompt, freshScope) != hint)
                { confirmationScheduler.Reset(); return true; }
            }
            else if (!ConfirmationPolicy.IsSupportedPrompt(fresh.Prompt))
            { confirmationScheduler.Reset(); return true; }
            if (ClickConfirmation(current, yes))
            {
                confirmationsAccepted++;
                status = "已确认主线提示";
                Services.Log.Information("Confirmed {Source} SelectYesno answer {Answer}; count={Count}",
                    scripted ? "quest" : "known", yes ? "Yes" : "No", confirmationsAccepted);
            }
            else
            {
                PauseContext(inCutscene);
                ResetTimers();
                Save();
                status = "确认失败，已关闭";
                Services.Log.Warning("SelectYesno target-button event unavailable; confirmation paused");
            }
        }
        else status = buttonEnabled ? "等待确认主线提示" : "等待确认按钮就绪";
        return true;
    }

    private void PauseContext(bool inCutscene)
    {
        if (inCutscene) configuration.SetCutsceneEnabled(false);
        else configuration.SetNpcEnabled(false);
    }

    private PlaybackSyncResult DisableNativeAutoPlay()
    {
        if (!cutsceneAutoPlay.IsAvailable)
        {
            status = "动画控制不可用";
            return PlaybackSyncResult.Failed;
        }
        var result = cutsceneAutoPlay.Ensure(false);
        if (result == PlaybackSyncResult.Failed)
        {
            configuration.SetCutsceneEnabled(false);
            ResetTimers();
            Save();
            status = "动画控制失败，已关闭";
            Services.Log.Warning("Could not disable native text auto-advance; timed cutscene dialogue paused");
            return result;
        }
        if (result == PlaybackSyncResult.Changed)
            Services.Log.Information("Native text auto-advance disabled for timed cutscene dialogue");
        if (result == PlaybackSyncResult.Waiting) status = "等待动画对话就绪";
        return result;
    }

    private readonly record struct ConfirmationSnapshot(string Prompt, string Identity, bool YesEnabled, bool NoEnabled);

    private unsafe ConfirmationSnapshot ReadConfirmation(AtkUnitBase* addon)
    {
        if (!IsVisibleAndReady(addon)) return new(string.Empty, string.Empty, false, false);
        var popup = (AddonSelectYesno*)addon;
        if (popup->PromptText == null || popup->PromptText->NodeText.StringPtr.Value == null)
            return new(string.Empty, string.Empty, false, false);
        var prompt = MemoryHelper.ReadSeStringNullTerminated((nint)popup->PromptText->NodeText.StringPtr.Value).TextValue;
        var identity = $"SelectYesno:{(nint)addon:X}:{revisions.GetValueOrDefault("SelectYesno")}:{prompt}";
        return new(prompt, identity, IsButtonEnabled(popup->YesButton), IsButtonEnabled(popup->NoButton));
    }

    private static unsafe bool IsButtonEnabled(AtkComponentButton* button) =>
        button != null && button->OwnerNode != null && button->IsEnabled && button->OwnerNode->AtkResNode.IsVisible();

    private static unsafe bool ClickConfirmation(AtkUnitBase* addon, bool yes)
    {
        if (!IsVisibleAndReady(addon)) return false;
        var popup = (AddonSelectYesno*)addon;
        if (!IsButtonEnabled(yes ? popup->YesButton : popup->NoButton)) return false;
        // The installed Questionable YesNoChoiceHandler uses the same callback:
        // SelectYesno 0 = Yes, 1 = No. Never enable a disabled native button.
        return addon->FireCallbackInt(yes ? 0 : 1);
    }

    private unsafe bool IsQuestSelectionMenu(string name, AtkUnitBase* addon)
    {
        if (name != "SelectIconString") return false;
        var list = addon->GetComponentListById(3);
        if (list == null) return false;
        var count = list->GetItemCount();
        if (count is <= 0 or > 64) return false;
        // Recognize actual quest titles from the client's current-language sheet.
        // A prompt-less icon dialogue is not automatically treated as a quest menu.
        questTitles ??= Services.Data.GetExcelSheet<Quest>()
            .Select(quest => quest.Name.ExtractText().Trim())
            .Where(title => !string.IsNullOrWhiteSpace(title))
            .ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            var label = list->GetItemLabel(i);
            if (label.Value == null) continue;
            var text = MemoryHelper.ReadSeStringNullTerminated((nint)label.Value).TextValue.Trim();
            if (questTitles.Contains(text)) return true;
        }
        return false;
    }

    private sealed record ChoiceSnapshot(string Prompt, string[] Labels, bool[] Disabled, string Identity);

    private unsafe ChoiceSnapshot? ReadChoice(string name, AtkUnitBase* addon)
    {
        if (!IsVisibleAndReady(addon)) return null;
        var list = name == "CutSceneSelectString"
            ? ((AddonCutSceneSelectString*)addon)->OptionList : addon->GetComponentListById(3);
        if (list == null || !list->IsItemInteractionEnabled) return null;
        var count = list->GetItemCount();
        if (count is <= 0 or > 64) return null;
        var prompt = ReadChoicePrompt(name, addon);
        var identity = new StringBuilder($"{name}:{(nint)addon:X}:{revisions.GetValueOrDefault(name)}:{count}:{prompt}\u001e");
        var labels = new string[count];
        var disabled = new bool[count];
        for (var i = 0; i < count; i++)
        {
            var label = list->GetItemLabel(i);
            labels[i] = label.Value == null ? string.Empty : MemoryHelper.ReadSeStringNullTerminated((nint)label.Value).TextValue;
            disabled[i] = list->GetItemDisabledState(i);
            identity.Append(labels[i]).Append('\u001f');
        }
        return new(prompt, labels, disabled, identity.ToString());
    }

    private static unsafe string ReadChoicePrompt(string name, AtkUnitBase* addon)
    {
        var index = name == "SelectIconString" ? 3 : 2;
        if (addon->AtkValues == null || addon->AtkValuesCount <= index) return string.Empty;
        var value = addon->AtkValues[index];
        var type = value.Type & AtkValueType.TypeMask;
        if (type is not (AtkValueType.String or AtkValueType.ConstString) || value.String.Value == null) return string.Empty;
        return MemoryHelper.ReadSeStringNullTerminated((nint)value.String.Value).TextValue;
    }
}
