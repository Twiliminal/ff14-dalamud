using Dalamud.Game.ClientState.Conditions;
using FateState = Dalamud.Game.ClientState.Fates.FateState;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Numerics;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace AutoLevel.LimitedJobs;

internal sealed unsafe partial class LimitedGame(IDataManager data, IClientState client, IPlayerState player,
    ICondition flags, IObjectTable objects, IFateTable fates, IGameGui gui, IPluginLog log, ITargetManager targets) : IFieldGame, IFieldSupply {
    private long _nextBook, _nextBag;
    private int _freeBagSlots = -1;
    private ulong _bagOwner;
    private int BagSlots(long now) {
        if (_bagOwner != player.ContentId || now >= _nextBag) {
            _bagOwner = player.ContentId;
            _freeBagSlots = PlayerGear.NormalFreeSlots();
            _nextBag = now + 1500;
        }
        return _freeBagSlots;
    }
    private int _pets = -1;
    private ulong _known;
    private ulong _owner;
    private int _bookFailed;
    public bool Loading => flags[ConditionFlag.BetweenAreas] || flags[ConditionFlag.BetweenAreas51] ||
        !player.IsLoaded || client.TerritoryType == 0 || objects.LocalPlayer == null;

    private bool Occupied => flags[ConditionFlag.Occupied] || flags[ConditionFlag.OccupiedInEvent] ||
        flags[ConditionFlag.OccupiedInQuestEvent] || flags[ConditionFlag.OccupiedInCutSceneEvent] ||
        flags[ConditionFlag.WatchingCutscene] || flags[ConditionFlag.WatchingCutscene78] ||
        flags[ConditionFlag.TradeOpen] || flags[ConditionFlag.MountOrOrnamentTransition] ||
        flags[ConditionFlag.Mounting] || flags[ConditionFlag.Mounting71] || flags[ConditionFlag.Jumping] ||
        flags[ConditionFlag.Crafting] || flags[ConditionFlag.Gathering] || flags[ConditionFlag.BeingMoved];

    public ProgressPoint Experience() {
        var job = player.ClassJob.Value;
        return new(player.GetClassJobLevel(job), player.GetClassJobExperience(job));
    }

    public int XpToNext(int level) => data.GetExcelSheet<ParamGrow>().TryGetRow((uint)level, out var row)
        ? (int)row.ExpToNext : 0;

    public bool Compatible(uint job) {
        if (!data.GetExcelSheet<ClassJob>().TryGetRow(job, out var row) ||
            row.Abbreviation.ExtractText() != (job == LimitedPlan.Bst ? "BST" : "BLU")) return false;
        var actions = data.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        uint[] ids = job == LimitedPlan.Bst ? [44879,44880,44881,44883,44884,44885] : [11385,11423];
        foreach (var id in ids) if (!actions.TryGetRow(id, out var a) || a.ClassJob.RowId != job || a.IsPvP) return false;
        return job == LimitedPlan.Bst || actions.TryGetRow(25880, out var sleep) && sleep.IsRoleAction && !sleep.IsPvP;
    }

    public void Note(string message) => log.Info("[Limited] " + message);

    public FieldState Read(long now, bool board, bool preview = false) {
        var pc = objects.LocalPlayer ?? throw new InvalidOperationException("未取得角色");
        var ui = UIState.Instance();
        var job = player.ClassJob.RowId;
        if (ui == null || !LimitedPlan.Supports(job)) throw new InvalidOperationException("当前职业不适用");
        var f = new FieldState {
            Now = now, Character = player.ContentId, Job = job, Progress = Experience(), Zone = client.TerritoryType,
            Position = pc.Position, Rotation = pc.Rotation, Hp = pc.MaxHp > 0 ? (float)pc.CurrentHp / pc.MaxHp : 0,
            Effective = player.EffectiveLevel, ItemLevel = ui->CurrentItemLevel,
            FreeBagSlots = board ? -1 : BagSlots(now),
            Combat = flags[ConditionFlag.InCombat], Casting = pc.IsCasting || flags[ConditionFlag.Casting],
            Busy = Occupied, Jumping = flags[ConditionFlag.Jumping], Dead = pc.IsDead || flags[ConditionFlag.Unconscious] || pc.CurrentHp == 0,
            Bound = flags[ConditionFlag.BoundByDuty] || flags[ConditionFlag.BoundByDuty56] || flags[ConditionFlag.BoundByDuty95],
            WaitingDuty = flags[ConditionFlag.WaitingForDuty] || flags[ConditionFlag.WaitingForDutyFinder],
            Mounted = flags[ConditionFlag.Mounted], Flying = flags[ConditionFlag.InFlight], Diving = flags[ConditionFlag.Diving],
            Selected = targets.Target?.GameObjectId ?? 0,
            CompanionSeconds = ui->Buddy.CompanionInfo.TimeLeft,
            CompanionCommand = ui->Buddy.CompanionInfo.ActiveCommand
        };
        if (board || f.Dead) return f;
        f.Wear = ReadWear();
        if (job == LimitedPlan.Bst) {
            ReadBook(f);
            f.CanFirst = f.Level >= 30 && UIState.IsInstanceContentUnlocked(Board.First.Content);
            f.CanSecond = f.Level >= 40 && UIState.IsInstanceContentUnlocked(Board.Second.Content);
        }
        var am = ActionManager.Instance();
        if (job == LimitedPlan.Blu && am != null) {
            f.BlueSlots = am->BlueMageActions.ToArray();
            f.Mp = pc.CurrentMp;
            f.CastId = pc.IsCasting ? pc.CastActionId : 0;
            f.ActionBusy = am->ActionQueued || am->AnimationLock > 0;
            var direct = BlueActions.Ranged(f);
            if (direct.Id != 0) f.BlueGcd = am->IsRecastTimerActive(ActionType.Action, direct.Id);
        }
        if (preview && job == LimitedPlan.Blu)
            f.BlueEquipmentPending = PlayerGear.EquippedId(0) == 0 ||
                PlayerGear.EquippedId(13) != player.ClassJob.Value.ItemSoulCrystal.RowId;
        if (preview || f.Bound || f.Busy || f.Flying || f.Diving) return f;
        if (!f.Combat && data.GetExcelSheet<TerritoryType>().TryGetRow(f.Zone, out var territory)) {
            var currents = territory.AetherCurrentCompFlgSet.RowId;
            var ps = PlayerState.Instance();
            f.CanFly = ps != null && currents > 0 && ps->IsAetherCurrentZoneComplete(currents);
        }
        var fm = FateManager.Instance();
        if (fm != null && fm->CurrentFate != null) f.InsideFate = fm->CurrentFate->FateId;
        f.Events = ReadEvents(f);
        var companion = ui->Buddy.CompanionInfo.Companion;
        uint buddy = f.Companion && companion != null && companion->CurrentHealth > 0 ? companion->EntityId : 0;
        // 只读本帧可用的仇恨条目。跨图、脱战后不沿用上一帧或列表尾部的实体。
        Span<uint> ids = stackalloc uint[32];
        int count = 0;
        if (f.Combat) {
            var haters = ui->Hater.Haters;
            count = FieldThreat.ValidCount(ui->Hater.HaterCount, Math.Min(haters.Length, ids.Length));
            for (int i = 0; i < count; ++i) ids[i] = haters[i].EntityId;
        }
        f.Targets = ReadTargets(f, pc.EntityId, buddy, ids[..count]);
        return f;
    }

    // 预检与按下开始时各取一次，只读已装备的技能。脱机、切图及其他职业不读取法书。
    public string BlueLoadout() {
        if (Loading || player.ClassJob.RowId != LimitedPlan.Blu) return "法书暂不可读";
        var am = ActionManager.Instance();
        if (am == null) return "法书暂不可读";
        var names = new List<string>();
        var rows = data.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        foreach (var id in am->BlueMageActions)
            if (id != 0 && rows.TryGetRow(id, out var row) && row.ClassJob.RowId == LimitedPlan.Blu)
                names.Add(row.Name.ExtractText());
        var inventory = InventoryManager.Instance();
        var greens = inventory == null ? -1 : inventory->GetInventoryItemCount(BirdCare.Greens, false, false, false);
        var feedStatus = am->GetActionStatus(ActionType.Item, BirdCare.Greens, objects.LocalPlayer!.GameObjectId);
        return $"青魔已装 {names.Count} 项 · {string.Join("、", names)} · 野菜 {greens} · 搭档已解锁 {QuestManager.IsQuestComplete(BirdCare.UnlockQuest)} · 野菜状态 {feedStatus}";
    }

    private void ReadBook(FieldState f) {
        if (_owner != f.Character) {
            _owner = f.Character;
            _bookFailed = 0;
            _nextBook = 0;
            _pets = -1;
            _known = 0;
        }
        if (f.Now >= _nextBook) {
            _nextBook = f.Now + 1500;
            try {
                var book = XBMManager.Instance();
                if (book == null || book->State != XBMManager.DataState.Received || book->NumUnlockedPets is < 1 or > 50) {
                    _pets = -1;
                } else if (_pets != book->NumUnlockedPets) {
                    ulong mask = 0;
                    for (uint i = 1; i <= 50; ++i) if (book->IsPetUnlocked(i)) mask |= 1UL << (int)i;
                    _pets = BitOperations.PopCount(mask) == book->NumUnlockedPets ? book->NumUnlockedPets : -1;
                    _known = mask;
                }
            } catch (Exception ex) {
                _pets = -1;
                _nextBook = f.Now + 30000;
                if (_bookFailed++ == 0) log.Warning($"[Limited] 无法确认图鉴，暂停捕获与奇盘。{ex.Message}");
            }
        }
        f.Pets = _pets;
        f.Known = _pets >= 0 ? _known : 0;
    }

    private List<EventSite> ReadEvents(FieldState f) {
        var list = new List<EventSite>();
        foreach (var fate in fates) {
            if (fate.State != FateState.Running || fate.TerritoryType.RowId != 0 && fate.TerritoryType.RowId != f.Zone ||
                fate.Radius <= 0 || fate.Level == 0 || fate.Progress >= 100) continue;
            var icon = FieldEvent.CombatIcon(fate.MapIconId, fate.IconId);
            if (icon is not (FieldEvent.Slay or FieldEvent.Boss or FieldEvent.Defend)) continue;
            if (icon != FieldEvent.Slay || f.Job == LimitedPlan.Blu) {
                if (!data.GetExcelSheet<Fate>().TryGetRow(fate.FateId, out var row) ||
                    row.SpecialFate || row.AdventEvent || row.MoonFaireEvent || row.MapIcon != icon) continue;
                if (icon == FieldEvent.Defend && !FieldEvent.SimpleDefense(row.Rule, row.ReqEventItem.RowId,
                    row.TurnInEventItem.RowId, row.EventItem.RowId, row.RequiredQuest.RowId)) continue;
            }
            var center = fate.Position;
            var distance = Vector3.Distance(center, f.Position);
            int participants = 0;
            if (distance <= 150) {
                foreach (var p in objects.PlayerObjects)
                    if (p.ObjectKind == ObjectKind.Pc && p.EntityId != player.EntityId && !p.IsDead &&
                        Vector3.DistanceSquared(p.Position, center) < fate.Radius * fate.Radius) ++participants;
            }
            var ev = new FieldEvent(fate.FateId, fate.Level, fate.MaxLevel, fate.TimeRemaining,
                fate.Progress, distance, fate.HasBonus, icon, participants);
            list.Add(new(ev, center, fate.Radius, fate.Name.TextValue));
        }
        return list;
    }

    private static bool Empty(ulong id) => id is 0 or 0xE0000000;
    private List<Target> ReadTargets(FieldState f, uint playerId, uint buddy, ReadOnlySpan<uint> haters) {
        var list = new List<Target>();
        var bases = data.GetExcelSheet<BNpcBase>();
        var action = f.Job == LimitedPlan.Bst ? 44879u : BlueActions.Ranged(f).Id;
        if (action == 0 && f.Sardine) action = 11423;
        if (action == 0) return list;
        foreach (var obj in objects) {
            if (obj is not IBattleNpc mob || mob.BattleNpcKind != BattleNpcSubKind.Combatant ||
                !mob.IsTargetable || mob.IsDead || mob.Level == 0 || mob.CurrentHp == 0 || mob.MaxHp == 0 ||
                !Empty(mob.OwnerId) || mob.Address == 0 || Vector3.DistanceSquared(mob.Position, f.Position) > 102 * 102) continue;
            var native = (BattleChara*)mob.Address;
            var fate = native->FateId;
            if (fate == 0 && (native->EventId.Id != 0 || !bases.TryGetRow(mob.BaseId, out var row) ||
                row.Rank != 0 || row.Special != 0 || mob.NameId == 541 || mob.BaseId == 19456)) {
                if (f.Job == LimitedPlan.Blu) (f.Bystanders ??= []).Add((mob.Position, mob.HitboxRadius));
                continue;
            }
            if (!ActionManager.CanUseActionOnTarget(action, (NativeObject*)mob.Address)) continue;
            var claim = native->CombatTaggerId.ObjectId;
            var target = mob.TargetObjectId;
            bool fighting = (mob.StatusFlags & StatusFlags.InCombat) != 0;
            var contact = FieldThreat.Read(mob.EntityId, playerId, buddy, target, claim, haters, f.Combat, fighting);
            bool free = !contact.Threat && Empty(claim) && Empty(target) && !fighting && mob.CurrentHp == mob.MaxHp;
            if (fate == 0 && !free && !contact.Mine && !contact.Threat &&
                !(f.Zone == 818 && mob.NameId is 8618 or 8632)) {
                if (f.Job == LimitedPlan.Blu) (f.Bystanders ??= []).Add((mob.Position, mob.HitboxRadius));
                continue;
            }
            bool marked = false, sleeping = false;
            int growth = 0;
            foreach (var status in mob.StatusList) {
                if (status.StatusId == 4626) marked = true;
                if (status.StatusId == 3 && status.RemainingTime > 0 && status.SourceId == playerId) sleeping = true;
                if (mob.NameId == 8632 && status.StatusId != 0 && !sleeping) free = false;
                if (mob.NameId == 8618 && status.StatusId != 0) {
                    // 巨大化 1 层才可再吃。未知效果、无法解析的层数一律避开。
                    growth = Math.Max(growth, status.StatusId is 1975 or 2280 && status.Param == 1 ? 1 : 3);
                }
            }
            list.Add(new(mob.GameObjectId, mob.NameId, mob.Level, fate, mob.Position, mob.HitboxRadius,
                (float)mob.CurrentHp / mob.MaxHp, contact.Mine, free, contact.Player, marked, sleeping, growth,
                contact.Companion, contact.Listed));
        }
        // 搭档先被击中时，玩家本人的战斗标记可能晚一帧。
        if (!f.Combat && list.Exists(t => t.Fate == 0 && t.Threat && !t.Sleeping)) f.Combat = true;
        return list;
    }

    public bool Unlocked(uint aetheryte) {
        var ui = UIState.Instance();
        return ui != null && aetheryte is > 0 and < 240 && ui->IsAetheryteUnlocked(aetheryte);
    }

    public bool Teleport(uint aetheryte) {
        var tp = Telepo.Instance();
        return tp != null && !MenuOpen() && Unlocked(aetheryte) && tp->Teleport(aetheryte, 0);
    }

    public bool Sync(ushort fateId) {
        var fm = FateManager.Instance();
        if (fm == null || fm->CurrentFate == null || fm->CurrentFate->FateId != fateId ||
            fm->CurrentFate->MaxLevel >= player.Level || fm->SyncedFateId == fateId) return false;
        fm->LevelSync();
        return true;
    }

    public bool Ride(bool mount) {
        var am = ActionManager.Instance();
        var id = mount ? 9u : 23u;
        return am != null && !flags[ConditionFlag.InFlight] && (!mount || !flags[ConditionFlag.InCombat]) &&
            am->GetActionStatus(ActionType.GeneralAction, id) == 0 && am->UseAction(ActionType.GeneralAction, id);
    }

    // 仅限设限特职练级调用。物品和搭档指令均核对国服表及实时可用性，不发聊天指令。
    public BirdResult OrderBird(BirdAction action) {
        if (Loading || Occupied || client.IsPvP || !LimitedPlan.Supports(player.ClassJob.RowId) ||
            flags[ConditionFlag.InCombat] || flags[ConditionFlag.Mounted] || flags[ConditionFlag.InFlight] ||
            flags[ConditionFlag.Diving] || flags[ConditionFlag.Casting] || flags[ConditionFlag.Unconscious] ||
            flags[ConditionFlag.BoundByDuty] || flags[ConditionFlag.BoundByDuty56] || flags[ConditionFlag.BoundByDuty95] ||
            flags[ConditionFlag.WaitingForDutyFinder] || flags[ConditionFlag.WaitingForDuty]) return BirdResult.Busy;
        var ui = UIState.Instance();
        var am = ActionManager.Instance();
        if (ui == null || am == null || am->AnimationLock > 0 || am->ActionQueued) return BirdResult.Busy;
        var time = ui->Buddy.CompanionInfo.TimeLeft;
        if (!float.IsFinite(time)) return BirdResult.Busy;
        if (action == BirdAction.Feed) {
            if (client.TerritoryType == LimitedPlan.Tempest.Territory || time > BirdCare.RenewAt) return BirdResult.Busy;
            if (!QuestManager.IsQuestComplete(BirdCare.UnlockQuest)) return BirdResult.Locked;
            if (!data.GetExcelSheet<Item>().TryGetRow(BirdCare.Greens, out var item) ||
                item.ItemAction.RowId != 309 || item.Name.ExtractText() != "基萨尔野菜") return BirdResult.Unsupported;
            var inv = InventoryManager.Instance();
            if (inv == null) return BirdResult.Busy;
            if (inv->GetInventoryItemCount(BirdCare.Greens, false, false, false) < 1) return BirdResult.Empty;
            // 起飞前或刚下坐骑时选中对象可能是敌人，野菜只对自身使用。
            if (objects.LocalPlayer is not { } self) return BirdResult.Busy;
            var target = self.GameObjectId;
            if (am->GetActionStatus(ActionType.Item, BirdCare.Greens, target) != 0) {
                target = 0xE0000000;
                if (am->GetActionStatus(ActionType.Item, BirdCare.Greens, target) != 0) return BirdResult.Busy;
            }
            return am->UseAction(ActionType.Item, BirdCare.Greens, target, 65535) ? BirdResult.Sent : BirdResult.Busy;
        }
        if (time <= 0 || action == BirdAction.Free && ui->Buddy.CompanionInfo.ActiveCommand == BirdCare.Free)
            return BirdResult.Busy;
        uint id = action == BirdAction.Dismiss ? BirdCare.Leave : BirdCare.Free;
        if (action is not (BirdAction.Dismiss or BirdAction.Free) ||
            !data.GetExcelSheet<BuddyAction>().TryGetRow(id, out var command) ||
            command.Name.ExtractText() != (action == BirdAction.Dismiss ? "离开" : "自由战术")) return BirdResult.Unsupported;
        // 搭档指令由 BuddyAction 处理，结果以搭档倒计时和当前战术的回读为准。
        return am->UseAction(ActionType.BuddyAction, id) ? BirdResult.Sent : BirdResult.Busy;
    }

    public bool Jump() {
        if (Occupied || flags[ConditionFlag.InFlight] || flags[ConditionFlag.InCombat] ||
            flags[ConditionFlag.Casting] || flags[ConditionFlag.Mounted]) return false;
        return Unstuck.Jump();
    }

    // CBT 是独立运行的任务，不能等普通练级计时器到期才通知它离场。
    public bool StillInFate(ushort id) {
        if (Loading || flags[ConditionFlag.Unconscious] || flags[ConditionFlag.BoundByDuty]) return false;
        var fm = FateManager.Instance();
        return fm != null && fm->CurrentFate != null && fm->CurrentFate->FateId == id &&
            fm->CurrentFate->Progress < 100;
    }

    public bool Land() {
        var am = ActionManager.Instance();
        return am != null && flags[ConditionFlag.InFlight] && flags[ConditionFlag.Mounted] &&
            am->GetActionStatus(ActionType.GeneralAction, 23) == 0 && am->UseAction(ActionType.GeneralAction, 23);
    }

    // 活着时使用通用技能 8「返回」。这一请求与倒地复活是两个独立的流程。
    public RecallRequest RecallHome() {
        if (Loading || client.IsPvP || Occupied || MenuOpen() || flags[ConditionFlag.InCombat] ||
            flags[ConditionFlag.Unconscious] || flags[ConditionFlag.Casting] || flags[ConditionFlag.BoundByDuty] ||
            flags[ConditionFlag.BoundByDuty56] || flags[ConditionFlag.BoundByDuty95] || !LimitedPlan.Supports(player.ClassJob.RowId))
            return RecallRequest.Busy;
        var am = ActionManager.Instance();
        if (am == null) return RecallRequest.Busy;
        if (am->GetActionStatus(ActionType.GeneralAction,8) != 0) return RecallRequest.Unavailable;
        return am->UseAction(ActionType.GeneralAction,8) ? RecallRequest.Sent : RecallRequest.Busy;
    }

    public ReturnRequest ConfirmRecall() {
        if (Loading || client.IsPvP || flags[ConditionFlag.InCombat] || flags[ConditionFlag.Unconscious] ||
            flags[ConditionFlag.BoundByDuty] || flags[ConditionFlag.BoundByDuty56] || flags[ConditionFlag.BoundByDuty95] ||
            Prompt() is not { } prompt) return ReturnRequest.Waiting;
        var home = player.HomeAetheryte.ValueNullable?.PlaceName.ValueNullable?.Name.ExtractText();
        if (!ReturnPrompt.MatchesRecall(prompt,home)) return ReturnRequest.OtherDialog;
        return ClickReturn();
    }

    public ReturnRequest ReturnHome() {
        if (Loading || client.IsPvP || !LimitedPlan.Supports(player.ClassJob.RowId) ||
            !flags[ConditionFlag.Unconscious] || objects.LocalPlayer is not { IsDead:true, CurrentHp:0 } ||
            flags[ConditionFlag.BoundByDuty] || flags[ConditionFlag.BoundByDuty56] || flags[ConditionFlag.BoundByDuty95])
            return ReturnRequest.Waiting;
        var agent = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentRevive.Instance();
        if (agent == null || agent->State is ReviveState.Reviving) return ReturnRequest.Waiting;
        if (agent->ResurrectionTimeLeft > 0 && !Empty(agent->ResurrectingPlayerId)) return ReturnRequest.RaiseOffered;
        if (Prompt() is not { } prompt) return ReturnRequest.Waiting;
        if (!ReturnPrompt.Matches(prompt)) return ReturnRequest.OtherDialog;
        return ClickReturn();
    }
    private ReturnRequest ClickReturn() {
        var box = (FFXIVClientStructs.FFXIV.Client.UI.AddonSelectYesno*)gui.GetAddonByName("SelectYesno",1).Address;
        if (box == null || !box->IsVisible || !box->IsReady || box->YesButton == null ||
            box->YesButton->OwnerNode == null || !box->YesButton->IsEnabled) return ReturnRequest.Waiting;
        var value = new FFXIVClientStructs.FFXIV.Component.GUI.AtkValue();
        value.SetInt(0);
        box->FireCallback(1, &value, true);
        return ReturnRequest.Sent;
    }

    public bool Select(ulong target) {
        if (objects.SearchById(target) is not IBattleNpc mob || mob.IsDead || !mob.IsTargetable ||
            mob.Address == 0 || mob.GameObjectId != target) return false;
        if (targets.Target?.GameObjectId != target) targets.Target = mob;
        return targets.Target?.GameObjectId == target;
    }

    public bool InActionRange(uint action, ulong target) => BlueReach(action, target) == 0;

    public uint BlueReach(uint action, ulong target) =>
        objects.LocalPlayer is { } pc && objects.SearchById(target) is IBattleNpc m &&
        !m.IsDead && m.IsTargetable && pc.Address != 0 && m.Address != 0 && m.GameObjectId == target &&
        ActionManager.CanUseActionOnTarget(action, (NativeObject*)m.Address)
            ? ActionManager.GetActionInRangeOrLoS(action, (NativeObject*)pc.Address, (NativeObject*)m.Address)
            : 563u;

    // 只向游戏请求朝向眼前选中的这一只敌人，不改角色配置，不接管移动。
    public bool FaceBlue(ulong target) {
        var am = ActionManager.Instance();
        if (am == null || am->ActionQueued || am->AnimationLock > 0 || Occupied ||
            player.ClassJob.RowId != LimitedPlan.Blu || flags[ConditionFlag.Mounted] ||
            objects.LocalPlayer is not { IsCasting:false, IsDead:false } ||
            targets.Target is not IBattleNpc mob || mob.GameObjectId != target ||
            mob.IsDead || !mob.IsTargetable || mob.Address == 0) return false;
        var point = mob.Position;
        am->AutoFaceTargetPosition(&point, target);
        return true;
    }

    // 仅供普通青魔补法术用。使用客户端的常规施法请求，保留目标校验和原生冷却检查。
    public BlueRequest CastBlue(uint action, ulong target) {
        var am = ActionManager.Instance();
        if (am == null || am->AnimationLock > 0 || am->ActionQueued || Occupied ||
            flags[ConditionFlag.Mounted] || player.ClassJob.RowId != LimitedPlan.Blu ||
            objects.LocalPlayer is not { IsCasting:false, IsDead:false } ||
            !am->BlueMageActions.Contains(action) || am->IsRecastTimerActive(ActionType.Action, action))
            return new(false, Busy:true);
        uint reach = 0;
        if (target == 0) target = 0xE0000000;
        else {
            if (targets.Target?.GameObjectId != target) return new(false, 563);
            reach = BlueReach(action, target);
            if (!BlueAim.CanRequest(reach)) return new(false, reach);
        }
        var status = am->GetActionStatus(ActionType.Action, action, target);
        bool sent = BlueAim.CanRequest(status) && am->UseAction(ActionType.Action, action, target);
        return new(sent, reach, status);
    }

    public bool Cast(uint action, ulong target) {
        var am = ActionManager.Instance();
        if (am == null || am->AnimationLock > 0 || am->ActionQueued || Occupied || flags[ConditionFlag.Mounted]) return false;
        if (player.ClassJob.RowId == LimitedPlan.Blu && action != 25880 &&
            (!am->BlueMageActions.Contains(action) || am->IsRecastTimerActive(ActionType.Action, action))) return false;
        if (target == 0) target = 0xE0000000;
        else if (!InActionRange(action, target)) return false;
        return am->GetActionStatus(ActionType.Action, action, target) == 0 &&
            am->UseAction(ActionType.Action, action, target);
    }

    // 每次只换一件，下一帧回读。主副手仅允许驯兽师专用斧盾。
    private int _slot, _waitingSlot;
    private uint _waitingItem;
    private long _until;
    // 仅在用户明确勾选接续时调用。用同一职业现有的完整套装，不新建、不修改、不保存。
    public string? EquipBlue() {
        if (player.ClassJob.RowId != LimitedPlan.Bst || Occupied || flags[ConditionFlag.InCombat])
            return "当前不能切换职业";
        var blue = data.GetExcelSheet<ClassJob>().GetRow(LimitedPlan.Blu);
        var level = player.GetClassJobLevel(blue);
        if (level <= 0) return "尚未解锁青魔法师";
        if (level >= LimitedPlan.Cap(LimitedPlan.Blu)) return "青魔法师已满级";
        var sets = RaptureGearsetModule.Instance();
        if (sets == null) return "无法读取套装";
        int best = -1, score = -1;
        for (int i = 0; i < sets->Entries.Length; i++) {
            if (!sets->IsValidGearset(i)) continue;
            var set = sets->GetGearset(i);
            if (set == null || set->ClassJob != LimitedPlan.Blu || set->ItemLevel <= score ||
                (set->Flags & RaptureGearsetModule.GearsetFlag.MainHandMissing) != 0 ||
                set->Items[(int)RaptureGearsetModule.GearsetItemIndex.MainHand].ItemId == 0 ||
                set->Items[(int)RaptureGearsetModule.GearsetItemIndex.SoulStone].ItemId != blue.ItemSoulCrystal.RowId) continue;
            bool missing = false;
            foreach (var part in set->Items)
                if ((part.Flags & RaptureGearsetModule.GearsetItemFlag.ItemMissing) != 0) { missing = true; break; }
            if (!missing) { best = i; score = set->ItemLevel; }
        }
        if (best < 0) return "未找到完整的青魔法师套装，驯兽师已满级";
        if (WeaponBags.ForSet(sets, best) is { } why) return why;
        if (sets->EquipGearset(best, 0) == 0) return null;
        WeaponBags.Clear();
        return "装备青魔套装失败";
    }

    public int NextOwnedLevel { get; private set; } = int.MaxValue;
    public string? GearNote { get; private set; }
    private bool _changed;
    public void ResetGear() {
        _slot = 0;
        _waitingItem = 0;
        _until = 0;
        _changed = false;
        NextOwnedLevel = int.MaxValue;
        GearNote = null;
    }

    public EquipResult Upgrade(long now, uint job) {
        if (flags[ConditionFlag.InCombat] || player.IsLevelSynced || player.ClassJob.RowId != job ||
            Occupied || !LimitedPlan.Supports(job)) return EquipResult.Blocked;
        var inv = InventoryManager.Instance();
        if (inv == null) return EquipResult.Blocked;
        if (_slot == 0 && _waitingItem == 0) ResetGear();
        if (_waitingItem != 0) {
            if (PlayerGear.EquippedId(_waitingSlot) != _waitingItem) {
                if (now < _until) return EquipResult.Pending;
                Note($"换装未生效，保留原装备。栏位 {_waitingSlot}");
                ResetGear();
                return EquipResult.Blocked;
            }
            if (_waitingSlot is 0 or 1)
                Note($"已核对{(_waitingSlot == 0 ? "主手" : "副手")}装备 {_waitingItem}");
            _waitingItem = 0;
            _changed = true;
        }

        if (job == LimitedPlan.Bst && (!data.GetExcelSheet<ClassJobCategory>().TryGetRow(203, out var bst) ||
            !bst.Unknown0 || bst.BLU)) return EquipResult.Blocked;
        var gear = data.GetExcelSheet<Item>();
        var stat = job == LimitedPlan.Bst ? 1u : 4u;
        var equipped = inv->GetInventoryContainer(InventoryType.EquippedItems);
        if (equipped == null || !equipped->IsLoaded) return EquipResult.Blocked;
        while (_slot < PlayerGear.Slots.Length) {
            var (slot, _, _) = PlayerGear.Slots[_slot++];
            if (!LimitedPlan.ArmorSlot(slot) && !(job == LimitedPlan.Bst && slot < 2)) continue;
            var from = equipped->GetInventorySlot(slot);
            if (from == null) return EquipResult.Blocked;
            var worn = from->ItemId;
            if (!gear.TryGetRow(worn, out var old) && worn != 0) return EquipResult.Blocked;
            uint il = worn == 0 ? 0 : old.LevelItem.RowId;
            int main = worn == 0 ? 0 : BattleGearSheet.Stat(old, stat, (from->Flags & InventoryItem.ItemFlags.HighQuality) != 0);
            int defense = worn == 0 ? 0 : old.DefensePhys;
            uint chosen = 0;
            InventoryType source = default;
            ushort index = 0;
            var otherRing = slot is 11 or 12 ? PlayerGear.EquippedId(23 - slot) : 0;
            // 按一栏一帧分摊，避免每帧扫描一遍全部物品。
            for (int bag = -1; bag < PlayerGear.NormalBags.Length; ++bag) {
                var type = bag < 0 ? PlayerGear.ArmoryOf(slot) : PlayerGear.NormalBags[bag];
                var container = inv->GetInventoryContainer(type);
                if (container == null || !container->IsLoaded) { ResetGear(); return EquipResult.Blocked; }
                for (int i = 0; i < container->Size; ++i) {
                    var part = container->GetInventorySlot(i);
                    if (part == null || part->ItemId == 0 || part->Condition < 3000 ||
                        !gear.TryGetRow(part->ItemId, out var item) || item.IsUnique && item.RowId == otherRing ||
                        !BattleGearSheet.Fits(item, job, slot)) continue;
                    int value = BattleGearSheet.Stat(item, stat, (part->Flags & InventoryItem.ItemFlags.HighQuality) != 0);
                    var starter = GearPolicy.Starter(item.RowId,slot,job);
                    if (item.LevelItem.RowId < il || value < main ||
                        (item.LevelItem.RowId == il && value == main && item.DefensePhys <= defense)) continue;
                    if (value <= 0 && slot > 1 && !starter && (!GearPolicy.BodySlot(slot) || item.DefensePhys <= defense)) continue;
                    if (slot == 0 && worn != 0 && item.DamagePhys < old.DamagePhys) continue;
                    // 记录真正持有的下一件升级装，普通升级不再触发整套扫描。
                    if (item.LevelEquip > player.Level) {
                        NextOwnedLevel = Math.Min(NextOwnedLevel, (int)item.LevelEquip);
                        continue;
                    }
                    main = value;
                    defense = item.DefensePhys;
                    il = item.LevelItem.RowId;
                    source = type;
                    index = (ushort)i;
                    chosen = item.RowId;
                }
            }
            if (chosen == 0) return EquipResult.Pending;
            if (PlayerGear.ItemAt(source, index) != chosen || PlayerGear.EquippedId(slot) != worn)
                return EquipResult.Blocked;
            if (WeaponBags.ForItem(slot, source, index, chosen) is { } why) {
                GearNote = why;
                return EquipResult.Blocked;
            }
            if (inv->MoveItemSlot(source, index, InventoryType.EquippedItems, (ushort)slot, true) != 0) {
                if (slot < 2) WeaponBags.Clear();
                ResetGear();
                return EquipResult.Blocked;
            }
            _waitingItem = chosen;
            _waitingSlot = slot;
            _until = now + 3500;
            return EquipResult.Pending;
        }
        _slot = 0;
        if (GearPolicy.Coffer(job, player.Level, Have) is { } box)
            GearNote = $"背包有{box}，可开箱后重新开始，保留金币";
        return _changed ? EquipResult.Changed : EquipResult.Ready;
    }
}
