using System.Collections;
using System.Numerics;
using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Paths;
using Dalamud.Game.ClientState.Conditions;
using Ocelot;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Ocelot.Ipc.MappingTheRealm;

// Called by treasure and event handlers on the framework thread. North Horn's
// raised camp is disconnected. Do not ask for a long walk before using its shard.
public static class TreasureTransit
{
    // Ocelot no longer provides ILifestreamIpc in BOCCHI 5.1.0.2.
    // Subscribe via Dalamud and let MTR handle the trip if any provider is absent.
    static ICallGateSubscriber<bool> lifeBusy;
    static ICallGateSubscriber<uint> lifeActive;
    static ICallGateSubscriber<uint,bool> lifeTransfer;
    static IMappingTheRealmIpc maps;
    static IZoneProvider zones;
    static DalamudServices game;
    static MappingTheRealmTrip owner, eventTrip;
    static Vector3 target, approach;
    static uint landing;
    static long started, lastTick, submitted, fallbackUntil;
    static bool walking;
    static object padOwner;
    static Vector3 pad, progress;
    static long lastPad, lastProgress;
    static int padRetries;

    // Don't reset on a vertical jump or a new short-lived route to the same spot.
    static int CheckPad(object leg, Vector3 here, Vector3 goal, long now)
    {
        if (!ReferenceEquals(leg,padOwner) || Flat(goal,pad)>1.5f || MathF.Abs(goal.Y-pad.Y)>2 ||
            now-lastPad>5000 || Flat(here,progress)>2.5f) {
            padOwner=leg; progress=here; pad=goal;
            lastProgress=now; padRetries=0;
        }
        lastPad=now;
        if (now-lastProgress<(Flat(goal,here)<12 ? 12000 : 25000)) return 0;
        lastProgress=now;
        if (padRetries++==0) return 1;
        padOwner=null;
        return 2;
    }

    public static int NormalPad(MappingTheRealmTrip leg, Vector3 goal)
    {
        try {
            var me=game?.ObjectTable.LocalPlayer;
            if (me==null || game.ClientState.TerritoryType!=1346 || me.IsDead || me.IsCasting ||
                game.Condition[ConditionFlag.InCombat] || game.Condition[ConditionFlag.BetweenAreas] ||
                game.Condition[ConditionFlag.BetweenAreas51] || game.Condition[ConditionFlag.OccupiedInQuestEvent] ||
                !maps.IsMeshReady() || (maps.IsPathing() && !maps.IsPathingForCaller()) ||
                leg.Arrived || leg.Failed || !leg.IsRunning || Flat(leg.Target,goal)>2) return 0;
            var result=CheckPad(leg,me.Position,goal,Environment.TickCount64);
            if (result==1) {
                leg.Cancel();
                game.PluginLog.Information("[寻宝] 普通宝点未能靠近，重新规划一次");
            }
            return result;
        } catch(Exception) { padOwner=null;return 0; }
    }


    static void BindLife(IDalamudPluginInterface plugin)
    {
        lifeBusy=plugin.GetIpcSubscriber<bool>("Lifestream.IsBusy");
        lifeActive=plugin.GetIpcSubscriber<uint>("Lifestream.GetActiveCustomAetheryte");
        lifeTransfer=plugin.GetIpcSubscriber<uint,bool>("Lifestream.AethernetTeleportByPlaceNameId");
    }

    public static void Bind(IDalamudPluginInterface plugin, IMappingTheRealmIpc nav, IZoneProvider islands, DalamudServices services,
        MappingTheRealmTrips trips)
    {
        BindLife(plugin);
        maps=nav;
        zones=islands;
        game=services;
        eventTrip=trips.Create("NorthCamp::Event");
    }

    public static void EndEvent()
    {
        if (eventTrip?.IsRunning==true) eventTrip.Cancel();
        if (ReferenceEquals(owner,eventTrip)) Clear();
    }

    public static bool EventHop(Vector3 goal)
    {
        if (eventTrip!=null && goal!=default && ViaCamp(eventTrip,goal)) return true;
        EndEvent();
        return false;
    }

    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X-b.X,a.Z-b.Z).Length();

    static bool FromCamp(uint zone, Vector3 here, Vector3 hub, Vector3 goal) =>
        zone==1346 && Flat(here,hub)<80 && MathF.Abs(here.Y-hub.Y)<15 &&
        Flat(hub,goal)>200 && hub.Y-goal.Y>35 && float.IsFinite(goal.LengthSquared()) && goal!=default;

    static float LandingCost(uint id, Vector3 gate, Vector3 goal) =>
        id>=5572 && id<=5576 ? Flat(gate,goal)+MathF.Abs(goal.Y-gate.Y) : float.PositiveInfinity;

    static uint Choose(IZone area, Vector3 goal)
    {
        // Use only destinations unlocked by this character, never the originating crystal.
        uint best=0;
        float cost=Flat(area.GetAetherytePosition(),goal)-80;
        IList shards=area.GetAethernetShards();
        for(int i=0;i<shards.Count;i++) {
            var s=(AethernetData)shards[i];
            float d=LandingCost(s.Id,s.Position,goal);
            if (d<cost && area.IsUsableAethernetDestination(s.Id)) {
                cost=d; best=s.Id;
            }
        }
        return best;
    }

    static void Clear()
    {
        owner=null; landing=0; walking=false;
        submitted=started=lastTick=0;
    }

    static bool Native(long now,string reason)
    {
        Clear();
        fallbackUntil=now+60000;
        game?.PluginLog.Information("[北征] "+reason+"，交回原导航");
        return false;
    }

    public static bool ViaCamp(MappingTheRealmTrip trip, Vector3 goal)
    {
        long now=Environment.TickCount64;
        try {
            if (game==null || game.ClientState.TerritoryType!=1346 || now<fallbackUntil) return false;
            var me=game.ObjectTable.LocalPlayer;
            var c=game.Condition;
            if (me==null || me.IsDead || c[ConditionFlag.InCombat]) {Clear();return false;}
            if (c[ConditionFlag.BetweenAreas] || c[ConditionFlag.BetweenAreas51]) return true;
            var area=zones.GetZone();
            var here=me.Position;
            var camp=area.GetMainAetheryte();
            if (!FromCamp(area.TerritoryType,here,camp.Position,goal)) {
                if (ReferenceEquals(owner,trip)) Clear();
                return false;
            }
            if (submitted!=0 && ReferenceEquals(owner,trip)) {
                if (now-submitted<12000 || (lifeBusy?.HasFunction==true && lifeBusy.InvokeFunc() && now-submitted<20000)) return true;
                return Native(now,"传送未到达");
            }
            if (lifeBusy?.HasFunction!=true || lifeActive?.HasFunction!=true ||
                lifeTransfer?.HasFunction!=true || !maps.IsAvailable) return false;
            if (lifeBusy.InvokeFunc() || me.IsCasting || c[ConditionFlag.OccupiedInQuestEvent] ||
                c[ConditionFlag.WatchingCutscene] || c[ConditionFlag.OccupiedInCutSceneEvent] ||
                !maps.IsMeshReady() || (maps.IsPathing() && !maps.IsPathingForCaller())) return true;
            if (!ReferenceEquals(owner,trip) || now-lastTick>5000 || Flat(target,goal)>3) {
                Clear();
                landing=Choose(area,goal);
                if (landing==0) return Native(now,"没有更近的已解锁传送点");
                owner=trip; started=now; target=goal; padOwner=null;
                approach=camp.GetCampStandOffPosition(here);
                // This trip may still be finishing its own Return chain.
                trip.Cancel();
            }
            lastTick=now;
            if (now-started>16000) {
                if (walking) trip.Cancel();
                return Native(now,"前往营地水晶超时");
            }
            if (Flat(here,camp.Position)>4.25f || lifeActive.InvokeFunc()==0) {
                if (walking && (trip.Failed || trip.Arrived)) {
                    if (trip.Failed || now-started>11000) return Native(now,"未识别营地水晶");
                    return true;
                }
                if (!walking && (maps.IsPathing() || maps.IsMoving())) return true;
                trip.Go(approach,0.55f,MovementOptions.OnFoot,null,false);
                walking=true;
                return true;
            }
            // Let the short walk and its local movement finish before starting a transfer.
            if (walking) {trip.Cancel(); walking=false;return true;}
            if (maps.IsMoving() || maps.IsPathing()) return true;
            if (!lifeTransfer.InvokeFunc(landing)) return Native(now,"岛内传送不可用");
            submitted=now;
            game.PluginLog.Information("[北征] 营地先传送至 "+landing+"，落地后继续原目标");
            return true;
        } catch(Exception ex) {
            return Native(now,ex.GetBaseException().Message);
        }
    }
}
