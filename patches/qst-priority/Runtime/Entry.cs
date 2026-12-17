using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using Microsoft.Extensions.Logging;
using Questionable.Controller;
using Questionable.Functions;
using Questionable.Model.Questing;

namespace QstPriority;

public static class Entry
{
    private static readonly Journal Journal = new();
    private const string Resume = "接续优先";
    private static bool failed, initialized;
    private static QuestController? owner;
    private static ElementId? handledNext;

    public static void AddPreset(Dictionary<string, List<ElementId>> presets)
        => presets.TryAdd("非著名调查员", Journal.Hildibrand.Select(x => (ElementId)new QuestId(x)).ToList());

    // Run before QST resets NextQuest and selects the first eligible priority in the same frame.
    public static unsafe void Tick(object controller, object functions, object registry, IClientState client, ICondition condition, object log, object configuration)
    {
        if (failed) return;
        try
        {
            var c = (QuestController)controller;
            var f = (QuestFunctions)functions;
            var r = (QuestRegistry)registry;
            if (!client.IsLoggedIn)
            {
                owner = null;
                return;
            }
            if (owner != c)
            {
                owner = c;
                Journal.Reset();
                initialized = false;
                handledNext = null;
                ((ILogger)log).LogInformation("QstPriority 1.0.1 active");
            }
            if (condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51]) return;
            var qm = QuestManager.Instance();
            if (qm == null) return;
            var slots = qm->NormalQuests;
            Span<ushort> ids = stackalloc ushort[slots.Length];
            Span<ushort> added = stackalloc ushort[slots.Length];
            for (int i = 0; i < slots.Length; i++) ids[i] = slots[i].QuestId;
            if (!initialized && r.Count == 0) return;
            int count = Journal.Observe(ids, added);
            if (c.SimulatedQuest != null || c.GatheringQuest != null ||
                c.AutomationType is not (QuestController.EAutomationType.Manual or QuestController.EAutomationType.Automatic))
                return;
            var config = (Questionable.Configuration)configuration;
            if (!initialized)
            {
                if (config.Priority.Presets.TryGetValue(Resume, out var saved) && c.PriorityManager.IsEmpty)
                {
                    Restore(c.PriorityManager, saved, f, r, (ILogger)log);
                }
                initialized = true;
            }
            var next = c.NextQuest?.Quest.Id;
            if (next == null) handledNext = null;
            // Don't add hidden tasks, disabled paths, or deliberately accept-only entries.
            for (int i = 0; i < count; ++i)
            {
                int index = ids.IndexOf(added[i]);
                if (slots[index].IsHidden) continue;
                var id = new QuestId(added[i]);
                if (r.TryGetQuest(id, out var q) && !q.Root.Disabled && q.FindSequence(slots[index].Sequence) != null)
                    Promote(c.PriorityManager, id, (ILogger)log, config);
            }
            // QST may confirm a follow-up before the journal diff or after a zone change.
            if (next != null && next != handledNext && !c.NextQuest!.Quest.Root.Disabled && f.IsQuestAccepted(next))
            {
                int slot = next is QuestId ? ids.IndexOf(next.Value) : -1;
                if (slot < 0 || !slots[slot].IsHidden)
                    Promote(c.PriorityManager, next, (ILogger)log, config);
                handledNext = next;
            }
        }
        catch (Exception e)
        {
            failed = true;
            ((ILogger)log).LogWarning(e, "QstPriority disabled; keeping native QST selection");
        }
    }

    private static void Restore(QuestPriorityManager manager, List<string> saved, QuestFunctions f, QuestRegistry registry, ILogger log)
    {
        var open = f.OpenQuests.ToHashSet();
        var entries = new List<ElementId>();
        bool following = open.Any(x => x is QuestId && Journal.Hildibrand.Contains(x.Value));
        foreach (string item in saved)
        {
            if (!ElementId.TryFromString(item, out var id) || id is not QuestId ||
                !registry.TryGetQuest(id, out var quest) || quest.Root.Disabled) continue;
            if (open.Contains(id))
            {
                entries.Add(id);
                continue;
            }
            int index = Array.IndexOf(Journal.Hildibrand, id.Value);
            if (index < 0 || f.IsQuestComplete(id) || f.IsQuestAccepted(id)) continue;
            // Logout between turn-in and the next acceptance leaves no active quest in this chain.
            if (!following && index > 0)
            {
                var previous = new QuestId(Journal.Hildibrand[index - 1]);
                following = Journal.CanResume(f.IsQuestComplete(previous), f.IsReadyToAcceptQuest(id));
            }
            if (following) entries.Add(id);
        }
        manager.Import(entries);
        log.LogInformation("QstPriority restored {Count} priorities", manager.Count);
    }

    private static void Promote(QuestPriorityManager manager, ElementId id, ILogger logger, Questionable.Configuration config)
    {
        if (manager.IsAcceptOnly(id)) return;
        var quests = manager.Quests;
        int i = 0;
        while (i < quests.Count && quests[i].Id != id) ++i;
        if (i == quests.Count) manager.Insert(0, id);
        else if (i > 0) manager.Move(i, 0);
        if (quests.Count == 0 || quests[0].Id != id) return;
        logger.LogInformation("QstPriority first: {Id} ({Count})", id, quests.Count);
        // Only the opt-in resume preset changes. A persistence failure must not stop live ordering.
        if (id is QuestId && config.Priority.Presets.TryGetValue(Resume, out var saved) && Journal.Remember(saved, id.ToString()))
        {
            try { ECommons.DalamudServices.Svc.PluginInterface.SavePluginConfig(config); }
            catch (Exception ex) { logger.LogWarning(ex, "QstPriority could not save resume order"); }
        }
    }
}
