using System.Numerics;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Mobs;
using BOCCHI.MobFarmer.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Ocelot.Ipc.MappingTheRealm;

public static partial class PartyAssist
{
    static readonly MovementOptions Ride = new() { UseFlight = false, UseMount = true };
    static MobFarmerConfig farm;
    static int average, partyCount, rank, missed, approachFailures;
    static uint focusId, skipId;
    static long nextPlan, noMobSince, skipUntil, focusSince, lastMove, nextFarm, holdUntil;
    static Vector3 centre, progress;
    static float closestGap;
    static bool second, wasGold, imbalance;
    static readonly Dictionary<uint,int> knownLevels = new();
    static readonly uint[] roster = new uint[8];
    static readonly uint[] members = new uint[8];
    static int memberCount;

    // patch replaces these two stubs with strongly typed getters on the
    // expanded upstream config. No reflection or config writes in combat.
    public static bool ByLevel() => false;
    public static bool GoldOnly() => false;
    public static bool NoYield() => CampPatrol.FarmRunning ||
        (game.ClientState.TerritoryType == 1252 && GoldOnly());

    static bool Busy() => game.Condition[ConditionFlag.BetweenAreas] ||
        game.Condition[ConditionFlag.BetweenAreas51] || game.Condition[ConditionFlag.LoggingOut] ||
        game.Condition[ConditionFlag.WatchingCutscene] || game.Condition[ConditionFlag.WatchingCutscene78] ||
        game.Condition[ConditionFlag.Unconscious];

    static void ReleaseFarm()
    {
        if (!CampPatrol.FarmRunning) return;
        CampPatrol.FarmRunning = false;
        try { Wait("刷怪结束"); } catch (Exception ex) { Warn(ex.Message); }
        rank = average = partyCount = missed = approachFailures = 0;
        focusId = skipId = 0;
        nextPlan = noMobSince = nextRoute = nextFarm = holdUntil = 0;
        centre = default;
    }

    static void ReadMembers(IPlayerCharacter me)
    {
        members[0] = me.EntityId;
        memberCount = 1;
        var list = game.PartyList;
        for (int i=0; i<Math.Min(8,list.Length) && memberCount<8; ++i)
        {
            var entry = list[i];
            if (entry != null && Valid(entry.EntityId) && entry.EntityId != me.EntityId)
                members[memberCount++] = entry.EntityId;
        }
    }

    static bool Ours(uint id)
    {
        if (!Valid(id)) return false;
        for (int i=0; i<memberCount; ++i) if (members[i]==id) return true;
        return false;
    }

    static unsafe int Knowledge(IPlayerCharacter character)
    {
        if (character == null || character.Address == 0) return 0;
        int l = ((BattleChara*)character.Address)->ForayInfo.Level;
        return l is >0 and <=40 ? Math.Min(20,l) : 0;
    }

    // An absent member still counts for the party threshold. Estimate unseen
    // ranks from the visible party, never from the config's monster cap.
    static unsafe int ReadAverage(IPlayerCharacter me, out int count)
    {
        var list = game.PartyList;
        count = Math.Clamp(list.Length,1,8);
        int own = Knowledge(me);
        var state = me.Address != 0 ? PlayerState.Instance() : null;
        if (state != null)
        {
            int effective = (int)state->GetContentValue(6u);
            int raw = (int)state->GetContentValue(7u);
            if (effective is >=1 and <=40) own = Math.Min(20,effective);
            else if (own==0 && raw is >=1 and <=40) own = Math.Min(20,raw);
        }
        if (own == 0) return 0;
        // Party entries remain available beyond render distance. Cache only
        // this roster's levels. Never use a departed member for a new party.
        int sum = own, known = 1, low=own, high=own;
        for (int i=0; i<8; ++i)
        {
            uint id=i<list.Length ? list[i]?.EntityId ?? 0u : 0u;
            if (roster[i]!=id) { knownLevels.Remove(roster[i]); roster[i]=id; }
        }
        for(int i=0; i<count && i<list.Length; ++i)
        {
            var e = list[i];
            if (e==null || !Valid(e.EntityId) || e.EntityId==me.EntityId) continue;
            int k = e.GameObject is IPlayerCharacter pc && pc.EntityId==e.EntityId ? Knowledge(pc) : 0;
            if (k>0) knownLevels[e.EntityId]=k;
            else knownLevels.TryGetValue(e.EntityId,out k);
            if (k>0) { sum += k; ++known; low=Math.Min(low,k); high=Math.Max(high,k); }
        }
        imbalance=high-low>=3;
        if (known<count && count==partyCount && average>0) return average;
        return sum / known;
    }

    static void SetCentre(long now, Vector3 here, bool rotate)
    {
        CancelRoute();
        second = rotate ? !second :
            Vector3.DistanceSquared(here,Centre(rank,true)) < Vector3.DistanceSquared(here,Centre(rank,false));
        centre = Centre(rank,second);
        progress = here;
        lastMove = now;
        noMobSince = nextRoute = 0;
        approachFailures = 0;
        game.PluginLog.Information($"[GoldFarm] {(wasGold ? "纯刷金币" : "CE 优先")} · {partyCount} 人 · 平均知见 {average} · {rank} 级区 {centre}");
    }

    static void UpdatePlan(long now, IPlayerCharacter me)
    {
        if (now < nextPlan) return;
        nextPlan = now + 1800;
        int value = ReadAverage(me, out int count);
        if (value==0) return;
        int target = DesiredLevel(value,count,farm.MaxMobLevel);
        if (target==0 || target==rank && partyCount==count && average==value && wasGold==GoldOnly()) return;
        average=value;
        partyCount=count;
        rank=target;
        wasGold=GoldOnly();
        missed=0;
        SetCentre(now,me.Position,false);
    }

    // Called on the framework thread only. Never retain client object handles
    // between scans. A living, owned target stays pinned across other spawns.
    static unsafe IBattleNpc Pick(IPlayerCharacter me, IBattleNpc leaderPick, bool defence, long now)
    {
        ReadMembers(me);
        float best=float.PositiveInfinity;
        IBattleNpc chosen=null;
        Vector3 here=me.Position;
        float reach=Math.Clamp(farm.MaxEuclideanDistance,10,100);
        foreach(var obj in game.ObjectTable)
        {
            if(obj is not IBattleNpc npc || !Enemy(npc)) continue;
            var pos=npc.Position;
            float d=Vector3.Distance(here,pos);
            if (d>Math.Max(48,reach) || Math.Abs(pos.Y-here.Y)>16) continue;
            uint target=(uint)npc.TargetObjectId;
            if (!Valid(target) && npc.TargetObject is { } victim) target=victim.EntityId;
            bool ours=Ours(target);
            bool keep=npc.EntityId==focusId;
            if (!ours && (defence || rank==0 || Valid(target) ||
                (npc.StatusFlags & StatusFlags.InCombat)!=0 ||
                npc.EntityId==skipId && now<skipUntil || d>reach ||
                Vector3.Distance(pos,centre)>reach || Math.Abs(pos.Y-centre.Y)>17)) continue;
            if (!ours)
            {
                if (npc.Address==0 || !MobData.TryFromNameId(npc.NameId,out var mob) ||
                    !farm.ConsiderSpecialMobs && MobData.MobsWithSpawnCondition.Contains(mob)) continue;
                var battle=(BattleChara*)npc.Address;
                if (battle->FateId!=0 || battle->ForayInfo.Level!=rank) continue;
            }
            float score=Rating(ours,leaderPick?.EntityId==npc.EntityId,
                keep || defence && npc.GameObjectId==assignedId,Valid(target),!defence,
                npc.CurrentHp/(float)Math.Max(1u,npc.MaxHp),d);
            if (score<best) { best=score; chosen=npc; }
        }
        return chosen;
    }

    static void GoToPack(IPlayerCharacter me,long now)
    {
        var here=me.Position;
        float d=Vector3.Distance(here,centre);
        if (d<=13)
        {
            CancelRoute();
            if (noMobSince==0) noMobSince=now;
            status=$"等待 {rank} 级空闲怪";
            if (now-noMobSince<8500) return;
        }
        else
        {
            noMobSince=0;
            if (Vector3.DistanceSquared(here,progress)>6.25f)
            {
                lastMove=now;
                progress=here;
                approachFailures=0;
            }
            if (route==null && AnotherTrip())
            {
                lastMove=now;
                status="等待其他导航结束";
                return;
            }
            if (now-lastMove<36000 && approachFailures<3)
            {
                status=$"前往 {rank} 级区 · {d:0} 米";
                if (route?.IsCompleted==true) ++approachFailures;
                Move(here,centre,7,0,now,true);
                return;
            }
        }
        // Both centres empty/blocked: cool down instead of bouncing every tick.
        if (++missed%2==0) holdUntil=now+12000;
        SetCentre(now,here,true);
    }

    // A long walking detour is fine as long as we are making progress. The
    // timeout only applies to unclaimed targets, never to an active fight.
    public static bool PullExpired(float gap, bool engaged, long now)
    {
        if (engaged || gap < closestGap-1.5f)
        {
            closestGap=gap;
            focusSince=now;
            return false;
        }
        return now-focusSince>22000;
    }

    static void FightOne(IPlayerCharacter me,IBattleNpc enemy,bool attack,long now)
    {
        if (focusId!=enemy.EntityId)
        {
            CancelRoute();
            HoldFire();
            nextRoute=0;
            focusId=enemy.EntityId;
            closestGap=float.PositiveInfinity;
            focusSince=now;
            game.PluginLog.Information($"[GoldFarm] {(attack ? "处理仇恨" : "集火")} · {enemy.Name.TextValue}");
        }
        if (PullExpired(Vector3.Distance(me.Position,enemy.Position),attack,now))
        {
            skipId=focusId;
            skipUntil=now+30000;
            focusId=0;
            Wait("目标无法接近，换一只");
            return;
        }
        noMobSince=holdUntil=0;
        missed=0;
        lastMove=now;
        Engage(me.Position,enemy,now,false,attack ? "优先处理仇恨" : "单体集火");
    }

    static void FarmStep(IMobFarmer job, long now)
    {
        // MTR owns the whole trip including the loading screen at a shard.
        if (route!=null && destinationId==0 &&
            (game.Condition[ConditionFlag.BetweenAreas] || game.Condition[ConditionFlag.BetweenAreas51]))
        {
            lastMove=lastProgress=now;
            status="传送中";
            return;
        }
        var me=game.ObjectTable.LocalPlayer;
        if (me==null || Busy() || me.IsDead || me.CurrentHp==0 || !Point(me.Position))
        {
            Wait("等待角色恢复");
            focusId=0;
            lastMove=now;
            return;
        }
        // Defend on the road too, before checking HP, mount, CE or the pull filter.
        var danger=Pick(me,null,true,now);
        if (danger!=null) { FightOne(me,danger,true,now); return; }
        bool combatFlag=game.Condition[ConditionFlag.InCombat];
        if (combatFlag)
        {
            // A monster may momentarily clear its target during a cast.
            if (focusId!=0 && game.TargetManager.Target is IBattleNpc current &&
                current.EntityId==focusId && Enemy(current) &&
                (!Valid((uint)current.TargetObjectId) || Ours((uint)current.TargetObjectId)))
            { FightOne(me,current,true,now); return; }
            Wait("等待仇恨目标");
            focusId=0;
            return;
        }
        if (me.MaxHp==0 || me.CurrentHp*100L < me.MaxHp*(long)farm.MinimumHpPercentToPull)
        { Wait("恢复体力"); focusId=0; return; }
        if (!GoldOnly() && me.CurrentHp*100L>=me.MaxHp*95L && CampPatrol.TryCe(job,now)) return;
        UpdatePlan(now,me);
        if (rank==0) { Wait("等待知见等级"); return; }
        var free=Pick(me,null,false,now);
        if (free!=null) { FightOne(me,free,false,now); return; }
        if (focusId!=0) { Wait("寻找下一只"); focusId=0; nextRoute=0; }
        if (now<holdUntil) { status="两处暂时无目标，稍后重试"; return; }
        GoToPack(me,now);
    }

    public static bool AutoUpdate(IMobFarmer job, FarmerSpotSession spots)
    {
        long now=Environment.TickCount64;
        try
        {
            if (game.ClientState.TerritoryType!=1252 && knownLevels.Count>0) knownLevels.Clear();
            if (CampPatrol.CeOnly())
            {
                var me=game.ObjectTable.LocalPlayer;
                bool safe=game.ClientState.TerritoryType==1252 && me!=null && !Busy() &&
                    !game.Condition[ConditionFlag.InCombat] && !me.IsDead && me.MaxHp>0 &&
                    me.CurrentHp*100L>=me.MaxHp*95L;
                CampPatrol.ReturnAfterCe(job,now,safe,GoldOnly());
                if (!job.Running) return false;
            }
            if (!job.Running || job.Suspended || game.ClientState.TerritoryType!=1252 ||
                !GoldOnly() && (!ByLevel() || spots.Current!=null))
            {
                ReleaseFarm();
                return false;
            }
            if (!CampPatrol.FarmRunning)
            {
                CampPatrol.FarmRunning=true;
                chains.CancelWhere(new Func<string,bool>(PullRoute));
                combat.Disable();
                game.PluginLog.Information("[GoldFarm] 0.5.3 · 自动选点");
            }
            if (now<nextFarm) return true;
            nextFarm=now+175;
            FarmStep(job,now);
        }
        catch(Exception ex)
        {
            Warn(ex.GetBaseException().Message);
            try { Wait("等待刷怪数据"); } catch(Exception) { }
            nextFarm=now+1200;
        }
        return true;
    }
}
