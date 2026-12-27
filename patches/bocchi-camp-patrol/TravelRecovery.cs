using System.Numerics;
using BOCCHI.Common.Data.Fates;
using BOCCHI.Common.Data.Goals;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.StateMemory;
using Dalamud.Game.ClientState.Conditions;

public static partial class EventGuide
{
    static Vector3 lastBypass, lastMotion, lastRetry;
    static long heldUntil, quietAfterDeath, retryHard, nextChange, invalidSince;
    static int badKey, badCount;
    static int watchKey, retries;
    static long motionSince, checkMotion;
    static bool monitoring;

    // WaitingForCriticalEncounter normally stops the route at the outer edge.
    // Finish the existing approach if an enemy is still chasing us there.
    static bool ContinueToCe(bool pursued,Vector3 here,Vector3 destination,float range) =>
        pursued && Valid(here) && Valid(destination) && float.IsFinite(range) &&
        Ground(here,destination)>Math.Max(8f,range+1f) && Ground(here,destination)<60f;

    public static bool WaitAtEdge(bool inside)
    {
        if (!inside || !active) return inside;
        try
        {
            if (travelKey>=0 || Environment.TickCount64>=travelUntil ||
                !memory.TryRemember<GoalMemory>(out var goal) || Key(goal.Goal)!=travelKey ||
                !memory.TryRemember<GoalPathStepMemory>(out var route) || route.PauseWhenPlanCompletes ||
                route.GetNextPathStep()?.PathStepData is not Pathfind leg ||
                !game.Condition[ConditionFlag.InCombat] || game.ObjectTable.LocalPlayer is not { IsDead:false } pc ||
                !maps.IsPathingForCaller() || !maps.IsMoving()) return true;
            return !ContinueToCe(true,pc.Position,leg.destination,leg.PartialWithin??leg.range);
        }
        catch(Exception e) { Warn(e);return true; }
    }

    // A live pot is not automatically the best goal. In particular the old
    // validator invalidated the selected ordinary FATE for a blacklisted pot.
    public static Fate InterruptingPot(Fate pot)
    {
        if (!active || pot==null) return pot;
        return config.PreferPotFates && !Blocked(pot.Id.Value) ? pot : null;
    }

    // A zero-duration goal is not a completed event. Let the next goal settle
    // before restarting a hunt. Leave explicit treasure mode alone.
    public static bool AllowFiller(bool original) =>
        original && (!active || Environment.TickCount64>=quietAfterDeath);

    public static bool HoldFiller()
    {
        if (!active || memory==null) return false;
        long now=Environment.TickCount64;
        if (memory.TryRemember<GoalMemory>(out _) || memory.TryRemember<GoalPathStepMemory>(out _) ||
            memory.TryRemember<CommittedFateMemory>(out _) || memory.TryRemember<CommittedCriticalEncounterMemory>(out _) ||
            memory.TryRemember<WaitingForCriticalEncounterMemory>(out _) ||
            memory.TryRemember<SuspendTravelForActivityMemory>(out _) ||
            memory.TryRemember<ReturningStateMemory>(out _))
        {
            heldUntil=now+2200;
            return true;
        }
        return now<heldUntil || now<quietAfterDeath;
    }

    public static void Invalidate()
    {
        if (!active || !memory.TryRemember<GoalMemory>(out var prior)) return;
        Invalidated(Key(prior.Goal),Environment.TickCount64);
    }

    static void Invalidated(int key,long now)
    {
        if (key==0) return;
        heldUntil=now+2400;
        if (key!=badKey || now-invalidSince>2500) {badCount=0;badKey=key;invalidSince=now;}
        if (++badCount<3) return;
        badCount=0;
        if (!Blocked(key))
        {
            excluded[key]=now+15000;
            game.PluginLog.Information("[EventGuide] 连续三次目标失效，暂避 15 秒并重选活动");
        }
    }

    // Only the next part of a ground route needs to improve. A pack farther
    // ahead is checked again as the player moves. Do not accept a plan that
    // introduces a closer hazard, reverses the route or misses the destination.
    static float Gap(Vector3 me,List<Vector3> route,List<Vector3> mobs,float limit)
    {
        float len=0,best=999;
        foreach(var p in route)
        {
            var d=p-me;
            var size=Ground(me,p);
            if (size<0.01f) {me=p;continue;}
            float stop=Math.Clamp((limit-len)/size,0,1);
            foreach(var mob in mobs)
            {
                float u=Math.Clamp(((mob.X-me.X)*d.X+(mob.Z-me.Z)*d.Z)/(size*size),0,stop);
                var near=me+u*d;
                if (MathF.Abs(near.Y-mob.Y)<=7 && (len>0 || u>0))
                    best=Math.Min(best,Ground(near,mob));
            }
            len+=size;
            if (len>=limit) break;
            me=p;
        }
        return best;
    }

    static bool Better(Vector3 me,List<Vector3> live,List<Vector3> plan,List<Vector3> mobs,
        Vector3 start,Vector3 endpoint,Vector3 threat)
    {
        if (plan==null || plan.Count==0 || live==null || live.Count==0 ||
            !Valid(start)||!Valid(threat)||!Valid(endpoint) || Vector3.Distance(me,start)>7 ||
            Vector3.Distance(live[^1],endpoint)>0.8f || Vector3.Distance(plan[^1],endpoint)>2.5f ||
            !float.IsFinite(Length(me,live)) || Length(me,plan)>Length(me,live)*1.35f+42) return false;
        float horizon=Math.Clamp(Ground(me,threat)+7,32,Horizon);
        float after=Gap(me,plan,mobs,horizon);
        return after>=14f && after>Gap(me,live,mobs,horizon)+3f;
    }

    static void ResetProgress()
    {
        watchKey=retries=0;
        monitoring=false;
        motionSince=checkMotion=0;
    }

    // 0 = keep travelling, 1 = rebuild just this step, 2 = let the original
    // unavailable-goal handler choose a different destination. Count retries
    // across replacement tasks, but reset after real progress or a new goal.
    static int Measure(int key,Vector3 point,long now,bool moving)
    {
        if (!monitoring || key!=watchKey || !Valid(point))
        {
            if (key!=watchKey) {retries=0;lastRetry=point;}
            watchKey=key;
            lastMotion=point;
            motionSince=now;
            monitoring=Valid(point);
            return 0;
        }
        if (Vector3.Distance(lastRetry,point)>10f) {retries=0;lastRetry=point;}
        if (Vector3.Distance(lastMotion,point)>1.3f)
        {
            lastMotion=point;motionSince=now;
            return 0;
        }
        if (now-motionSince<(moving ? 9500 : 24000)) return 0;
        lastRetry=point;
        monitoring=false;
        if (++retries<=2) return 1;
        ResetProgress();
        return 2;
    }

    // Only before a new walking step. Do not consume the destination or
    // interrupt a Return, a manually paused plan, an engagement or a fight.
    public static Vector3 CampGoal()
    {
        if (!active || zone!=1346) return default;
        try
        {
            if (game.ClientState.TerritoryType!=zone || game.Condition[ConditionFlag.InCombat] ||
                !memory.TryRemember<GoalMemory>(out var goal) || Key(goal.Goal)==0 ||
                !memory.TryRemember<GoalPathStepMemory>(out var path) || path.RoutingFailed ||
                path.PauseWhenPlanCompletes || path.GetNextPathStep()?.PathStepData is not Pathfind leg ||
                memory.TryRemember<NavigationInterruptedMemory>(out _) ||
                memory.TryRemember<ReturningStateMemory>(out _) ||
                memory.TryRemember<SuspendTravelForActivityMemory>(out _) ||
                memory.TryRemember<CommittedFateMemory>(out _) ||
                memory.TryRemember<CommittedCriticalEncounterMemory>(out _) ||
                memory.TryRemember<WaitingForCriticalEncounterMemory>(out _) ||
                !Valid(leg.destination)) return default;
            monitoring=false;
            return leg.destination;
        }
        catch(Exception e) {Warn(e);return default;}
    }

    public static int Progress(Task step)
    {
        if (!active) return 0;
        long now=Environment.TickCount64;
        if (now<checkMotion) return 0;
        checkMotion=now+450;
        try
        {
            if (!memory.TryRemember<GoalMemory>(out var goal) || Key(goal.Goal)==0 ||
                !memory.TryRemember<GoalPathStepMemory>(out var path) ||
                path.GetNextPathStep()?.PathStepData is not Pathfind leg || path.PauseWhenPlanCompletes ||
                memory.TryRemember<NavigationInterruptedMemory>(out _) ||
                memory.TryRemember<ReturningStateMemory>(out _) ||
                memory.TryRemember<SuspendTravelForActivityMemory>(out _) ||
                memory.TryRemember<CommittedFateMemory>(out _) ||
                memory.TryRemember<CommittedCriticalEncounterMemory>(out _) ||
                memory.TryRemember<WaitingForCriticalEncounterMemory>(out _) ||
                game.ClientState.TerritoryType!=zone || game.ObjectTable.LocalPlayer is not { IsDead:false } pc ||
                game.Condition[ConditionFlag.BetweenAreas] || game.Condition[ConditionFlag.BetweenAreas51] ||
                game.Condition[ConditionFlag.InCombat] || game.Condition[ConditionFlag.Casting] ||
                game.Condition[ConditionFlag.Mounting] || game.Condition[ConditionFlag.OccupiedInQuestEvent] ||
                game.Condition[ConditionFlag.WatchingCutscene] || !maps.IsMeshReady() ||
                !Valid(leg.destination) || Vector3.Distance(pc.Position,leg.destination)<=Math.Max(5f,leg.range+1f))
            {
                monitoring=false;
                return 0;
            }
            bool walking=maps.IsMoving();
            if ((walking || maps.IsPathing()) && !maps.IsPathingForCaller())
            {
                monitoring=false;
                return 0;
            }
            int action=Measure(Key(goal.Goal),pc.Position,now,walking);
            if (action==0 || step==null || step.IsCompleted) return 0;
            heldUntil=now+3000;
            ResetRoute();
            if(action==1) game.PluginLog.Information("[EventGuide] 赶路长时间没有位移，保留本场活动并重新寻路");
            return action;
        }
        catch(Exception e) {monitoring=false;Warn(e);return 0;}
    }
}
