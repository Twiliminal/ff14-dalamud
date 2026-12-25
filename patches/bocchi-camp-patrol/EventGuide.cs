extern alias BocchiUpstream;
using System.Numerics;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.CriticalEncounters;
using BOCCHI.Common.Data.Fates;
using BOCCHI.Common.Data.Goals;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using KnowledgeThreat = BocchiUpstream::BOCCHI.Treasure.Services.KnowledgeThreat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Ocelot;
using Ocelot.Ipc.BossMod;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;

// Runs on BOCCHI's existing framework ticks. The asynchronous mesh request only
// sees copied positions. Never retain a Dalamud object or pointer between frames.
public static partial class EventGuide
{
    public const string Version = "0.5.0";
    static DalamudServices game;
    static IVNavmeshIpc mesh;
    static IMappingTheRealmIpc maps;
    static IAutomatorMemory memory;
    static IZoneProvider zones;
    static IPlayer job;
    static IBossModIpc boss;
    static AutomatorConfig config;
    static Task<List<Vector3>> approach;
    static ulong attacker;
    static long nextTarget, nextApproach, approachStarted, followUntil;
    static Vector3 walkFrom, walkTo;
    static ICallGateSubscriber<List<Vector3>> waypoints;
    static ICallGateSubscriber<Vector3,Vector3,bool,Vector3,float,Task<List<Vector3>>> avoid;
    static bool active;
    static uint zone;
    static long nextSample, nextWarning, nextScan, nextInfo;
    static readonly List<Vector3> players = new();
    static readonly List<Vector3> threats = new();
    static readonly List<Vector3> peers = new();
    static long retryPeers;
    static bool avoidingPeer;
    static readonly HashSet<uint> seen = new();
    static readonly Dictionary<int,long> excluded = new();
    static Task owner;
    static Task<List<Vector3>> query;
    static long requested;
    static Vector3 from, end, obstacle, anchor, segmentEnd;
    static readonly List<Vector3> suffix = new();
    static int attempts, changes;
    static int travelKey, failedTrip;
    static long travelUntil;
    public static int Detours, Skips, Crowded;
    const float Clearance = 19f;
    const float Horizon = 68f;

    public static void Bind(DalamudServices services, IDalamudPluginInterface plugin,
        IVNavmeshIpc vnav, IMappingTheRealmIpc mtr, IAutomatorMemory store, IZoneProvider islands,
        IPlayer user, IBossModIpc bossMod, AutomatorConfig settings)
    {
        game = services;
        mesh = vnav;
        maps = mtr;
        memory = store;
        zones = islands;
        job = user;
        boss = bossMod;
        config = settings;
        try
        {
            waypoints = plugin.GetIpcSubscriber<List<Vector3>>("vnavmesh.Path.ListWaypoints");
            avoid = plugin.GetIpcSubscriber<Vector3,Vector3,bool,Vector3,float,Task<List<Vector3>>>("vnavmesh.Nav.PathfindAvoid");
        }
        catch (Exception e) { Warn(e); }
    }

    static bool Valid(Vector3 p) => float.IsFinite(p.LengthSquared()) && p != Vector3.Zero;
    static float Ground(Vector3 a, Vector3 b) => new Vector2(a.X-b.X,a.Z-b.Z).Length();
    static void Warn(Exception e)
    {
        long now = Environment.TickCount64;
        if (game == null || now < nextWarning) return;
        nextWarning = now + 30000;
        game.PluginLog.Warning("[EventGuide] 沿用原流程 · " + e.GetBaseException().Message);
    }

    // The extra preference is deliberately limited to the normal CE/FATE mode.
    public static void Mode(bool enabled, bool normal, bool suspended, bool shopping)
    {
        uint current = game?.ClientState.TerritoryType ?? 0;
        // Filler navigation never calls Travel, but both the activity probe and
        // selector must still share exclusions while the filler is moving.
        bool run = enabled && normal && !shopping && current is 1252 or 1346;
        if (zone != current || active != run)
        {
            zone = current;
            active = run;
            ResetRoute();
            EndDefence();
            players.Clear();
            threats.Clear();
            excluded.Clear();
            ResetProgress();
            heldUntil=0;
            quietAfterDeath=0;
            badKey=badCount=0;
            travelKey = failedTrip = 0;
            nextSample = nextInfo = 0;
            if (active) game.PluginLog.Information("[EventGuide] " + Version + " · 优先人群，避开高等级野怪");
        }
    }

    static void Sample()
    {
        long now = Environment.TickCount64;
        if (now < nextSample) return;
        nextSample = now + 700;
        players.Clear();
        seen.Clear();
        var me = game.ObjectTable.LocalPlayer;
        if (me == null) return;
        foreach (var obj in game.ObjectTable)
        {
            if (obj is not IPlayerCharacter pc || pc.IsDead || pc.EntityId == me.EntityId ||
                pc.EntityId is 0 or 0xE0000000 or uint.MaxValue || !seen.Add(pc.EntityId)) continue;
            var p = pc.Position;
            if (Valid(p)) players.Add(p);
        }
    }

    // Only count living players rendered on the same floor, close to the event.
    // One passer-by should not pull us away from an otherwise better option.
    static int Count(List<Vector3> visible, Vector3 at, float radius)
    {
        if (!Valid(at)) return 0;
        float r = Math.Clamp(float.IsFinite(radius) && radius > 0 ? radius : 35f, 18f, 62f);
        int n = 0;
        for (int i=0; i<visible.Count; ++i)
        {
            Vector3 p = visible[i];
            if (MathF.Abs(p.Y-at.Y) <= 13 && Ground(p,at) <= r) ++n;
        }
        return n < 2 ? 0 : n;
    }

    static bool Blocked(int key)
    {
        if (excluded.TryGetValue(key,out long until) && Environment.TickCount64 < until) return true;
        return memory != null && memory.TryRemember<RouteUnreachableGoalMemory>(out var skip) &&
            !skip.IsExpired && Key(skip.Goal)==key;
    }
    static int Key(IGoal goal) => goal.GoalType is CriticalEncounterGoal ce ? -(int)ce.id.Value :
        goal.GoalType is FateGoal fate ? fate.id.Value : 0;

    static void Note(int key, int count)
    {
        if (count < 2 || Environment.TickCount64 < nextInfo) return;
        nextInfo = Environment.TickCount64 + 12000;
        Crowded++;
        game.PluginLog.Information("[EventGuide] " + (key < 0 ? "CE " : "FATE ") + Math.Abs(key) +
            " 附近可见 " + count + " 人");
    }

    // Called after all upstream filters. Zero is a rejected FATE, never boost it.
    public static float Score(float original, Fate fate)
    {
        if (!active || !(original > 0) || fate == null) return original;
        try
        {
            if (Blocked(fate.Id.Value)) return 0;
            Sample();
            int count = Count(players, fate.Position, fate.Radius);
            Note(fate.Id.Value, count);
            return original + Math.Min(count, 48) * 1200f;
        }
        catch (Exception e) { Warn(e); return original; }
    }

    // With pot priority explicitly off, a populated ordinary FATE can beat a pot.
    public static Fate Choose(Fate vanilla, Fate ordinary, float potScore, float normalScore,
        AutomatorConfig config)
    {
        if (!active || config.PreferPotFates || ordinary == null || vanilla == ordinary) return vanilla;
        return normalScore >= 2400f && normalScore > potScore ? ordinary : vanilla;
    }

    // Stable ranking, no mutation of the repository. BOCCHI still checks time,
    // registration, exclusions, journal requirements and reachability itself.
    public static IReadOnlyList<CriticalEncounter> Rank(IReadOnlyList<CriticalEncounter> input)
    {
        if (!active || input == null || input.Count == 0) return input;
        try
        {
            if (input.Count == 1 && !Blocked(-(int)input[0].Id.Value)) return input;
            Sample();
            var order = new List<CriticalEncounter>(input.Count);
            var scores = new List<int>(input.Count);
            for (int i=0;i<input.Count;i++)
            {
                var ce = input[i];
                if (Blocked(-(int)ce.Id.Value)) continue;
                int n = ce.IsPreparing() ? Count(players, ce.RegistrationCenter, ce.Radius) : 0;
                int slot = scores.Count;
                while (slot > 0 && scores[slot-1] < n) --slot;
                order.Insert(slot, ce);
                scores.Insert(slot, n);
            }
            if (order.Count > 0) Note(-(int)order[0].Id.Value, scores[0]);
            return order;
        }
        catch (Exception e) { Warn(e); return input; }
    }

    static void ResetRoute()
    {
        owner = null;
        query = null;
        segmentEnd = default;
        retryPeers = 0;
        attempts = changes = 0;
        nextScan = 0;
        lastBypass = default;
        retryHard = nextChange = 0;
    }

    // The treasure service runs before the state machine and clears its
    // defence flag immediately on KO. Snapshot it before StopDefendingHunt.
    public static void FillerDown(bool defending, bool paused)
    {
        if (!active || (paused && !defending) || quietAfterDeath==long.MaxValue) return;
        quietAfterDeath=long.MaxValue;
        game.PluginLog.Information("[EventGuide] 寻宝途中倒地，本轮暂停寻宝，保留 CE 和危命");
    }

    // Only a death in transit is a reason to skip the destination after revival.
    public static void Down()
    {
        if (active)
        {
            // A lethal filler route must not immediately resume from the same
            // coffer after a raise. Do not change the user's saved hunt option.
            quietAfterDeath=memory.TryRemember<TreasureHuntSelfDefenceMemory>(out _)
                ? long.MaxValue : Math.Max(quietAfterDeath,Environment.TickCount64+300000);
        }
        if (active && travelKey != 0 && Environment.TickCount64 < travelUntil &&
            memory.TryRemember<GoalPathStepMemory>(out _) &&
            memory.TryRemember<GoalMemory>(out var goal) && Key(goal.Goal) == travelKey &&
            !memory.TryRemember<CommittedFateMemory>(out _) &&
            !memory.TryRemember<CommittedCriticalEncounterMemory>(out _))
        {
            failedTrip=travelKey;
            excluded[failedTrip]=long.MaxValue;
            memory.Forget<GoalMemory>();
            memory.Forget<WaitingForCriticalEncounterMemory>();
            game.PluginLog.Information("[EventGuide] 赶路倒地，复活后改选活动");
        }
        travelKey = 0;
        ResetRoute();
        ResetProgress();
    }

    public static void Revived()
    {
        // Start the cooldown on revival, not while the 180s raise timer runs.
        if (active && failedTrip!=0)
            excluded[failedTrip]=Environment.TickCount64+150000;
        failedTrip=0;
    }

    static unsafe void Scan(Vector3 me, ulong playerId)
    {
        threats.Clear();
        peers.Clear();
        int level = KnowledgeThreat.TryGetPlayerForayLevel(game.ObjectTable) ?? 0;
        if (level <= 0) return;
        if (zone == 1252) level = Math.Min(level,20);
        foreach (var obj in game.ObjectTable)
        {
            if (obj is not IBattleNpc npc || npc.IsDead || !npc.IsTargetable ||
                npc.BattleNpcKind != BattleNpcSubKind.Combatant ||
                (npc.StatusFlags & StatusFlags.Hostile) == 0 ||
                npc.BaseId == KnowledgeThreat.OccultIsleblazerBaseId ||
                npc.NameId == KnowledgeThreat.CrescentHauntNameId) continue;
            var point = npc.Position;
            if (!Valid(point) || Ground(point,me) > Horizon+Clearance) continue;
            var enemy = (FFXIVClientStructs.FFXIV.Client.Game.Character.BattleChara*)npc.Address;
            if (enemy == null || enemy->FateId != 0 || npc.TargetObjectId==playerId) continue;
            int rank=enemy->ForayInfo.Level;
            if (rank>level) threats.Add(point);
            else if (rank==level) peers.Add(point);
        }
    }

    // Test the actual path corridor, including long sparse segments and slopes.
    // Ignore a monster on another floor or one already behind us as we escape.
    static int Danger(Vector3 origin, List<Vector3> path, List<Vector3> mobs)
    {
        float walked = 0, first = Horizon;
        int match = -1;
        Vector3 a = origin;
        for (int j=0;j<path.Count && walked < first;j++)
        {
            Vector3 b = path[j];
            var d = b-a;
            float len = Ground(a,b);
            if (len < 0.01f) { a = b; continue; }
            for (int i=0;i<mobs.Count;i++)
            {
                Vector3 m = mobs[i];
                float t = ((m.X-a.X)*d.X + (m.Z-a.Z)*d.Z)/(len*len);
                if (t <= 0 && walked < 0.1f) continue;
                t = Math.Clamp(t,0,1);
                float ahead = walked + len*t;
                var closest = a + t*d;
                if (ahead >= first || MathF.Abs(closest.Y-m.Y) > 7 || Ground(closest,m) >= Clearance)
                    continue;
                if (Ground(origin,m) < Clearance && Ground(closest,m) >= Ground(origin,m)-0.2f) continue;
                first = ahead;
                match = i;
            }
            walked += len;
            a = b;
        }
        return match;
    }

    static float Length(Vector3 start,List<Vector3> path)
    {
        float result = 0;
        foreach (var p in path)
        {
            if (!Valid(p)) return float.PositiveInfinity;
            result += Vector3.Distance(start,p);
            start = p;
        }
        return result;
    }

    // Replan only the local part of long island routes. Asking the mesh for
    // the whole kilometre-long trip can take longer than it takes to hit aggro.
    static Vector3 Rejoin(Vector3 start, List<Vector3> route, List<Vector3> tail)
    {
        tail.Clear();
        float remaining = Horizon + 34;
        var p = start;
        for (int i=0; i<route.Count; i++)
        {
            float size = Ground(p,route[i]);
            if (size > remaining)
            {
                var at = Vector3.Lerp(p,route[i],remaining/size);
                for (int j=i; j<route.Count; j++) tail.Add(route[j]);
                return at;
            }
            p = route[i];
            remaining -= size;
        }
        return route[^1];
    }

    static List<Vector3> Join(List<Vector3> plan, List<Vector3> route, Vector3 anchor, List<Vector3> tail)
    {
        if (plan==null || plan.Count==0 || !Valid(anchor) ||
            Vector3.Distance(plan[^1],anchor)>2.5f || route.Count<tail.Count) return null;
        int start=route.Count-tail.Count;
        for (int i=0;i<tail.Count;i++)
            if (Vector3.DistanceSquared(route[start+i],tail[i])>0.1f) return null;
        var combined = new List<Vector3>(plan);
        combined.AddRange(tail);
        return combined;
    }

    // A CE can appear while an outdoor enemy is still pursuing us. Don't spend
    // ten seconds trying to summon a mount while the game forbids mounting.
    public static MovementOptions TravelOptions()
    {
        if (!active || game == null || !game.Condition[ConditionFlag.InCombat] ||
            !memory.TryRemember<GoalMemory>(out var goal) || Key(goal.Goal)==0) return null;
        return MovementOptions.OnFoot;
    }

    static bool OwnEnd(Vector3 endpoint, Vector3 destination, float range) =>
        Valid(endpoint) && Valid(destination) && Vector3.Distance(endpoint,destination) <= Math.Clamp(range,0,80)+5;

    // MappingTheRealm may walk to an unattuned shard before continuing to the
    // event. Only recognize known ground stops on this island during our own
    // active path task. Do not accept arbitrary intermediate destinations.
    static bool ShardEnd(Vector3 endpoint, IZone island, uint territory)
    {
        if (!Valid(endpoint) || island == null || territory is not (1252 or 1346) ||
            island.TerritoryType != territory) return false;
        foreach (var shard in island.GetAetherytes())
            if (Valid(shard.Position) && Vector3.DistanceSquared(endpoint,shard.Position) <= 36f)
                return true;
        return false;
    }

    static bool SetSegment(Vector3 point)
    {
        if (Valid(segmentEnd) && Vector3.DistanceSquared(point,segmentEnd) <= 0.64f) return false;
        segmentEnd = point;
        lastBypass = default;
        retryHard = nextChange = 0;
        retryPeers = 0;
        attempts = changes = 0;
        query = null;
        suffix.Clear();
        return true;
    }

    static bool Accept(Vector3 me, List<Vector3> live, List<Vector3> plan, List<Vector3> mobs,
        Vector3 start, Vector3 endpoint, Vector3 threat)
    {
        if (live == null || live.Count == 0 || plan == null || plan.Count == 0 ||
            Vector3.Distance(me,start)>7 || Vector3.Distance(live[^1],endpoint)>0.8f ||
            Vector3.Distance(plan[^1],endpoint)>2.5f || Ground(threat,me) < Clearance ||
            !float.IsFinite(Length(me,live)) || Length(me,plan)>Length(me,live)*1.35f+42) return false;
        return Danger(me,plan,mobs)<0;
    }

    // A same-level pull can lead into another pack while BOCCHI tries to
    // outrun it. Prefer a bypass, but never abandon a route solely for an
    // equal-level mob, or stop moving under attack to choose a different event.
    static int RouteRisk(Vector3 origin, List<Vector3> path, long now)
    {
        int hard=Danger(origin,path,threats);
        if (hard>=0 || now<retryPeers) return hard;
        int other=Danger(origin,path,peers);
        if (other<0) return -1;
        threats.Add(peers[other]);
        return threats.Count-1;
    }

    // PathfindAvoid can only exclude one circle. A rejected local detour
    // does not imply an unreachable event. Never cancel MTR for that reason.
    static bool BlockedRoute(int key, bool peer, bool pursued, long now)
    {
        query=null;
        attempts=0;
        retryPeers=now+3500;
        if (!peer) retryHard=now+(pursued ? 1100 : 1800);
        nextScan=now+300;
        return false;
    }

    // The Wrath recipe uses manual targeting. InCombatHandler is the upstream
    // decision to stand and fight. Do not pick neutral mobs, pull or cast.
    static bool Attacking(IBattleNpc mob, IPlayerCharacter me)
    {
        if (mob == null || mob.IsDead || !mob.IsTargetable || mob.CurrentHp == 0 ||
            mob.BattleNpcKind != BattleNpcSubKind.Combatant ||
            (mob.StatusFlags & StatusFlags.Hostile) == 0 || mob.TargetObjectId != me.GameObjectId ||
            me.GameObjectId is 0 or 0xE0000000 || !Valid(mob.Position)) return false;
        return MathF.Abs(mob.Position.Y-me.Position.Y) <= 7 &&
            Vector3.Distance(mob.Position,me.Position)-mob.HitboxRadius <= 25;
    }

    static IBattleNpc PickAttacker(IPlayerCharacter me, IGameObject current, IEnumerable<IGameObject> objects)
    {
        if (current != null && !current.IsDead && current.IsTargetable &&
            (current is not IBattleNpc npc || npc.CurrentHp > 0))
            return current is IBattleNpc enemy && Attacking(enemy,me) ? enemy : null;
        IBattleNpc best = null;
        float nearest = float.PositiveInfinity;
        foreach (var obj in objects)
        {
            if (obj is not IBattleNpc mob || !Attacking(mob,me)) continue;
            float gap = Vector3.Distance(me.Position,mob.Position)-mob.HitboxRadius;
            if (gap < nearest) { best = mob; nearest = gap; }
        }
        return best;
    }

    static bool OurWalk()
    {
        if (followUntil == 0 || waypoints == null || !waypoints.HasFunction) return false;
        var path = waypoints.InvokeFunc();
        return path != null && path.Count > 0 && Vector3.Distance(path[^1],walkTo)<0.6f;
    }

    public static void EndDefence()
    {
        try { if (OurWalk()) mesh.Stop(); }
        catch (Exception e) { Warn(e); }
        approach = null;
        attacker = 0;
        nextTarget = nextApproach = followUntil = 0;
    }

    static bool CanApproach(Vector3 start, Vector3 me, Vector3 enemy, float radius, List<Vector3> plan)
    {
        if (plan == null || plan.Count==0 || Vector3.Distance(me,start)>1.5f ||
            Length(me,plan)>Math.Min(24, Vector3.Distance(me,enemy)*1.45f+2)) return false;
        float gap = Vector3.Distance(plan[^1],enemy)-radius;
        return gap >= 0.4f && gap <= 2.8f;
    }

    // When BossMod handles movement, do not compete with it. Otherwise allow
    // a short, verified ground approach to the attacker for a melee job.
    static bool KeepApproach()
    {
        if (!active || config.CombatAutorotation is not (CombatAutorotation.WrathCombo or CombatAutorotation.RotationSolverReborn) ||
            game.ClientState.TerritoryType!=zone || !game.Condition[ConditionFlag.InCombat] ||
            game.Condition[ConditionFlag.Mounted] || game.Condition[ConditionFlag.BetweenAreas] ||
            game.Condition[ConditionFlag.BetweenAreas51]) return false;
        var me = game.ObjectTable.LocalPlayer;
        if (me == null || me.IsDead || me.IsCasting || !Valid(me.Position)) return false;
        long now = Environment.TickCount64;
        var targets = game.TargetManager;
        var current = targets.Target;
        if (now<nextTarget && followUntil==0 && approach==null) return false;
        nextTarget=now+275;
        var enemy = PickAttacker(me,current,game.ObjectTable);
        if (enemy == null) { attacker = 0; approach = null; return false; }
        if (current?.GameObjectId != enemy.GameObjectId)
        {
            targets.Target = enemy;
            if (targets.Target?.GameObjectId!=enemy.GameObjectId) return false;
            game.PluginLog.Information("[EventGuide] 切换到正在攻击自己的野怪");
        }
        if (attacker != enemy.GameObjectId)
        {
            attacker = enemy.GameObjectId;
            approach = null;
            nextApproach = now+500;
            return false;
        }
        if (boss.IsAvailable || !job.IsMelee() || maps.IsPathing() || !mesh.IsNavmeshReady()) return false;
        var here=me.Position;
        var at=enemy.Position;
        float reach=enemy.HitboxRadius;
        float distance=Vector3.Distance(here,at);
        if (distance-reach <= 2.8f || distance>23) { approach=null; return false; }
        if (followUntil != 0) return now<followUntil && Vector3.Distance(walkTo,at)-reach<3.5f && OurWalk();
        if (mesh.IsRunning()) return false;
        if (approach!=null)
        {
            if (!approach.IsCompleted && now-approachStarted<1300) return false;
            var ready=approach;
            approach=null;
            if (ready.IsFaulted) _=ready.Exception;
            if (!ready.IsCompletedSuccessfully || now-approachStarted>1400 ||
                !CanApproach(walkFrom,here,at,reach,ready.Result)) return false;
            var plan=ready.Result;
            Scan(here,me.GameObjectId);
            if (Danger(here,plan,threats)>=0) return false;
            walkTo=plan[^1];
            mesh.FollowPath(plan,false);
            followUntil=now+4300;
            return true;
        }
        if (now<nextApproach || mesh.IsPathfinding()) return false;
        walkFrom=here;
        approachStarted=now;
        nextApproach=now+2000;
        approach=mesh.Pathfind(here,at+(here-at)*((reach+1.65f)/distance),false);
        return false;
    }

    public static void Defence(IPathfinder original)
    {
        try { if (KeepApproach()) return; }
        catch (Exception e) { Warn(e); approach=null; }
        followUntil=0;
        original.Stop();
    }

    // Preserve the existing navigation task when a local detour fails.
    public static bool Travel(Task step)
    {
        try
        {
            if (!active || step == null || step.IsCompleted || waypoints == null || !waypoints.HasFunction)
            {
                if (owner != null) ResetRoute();
                return false;
            }
            if (!ReferenceEquals(step, owner))
            {
                ResetRoute();
                owner = step;
            }
            long now = Environment.TickCount64;
            if (now < nextScan || now < nextChange) return false;
            nextScan = now + 260;
            if (!memory.TryRemember<GoalMemory>(out var target) || Key(target.Goal) == 0 ||
                !memory.TryRemember<GoalPathStepMemory>(out var path) ||
                path.GetNextPathStep()?.PathStepData is not Pathfind leg ||
                path.PauseWhenPlanCompletes || memory.TryRemember<NavigationInterruptedMemory>(out _) ||
                memory.TryRemember<CommittedFateMemory>(out _) ||
                memory.TryRemember<CommittedCriticalEncounterMemory>(out _) ||
                !maps.IsPathing() || !mesh.IsRunning() || !mesh.IsNavmeshReady()) return false;
            var player = game.ObjectTable.LocalPlayer;
            if (player == null || player.IsDead || game.ClientState.TerritoryType!=zone ||
                game.Condition[ConditionFlag.BetweenAreas] || game.Condition[ConditionFlag.BetweenAreas51] ||
                game.Condition[ConditionFlag.InFlight]) return false;
            Vector3 me = player.Position;
            if (!Valid(me)) return false;
            var current = waypoints.InvokeFunc();
            if (current == null || current.Count == 0 || !Valid(leg.destination)) return false;
            bool direct = OwnEnd(current[^1],leg.destination,leg.RetryRange ?? leg.range);
            if (!direct && !ShardEnd(current[^1],zones?.GetZone(),zone)) return false;
            if (SetSegment(current[^1]) && !direct)
                game.PluginLog.Information("[EventGuide] 检查前往传送水晶的中转路线");
            travelKey = Key(target.Goal);
            travelUntil = now + 12000;
            bool pursued=game.Condition[ConditionFlag.InCombat];
            Scan(me,player.GameObjectId);
            int hardCount=threats.Count;
            int risk = RouteRisk(me,current,now);
            if (risk < 0)
            {
                attempts = 0;
                query = null;
                return false;
            }
            bool peer = risk>=hardCount;
            if (!peer && now<retryHard) return false;
            if (peer!=avoidingPeer)
            {
                avoidingPeer=peer;
                attempts=0;
                query=null;
            }
            var mob = threats[risk];
            if (changes>0 && Ground(me,lastBypass)>32f) changes=0;
            if (query!=null && Ground(obstacle,mob)>8f) { query=null; attempts=0; }
            if (query != null)
            {
                if (!query.IsCompleted && now-requested < 1100)
                {
                    nextScan = now+70;
                    return false;
                }
                Task<List<Vector3>> pending = query;
                query = null;
                if (pending.IsFaulted) _ = pending.Exception;
                var candidate = pending.IsCompletedSuccessfully && now-requested<1400
                    ? Join(pending.Result,current,anchor,suffix) : null;
                if (Accept(me,current,candidate,threats,from,end,obstacle) ||
                    (!peer && Better(me,current,candidate,threats,from,end,obstacle)))
                {
                    // Keep MTR in charge of arrival, mounts and cancellation. Only
                    // change the currently owned ground leg, with the same endpoint.
                    var detour = candidate;
                    while (detour.Count>1 && Vector3.Distance(detour[0],from)<1.5f) detour.RemoveAt(0);
                    if ((Danger(me,detour,threats)<0 ||
                        (!peer && Better(me,current,detour,threats,from,end,obstacle))) &&
                        !step.IsCompleted && maps.IsPathing())
                    {
                        mesh.FollowPath(detour,false);
                        lastBypass=me;
                        nextChange=now+1050;
                        ++changes;
                        ++Detours;
                        attempts = 0;
                        nextScan = now+600;
                        game.PluginLog.Information(peer ? "[EventGuide] 已绕开前方同级野怪" :
                            "[EventGuide] 已绕开前方高等级怪，继续赶往原活动");
                        return false;
                    }
                }
            }
            if (changes>=3 || attempts>=2 || Ground(me,mob)<21 || avoid == null || !avoid.HasFunction)
                return BlockedRoute(travelKey,peer,pursued,now);
            end = current[^1];
            obstacle = mob;
            from = me;
            requested = now;
            ++attempts;
            // The native mesh may reject a wide corridor at a narrow bridge.
            // Retry once at a tighter radius and independently check every route.
            anchor = Rejoin(from,current,suffix);
            if (!Valid(anchor)) return BlockedRoute(travelKey,peer,pursued,now);
            query = avoid.InvokeFunc(from,anchor,false,obstacle,attempts==1?24f:16f);
            nextScan = now+65;
            return false;
        }
        catch (Exception e)
        {
            Warn(e);
            query = null;
            nextScan = Environment.TickCount64 + 2000;
            return false;
        }
    }
}
