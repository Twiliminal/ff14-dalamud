using System.Numerics;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.UI;
using BOCCHI.MobFarmer.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin;
using Ocelot;
using Ocelot.Chain;
using Ocelot.Ipc.BossMod;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.PlayerState;

// Copied into BOCCHI.MobFarmer. Only the singleton farmer's framework update drives it.
// Keep IDs, positions and our own route task, never game object pointers across ticks.
public static partial class PartyAssist
{
    public const string Version = "0.5.3";
    const string Module = "BossMod.Autorotation.MiscAI.AutoTarget";
    const string Clear = "BossMod.Presets.ClearTransientStrategy";
    static readonly MovementOptions Walk = new() {
        UseMount = false, UseFlight = false, UseAetherytes = false, UseAethernet = false, UseWarps = false
    };

    static DalamudServices game;
    static IPlayer player;
    static IChainManager chains;
    static IFarmerCombatController combat;
    static IMappingTheRealmIpc maps;
    static IVNavmeshIpc nav;
    static IBossModIpc boss;
    static IDalamudPluginInterface plugin;
    static Dalamud.Plugin.Ipc.ICallGateSubscriber<bool> pendingMove;

    // Nav.PathfindInProgress also includes passive path queries. On CN it can
    // remain true for minutes with neither an active route nor a queued move.
    static bool AnotherTrip()
    {
        if (maps.IsPathing() || nav.IsRunning()) return true;
        if (pendingMove == null || !pendingMove.HasFunction) return nav.IsPathfinding();
        return pendingMove.InvokeFunc();
    }
    static AutomatorConfig settings;
    static string status, pinned;
    static bool fighting;
    static ulong leaderId, assignedId;
    static long nextTick, nextPin, nextWarning, nextRoute, lastProgress, soloSince;
    static Task route;
    static Vector3 endpoint, progressPoint;
    static uint destinationId;
    public static bool Active;

    public static void Bind(DalamudServices services, IPlayer user, IChainManager manager,
        IFarmerCombatController controller, IMappingTheRealmIpc mtr, IVNavmeshIpc mesh,
        IBossModIpc bossMod, IDalamudPluginInterface pi, AutomatorConfig config, MobFarmerConfig options)
    {
        game = services;
        player = user;
        chains = manager;
        combat = controller;
        maps = mtr;
        nav = mesh;
        boss = bossMod;
        plugin = pi;
        pendingMove = pi.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
        settings = config;
        farm = options;
    }

    static bool Valid(uint id) => id != 0 && id != 0xE0000000 && id != uint.MaxValue;
    static bool Point(Vector3 p) => p != Vector3.Zero && float.IsFinite(p.LengthSquared());

    // Out-of-range party members still have a party entry. Missing data must never
    // select a random pack. PartyLeaderIndex is not necessarily zero.
    public static bool Follower()
    {
        if (game.ClientState.TerritoryType is not (1252 or 1346)) return false;
        var party = game.PartyList;
        if (party.Length < 2)
        {
            if (!Active) return false;
            long now = Environment.TickCount64;
            if (soloSince == 0) soloSince = now;
            return now - soloSince < 800;
        }
        soloSince = 0;
        uint index = party.PartyLeaderIndex;
        if (index >= party.Length || index >= 8) return true;
        var leader = party[(int)index];
        if (leader == null) return true;
        if (leader.ContentId != 0 && leader.ContentId == game.PlayerState.ContentId) return false;
        return !Valid(leader.EntityId) || leader.EntityId != game.ObjectTable.LocalPlayer?.EntityId;
    }

    static bool PullRoute(string name) => name == "MobFarmer::Gather" || name == "MobFarmer::Stack" ||
        name == "MobFarmer::ToSpot";

    public static void Begin()
    {
        ReleaseFarm();
        Active = true;
        status = "等待队长";
        nextTick = nextRoute = nextPin = soloSince = 0;
        // The original Gathering/Stacking handlers can leave a trip behind on Exit.
        chains.CancelWhere(new Func<string, bool>(PullRoute));
        combat.Disable();
        game.PluginLog.Information("[PartyAssist] 跟随队长，使用队长目标");
    }

    public static bool Draw()
    {
        if (!Active && !CampPatrol.FarmRunning) return false;
        BocchiUi.LabelledValue(Active ? "组队刷怪" : GoldOnly() ? "纯刷金币" : "刷怪 · CE 优先", status ?? "准备中");
        if (!Active && imbalance) BocchiUi.MutedWrapped("队伍等级差较大，建议队长开启知见等级同步");
        if (!Active && rank > 0) BocchiUi.LabelledValue("选点", $"{partyCount} 人 · 平均知见 {average} · 目标 {rank} 级");
        return true;
    }

    static void Warn(string message)
    {
        var now = Environment.TickCount64;
        if (now < nextWarning) return;
        nextWarning = now + 15000;
        game.PluginLog.Warning("[PartyAssist] " + message);
    }

    static void Unpin()
    {
        if (pinned == null) return;
        try
        {
            var clear = plugin.GetIpcSubscriber<string, string, string, bool>(Clear);
            if (clear.HasFunction) clear.InvokeFunc(pinned, Module, "Retarget");
        }
        catch (Exception ex) { Warn(ex.Message); }
        pinned = null;
    }

    static void KeepTarget(long now)
    {
        if (now < nextPin) return;
        nextPin = now + 1500;
        var backend = settings.CombatAutorotation;
        string preset = backend == CombatAutorotation.BossMod ? "BOCCHI AR MOB" :
            backend is CombatAutorotation.WrathCombo or CombatAutorotation.RotationSolverReborn ? "BOCCHI AI MOB" : null;
        if (pinned != preset) Unpin();
        if (preset == null || !boss.IsAvailable) return;
        try
        {
            // Change only BOCCHI's temporary MOB retarget track. Never clear a whole preset.
            if (plugin.GetIpcSubscriber<string, string, string, bool>(Clear).HasFunction &&
                boss.AddTransientStrategy(preset, Module, "Retarget", "Never")) pinned = preset;
        }
        catch (Exception ex) { Warn(ex.Message); }
    }

    static void HoldFire()
    {
        if (fighting)
        {
            combat.Disable();
            fighting = false;
        }
        Unpin();
        nextPin = 0;
        if (assignedId != 0 && game.TargetManager.Target?.GameObjectId == assignedId)
            game.TargetManager.Target = null;
        assignedId = 0;
    }

    static void CancelRoute()
    {
        var own = route;
        route = null;
        destinationId = 0;
        if (own == null) return;
        if (!own.IsCompleted) maps.Stop();
        else if (own.IsFaulted) Warn(own.Exception.GetBaseException().Message);
    }

    static void Wait(string message)
    {
        status = message;
        CancelRoute();
        HoldFire();
    }

    public static void Release()
    {
        ReleaseFarm();
        if (!Active) return;
        try { Wait("已停止跟随"); }
        catch (Exception ex) { Warn(ex.Message); }
        Active = false;
        leaderId = assignedId = 0;
        fighting = false;
        soloSince = 0;
        game.PluginLog.Information("[PartyAssist] 已结束跟随");
    }

    // One in-zone trip at a time. Replan a moving destination, retry a failed
    // route and release only our own task. Never issue a global vnavmesh stop.
    static void Move(Vector3 here, Vector3 dest, float radius, uint id, long now, bool travel = false)
    {
        if (route != null)
        {
            if (Vector3.DistanceSquared(here, progressPoint) >= 2.25f)
            {
                progressPoint = here;
                lastProgress = now;
            }
            bool changed = id != destinationId;
            bool moved = Vector3.DistanceSquared(dest, endpoint) > 16f;
            if (!route.IsCompleted && !changed && now - lastProgress < (travel ? 16000 : 8500) && (!moved || now < nextRoute))
                return;
            bool failed = route.IsFaulted;
            CancelRoute();
            nextRoute = now + (failed ? 1800 : 220);
            return;
        }
        if (now < nextRoute) return;
        nextRoute = now + 800;
        if (!maps.IsAvailable || !nav.IsNavmeshReady()) { status = "等待寻路就绪"; return; }
        if (AnotherTrip()) { status = "等待其他导航结束"; return; }
        endpoint = dest;
        progressPoint = here;
        destinationId = id;
        lastProgress = now;
        nextRoute = now + 1200;
        route = maps.PathToArea(game.ClientState.TerritoryType, dest, radius, true, CancellationToken.None, travel ? Ride : Walk);
    }

    static void Follow(Vector3 here, Vector3 dest, uint id, long now)
    {
        HoldFire();
        status = "跟随队长";
        float distance = Vector3.Distance(here, dest);
        if (distance > 6 || (route != null && id == destinationId && distance > 3.5f))
            Move(here, dest, 3, id, now);
        else CancelRoute();
    }

    static bool Enemy(IBattleNpc mob) => mob != null && Valid(mob.EntityId) &&
        mob.BattleNpcKind == BattleNpcSubKind.Combatant && (mob.StatusFlags & StatusFlags.Hostile) != 0 &&
        mob.IsTargetable && !mob.IsDead && mob.CurrentHp > 0 && Point(mob.Position);

    public static void Tick()
    {
        long now = Environment.TickCount64;
        if (now < nextTick) return;
        nextTick = now + 125;
        try { Step(now); }
        catch (Exception ex)
        {
            Warn(ex.Message);
            try { Wait("等待队伍数据"); } catch (Exception) { }
            nextTick = now + 1000;
        }
    }

    static void Step(long now)
    {
        var c = game.Condition;
        var me = game.ObjectTable.LocalPlayer;
        if (me == null || me.IsDead || me.CurrentHp == 0 || c[ConditionFlag.Unconscious] ||
            c[ConditionFlag.BetweenAreas] || c[ConditionFlag.BetweenAreas51] || c[ConditionFlag.LoggingOut] ||
            c[ConditionFlag.WatchingCutscene] || c[ConditionFlag.WatchingCutscene78])
        {
            Wait("等待角色恢复");
            return;
        }
        var party = game.PartyList;
        uint index = party.PartyLeaderIndex;
        var entry = party.Length > 1 && index < party.Length && index < 8 ? party[(int)index] : null;
        if (entry == null || !Valid(entry.EntityId) || entry.EntityId == me.EntityId)
        {
            Wait("等待队长");
            return;
        }
        var key = entry.ContentId == 0 ? entry.EntityId : entry.ContentId;
        if (leaderId != key)
        {
            Wait("队长变更");
            leaderId = key;
            nextRoute = 0;
        }
        var lead = entry.GameObject as IPlayerCharacter;
        var here = me.Position;
        var enemy = lead?.TargetObject as IBattleNpc;
        // Defend even while following a leader who has no target. When the
        // leader already attacks a threat, focus the same entity.
        var threat = Pick(me, enemy, true, now);
        if (threat != null)
        {
            Engage(here, threat, now, true, "集火仇恨目标");
            return;
        }
        var dest = lead?.Position ?? entry.Position;
        if (!Point(here) || !Point(dest) || (lead == null &&
            (entry.Territory.RowId != game.ClientState.TerritoryType || entry.CurrentHP == 0)) ||
            (lead != null && (lead.EntityId != entry.EntityId || lead.IsDead || lead.CurrentHp == 0)))
        {
            Wait("等待队长返回");
            return;
        }

        if (!Enemy(enemy) || Vector3.Distance(here, dest) > 32 ||
            Vector3.Distance(dest, enemy.Position) - enemy.HitboxRadius > 32)
        {
            Follow(here, dest, entry.EntityId, now);
            return;
        }

        Engage(here, enemy, now, true, "集火队长目标");
    }

    static void Engage(Vector3 here, IBattleNpc enemy, long now, bool follow, string message)
    {
        var c = game.Condition;
        bool melee = player.IsMelee();
        float gap = Vector3.Distance(here, enemy.Position) - enemy.HitboxRadius;
        float reach = melee ? 2.9f : 22f;
        if (gap > reach + (fighting ? (melee ? 2.5f : 2f) : 0))
        {
            HoldFire();
            status = follow ? "靠近队长目标" : "靠近目标";
            Move(here, enemy.Position, enemy.HitboxRadius + (melee ? 1.6f : 16f), enemy.EntityId, now);
            return;
        }

        CancelRoute();
        if ((c[ConditionFlag.Mounted] || c[ConditionFlag.MountOrOrnamentTransition]) &&
            DismountAssist.TryDismount(c)) { HoldFire(); return; }
        var targets = game.TargetManager;
        if (targets.Target?.GameObjectId != enemy.GameObjectId)
        {
            targets.Target = enemy;
            assignedId = enemy.GameObjectId;
        }
        if (targets.Target?.GameObjectId != enemy.GameObjectId) { HoldFire(); status = "等待锁定目标"; return; }
        if (combat.RetryPrepare()) nextPin = 0;
        if (!combat.IsActive) { status = "已选中目标，等待战斗插件"; return; }
        fighting = true;
        combat.EnableFighting();
        KeepTarget(now);
        combat.Tick();
        status = message;
    }
}
