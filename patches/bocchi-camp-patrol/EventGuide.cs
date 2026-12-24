extern alias BocchiUpstream;
using System.Numerics;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.CriticalEncounters;
using BOCCHI.Common.Data.Fates;
using BOCCHI.Common.Data.Goals;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Services;
using KnowledgeThreat = BocchiUpstream::BOCCHI.Treasure.Services.KnowledgeThreat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Ocelot;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;

// Runs on BOCCHI's existing framework ticks. The asynchronous mesh request only
// sees copied positions. Never retain a Dalamud object or pointer between frames.
public static class EventGuide
{
    public const string Version = "0.3.0";
    static DalamudServices game;
    static IVNavmeshIpc mesh;
    static IMappingTheRealmIpc maps;
    static IAutomatorMemory memory;
    static ICallGateSubscriber<List<Vector3>> waypoints;
    static ICallGateSubscriber<Vector3,Vector3,bool,Vector3,float,Task<List<Vector3>>> avoid;
    static bool active;
    static uint zone;
    static long nextSample, nextWarning, nextScan, nextInfo;
    static readonly List<Vector3> players = new();
    static readonly List<Vector3> threats = new();
    static readonly HashSet<uint> seen = new();
    static readonly Dictionary<int,long> excluded = new();
    static Task owner;
    static Task<List<Vector3>> query;
    static long requested;
    static Vector3 from, end, obstacle, anchor;
    static readonly List<Vector3> suffix = new();
    static int attempts, changes;
    static int travelKey;
    static long travelUntil;
    public static int Detours, Skips, Crowded;
    const float Clearance = 19f;
    const float Horizon = 68f;

    public static void Bind(DalamudServices services, IDalamudPluginInterface plugin,
        IVNavmeshIpc vnav, IMappingTheRealmIpc mtr, IAutomatorMemory store)
    {
        game = services;
        mesh = vnav;
        maps = mtr;
        memory = store;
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
        bool run = enabled && normal && !suspended && !shopping && current is 1252 or 1346;
        if (zone != current || active != run)
        {
            zone = current;
            active = run;
            ResetRoute();
            players.Clear();
            threats.Clear();
            excluded.Clear();
            travelKey = 0;
            nextSample = nextInfo = 0;
            if (active) game.PluginLog.Information("[EventGuide] 0.3.0 · 优先人群，避开高等级野怪");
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

    static bool Blocked(int key) => excluded.TryGetValue(key, out long until) && Environment.TickCount64 < until;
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
        attempts = changes = 0;
        nextScan = 0;
    }

    // Only a death in transit is a reason to skip the destination after revival.
    public static void Down()
    {
        if (active && travelKey != 0 && Environment.TickCount64 < travelUntil &&
            memory.TryRemember<GoalPathStepMemory>(out _) &&
            memory.TryRemember<GoalMemory>(out var goal) && Key(goal.Goal) == travelKey &&
            !memory.TryRemember<CommittedFateMemory>(out _) &&
            !memory.TryRemember<CommittedCriticalEncounterMemory>(out _))
        {
            excluded[travelKey] = Environment.TickCount64 + 150000;
            memory.Forget<GoalMemory>();
            game.PluginLog.Information("[EventGuide] 赶路倒地，复活后改选活动");
        }
        travelKey = 0;
        ResetRoute();
    }

    static unsafe void Scan(Vector3 me)
    {
        threats.Clear();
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
            if (enemy != null && enemy->FateId == 0 && enemy->ForayInfo.Level > level)
                threats.Add(point);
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

    static bool Accept(Vector3 me, List<Vector3> live, List<Vector3> plan, List<Vector3> mobs,
        Vector3 start, Vector3 endpoint, Vector3 threat)
    {
        if (live == null || live.Count == 0 || plan == null || plan.Count == 0 ||
            Vector3.Distance(me,start)>7 || Vector3.Distance(live[^1],endpoint)>0.8f ||
            Vector3.Distance(plan[^1],endpoint)>2.5f || Ground(threat,me) < Clearance ||
            !float.IsFinite(Length(me,live)) || Length(me,plan)>Length(me,live)*1.35f+42) return false;
        return Danger(me,plan,mobs)<0;
    }

    static bool Skip(int key)
    {
        excluded[key] = Environment.TickCount64 + 90000;
        Skips++;
        ResetRoute();
        travelKey = 0;
        return true;
    }

    // true asks the owner to use its existing DropUnreachableGoal path. Never
    // stop global navigation or reset vnav when a task changes or completes.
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
            if (now < nextScan) return false;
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
            if (current == null || current.Count == 0 || !OwnEnd(current[^1],leg.destination,leg.range)) return false;
            travelKey = Key(target.Goal);
            travelUntil = now + 12000;
            if (game.Condition[ConditionFlag.InCombat]) { query = null; return false; }
            Scan(me);
            int risk = Danger(me,current,threats);
            if (risk < 0)
            {
                attempts = 0;
                query = null;
                return false;
            }
            var mob = threats[risk];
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
                if (Accept(me,current,candidate,threats,from,end,obstacle))
                {
                    // Keep MTR in charge of arrival, mounts and cancellation. Only
                    // change the currently owned ground leg, with the same endpoint.
                    var detour = candidate;
                    while (detour.Count>1 && Vector3.Distance(detour[0],from)<1.5f) detour.RemoveAt(0);
                    if (Danger(me,detour,threats)<0 && !step.IsCompleted && maps.IsPathing())
                    {
                        mesh.FollowPath(detour,false);
                        ++changes;
                        ++Detours;
                        attempts = 0;
                        nextScan = now+600;
                        game.PluginLog.Information("[EventGuide] 已绕开前方高等级怪，继续赶往原活动");
                        return false;
                    }
                }
            }
            if (changes>=5 || attempts>=2 || Ground(me,mob)<24 || avoid == null || !avoid.HasFunction)
                return Skip(travelKey);
            end = current[^1];
            obstacle = mob;
            from = me;
            requested = now;
            ++attempts;
            // The native mesh may reject a wide corridor at a narrow bridge.
            // Retry once at a tighter radius and independently check every route.
            anchor = Rejoin(from,current,suffix);
            if (!Valid(anchor)) return Skip(travelKey);
            query = avoid.InvokeFunc(from,anchor,false,obstacle,attempts==1?23f:19f);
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
