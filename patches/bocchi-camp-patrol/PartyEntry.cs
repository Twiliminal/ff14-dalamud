using FFXIVClientStructs.FFXIV.Client.Enums;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Dalamud.Game.ClientState.Conditions;

// A temporary gap in the party list at a zone boundary must never send a
// follower to Jeffroy. Do not retain game objects or write member IDs to disk.
public static partial class EventGuide
{
    const int AwaitLeader=6, VerifySolo=7;
    const long SoloDelay=10000;
    static long soloSince, lastSoloCheck;
    const int UnknownParty=-1, Solo=0, Leader=1, Member=2;
    static readonly ulong[] islandParty=new ulong[8];
    static readonly ulong[] currentParty=new ulong[8];
    static int partySize=UnknownParty;
    static ulong observedLeader;
    static long samplePartyAt, groupSeen, stableAt, waitForParty, approachStartedAt;
    static bool acceptedForParty;
    static long queueGone;

    static void ResetParty()
    {
        partySize=UnknownParty;
        soloSince=lastSoloCheck=0;
        observedLeader=0;
        samplePartyAt=groupSeen=stableAt=waitForParty=approachStartedAt=queueGone=0;
        acceptedForParty=false;
        Array.Clear(islandParty);
        Array.Clear(currentParty);
    }

    static int ValidateParty(int count,ulong leader,ulong cid)
    {
        if (count is <2 or >8 || cid==0 || leader==0) return UnknownParty;
        Array.Sort(currentParty,0,count);
        bool self=false, found=false;
        for (int i=0;i<count;i++)
        {
            ulong id=currentParty[i];
            if (id==0 || (i>0 && id==currentParty[i-1])) return UnknownParty;
            self |= id==cid;
            found |= id==leader;
        }
        return self && found ? count : UnknownParty;
    }

    // In the instance the normal party list is available. In the village
    // a cross-world party may only exist in the cross-realm info proxy.
    static unsafe int ReadParty(out ulong lead,out bool stillInside)
    {
        lead=0; stillInside=false;
        var party=game.PartyList;
        int count=party.Length;
        if (count>8 || party.IsAlliance) return UnknownParty;
        if (count>=2)
        {
            uint leaderIndex=party.PartyLeaderIndex;
            if (leaderIndex>=count) return UnknownParty;
            for (int i=0;i<count;i++)
            {
                var member=party[i];
                if (member==null) return UnknownParty;
                currentParty[i]=member.ContentId;
                if (i==leaderIndex) lead=member.ContentId;
                if (villageSeen && member.ContentId!=ticketCid &&
                    ExpectedDuty(member.Territory.RowId)!=0) stillInside=true;
            }
            return ValidateParty(count,lead,ticketCid);
        }
        if (party.GroupManagerAddress==0) return Solo;
        var proxy=InfoProxyCrossRealm.Instance();
        if (proxy==null || !proxy->IsInCrossRealmParty) return Solo;
        if (proxy->IsInAllianceRaid || proxy->GroupCount!=1 || proxy->LocalPlayerGroupIndex>=proxy->GroupCount)
            return UnknownParty;
        ref var group=ref proxy->CrossRealmGroups[proxy->LocalPlayerGroupIndex];
        count=group.GroupMemberCount;
        if (count is <2 or >8) return UnknownParty;
        for (int i=0;i<count;i++)
        {
            ref var member=ref group.GroupMembers[i];
            currentParty[i]=member.ContentId;
            if (member.IsPartyLeader)
            {
                if (lead!=0) return UnknownParty;
                lead=member.ContentId;
            }
        }
        return ValidateParty(count,lead,ticketCid);
    }

    static void CaptureParty(long now)
    {
        if (ticketCid==0 || now<samplePartyAt) return;
        samplePartyAt=now+(lastLeft>30 ? 5000 : 500);
        int size=ReadParty(out _,out _);
        // Retain the last valid group while the server tears the instance down.
        if (size==UnknownParty || (partySize>0 && size<partySize && now-groupSeen<12000)) return;
        if (size>0) groupSeen=now;
        partySize=size;
        Array.Copy(currentParty,islandParty,size);
    }

    // During loading or a handover wait for a stable roster. A leadership
    // transfer within the same party is valid; a different party is not.
    static int EntryRole(long now)
    {
        int size=ReadParty(out var leader,out var inside);
        if (partySize>=2 && size==Solo)
        {
            observedLeader=0;
            return VerifySolo;
        }
        soloSince=lastSoloCheck=0;
        if (partySize<0 || size!=partySize)
        {
            observedLeader=0;
            return UnknownParty;
        }
        if (size==0) return Solo;
        for (int i=0;i<size;i++)
            if (islandParty[i]!=currentParty[i]) { observedLeader=0; return UnknownParty; }
        if (leader!=observedLeader)
        {
            observedLeader=leader;
            stableAt=now+(leader==ticketCid ? 3000 : 600);
        }
        if (now<stableAt || (leader==ticketCid && inside)) return UnknownParty;
        return leader==ticketCid ? Leader : Member;
    }

    // A missing list alone is inconclusive during loading. Require fresh
    // samples in the village, a readable cross-world proxy and no active queue.
    static unsafe bool SoloQueueClear()
    {
        if (game.PartyList.GroupManagerAddress==0 || game.Condition[ConditionFlag.InDutyQueue]) return false;
        var proxy=InfoProxyCrossRealm.Instance();
        if (proxy==null || proxy->IsInCrossRealmParty || proxy->IsInAllianceRaid) return false;
        var finder=ContentsFinder.Instance();
        return finder!=null && finder->QueueInfo.QueueState==ContentsFinderQueueState.None &&
            Visible("ContentsFinderConfirm")==null;
    }

    static int SoloStep(long now,bool clear)
    {
        if (!clear || !villageSeen || partySize<2 || ticketCid==0)
        {
            soloSince=lastSoloCheck=0;
            return 1;
        }
        if (soloSince==0 || now-lastSoloCheck>2000 || now<lastSoloCheck) soloSince=now;
        lastSoloCheck=now;
        if (now-soloSince<SoloDelay) return 1;
        // Keep the original character, island and mode. A late disband after
        // several minutes of waiting gets a fresh solo approach deadline.
        bool ownDialog=entryPhase is Menu or Confirm;
        ResetParty();
        partySize=Solo;
        entryStarted=approachStartedAt=now;
        if (!ownDialog)
        {
            entryPhase=Approach;
            npcId=0;
            talks=walks=0;
            issued=0;
        }
        game.PluginLog.Information("[IslandSession] 原队伍已解散，自动单排原岛区");
        return 0;
    }

    // Called every lobby tick before any approach, menu, or queue action.
    // No member ever uses the NPC, SelectString or SelectYesno.
    static int PartyStep(long now)
    {
        int role=EntryRole(now);
        if (role==VerifySolo)
        {
            StopWalk();
            waitForParty=0;
            return VerifySolo;
        }
        if (role==UnknownParty)
        {
            StopWalk();
            if (waitForParty==0)
            {
                waitForParty=now;
                if (partySize>0) game.PluginLog.Information("[EventGuide] 等待原队伍和队长信息就绪");
            }
            return now-waitForParty>120000 ? EndEntry("队伍名单不符或信息未就绪，未替其他队伍报名") : 1;
        }
        waitForParty=0;
        if (role==Member)
        {
            if (entryPhase==Approach)
            {
                StopWalk();
                entryPhase=AwaitLeader;
                game.PluginLog.Information("[EventGuide] 等待队长重排原岛区");
            }
            if (entryPhase!=AwaitLeader) return EndEntry("已开始报名后更换队长，未重复提交");
            return AwaitLeader;
        }
        if (entryPhase==AwaitLeader)
        {
            if (acceptedForParty) return 1;
            entryPhase=Approach;
        }
        if (approachStartedAt==0)
        {
            approachStartedAt=now;
            if (role==Leader) game.PluginLog.Information("[EventGuide] 队伍已就绪，由本机队长重排原岛区");
        }
        return 0;
    }

    // Only accept one pop per queue. If the leader cancels, wait for a new
    // queue without clicking a stale window or initiating anything ourselves.
    static int MemberQueue(bool ready,bool clear,uint id,bool regular,long now)
    {
        if (entryPhase!=AwaitLeader || partySize<2 || observedLeader==0 || observedLeader==ticketCid)
            return 1;
        if (clear)
        {
            if (queueGone==0) queueGone=now;
            if (now-queueGone>=1200) acceptedForParty=false;
            return 1;
        }
        queueGone=0;
        if (!ready || acceptedForParty || id==0) return 1;
        return regular && MatchesIsland(lastIsland,(int)id) ? 0 : 4;
    }

    static unsafe int FollowQueue(long now)
    {
        var finder=ContentsFinder.Instance();
        if (finder==null) return 1;
        var state=finder->QueueInfo.QueueState;
        var panel=Visible("ContentsFinderConfirm");
        var item=finder->QueueInfo.PoppedQueueEntry;
        int action=MemberQueue(state==ContentsFinderQueueState.Ready && panel!=null,
            state==ContentsFinderQueueState.None && panel==null && !game.Condition[ConditionFlag.InDutyQueue],
            item.Id,item.ContentType==ContentsType.Regular,now);
        if (action==4) return EndEntry("队长排的不是原岛区，未确认");
        if (action==0) AcceptQueue(panel,now,true);
        return 1;
    }
}
