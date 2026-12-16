using NpcTalkAuto.Core;
using NpcTalkAuto;
using System.Text.Json;

var normal = new TalkObservation(true, true, true, true, false, false, false, false, "window:1/revision:1/text:hello");
var failures = 0;
var completed = 0;

Run("waits a full fixed interval and advances only once", () =>
{
    var s = new AdvanceScheduler();
    No(s.ShouldAdvance(normal, 0, 1));
    Near(s.RemainingSeconds(0), 1);
    No(s.ShouldAdvance(normal, 0.999, 1));
    Yes(s.ShouldAdvance(normal, 1, 1));
    Near(s.RemainingSeconds(1), 0);
    No(s.ShouldAdvance(normal, 1.001, 1));
    No(s.ShouldAdvance(normal, 100, 1));
    No(s.ShouldAdvance(normal, 101, 0.1));
});

Run("every unsafe gate prevents an overdue click and restarts the wait", () =>
{
    TalkObservation[] unsafeObservations =
    [
        normal with { Enabled = false }, normal with { LoggedIn = false },
        normal with { Visible = false }, normal with { Ready = false },
        normal with { Cutscene35 = true }, normal with { Cutscene58 = true },
        normal with { Cutscene78 = true }, normal with { Blocked = true },
        normal with { Identity = "" }, normal with { Identity = null! },
    ];
    foreach (var unsafeObservation in unsafeObservations)
    {
        var s = new AdvanceScheduler();
        No(s.ShouldAdvance(normal, 0, 1));
        No(s.ShouldAdvance(unsafeObservation, 1, 1));
        Near(s.RemainingSeconds(1), 0);
        No(s.ShouldAdvance(normal, 1.1, 1));
        No(s.ShouldAdvance(normal, 2, 1));
        Yes(s.ShouldAdvance(normal, 2.1, 1));
    }
});

Run("changing text starts a fresh interval instead of using the old deadline", () =>
{
    var s = new AdvanceScheduler();
    var next = normal with { Identity = "window:1/revision:2/text:next" };
    No(s.ShouldAdvance(normal, 0, 1));
    No(s.ShouldAdvance(next, 0.9, 1));
    No(s.ShouldAdvance(next, 1, 1));
    Yes(s.ShouldAdvance(next, 1.9, 1));
});

Run("an identical next line with a new lifecycle revision can advance once", () =>
{
    var s = new AdvanceScheduler();
    No(s.ShouldAdvance(normal, 0, 1));
    Yes(s.ShouldAdvance(normal, 1, 1));
    var next = normal with { Identity = "window:1/revision:2/text:hello" };
    No(s.ShouldAdvance(next, 1.1, 1));
    Yes(s.ShouldAdvance(next, 2.1, 1));
    No(s.ShouldAdvance(next, 2.2, 1));
});

Run("closing and reopening the same window waits again", () =>
{
    var s = new AdvanceScheduler();
    No(s.ShouldAdvance(normal, 0, 1));
    Yes(s.ShouldAdvance(normal, 1, 1));
    No(s.ShouldAdvance(normal with { Visible = false }, 1.2, 1));
    No(s.ShouldAdvance(normal, 1.3, 1));
    Yes(s.ShouldAdvance(normal, 2.3, 1));
});

Run("a frame hitch restarts pending timers without repeating consumed lines", () =>
{
    var s = new AdvanceScheduler();
    No(s.ShouldAdvance(normal, 0, 1));
    No(s.ShouldAdvance(normal, 3.001, 1));
    Near(s.RemainingSeconds(3.001), 1);
    No(s.ShouldAdvance(normal, 4, 1));
    Yes(s.ShouldAdvance(normal, 4.001, 1));
    No(s.ShouldAdvance(normal, 100, 1));
});

Run("a three second gap is permitted and a longer gap is reset", () =>
{
    var s = new AdvanceScheduler();
    No(s.ShouldAdvance(normal, 0, 2));
    Yes(s.ShouldAdvance(normal, 3, 2));
    s.Reset();
    No(s.ShouldAdvance(normal, 0, 2));
    No(s.ShouldAdvance(normal, 3.0001, 2));
});

Run("a backward clock never immediately advances a pending line", () =>
{
    var s = new AdvanceScheduler();
    No(s.ShouldAdvance(normal, 10, 1));
    No(s.ShouldAdvance(normal, 9, 1));
    No(s.ShouldAdvance(normal, 9.9, 1));
    Yes(s.ShouldAdvance(normal, 10, 1));
    No(s.ShouldAdvance(normal, 1, 1));
});

Run("changing the configured interval restarts a pending wait", () =>
{
    var s = new AdvanceScheduler();
    No(s.ShouldAdvance(normal, 0, 5));
    No(s.ShouldAdvance(normal, 0.8, 0.5));
    No(s.ShouldAdvance(normal, 1.2, 0.5));
    Yes(s.ShouldAdvance(normal, 1.3, 0.5));
    No(s.ShouldAdvance(normal, 2, 1));
});

Run("clamps too short intervals and replaces NaN with the one second default", () =>
{
    var s = new AdvanceScheduler();
    No(s.ShouldAdvance(normal, 0, -1));
    No(s.ShouldAdvance(normal, 0.099, -1));
    Yes(s.ShouldAdvance(normal, 0.1, -1));
    s.Reset();
    No(s.ShouldAdvance(normal, 0, double.NaN));
    No(s.ShouldAdvance(normal, 0.99, double.NaN));
    Yes(s.ShouldAdvance(normal, 1, double.NaN));
});

Run("clamps long intervals to sixty seconds without treating regular frames as a hitch", () =>
{
    var s = new AdvanceScheduler();
    No(s.ShouldAdvance(normal, 0, double.PositiveInfinity));
    for (var i = 1; i < 60; i++)
        No(s.ShouldAdvance(normal, i, double.PositiveInfinity));
    Yes(s.ShouldAdvance(normal, 60, double.PositiveInfinity));
});

Run("invalid timestamps clear state and explicit reset cancels pending work", () =>
{
    foreach (var badTime in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
    {
        var s = new AdvanceScheduler();
        No(s.ShouldAdvance(normal, 0, 1));
        No(s.ShouldAdvance(normal, badTime, 1));
        Near(s.RemainingSeconds(0), 0);
        No(s.ShouldAdvance(normal, 1, 1));
        Yes(s.ShouldAdvance(normal, 2, 1));
        s.Reset();
        Near(s.RemainingSeconds(2), 0);
        No(s.ShouldAdvance(normal, 3, 1));
    }
});

var ordinaryChoice = new ChoiceObservation(false, true, true, true, true, false,
    "SelectString", "window:2/revision:1/first:continue");

Run("ordinary choices preserve the configured 0.7 second interval", () =>
{
    foreach (var addon in new[] { "SelectString", "SelectIconString" })
    {
        var s = new ChoiceScheduler();
        var choice = ordinaryChoice with { AddonName = addon };
        No(s.ShouldSelect(choice, 0, 0.7));
        Near(s.RemainingSeconds(0), 0.7);
        No(s.ShouldSelect(choice, 0.699, 0.7));
        Yes(s.ShouldSelect(choice, 0.7, 0.7));
        No(s.ShouldSelect(choice, 1.4, 0.7));
    }
});

Run("cutscene-only menu never selects during ordinary dialogue", () =>
{
    var s = new ChoiceScheduler();
    var choice = ordinaryChoice with { AddonName = "CutSceneSelectString" };
    No(s.ShouldSelect(choice, 0, 0.7));
    No(s.ShouldSelect(choice, 1, 0.7));
    choice = choice with { InCutscene = true };
    No(s.ShouldSelect(choice, 1.1, 0.7));
    No(s.ShouldSelect(choice, 1.799, 0.7));
    Yes(s.ShouldSelect(choice, 1.801, 0.7));
});

Run("ordinary and cutscene choices each honor only their own enable toggle", () =>
{
    foreach (var cutscene in new[] { false, true })
    {
        var s = new ChoiceScheduler();
        var choice = ordinaryChoice with { InCutscene = cutscene };
        No(s.ShouldSelect(choice, 0, 0.7));
        var disabled = cutscene ? choice with { CutsceneEnabled = false } : choice with { NpcEnabled = false };
        No(s.ShouldSelect(disabled, 0.7, 0.7));
        No(s.ShouldSelect(choice, 0.8, 0.7));
        Yes(s.ShouldSelect(choice, 1.5, 0.7));
        s.Reset();
        var unrelatedDisabled = cutscene ? choice with { NpcEnabled = false } : choice with { CutsceneEnabled = false };
        No(s.ShouldSelect(unrelatedDisabled, 2, 0.7));
        Yes(s.ShouldSelect(unrelatedDisabled, 2.701, 0.7));
    }
});

Run("choice context transitions wait a full interval instead of using an old deadline", () =>
{
    foreach (var startingContext in new[] { false, true })
    {
        var s = new ChoiceScheduler();
        var first = ordinaryChoice with { InCutscene = startingContext };
        var next = first with { InCutscene = !startingContext };
        No(s.ShouldSelect(first, 0, 0.7));
        No(s.ShouldSelect(next, 0.6, 0.7));
        No(s.ShouldSelect(next, 0.7, 0.7));
        Yes(s.ShouldSelect(next, 1.301, 0.7));
    }
});

Run("confirmations, quest dialogs and other unsupported menus never select", () =>
{
    foreach (var addon in new[]
    {
        "SelectYesno", "JournalAccept", "JournalResult", "Request", "InputString", "Shop", "SelectOk", "Talk", "", "selectstring",
    })
    foreach (var cutscene in new[] { false, true })
    {
        var s = new ChoiceScheduler();
        No(s.ShouldSelect(ordinaryChoice, 0, 0.7));
        var unsupported = ordinaryChoice with { InCutscene = cutscene, AddonName = addon };
        No(s.ShouldSelect(unsupported, 0.7, 0.7));
        Near(s.RemainingSeconds(0.7), 0);
        No(s.ShouldSelect(unsupported, 10, 0.7));
    }
});

Run("a blocked, unready or logged-out menu cannot consume an overdue selection", () =>
{
    foreach (var unsafeChoice in new[]
    {
        ordinaryChoice with { Blocked = true }, ordinaryChoice with { Ready = false },
        ordinaryChoice with { LoggedIn = false }, ordinaryChoice with { Identity = "" },
        ordinaryChoice with { Identity = null! },
    })
    {
        var s = new ChoiceScheduler();
        No(s.ShouldSelect(ordinaryChoice, 0, 0.7));
        No(s.ShouldSelect(unsafeChoice, 0.7, 0.7));
        Near(s.RemainingSeconds(0.7), 0);
        No(s.ShouldSelect(ordinaryChoice, 0.8, 0.7));
        Yes(s.ShouldSelect(ordinaryChoice, 1.5, 0.7));
    }
});

Run("a consumed menu does not repeat and a new identical menu revision can select", () =>
{
    var s = new ChoiceScheduler();
    No(s.ShouldSelect(ordinaryChoice, 0, 0.7));
    Yes(s.ShouldSelect(ordinaryChoice, 0.7, 0.7));
    No(s.ShouldSelect(ordinaryChoice, 0.8, 0.7));
    No(s.ShouldSelect(ordinaryChoice, 50, 0.7));
    var next = ordinaryChoice with { Identity = "window:2/revision:2/first:continue" };
    No(s.ShouldSelect(next, 50.1, 0.7));
    No(s.ShouldSelect(next, 50.799, 0.7));
    Yes(s.ShouldSelect(next, 50.801, 0.7));
});

Run("choice hitches, interval changes and explicit resets start a fresh wait", () =>
{
    var s = new ChoiceScheduler();
    No(s.ShouldSelect(ordinaryChoice, 0, 0.7));
    No(s.ShouldSelect(ordinaryChoice, 4, 0.7));
    Near(s.RemainingSeconds(4), 0.7);
    No(s.ShouldSelect(ordinaryChoice, 4.5, 1.2));
    No(s.ShouldSelect(ordinaryChoice, 5.699, 1.2));
    Yes(s.ShouldSelect(ordinaryChoice, 5.701, 1.2));
    s.Reset();
    No(s.ShouldSelect(ordinaryChoice, 6, 0.7));
    Yes(s.ShouldSelect(ordinaryChoice, 6.701, 0.7));
});

var storyConfirmation = new ConfirmationObservation(true, true, true, true, true, false,
    "要等同伴们回来吗？", "SelectYesno:window:3/revision:1/prompt:wait-companions");

Run("the known story confirmation accepts displayed punctuation and whitespace variants", () =>
{
    foreach (var prompt in new[]
    {
        "要等同伴们回来吗？", "要等同伴们回来吗?", "要等同伴们回来吗",
        "  要等同伴们回来吗？\n", "要等 同伴们\n回来吗？", "\u3000要等同伴们回来吗？\u00a0",
    })
        Yes(ConfirmationPolicy.IsSupportedPrompt(prompt));
});

Run("unknown prompts and surrounding purchase or deletion text are never allowed", () =>
{
    foreach (var prompt in new string?[]
    {
        null, "", " \t\n", "？", "是否购买该物品？", "确定要删除吗？", "要等同伴回来吗？",
        "要等同伴们回来吗？需要支付100金币。", "购买：要等同伴们回来吗？", "要等同伴们回来吗！",
        "不要等同伴们回来吗？", "要等同伴们回来吗。", "要等同伴们回来吗？取消",
    })
        No(ConfirmationPolicy.IsSupportedPrompt(prompt));
});

Run("a story yes confirmation waits the user half-second interval and fires once", () =>
{
    var s = new ConfirmationScheduler();
    No(s.ShouldConfirm(storyConfirmation, 0, 0.5));
    Near(s.RemainingSeconds(0), 0.5);
    No(s.ShouldConfirm(storyConfirmation, 0.499, 0.5));
    Yes(s.ShouldConfirm(storyConfirmation, 0.5, 0.5));
    Near(s.RemainingSeconds(0.5), 0);
    No(s.ShouldConfirm(storyConfirmation, 0.6, 0.5));
    No(s.ShouldConfirm(storyConfirmation, 100, 0.5));
});

Run("every confirmation gate clears a pending click and requires a fresh interval", () =>
{
    foreach (var unsafeConfirmation in new[]
    {
        storyConfirmation with { Enabled = false }, storyConfirmation with { LoggedIn = false },
        storyConfirmation with { Visible = false }, storyConfirmation with { Ready = false },
        storyConfirmation with { YesEnabled = false }, storyConfirmation with { Blocked = true },
        storyConfirmation with { Prompt = "是否购买该物品？" }, storyConfirmation with { Prompt = null! },
        storyConfirmation with { Identity = "" }, storyConfirmation with { Identity = null! },
    })
    {
        var s = new ConfirmationScheduler();
        No(s.ShouldConfirm(storyConfirmation, 0, 0.5));
        No(s.ShouldConfirm(unsafeConfirmation, 0.5, 0.5));
        Near(s.RemainingSeconds(0.5), 0);
        No(s.ShouldConfirm(storyConfirmation, 0.6, 0.5));
        No(s.ShouldConfirm(storyConfirmation, 1.099, 0.5));
        Yes(s.ShouldConfirm(storyConfirmation, 1.101, 0.5));
    }
});

Run("an unrelated replacement prompt cannot inherit a due story confirmation", () =>
{
    var s = new ConfirmationScheduler();
    No(s.ShouldConfirm(storyConfirmation, 0, 0.5));
    // Native addon pointers can be reused, so the prompt remains a separate gate.
    var purchase = storyConfirmation with { Prompt = "要等同伴们回来吗？费用100金币。" };
    No(s.ShouldConfirm(purchase, 0.5, 0.5));
    No(s.ShouldConfirm(purchase, 5, 0.5));
    No(s.ShouldConfirm(storyConfirmation, 5.1, 0.5));
    Yes(s.ShouldConfirm(storyConfirmation, 5.601, 0.5));
});

Run("a new confirmation revision restarts the wait and can be confirmed once", () =>
{
    var s = new ConfirmationScheduler();
    No(s.ShouldConfirm(storyConfirmation, 0, 0.5));
    Yes(s.ShouldConfirm(storyConfirmation, 0.5, 0.5));
    var next = storyConfirmation with { Identity = "SelectYesno:window:3/revision:2/prompt:wait-companions" };
    No(s.ShouldConfirm(next, 0.6, 0.5));
    No(s.ShouldConfirm(next, 1.099, 0.5));
    Yes(s.ShouldConfirm(next, 1.101, 0.5));
    No(s.ShouldConfirm(next, 2, 0.5));
});

Run("a closing confirmation cannot leave an old timer armed when reopened", () =>
{
    var s = new ConfirmationScheduler();
    No(s.ShouldConfirm(storyConfirmation, 0, 0.5));
    No(s.ShouldConfirm(storyConfirmation with { Visible = false }, 0.49, 0.5));
    No(s.ShouldConfirm(storyConfirmation, 0.5, 0.5));
    No(s.ShouldConfirm(storyConfirmation, 0.999, 0.5));
    Yes(s.ShouldConfirm(storyConfirmation, 1, 0.5));
});

Run("confirmation stalls and interval changes start a fresh wait", () =>
{
    var s = new ConfirmationScheduler();
    No(s.ShouldConfirm(storyConfirmation, 0, 0.5));
    No(s.ShouldConfirm(storyConfirmation, 4, 0.5));
    Near(s.RemainingSeconds(4), 0.5);
    No(s.ShouldConfirm(storyConfirmation, 4.1, 1));
    No(s.ShouldConfirm(storyConfirmation, 5.099, 1));
    Yes(s.ShouldConfirm(storyConfirmation, 5.101, 1));
    s.Reset();
    Near(s.RemainingSeconds(5.2), 0);
    No(s.ShouldConfirm(storyConfirmation, 6, 0.5));
    Yes(s.ShouldConfirm(storyConfirmation, 6.5, 0.5));
});

Run("version four JSON with all automation off stays off after the two-button migration", () =>
{
    var configuration = JsonSerializer.Deserialize<Configuration>("""
        { "Version":4, "AdvanceNpcDialogue":false, "SelectFirstNpcChoice":false,
          "SelectFirstCutsceneChoice":false, "ConfirmWaitForCompanions":false,
          "IntervalSeconds":0.4999999, "ShowDuringCutscenes":true }
        """)!;
    configuration.Normalize();
    No(configuration.NpcEnabled);
    No(configuration.CutsceneEnabled);
    No(configuration.AdvanceNpcDialogue);
    No(configuration.SelectFirstNpcChoice);
    No(configuration.ConfirmWaitForCompanions);
    No(configuration.SelectFirstCutsceneChoice);
    Yes(configuration.Version == 5);
    Near(configuration.IntervalSeconds, 0.4999999);
});

Run("every old flag combination migrates ordinary and cutscene groups independently", () =>
{
    for (var mask = 0; mask < 16; mask++)
    {
        var ordinaryTalk = (mask & 1) != 0;
        var ordinaryChoiceEnabled = (mask & 2) != 0;
        var companionConfirmation = (mask & 4) != 0;
        var cutsceneChoice = (mask & 8) != 0;
        var configuration = new Configuration
        {
            Version = 4,
            AdvanceNpcDialogue = ordinaryTalk,
            SelectFirstNpcChoice = ordinaryChoiceEnabled,
            ConfirmWaitForCompanions = companionConfirmation,
            SelectFirstCutsceneChoice = cutsceneChoice,
            IntervalSeconds = 0.5f,
        };
        configuration.Normalize();
        var expectedNpc = ordinaryTalk || ordinaryChoiceEnabled || companionConfirmation;
        Yes(configuration.NpcEnabled == expectedNpc);
        Yes(configuration.CutsceneEnabled == cutsceneChoice);
        Yes(configuration.AdvanceNpcDialogue == expectedNpc);
        Yes(configuration.SelectFirstNpcChoice == expectedNpc);
        Yes(configuration.ConfirmWaitForCompanions == (expectedNpc || cutsceneChoice));
        Yes(configuration.SelectFirstCutsceneChoice == cutsceneChoice);
        Near(configuration.IntervalSeconds, 0.5);
    }
});

Run("version five group fields are authoritative over contradictory legacy flags", () =>
{
    for (var mask = 0; mask < 4; mask++)
    {
        var npc = (mask & 1) != 0;
        var cutscene = (mask & 2) != 0;
        var configuration = new Configuration
        {
            Version = 5,
            NpcEnabled = npc,
            CutsceneEnabled = cutscene,
            AdvanceNpcDialogue = !npc,
            SelectFirstNpcChoice = !npc,
            ConfirmWaitForCompanions = !npc,
            SelectFirstCutsceneChoice = !cutscene,
        };
        configuration.Normalize();
        Yes(configuration.NpcEnabled == npc);
        Yes(configuration.CutsceneEnabled == cutscene);
        Yes(configuration.AdvanceNpcDialogue == npc);
        Yes(configuration.SelectFirstNpcChoice == npc);
        Yes(configuration.ConfirmWaitForCompanions == (npc || cutscene));
        Yes(configuration.SelectFirstCutsceneChoice == cutscene);
    }
});

Run("ordinary and animation button changes never toggle the other group", () =>
{
    for (var mask = 0; mask < 4; mask++)
    {
        var npc = (mask & 1) != 0;
        var cutscene = (mask & 2) != 0;
        var configuration = new Configuration { Version = 5, NpcEnabled = npc, CutsceneEnabled = cutscene, IntervalSeconds = 0.5f };
        configuration.Normalize();
        configuration.SetNpcEnabled(!npc);
        Yes(configuration.NpcEnabled == !npc);
        Yes(configuration.CutsceneEnabled == cutscene);
        Yes(configuration.AdvanceNpcDialogue == !npc);
        Yes(configuration.SelectFirstNpcChoice == !npc);
        Yes(configuration.ConfirmWaitForCompanions == (!npc || cutscene));
        Yes(configuration.SelectFirstCutsceneChoice == cutscene);
        configuration.SetCutsceneEnabled(!cutscene);
        Yes(configuration.NpcEnabled == !npc);
        Yes(configuration.CutsceneEnabled == !cutscene);
        Yes(configuration.AdvanceNpcDialogue == !npc);
        Yes(configuration.SelectFirstCutsceneChoice == !cutscene);
        Near(configuration.IntervalSeconds, 0.5);
    }
});

Run("changing the shared interval cannot restore either stopped group", () =>
{
    for (var mask = 0; mask < 4; mask++)
    {
        var npc = (mask & 1) != 0;
        var cutscene = (mask & 2) != 0;
        var configuration = new Configuration { Version = 5, NpcEnabled = npc, CutsceneEnabled = cutscene, IntervalSeconds = 0.5f };
        configuration.Normalize();
        configuration.IntervalSeconds = 0.7f;
        configuration.Normalize();
        Yes(configuration.NpcEnabled == npc);
        Yes(configuration.CutsceneEnabled == cutscene);
        Near(configuration.IntervalSeconds, 0.7);
    }
});

Run("the global off command closes both groups and normalization keeps them off", () =>
{
    var configuration = new Configuration();
    configuration.Normalize();
    Yes(configuration.NpcEnabled);
    Yes(configuration.CutsceneEnabled);
    configuration.SetAutomationEnabled(false);
    configuration.Normalize();
    No(configuration.NpcEnabled);
    No(configuration.CutsceneEnabled);
    No(configuration.AdvanceNpcDialogue);
    No(configuration.SelectFirstNpcChoice);
    No(configuration.SelectFirstCutsceneChoice);
    No(configuration.ConfirmWaitForCompanions);
    configuration.SetAutomationEnabled(true);
    Yes(configuration.NpcEnabled);
    Yes(configuration.CutsceneEnabled);
});

Run("the two independent button states survive a JSON round trip", () =>
{
    for (var mask = 0; mask < 4; mask++)
    {
        var npc = (mask & 1) != 0;
        var cutscene = (mask & 2) != 0;
        var original = new Configuration { Version = 5, NpcEnabled = npc, CutsceneEnabled = cutscene, IntervalSeconds = 0.4999999f };
        original.Normalize();
        var restored = JsonSerializer.Deserialize<Configuration>(JsonSerializer.Serialize(original))!;
        restored.Normalize();
        Yes(restored.NpcEnabled == npc);
        Yes(restored.CutsceneEnabled == cutscene);
        Near(restored.IntervalSeconds, 0.4999999);
        Yes(restored.ShowDuringCutscenes);
    }
});

var cinematicDialogue = new DialogueObservation(true, true, true, true, true, true, false,
    "Talk:window:4/revision:1/text:cinematic");

Run("ordinary and cinematic text each honor only their own button", () =>
{
    for (var mask = 0; mask < 4; mask++)
    {
        var npcEnabled = (mask & 1) != 0;
        var cutsceneEnabled = (mask & 2) != 0;
        foreach (var inCutscene in new[] { false, true })
        {
            var s = new DialogueAdvanceScheduler();
            var observation = cinematicDialogue with
            {
                InCutscene = inCutscene,
                NpcEnabled = npcEnabled,
                CutsceneEnabled = cutsceneEnabled,
            };
            var enabled = inCutscene ? cutsceneEnabled : npcEnabled;
            No(s.ShouldAdvance(observation, 0, 0.5));
            Near(s.RemainingSeconds(0), enabled ? 0.5 : 0);
            Yes(s.ShouldAdvance(observation, 0.5, 0.5) == enabled);
        }
    }
});

Run("a reused Talk identity waits again when crossing either dialogue context", () =>
{
    foreach (var initialContext in new[] { false, true })
    {
        var s = new DialogueAdvanceScheduler();
        var first = cinematicDialogue with { InCutscene = initialContext };
        var second = first with { InCutscene = !initialContext };
        No(s.ShouldAdvance(first, 0, 1));
        No(s.ShouldAdvance(second, 0.5, 1));
        No(s.ShouldAdvance(second, 1, 1));
        Yes(s.ShouldAdvance(second, 1.5, 1));
        No(s.ShouldAdvance(first, 1.6, 1));
        No(s.ShouldAdvance(first, 2, 1));
        Yes(s.ShouldAdvance(first, 2.6, 1));
    }
});

Run("a choice window cancels a due cinematic click and restarts the full interval", () =>
{
    var s = new DialogueAdvanceScheduler();
    No(s.ShouldAdvance(cinematicDialogue, 0, 0.5));
    No(s.ShouldAdvance(cinematicDialogue with { Blocked = true }, 0.5, 0.5));
    Near(s.RemainingSeconds(0.5), 0);
    No(s.ShouldAdvance(cinematicDialogue, 0.6, 0.5));
    No(s.ShouldAdvance(cinematicDialogue, 1.099, 0.5));
    Yes(s.ShouldAdvance(cinematicDialogue, 1.101, 0.5));
});

Run("a cinematic line permits bounded retries and an identical new revision starts a new budget", () =>
{
    var s = new DialogueAdvanceScheduler();
    No(s.ShouldAdvance(cinematicDialogue, 0, 0.5));
    Yes(s.ShouldAdvance(cinematicDialogue, 0.5, 0.5));
    No(s.ShouldAdvance(cinematicDialogue, 0.6, 0.5));
    Yes(s.ShouldAdvance(cinematicDialogue, 1, 0.5));
    Yes(s.ShouldAdvance(cinematicDialogue, 1.5, 0.5));
    No(s.ShouldAdvance(cinematicDialogue, 2, 0.5));
    var next = cinematicDialogue with { Identity = "Talk:window:4/revision:2/text:cinematic" };
    No(s.ShouldAdvance(next, 2.1, 0.5));
    No(s.ShouldAdvance(next, 2.599, 0.5));
    Yes(s.ShouldAdvance(next, 2.601, 0.5));
    No(s.ShouldAdvance(next, 3, 0.5));
});

Run("cinematic text forwards login visibility readiness and identity gates", () =>
{
    DialogueObservation[] unsafeObservations =
    [
        cinematicDialogue with { LoggedIn = false },
        cinematicDialogue with { Visible = false },
        cinematicDialogue with { Ready = false },
        cinematicDialogue with { Blocked = true },
        cinematicDialogue with { Identity = "" },
        cinematicDialogue with { Identity = null! },
    ];
    foreach (var invalid in unsafeObservations)
    {
        var s = new DialogueAdvanceScheduler();
        No(s.ShouldAdvance(cinematicDialogue, 0, 0.5));
        No(s.ShouldAdvance(invalid, 0.5, 0.5));
        Near(s.RemainingSeconds(0.5), 0);
        No(s.ShouldAdvance(cinematicDialogue, 0.6, 0.5));
        Yes(s.ShouldAdvance(cinematicDialogue, 1.101, 0.5));
    }
});

const string questTag = "QST v15.756.3.2402";

Run("quest hints parse exact tagged scripted yes and no without changing the prompt", () =>
{
    foreach (var yes in new[] { true, false })
    {
        const string prompt = "是否要开始等待？";
        Yes(QuestDialogueHint.TryParse($"[{questTag}] Question: '{prompt}', scripted: {(yes ? "Yes" : "No")}", questTag, out var hint));
        Yes(hint != null && hint.Kind == QuestAnswerKind.YesNo && hint.Prompt == prompt && hint.Yes == yes && hint.Answer == null);
    }
});

Run("quest list hints preserve empty prompts and internal apostrophes", () =>
{
    foreach (var pair in new[]
    {
        (Prompt: "", Answer: "开始"),
        (Prompt: "要说什么？", Answer: "开始等待"),
        (Prompt: "It's time to wait?", Answer: "Let's begin!"),
        (Prompt: "是否要\n开始等待？", Answer: "开始\n等待"),
    })
    {
        Yes(QuestDialogueHint.TryParse($"[{questTag}] Question: '{pair.Prompt}', scripted: '{pair.Answer}'", questTag, out var hint));
        Yes(hint != null && hint.Kind == QuestAnswerKind.List && hint.Prompt == pair.Prompt && hint.Yes == null && hint.Answer == pair.Answer);
    }
});

Run("quest hint parser rejects wrong tags answering messages and surrounding text", () =>
{
    var valid = $"[{questTag}] Question: '是否要开始等待？', scripted: Yes";
    foreach (var message in new[]
    {
        $"[QST v15.756.3.2403] Question: '是否要开始等待？', scripted: Yes",
        $"QST v15.756.3.2402 Question: '是否要开始等待？', scripted: Yes",
        $"[{questTag}] Question: '是否要开始等待？', answering Yes",
        $"[{questTag}] Question: '是否要开始等待？', answering: Yes",
        $"[{questTag}] Question: '是否要开始等待？', scripted: yes",
        "prefix " + valid, valid + " suffix", valid + "\nextra",
        null!, "",
        " [" + questTag + "] Question: '是否要开始等待？', scripted: Yes",
        $"[{questTag}] Question: '是否要开始等待？', scripted: Maybe",
        $"[{questTag}] Question: 是否要开始等待？, scripted: Yes",
    })
    {
        No(QuestDialogueHint.TryParse(message, questTag, out var hint));
        Yes(hint == null);
    }
});

Run("quest hints reject empty yes-no questions and empty list answers", () =>
{
    foreach (var message in new[]
    {
        $"[{questTag}] Question: '', scripted: Yes",
        $"[{questTag}] Question: ' \t ', scripted: No",
        $"[{questTag}] Question: '要说什么？', scripted: ''",
        $"[{questTag}] Question: '要说什么？', scripted: ' \t '",
    })
        No(QuestDialogueHint.TryParse(message, questTag, out _));
});

Run("quest tag punctuation is matched literally rather than as a pattern", () =>
{
    const string tag = "QST [dev].v15+test";
    Yes(QuestDialogueHint.TryParse($"[{tag}] Question: '要等待莱楠吗？', scripted: Yes", tag, out _));
    No(QuestDialogueHint.TryParse("[QST devXv15test] Question: '要等待莱楠吗？', scripted: Yes", tag, out _));
});

Run("quest hint scope window and complete prompt must all match", () =>
{
    var hint = new QuestDialogueHint("是否要开始等待？", true, null);
    foreach (var query in new[]
    {
        (Scope: "cutscene", Window: "SelectYesno:window:7/revision:2", Prompt: hint.Prompt),
        (Scope: "NPC", Window: "SelectYesno:window:7/revision:2", Prompt: hint.Prompt),
        (Scope: "npc", Window: "SelectYesno:window:8/revision:2", Prompt: hint.Prompt),
        (Scope: "npc", Window: "SelectYesno:window:7/revision:3", Prompt: hint.Prompt),
        (Scope: "npc", Window: "SelectYesno:window:7/revision:2", Prompt: "是否要开始等待?"),
        (Scope: "npc", Window: "SelectYesno:window:7/revision:2", Prompt: "是否要开始 等待？"),
        (Scope: "npc", Window: "SelectYesno:window:7/revision:2", Prompt: hint.Prompt + "取消"),
    })
    {
        var hints = new QuestDialogueHints();
        hints.Remember(hint, "npc", "SelectYesno:window:7/revision:2", 10);
        Yes(hints.TryGet("npc", "SelectYesno:window:7/revision:2", hint.Prompt, 10.5, out var found));
        Yes(found == hint);
        Yes(hints.TryGet("npc", "SelectYesno:window:7/revision:2", " \t" + hint.Prompt + "\n", 10.5, out _));
        No(hints.TryGet(query.Scope, query.Window, query.Prompt, 10.5, out _));
    }
});

Run("a hint remembered before addon readiness remains available in the same window", () =>
{
    var hints = new QuestDialogueHints();
    var hint = new QuestDialogueHint("", null, "开始等待");
    // Arrival precedes native button readiness; a later frame uses the same stable window key.
    hints.Remember(hint, "npc", "SelectString:window:4/revision:1", 1);
    Yes(hints.TryGet("npc", "SelectString:window:4/revision:1", "", 3, out var found));
    Yes(found != null && found == hint && found.Kind == QuestAnswerKind.List);
});

Run("quest decisions expire after the maximum age and reject backward time", () =>
{
    var hint = new QuestDialogueHint("是否要开始等待？", false, null);
    var hints = new QuestDialogueHints();
    hints.Remember(hint, "npc", "SelectYesno:7", 10);
    Yes(hints.TryGet("npc", "SelectYesno:7", hint.Prompt, 129.999, out _));
    No(hints.TryGet("npc", "SelectYesno:7", hint.Prompt, 130.001, out _));
    hints.Remember(hint, "npc", "SelectYesno:7", 20);
    No(hints.TryGet("npc", "SelectYesno:7", hint.Prompt, 19.999, out _));
});

Run("nonfinite hint timestamps never authorize a dialogue action", () =>
{
    var hint = new QuestDialogueHint("是否要开始等待？", true, null);
    foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
    {
        var hints = new QuestDialogueHints();
        hints.Remember(hint, "npc", "SelectYesno:7", 10);
        No(hints.TryGet("npc", "SelectYesno:7", hint.Prompt, invalid, out _));
        hints.Clear();
        hints.Remember(hint, "npc", "SelectYesno:7", invalid);
        No(hints.TryGet("npc", "SelectYesno:7", hint.Prompt, 10, out _));
    }
});

Run("new quest decisions replace a prior decision and clear removes all hints", () =>
{
    var hints = new QuestDialogueHints();
    var yes = new QuestDialogueHint("是否要开始等待？", true, null);
    var no = yes with { Yes = false };
    hints.Remember(yes, "npc", "SelectYesno:7", 10);
    hints.Remember(no, "npc", "SelectYesno:7", 11);
    Yes(hints.TryGet("npc", "SelectYesno:7", no.Prompt, 11.5, out var found));
    Yes(found == no);
    hints.Clear();
    No(hints.TryGet("npc", "SelectYesno:7", no.Prompt, 11.6, out _));
});

Run("the logged Lyna waiting prompt is an exact fallback confirmation", () =>
{
    Yes(ConfirmationPolicy.IsSupportedPrompt("要等待莱楠吗？"));
    Yes(ConfirmationPolicy.IsSupportedPrompt(" 要等 待莱楠吗?\n"));
    No(ConfirmationPolicy.IsSupportedPrompt("要等待莱楠吗？需要支付100金币。"));
    No(ConfirmationPolicy.IsSupportedPrompt("是否要开始等待？"));
    var s = new ConfirmationScheduler();
    var observation = storyConfirmation with { Prompt = "要等待莱楠吗？", Identity = "SelectYesno:8/revision:1" };
    No(s.ShouldConfirm(observation, 0, 0.5));
    Yes(s.ShouldConfirm(observation, 0.5, 0.5));
});

Run("only a bound quest decision permits a new complete yes-no prompt", () =>
{
    foreach (var answer in new[] { "Yes", "No" })
    {
        var s = new ConfirmationScheduler();
        var ordinary = storyConfirmation with { Prompt = "是否要开始等待？", Identity = "SelectYesno:8/revision:1/answer:" + answer };
        No(s.ShouldConfirm(ordinary, 0, 0.5));
        No(s.ShouldConfirm(ordinary, 0.5, 0.5));
        var authorized = ordinary with { HasQuestDecision = true };
        No(s.ShouldConfirm(authorized, 0.6, 0.5));
        No(s.ShouldConfirm(authorized, 1.099, 0.5));
        Yes(s.ShouldConfirm(authorized, 1.101, 0.5));
        No(s.ShouldConfirm(authorized, 2, 0.5));
    }
});

Run("losing a quest decision cancels a due unknown confirmation", () =>
{
    var s = new ConfirmationScheduler();
    var bound = storyConfirmation with { Prompt = "是否要开始等待？", Identity = "SelectYesno:8/revision:1/answer:Yes", HasQuestDecision = true };
    No(s.ShouldConfirm(bound, 0, 0.5));
    No(s.ShouldConfirm(bound with { HasQuestDecision = false }, 0.5, 0.5));
    Near(s.RemainingSeconds(0.5), 0);
    No(s.ShouldConfirm(bound, 0.6, 0.5));
    Yes(s.ShouldConfirm(bound, 1.101, 0.5));
});

Run("even a bound decision cannot bypass empty prompt button or visibility gates", () =>
{
    var bound = storyConfirmation with { Prompt = "是否要开始等待？", HasQuestDecision = true };
    foreach (var invalid in new[]
    {
        bound with { Prompt = "" }, bound with { Prompt = " \t" }, bound with { Prompt = null! },
        bound with { YesEnabled = false }, bound with { Visible = false }, bound with { Ready = false },
        bound with { Enabled = false }, bound with { LoggedIn = false }, bound with { Blocked = true },
        bound with { Identity = "" },
    })
    {
        var s = new ConfirmationScheduler();
        No(s.ShouldConfirm(bound, 0, 0.5));
        No(s.ShouldConfirm(invalid, 0.5, 0.5));
        Near(s.RemainingSeconds(0.5), 0);
    }
});

Run("a background four-second frame gap can advance the fresh current dialogue once", () =>
{
    var s = new AdvanceScheduler();
    var background = normal with { Background = true };
    No(s.ShouldAdvance(background, 0, 0.5));
    Yes(s.ShouldAdvance(background, 4, 0.5));
    No(s.ShouldAdvance(background, 8, 0.5));
    No(s.ShouldAdvance(background, 120, 0.5));
    Near(s.RemainingSeconds(120), 0);
});

Run("slow background frames advance each new revision once without a catch-up burst", () =>
{
    var s = new AdvanceScheduler();
    for (var revision = 0; revision < 4; revision++)
    {
        var observation = normal with { Background = true, Identity = $"popup:1/revision:{revision}" };
        var now = revision * 12;
        No(s.ShouldAdvance(observation, now, 0.5));
        Yes(s.ShouldAdvance(observation, now + 4, 0.5));
        No(s.ShouldAdvance(observation, now + 8, 0.5));
    }
});

Run("returning to the foreground keeps the long-frame safety restart", () =>
{
    var s = new AdvanceScheduler();
    No(s.ShouldAdvance(normal with { Background = true }, 0, 0.5));
    No(s.ShouldAdvance(normal, 4, 0.5));
    Near(s.RemainingSeconds(4), 0.5);
    No(s.ShouldAdvance(normal, 4.499, 0.5));
    Yes(s.ShouldAdvance(normal, 4.5, 0.5));
});

Run("background mode cannot bypass any unsafe dialogue gate", () =>
{
    var background = normal with { Background = true };
    foreach (var invalid in new[]
    {
        background with { Enabled = false }, background with { LoggedIn = false },
        background with { Visible = false }, background with { Ready = false },
        background with { Blocked = true }, background with { Cutscene35 = true },
        background with { Cutscene58 = true }, background with { Cutscene78 = true },
        background with { Identity = "" }, background with { Identity = null! },
    })
    {
        var s = new AdvanceScheduler();
        No(s.ShouldAdvance(background, 0, 0.5));
        No(s.ShouldAdvance(invalid, 4, 0.5));
        Near(s.RemainingSeconds(4), 0);
        No(s.ShouldAdvance(background, 8, 0.5));
        Yes(s.ShouldAdvance(background, 12, 0.5));
    }
});

Run("background clock reversal interval edits and explicit reset still start fresh waits", () =>
{
    var s = new AdvanceScheduler();
    var background = normal with { Background = true };
    No(s.ShouldAdvance(background, 10, 0.5));
    No(s.ShouldAdvance(background, 9, 0.5));
    Near(s.RemainingSeconds(9), 0.5);
    No(s.ShouldAdvance(background, 13, 1));
    Near(s.RemainingSeconds(13), 1);
    Yes(s.ShouldAdvance(background, 17, 1));
    s.Reset();
    No(s.ShouldAdvance(background, 21, 0.5));
    Yes(s.ShouldAdvance(background, 25, 0.5));
});

Run("dialogue wrapper forwards background state for both ordinary and cutscene text", () =>
{
    foreach (var cutscene in new[] { false, true })
    {
        var s = new DialogueAdvanceScheduler();
        var observation = cinematicDialogue with { InCutscene = cutscene, Background = true };
        No(s.ShouldAdvance(observation, 0, 0.5));
        Yes(s.ShouldAdvance(observation, 4, 0.5));
        Yes(s.ShouldAdvance(observation, 8, 0.5));
        No(s.ShouldAdvance(observation, 8.001, 0.5));
    }
});

Run("choice and confirmation wrappers forward background state without repeated clicks", () =>
{
    var choices = new ChoiceScheduler();
    var choice = ordinaryChoice with { Background = true };
    No(choices.ShouldSelect(choice, 0, 0.5));
    Yes(choices.ShouldSelect(choice, 4, 0.5));
    No(choices.ShouldSelect(choice, 8, 0.5));
    var confirmations = new ConfirmationScheduler();
    var confirmation = storyConfirmation with { Background = true };
    No(confirmations.ShouldConfirm(confirmation, 0, 0.5));
    Yes(confirmations.ShouldConfirm(confirmation, 4, 0.5));
    No(confirmations.ShouldConfirm(confirmation, 8, 0.5));
});

Run("a background scene transition never inherits an overdue timer", () =>
{
    foreach (var startingCutscene in new[] { false, true })
    {
        var s = new DialogueAdvanceScheduler();
        var first = cinematicDialogue with { InCutscene = startingCutscene, Background = true };
        var next = first with { InCutscene = !startingCutscene };
        No(s.ShouldAdvance(first, 0, 0.5));
        No(s.ShouldAdvance(next, 4, 0.5));
        Near(s.RemainingSeconds(4), 0.5);
        Yes(s.ShouldAdvance(next, 8, 0.5));
        Yes(s.ShouldAdvance(next, 12, 0.5));
        No(s.ShouldAdvance(next, 12.001, 0.5));
    }
});

Run("only a recent active input in the foreground panel pauses automation", () =>
{
    Yes(SettingsEditingGate.ShouldBlock(true, true, false, 10, 10));
    Yes(SettingsEditingGate.ShouldBlock(true, true, false, 10, 10.5));
    No(SettingsEditingGate.ShouldBlock(true, true, false, 10, 10.500001));
    No(SettingsEditingGate.ShouldBlock(true, true, true, 10, 10));
    No(SettingsEditingGate.ShouldBlock(false, true, false, 10, 10));
    No(SettingsEditingGate.ShouldBlock(true, false, false, 10, 10));
    No(SettingsEditingGate.ShouldBlock(true, true, false, 10, 9.999));
});

Run("invalid settings observation times cannot leave a sticky editing pause", () =>
{
    foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
    {
        No(SettingsEditingGate.ShouldBlock(true, true, false, invalid, 10));
        No(SettingsEditingGate.ShouldBlock(true, true, false, 10, invalid));
    }
    No(SettingsEditingGate.ShouldBlock(true, true, false, 10, 20));
    Yes(SettingsEditingGate.ShouldBlock(true, true, false, 20, 20.1));
    No(SettingsEditingGate.ShouldBlock(true, true, true, 20, 20.1));
});

Run("a reveal-only Talk click can retry after the half-second floor but stops after three attempts", () =>
{
    var s = new AdvanceScheduler();
    var talk = normal with { RetryUnchangedDialogue = true };
    No(s.ShouldAdvance(talk, 0, 0.1));
    Yes(s.AttemptNumber == 0);
    Yes(s.ShouldAdvance(talk, 0.1, 0.1));
    Yes(s.AttemptNumber == 1);
    No(s.ShouldAdvance(talk, 0.2, 0.1));
    No(s.ShouldAdvance(talk, 0.599, 0.1));
    Yes(s.ShouldAdvance(talk, 0.601, 0.1));
    Yes(s.AttemptNumber == 2);
    No(s.ShouldAdvance(talk, 1.1, 0.1));
    Yes(s.ShouldAdvance(talk, 1.102, 0.1));
    Yes(s.AttemptNumber == 3);
    No(s.ShouldAdvance(talk, 1.7, 0.1));
    No(s.ShouldAdvance(talk, 100, 0.1));
    Yes(s.AttemptNumber == 3);
});

Run("dialogue retries respect a longer user interval in both ordinary and cinematic contexts", () =>
{
    foreach (var cutscene in new[] { false, true })
    {
        var s = new DialogueAdvanceScheduler();
        var talk = cinematicDialogue with { InCutscene = cutscene };
        No(s.ShouldAdvance(talk, 0, 1.1));
        Yes(s.ShouldAdvance(talk, 1.1, 1.1));
        Yes(s.AttemptNumber == 1);
        No(s.ShouldAdvance(talk, 2.199, 1.1));
        Yes(s.ShouldAdvance(talk, 2.201, 1.1));
        Yes(s.AttemptNumber == 2);
        No(s.ShouldAdvance(talk, 3.3, 1.1));
        Yes(s.ShouldAdvance(talk, 3.302, 1.1));
        Yes(s.AttemptNumber == 3);
        No(s.ShouldAdvance(talk, 4.5, 1.1));
    }
});

Run("a new dialogue identity or context resets the retry budget and waits a full interval", () =>
{
    var s = new DialogueAdvanceScheduler();
    No(s.ShouldAdvance(cinematicDialogue, 0, 0.5));
    Yes(s.ShouldAdvance(cinematicDialogue, 0.5, 0.5));
    Yes(s.ShouldAdvance(cinematicDialogue, 1, 0.5));
    var next = cinematicDialogue with { Identity = "Talk:window:4/revision:2/text:new" };
    No(s.ShouldAdvance(next, 1.1, 0.5));
    Yes(s.AttemptNumber == 0);
    No(s.ShouldAdvance(next, 1.599, 0.5));
    Yes(s.ShouldAdvance(next, 1.601, 0.5));
    Yes(s.AttemptNumber == 1);
    var otherContext = next with { InCutscene = false };
    No(s.ShouldAdvance(otherContext, 1.7, 0.5));
    Yes(s.AttemptNumber == 0);
    Yes(s.ShouldAdvance(otherContext, 2.201, 0.5));
    Yes(s.AttemptNumber == 1);
});

Run("background retry frames dispatch once per observed frame without catching up a backlog", () =>
{
    var s = new AdvanceScheduler();
    var talk = normal with { Background = true, RetryUnchangedDialogue = true };
    No(s.ShouldAdvance(talk, 0, 0.1));
    foreach (var frame in new[] { 4d, 8d, 12d })
    {
        Yes(s.ShouldAdvance(talk, frame, 0.1));
        No(s.ShouldAdvance(talk, frame, 0.1));
        No(s.ShouldAdvance(talk, frame + 0.001, 0.1));
    }
    Yes(s.AttemptNumber == 3);
    No(s.ShouldAdvance(talk, 16, 0.1));
    No(s.ShouldAdvance(talk, 120, 0.1));
});

Run("editing an interval while retrying restarts the wait without refunding used attempts", () =>
{
    var s = new AdvanceScheduler();
    var talk = normal with { RetryUnchangedDialogue = true };
    No(s.ShouldAdvance(talk, 0, 0.5));
    Yes(s.ShouldAdvance(talk, 0.5, 0.5));
    No(s.ShouldAdvance(talk, 0.6, 1.1));
    Yes(s.AttemptNumber == 1);
    No(s.ShouldAdvance(talk, 1.699, 1.1));
    Yes(s.ShouldAdvance(talk, 1.701, 1.1));
    Yes(s.AttemptNumber == 2);
    No(s.ShouldAdvance(talk, 1.8, 0.1));
    Yes(s.AttemptNumber == 2);
    No(s.ShouldAdvance(talk, 2.299, 0.1));
    Yes(s.ShouldAdvance(talk, 2.301, 0.1));
    Yes(s.AttemptNumber == 3);
    No(s.ShouldAdvance(talk, 2.4, 2));
    No(s.ShouldAdvance(talk, 4.5, 2));
    Yes(s.AttemptNumber == 3);
});

Run("clock reversal and foreground stalls restart retry waits without refunding the budget", () =>
{
    var s = new AdvanceScheduler();
    var talk = normal with { RetryUnchangedDialogue = true };
    No(s.ShouldAdvance(talk, 10, 0.5));
    Yes(s.ShouldAdvance(talk, 10.5, 0.5));
    No(s.ShouldAdvance(talk, 9, 0.5));
    Yes(s.AttemptNumber == 1);
    No(s.ShouldAdvance(talk, 9.499, 0.5));
    Yes(s.ShouldAdvance(talk, 9.501, 0.5));
    Yes(s.AttemptNumber == 2);
    No(s.ShouldAdvance(talk, 13, 0.5));
    Yes(s.AttemptNumber == 2);
    No(s.ShouldAdvance(talk, 13.499, 0.5));
    Yes(s.ShouldAdvance(talk, 13.501, 0.5));
    Yes(s.AttemptNumber == 3);
    No(s.ShouldAdvance(talk, 14.1, 0.5));
});

Run("unsafe observations and explicit reset clear pending retries before a new full wait", () =>
{
    var talk = normal with { RetryUnchangedDialogue = true };
    foreach (var invalid in new[]
    {
        talk with { Enabled = false }, talk with { LoggedIn = false },
        talk with { Visible = false }, talk with { Ready = false },
        talk with { Blocked = true }, talk with { Identity = "" },
    })
    {
        var s = new AdvanceScheduler();
        No(s.ShouldAdvance(talk, 0, 0.5));
        Yes(s.ShouldAdvance(talk, 0.5, 0.5));
        No(s.ShouldAdvance(invalid, 1, 0.5));
        Yes(s.AttemptNumber == 0);
        No(s.ShouldAdvance(talk, 1.1, 0.5));
        Yes(s.ShouldAdvance(talk, 1.601, 0.5));
        Yes(s.AttemptNumber == 1);
        s.Reset();
        Yes(s.AttemptNumber == 0);
        No(s.ShouldAdvance(talk, 2, 0.5));
    }
});

Run("list and yes-no decisions never inherit the Talk retry policy", () =>
{
    var choices = new ChoiceScheduler();
    var choice = ordinaryChoice with { Background = true };
    No(choices.ShouldSelect(choice, 0, 0.1));
    Yes(choices.ShouldSelect(choice, 4, 0.1));
    foreach (var frame in new[] { 8d, 12d, 16d, 120d }) No(choices.ShouldSelect(choice, frame, 0.1));
    var confirmations = new ConfirmationScheduler();
    var confirmation = storyConfirmation with { Background = true, HasQuestDecision = true };
    No(confirmations.ShouldConfirm(confirmation, 0, 0.1));
    Yes(confirmations.ShouldConfirm(confirmation, 4, 0.1));
    foreach (var frame in new[] { 8d, 12d, 16d, 120d }) No(confirmations.ShouldConfirm(confirmation, frame, 0.1));
});

Console.WriteLine($"{completed - failures}/{completed} scheduler/configuration/quest-hint/background/retry checks passed.");
return failures == 0 ? 0 : 1;

void Run(string name, Action check)
{
    completed++;
    try
    {
        check();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {name}: {error.Message}");
    }
}

static void Yes(bool value)
{
    if (!value) throw new InvalidOperationException("Expected advance.");
}

static void No(bool value)
{
    if (value) throw new InvalidOperationException("Unexpected advance.");
}

static void Near(double actual, double expected)
{
    if (Math.Abs(actual - expected) > 0.000001)
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
}
