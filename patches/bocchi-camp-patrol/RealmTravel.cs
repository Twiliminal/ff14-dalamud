using System.Numerics;
using System.Text.Json;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

// MTR 2 owns every movement. Its route preview exposes legs, not mutable
// waypoints. Inspect a ground query for the current leg and, on a verified
// improvement, let the native route builder replan to its original objective.
public static partial class EventGuide
{
    static ICallGateSubscriber<Vector3[],bool,Task> follow;
    static ICallGateSubscriber<uint,Vector3,CancellationToken,Task<string>> simulate;
    static ICallGateSubscriber<uint,Vector2[],float,byte,float,Task<string>> addArea;
    static ICallGateSubscriber<string,Task<bool>> removeArea;
    static ICallGateSubscriber<bool> externalWalk,externalQueue;
    static Task<string> preview, pendingArea;
    static Task<Vector3[]> sample;
    static Vector3 sampleFrom, segment, goalPoint, previewFrom, lastReplanPoint;
    static long sampleTime, nextQuery, expires, replanAfter;
    static string areaId;
    static bool replanning;
    static List<Vector3> corridor;

    static void BindMovement(IDalamudPluginInterface plugin)
    {
        follow=plugin.GetIpcSubscriber<Vector3[],bool,Task>("MappingTheRealm.MoveAlongPath");
        simulate=plugin.GetIpcSubscriber<uint,Vector3,CancellationToken,Task<string>>("MappingTheRealm.SimulateRoute");
        addArea=plugin.GetIpcSubscriber<uint,Vector2[],float,byte,float,Task<string>>("MappingTheRealm.AddAvoidanceArea");
        removeArea=plugin.GetIpcSubscriber<string,Task<bool>>("MappingTheRealm.RemoveAvoidanceArea");
        // Other plugins may still be navigating via vnavmesh. Never drive it.
        externalWalk=plugin.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
        externalQueue=plugin.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
    }

    static bool ExternalTrip() =>
        externalWalk?.HasFunction==true && externalWalk.InvokeFunc() ||
        externalQueue?.HasFunction==true && externalQueue.InvokeFunc();

    static Task WalkGround(Vector3[] points)
    {
        if (points==null || points.Length==0 || follow?.HasFunction!=true ||
            maps.IsPathing() || maps.IsMoving() || ExternalTrip()) return null;
        foreach (var point in points) if (!Valid(point)) return null;
        return follow.InvokeFunc(points,false);
    }

    static void StopWalkTask(ref Task walk)
    {
        var previous=walk;
        walk=null;
        if (previous==null) return;
        if (previous.IsFaulted) _=previous.Exception;
        if (!previous.IsCompleted && maps.IsPathingForCaller()) maps.Stop();
    }

    static Vector3 FirstLeg(string json,Vector3 destination,uint territory)
    {
        if (string.IsNullOrEmpty(json)) return destination;
        try
        {
            using var route=JsonDocument.Parse(json);
            var steps=route.RootElement.GetProperty("Steps");
            if (steps.GetArrayLength()==0) return destination;
            var step=steps[0];
            if (step.GetProperty("ToTerritoryId").GetUInt32()!=territory) return destination;
            var to=step.GetProperty("To");
            if (to.GetArrayLength()!=3) return destination;
            var point=new Vector3(to[0].GetSingle(),to[1].GetSingle(),to[2].GetSingle());
            if (ShardEnd(point,zones?.GetZone(),territory)) return point;
        }
        catch (Exception) { /* A preview is optional. Keep the native trip. */ }
        return destination;
    }

    static void ForgetCorridor()
    {
        preview=null;
        sample=null;
        corridor=null;
        goalPoint=segment=default;
        nextQuery=0;
        if (!replanning) ReleaseAvoidance();
    }

    static List<Vector3> Corridor(Vector3 here,Vector3 destination,long now)
    {
        if (!Valid(destination)) return null;
        if (goalPoint!=destination || (Valid(segment) && segment!=destination &&
            (Ground(here,segment)<5 || Ground(here,previewFrom)>30 && Ground(here,segment)>Ground(previewFrom,segment)+18)))
        {
            ForgetCorridor();
            goalPoint=destination;
            previewFrom=here;
            if (simulate?.HasFunction==true)
                preview=simulate.InvokeFunc(zone,destination,CancellationToken.None);
        }
        if (preview!=null)
        {
            if (!preview.IsCompleted) return null;
            if (preview.IsFaulted) _=preview.Exception;
            segment=preview.IsCompletedSuccessfully ? FirstLeg(preview.Result,destination,zone) : destination;
            preview=null;
        }
        if (!Valid(segment)) segment=destination;
        if (sample!=null)
        {
            if (!sample.IsCompleted) return null;
            var result=sample;
            sample=null;
            if (result.IsFaulted) _=result.Exception;
            if (!result.IsCompletedSuccessfully || result.Result==null || result.Result.Length==0 ||
                Ground(here,sampleFrom)>12 || !OwnEnd(result.Result[^1],segment,2)) return null;
            corridor=new List<Vector3>(result.Result);
        }
        if (query!=null || pendingArea!=null) return corridor;
        if (corridor!=null && Ground(here,sampleFrom)<9 && now-sampleTime<1800) return corridor;
        if (now<nextQuery || replanning) return null;
        nextQuery=now+850;
        sampleFrom=here;
        sampleTime=now;
        corridor=null;
        sample=maps.CalculatePath(here,segment,CancellationToken.None);
        return null;
    }

    static bool CanAvoid(long now) => addArea?.HasFunction==true && removeArea?.HasFunction==true &&
        pendingArea==null && areaId==null && now>=replanAfter &&
        (now>=replanAfter+12000 || Ground(from,lastReplanPoint)>32);

    static void BeginAvoidance(Vector3 point,float radius,long now)
    {
        // Positive cost is a preference. Hard exclusions (zero cost) would
        // stop a live MTR route outright and may strand a player at a bridge.
        expires=now+1700;
        pendingArea=addArea.InvokeFunc(zone,new[]{new Vector2(point.X,point.Z)},radius,1,40f);
    }

    static bool PollAvoidance(long now)
    {
        if (pendingArea==null) return true;
        if (!pendingArea.IsCompleted) return false;
        var done=pendingArea;
        pendingArea=null;
        if (done.IsFaulted) _=done.Exception;
        areaId=done.IsCompletedSuccessfully ? done.Result : null;
        if (string.IsNullOrEmpty(areaId) || now>=expires || !maps.IsPathingForCaller())
        {
            ReleaseAvoidance();
            return false;
        }
        requested=now;
        query=maps.CalculatePath(from,anchor,CancellationToken.None);
        return true;
    }

    static bool KeepAvoidance(long now)
    {
        if (areaId==null || !maps.IsPathingForCaller()) return false;
        replanning=true;
        expires=now+4500;
        replanAfter=now+5800;
        lastReplanPoint=from;
        return true;
    }

    static void RemoveArea(string id)
    {
        try { if (!string.IsNullOrEmpty(id) && removeArea?.HasFunction==true) _=removeArea.InvokeFunc(id); }
        catch (Exception e) { Warn(e); }
    }

    static void RemoveLateArea(Task<string> task)
    {
        if (task.IsFaulted) _=task.Exception;
        if (task.IsCompletedSuccessfully) RemoveArea(task.Result);
    }

    static void ReleaseAvoidance()
    {
        if (pendingArea!=null)
        {
            if (pendingArea.IsCompleted) RemoveLateArea(pendingArea);
            else _=pendingArea.ContinueWith(new Action<Task<string>>(RemoveLateArea),
                CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
        }
        pendingArea=null;
        RemoveArea(areaId);
        areaId=null;
        query=null;
        replanning=false;
        expires=0;
    }

    public static void CleanTravel()
    {
        ReleaseAvoidance();
        StopWalkTask(ref villageWalk);
        StopWalkTask(ref combatWalk);
    }
}
