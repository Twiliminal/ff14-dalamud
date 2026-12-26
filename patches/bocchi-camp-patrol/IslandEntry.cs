using Dalamud.Game.ClientState.Objects.SubKinds;
using BOCCHI.Common.Data.Zones;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Enums;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

public static partial class EventGuide
{
    // An expiry ticket lives only in this run and on the framework thread.
    // It can never be created by a fresh login, a zone change or a wall clock.
    const uint South=1252, North=1346;
    // CN TerritoryType: both variants use PlaceName 4757, Map 1025 and o6e1.
    // IINACT recorded 0x4FE (1278) after the timed South Horn exit.
    static bool IsVillage(uint territory) => territory is 1269 or 1278;
    const int Approach=1, Menu=2, Confirm=3, Registered=4, Loading=5;
    static int entryPhase, talks, walks;
    static ulong ticketCid, npcId;
    static uint lastIsland;
    static long predictedEnd, lastSeen, entryStarted, issued, nextEntry, lastTimerSample;
    static float lastLeft;
    static bool ticking, villageSeen;
    static Vector3 approachEnd;
    static Task<List<Vector3>> villagePlan;
    static Vector3 villageStart;

    static int ExpectedDuty(uint territory) => territory==South ? 1018 : territory==North ? 1093 : 0;
    static bool MatchesIsland(uint territory,int duty) => duty>0 && ExpectedDuty(territory)==duty;
    static bool EntryNpc(uint id) => id is 1053611 or 1054159;

    static void ForgetTicket()
    {
        ResetParty();
        ticketCid=lastIsland=0;
        lastLeft=0;
        lastSeen=predictedEnd=lastTimerSample=0;
        ticking=false;
    }

    static void Observe(uint current,int duty,ulong cid,float remaining,long now)
    {
        // A final empty director can lose the duty ID before the clock.
        // Keep the last independently observed time, never infer a timeout from zero.
        if (duty==0 && current==lastIsland && cid==ticketCid) return;
        if (!MatchesIsland(current,duty) || cid==0 || !float.IsFinite(remaining) || remaining>10805)
        { ForgetTicket(); return; }
        if (cid!=ticketCid || current!=lastIsland)
        {
            ForgetTicket();
            ticketCid=cid;
            lastIsland=current;
        }
        // A director that is being destroyed may expose 0 even after manual
        // departure. Never let that create or advance our expiry prediction.
        if (remaining<=0) return;
        var estimate=now+(long)(remaining*1000);
        bool validGap=now-lastSeen<=5000 || (ticking && lastLeft<=30 && now-lastSeen<=30000);
        if (lastSeen>0 && remaining<lastLeft && validGap &&
            Math.Abs(estimate-predictedEnd)<=1500) ticking=true;
        else if (lastSeen==0 || !validGap || Math.Abs(estimate-predictedEnd)>1500)
            ticking=false;
        lastSeen=now;
        lastLeft=remaining;
        predictedEnd=estimate;
    }

    // A long frame or loading screen can hide the final few seconds.
    // Only the sampling window is wider. The predicted deadline still applies.
    static bool Expired(ulong cid,long now) =>
        ticketCid!=0 && ticketCid==cid && ticking && lastLeft>0 && lastLeft<=30 &&
        now>=predictedEnd-(lastLeft<=3 ? 500 : 0) && now-predictedEnd<=60000;

    static int BeginReturn(long now)
    {
        entryPhase=Approach;
        entryStarted=now;
        nextEntry=now+1300;
        game.PluginLog.Information("[EventGuide] 准备重新进岛，等待幻境村读图完成");
        return 2;
    }

    static void StopWalk()
    {
        villagePlan=null;
        var end=approachEnd;
        approachEnd=default;
        if (!Valid(end) || !IsVillage(game?.ClientState.TerritoryType??0) ||
            waypoints?.HasFunction!=true || mesh==null || !mesh.IsRunning()) return;
        var pts=waypoints.InvokeFunc();
        if (pts!=null && pts.Count>0 && Vector3.DistanceSquared(pts[^1],end)<0.16f) mesh.Stop();
    }

    public static void CancelEntry()
    {
        entryPhase=walks=talks=0;
        entryStarted=issued=nextEntry=0;
        villageSeen=false;
        npcId=0;
        ForgetTicket();
        try { StopWalk(); } catch(Exception e){ Warn(e); }
    }

    static int EndEntry(string note)
    {
        CancelEntry();
        game.PluginLog.Warning("[EventGuide] 暂停重进 · "+note);
        game.ChatGui.PrintError("[BOCCHI] 暂停重进 · "+note);
        return 4;
    }

    // IslandSession runs before every owner. 0 pass, 1 hold, 2 arrived in
    // village, 3 ready to restore the owner, 4 cancel without restarting.
    public static unsafe int Session(bool on,bool optIn)
    {
        try
        {
            if (!on || game==null || (!optIn && entryPhase==0))
            {
                if(entryPhase!=0 || ticketCid!=0) CancelEntry();
                return 0;
            }
            var now=Environment.TickCount64;
            var current=game.ClientState.TerritoryType;
            var transit=game.Condition[ConditionFlag.BetweenAreas] || game.Condition[ConditionFlag.BetweenAreas51];
            // Wait through a transient territory 0 or player-state gap at a
            // confirmed expiry. Never interact while the character is absent.
            if (optIn && ticketCid!=0 && (current==0 || !game.ClientState.IsLoggedIn) &&
                (Expired(ticketCid,now) || (entryPhase!=0 && now-entryStarted<(partySize>0 ? 600000 : 180000)) ||
                 (entryPhase==0 && transit && ticking && lastLeft<=30 &&
                  now<predictedEnd && predictedEnd-now<=3000))) return 1;
            if (!optIn || !game.ClientState.IsLoggedIn)
            {
                bool was=entryPhase!=0;
                CancelEntry();
                return was?4:0;
            }
            // The native zone provider can become empty one frame before the
            // territory changes. Hold the owner once its clock has actually run out.
            if (entryPhase==0 && current==lastIsland && Expired(ticketCid,now)) return 1;
            if(entryPhase==0 && ExpectedDuty(current)!=0 && !transit)
            {
                if(now<lastTimerSample) return 0;
                var framework=EventFramework.Instance();
                var director=framework==null ? null : framework->GetPublicContentDirector();
                if (director!=null && game.PlayerState.IsLoaded)
                {
                    if (zones.GetZone().IsInForkedTower()) ForgetTicket();
                    else
                    {
                        bool first=ticketCid==0;
                        Observe(current,director->ContentFinderCondition,game.PlayerState.ContentId,director->ContentTimeLeft,now);
                        CaptureParty(now);
                        if (first && ticketCid!=0)
                            game.PluginLog.Information($"[IslandSession] 监测岛区 {current}，剩余 {lastLeft:F0} 秒");
                    }
                }
                lastTimerSample=now+200;
                return 0;
            }
            if(entryPhase==0)
            {
                // Aetheryte travel, respawn and other loading screens are not exits.
                if (current==lastIsland && lastIsland!=0) return 0;
                if (!IsVillage(current)) { ForgetTicket(); return 0; }
                if (ticketCid==0) return 0;
                if (!Expired(ticketCid,now))
                {
                    game.PluginLog.Information($"[EventGuide] 回村 {current} 未识别为到期，最后读数 {lastLeft:F1}s，计时有效 {ticking}，偏差 {now-predictedEnd}ms");
                    ForgetTicket();
                    return 0;
                }
                game.PluginLog.Information($"[EventGuide] 新月岛计时结束，返回幻境村 {current}");
                return BeginReturn(now);
            }
            if (now-entryStarted>(partySize>0 ? 600000 : 180000))
                return EndEntry("等待入岛超时，请检查入口或排队状态");
            if (current!=0 && !IsVillage(current) && current!=lastIsland) return EndEntry("已移至其他地图");
            if (now<nextEntry || transit || current==0 || !game.PlayerState.IsLoaded) return 1;
            nextEntry=now+300;
            if (game.PlayerState.ContentId!=ticketCid) return EndEntry("角色已改变");
            var pc=game.ObjectTable.LocalPlayer;
            if (pc==null || !Valid(pc.Position)) return 1;
            if (current==lastIsland)
            {
                if (!villageSeen) return 1;
                var framework=EventFramework.Instance();
                var director=framework==null ? null : framework->GetPublicContentDirector();
                if (director==null || director->ContentTimeLeft<30) return 1;
                if (!MatchesIsland(current,director->ContentFinderCondition)) return EndEntry("进入的任务不匹配");
                if (!maps.IsAvailable || !mesh.IsNavmeshReady() || zones.GetZone().TerritoryType!=current) return 1;
                CancelEntry();
                game.PluginLog.Information("[EventGuide] 已重新进入同一岛区，导航就绪");
                return 3;
            }
            if (!IsVillage(current)) return 1;
            if (!villageSeen) { villageSeen=true; nextEntry=now+1500; return 1; }
            if (pc.IsDead || game.Condition[ConditionFlag.InCombat] ||
                game.Condition[ConditionFlag.WatchingCutscene] || game.Condition[ConditionFlag.OccupiedInCutSceneEvent])
                return EndEntry("角色正忙");
            int action=PartyStep(now);
            if (action==VerifySolo) action=SoloStep(now,SoloQueueClear());
            if (action==AwaitLeader) return FollowQueue(now);
            return action==0 ? Lobby(pc,now) : action;
        }
        catch(Exception e)
        {
            bool pending=entryPhase!=0;
            CancelEntry(); Warn(e);
            return pending?4:0;
        }
    }

    static string Compact(string value) => (value??"").Replace(" ","").Replace("　","").Replace("\r","")
        .Replace("\n","").Replace("\t","").Replace("“","").Replace("”","").Replace("「","").Replace("」","")
        .Replace("\"","").Replace("＂","").Replace("《","").Replace("》","").Trim();

    // CN custom/009/CtsMkdEntrance_00929 rows 1 and 6–8. No substring match:
    // the hard-mode tower, questions about entry and unrelated prompts differ.
    static bool EntranceText(string text,uint island,bool confirmation)
    {
        string chapter=island==South?"南征之章":island==North?"北征之章":"";
        if (chapter=="") return false;
        string s=Compact(text);
        const string sync="※知见等级超过20级时，会自动将知见等级同步到20级。";
        if (confirmation && island==South && s.EndsWith(sync,StringComparison.Ordinal))
            s=s[..^sync.Length];
        string a=confirmation?"确定要进入":"进入", b=confirmation?"吗？":"";
        return s==a+"蜃景幻界新月岛"+chapter+b || s==a+chapter+b;
    }

    static unsafe AtkUnitBase* Visible(string name)
    {
        var p=(AtkUnitBase*)game.GameGui.GetAddonByName(name).Address;
        return p!=null && p->IsReady && p->IsVisible ? p : null;
    }

    static unsafe int ReadChoice(AtkUnitBase* menu,bool icons,uint island)
    {
        var popup=icons ? &((AddonSelectIconString*)menu)->PopupMenu.PopupMenu :
                          &((AddonSelectString*)menu)->PopupMenu.PopupMenu;
        if (popup->EntryCount is <1 or >16 || popup->EntryNames==null) return -1;
        int found=-1;
        for (int i=0;i<popup->EntryCount;i++)
        {
            if (popup->EntryNames[i].Value==null) continue;
            var name=new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(popup->EntryNames[i].AsSpan()).ExtractText();
            if (!EntranceText(name,island,false)) continue;
            if (found>=0) return -1;
            found=i;
        }
        return found;
    }

    // The CN entrance uses a second SelectString in some chapters. Only
    // accept the exact two-choice question after our own island selection.
    static int ConfirmationChoice(int phase,uint island,string header,string first,string second)
    {
        if (phase!=Confirm || !EntranceText(header,island,true)) return -1;
        string a=Compact(first), b=Compact(second);
        return a=="是" && b=="否" ? 0 : a=="否" && b=="是" ? 1 : -1;
    }

    static unsafe int ReadConfirmation(AtkUnitBase* menu,bool icons)
    {
        var popup=icons ? &((AddonSelectIconString*)menu)->PopupMenu.PopupMenu :
                          &((AddonSelectString*)menu)->PopupMenu.PopupMenu;
        if (popup->EntryCount!=2 || popup->EntryNames==null || popup->EntryNames[0].Value==null ||
            popup->EntryNames[1].Value==null || menu->AtkValues==null || menu->AtkValuesCount>128) return -1;
        string first=new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(popup->EntryNames[0].AsSpan()).ExtractText();
        string second=new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(popup->EntryNames[1].AsSpan()).ExtractText();
        for(int i=0;i<menu->AtkValuesCount;i++)
        {
            var item=menu->AtkValues[i];
            if (item.Type is not (AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString)
                || item.String.Value==null) continue;
            string label=new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(item.String.AsSpan()).ExtractText();
            int index=ConfirmationChoice(entryPhase,lastIsland,label,first,second);
            if (index>=0) return index;
        }
        return -1;
    }

    static bool QueueMatches(int phase,uint island,uint popped,bool regular) =>
        phase==Registered && regular && ExpectedDuty(island)>0 && popped==ExpectedDuty(island);

    static unsafe void AcceptQueue(AtkUnitBase* accept,long now,bool member)
    {
        if (accept==null) return;
        var panel=(AddonContentsFinderConfirm*)accept;
        if (panel->CommenceButton==null || !panel->CommenceButton->IsEnabled) return;
        if (member) acceptedForParty=true;
        else entryPhase=Loading;
        issued=now;
        new AddonMaster.ContentsFinderConfirm(accept).Commence();
        game.PluginLog.Information(member ? "[EventGuide] 已确认队长重排的原岛区" :
            "[EventGuide] 已确认本次新月岛排队");
    }

    static unsafe int Lobby(IPlayerCharacter pc,long now)
    {
        var cf=ContentsFinder.Instance();
        if (cf==null) return 1;
        var status=cf->QueueInfo.QueueState;
        var accept=Visible("ContentsFinderConfirm");
        if (status!=ContentsFinderQueueState.None || accept!=null || game.Condition[ConditionFlag.InDutyQueue])
        {
            if(status==ContentsFinderQueueState.InContent) return 1;
            if(entryPhase<Confirm || (entryPhase==Confirm && now-issued>18000))
                return EndEntry("已有其他排队或本次交互已过期");
            // The game or a dialog helper may have handled Yes/No between ticks.
            // Confirm is only set on our own matching menu selection.
            if(entryPhase==Confirm && status!=ContentsFinderQueueState.None) entryPhase=Registered;
            if(status==ContentsFinderQueueState.Ready && accept!=null)
            {
                var ready=cf->QueueInfo.PoppedQueueEntry;
                if (entryPhase==Loading) return 1;
                if (!QueueMatches(entryPhase,lastIsland,ready.Id,ready.ContentType==FFXIVClientStructs.FFXIV.Client.UI.Agent.ContentsType.Regular))
                    return EndEntry("等待确认的副本与本次报名不符");
                AcceptQueue(accept,now,false);
            }
            return 1;
        }
        if (entryPhase==Loading || entryPhase==Registered)
        {
            if (now-issued>35000) return EndEntry("报名后没有进入，未重复提交");
            return 1;
        }
        var plain=Visible("SelectString");
        var icons=Visible("SelectIconString");
        var prompt=Visible("SelectYesno");
        if (entryPhase==Approach)
        {
            if (plain!=null || icons!=null || prompt!=null || Visible("Talk")!=null ||
                game.Condition[ConditionFlag.OccupiedInQuestEvent]) return EndEntry("入口处已有其他对话");
            return ReachEntrance(pc,now);
        }
        // Each menu is scoped to the interaction initiated by this session.
        if (now-issued>18000) return EndEntry(entryPhase==Confirm ?
            "未识别原岛区确认窗口，未重复报名" : "未找到对应岛区选项，未操作其他窗口");
        if (game.TargetManager.Target is {} target && target.GameObjectId!=npcId)
            return EndEntry("交互目标已改变");
        if (prompt!=null)
        {
            var yes=(AddonSelectYesno*)prompt;
            if (yes->PromptText==null || yes->YesButton==null || !yes->YesButton->IsEnabled) return 1;
            string text=new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(yes->PromptText->NodeText.AsSpan()).ExtractText();
            if (!EntranceText(text,lastIsland,true)) return EndEntry("未匹配入岛提示，请手动确认");
            issued=now;
            entryPhase=Registered;
            new AddonMaster.SelectYesno(yes).Yes();
            game.PluginLog.Information("[EventGuide] 已确认进入原岛区");
            return 1;
        }
        if (entryPhase==Confirm && (plain!=null || icons!=null))
        {
            if (plain!=null && icons!=null) return 1;
            var menu=plain!=null ? plain : icons;
            int choice=ReadConfirmation(menu,plain==null);
            if (choice<0) return 1;
            issued=now;
            entryPhase=Registered;
            if (plain!=null) new AddonMaster.SelectString(menu).Entries[choice].Select();
            else new AddonMaster.SelectIconString(menu).Entries[choice].Select();
            game.PluginLog.Information("[EventGuide] 已选择原岛区确认列表中的“是”");
            return 1;
        }
        if (entryPhase==Menu && (plain!=null || icons!=null))
        {
            var menu=plain!=null ? plain : icons;
            int idx=ReadChoice(menu,plain==null,lastIsland);
            if (idx<0) return 1;
            entryPhase=Confirm;
            issued=now;
            nextEntry=now+600;
            if (plain!=null) new AddonMaster.SelectString(menu).Entries[idx].Select();
            else new AddonMaster.SelectIconString(menu).Entries[idx].Select();
            game.PluginLog.Information("[EventGuide] 已选择原岛区入口");
        }
        else if (entryPhase==Menu && now-issued>5500 && talks<2 &&
            !game.Condition[ConditionFlag.OccupiedInQuestEvent] && Visible("Talk")==null)
            entryPhase=Approach;
        return 1;
    }

    // CN quest 5313, Jeffroy (1053611), Phantom Village.
    static Vector3 VillageHint(uint area) => area==1278 ? new(-77.958374f,5f,-15.396423f) : default;

    static unsafe int ReachEntrance(IPlayerCharacter pc,long now)
    {
        if (now-approachStartedAt>80000) return EndEntry("无法靠近杰弗瑞");
        IGameObject nearest=null;
        float best=float.PositiveInfinity;
        foreach(var obj in game.ObjectTable)
        {
            if (obj==null || obj.ObjectKind!=ObjectKind.EventNpc || !EntryNpc(obj.BaseId) ||
                !obj.IsTargetable || !Valid(obj.Position) || obj.Name.TextValue!="杰弗瑞") continue;
            float distance=Vector3.Distance(pc.Position,obj.Position);
            if (distance>=best) continue;
            best=distance; nearest=obj;
        }
        // The village entrance may be outside the object table after a delay.
        // The known south-side location is only a route hint, never an NPC ID.
        Vector3 goal=nearest?.Position ?? VillageHint(game.ClientState.TerritoryType);
        if (!Valid(goal)) return 1;
        best=Vector3.Distance(pc.Position,goal);
        if (best>3.2f)
        {
            if (maps.IsPathing() || mesh.IsRunning() || !mesh.IsNavmeshReady()) return 1;
            if (villagePlan==null)
            {
                if (++walks>3) return EndEntry("未能抵达入口");
                villageStart=pc.Position;
                villagePlan=mesh.Pathfind(villageStart,goal,false,1.7f);
                return 1;
            }
            if(!villagePlan.IsCompleted) return 1;
            var plan=villagePlan;
            villagePlan=null;
            if(plan.IsFaulted) _=plan.Exception;
            if(!plan.IsCompletedSuccessfully || plan.Result==null || plan.Result.Count==0 ||
                Vector3.Distance(villageStart,pc.Position)>2 || Vector3.Distance(plan.Result[^1],goal)>3 ||
                Length(pc.Position,plan.Result)>best*2+12) return 1;
            approachEnd=plan.Result[^1];
            mesh.FollowPath(plan.Result,false);
            return 1;
        }
        StopWalk();
        if (mesh.IsRunning() || maps.IsPathing() || game.Condition[ConditionFlag.Casting]) return 1;
        var ts=TargetSystem.Instance();
        if (ts==null || nearest==null || nearest.Address==0 || pc.Address==0) return 1;
        game.TargetManager.Target=nearest;
        npcId=nearest.GameObjectId;
        issued=now;
        entryPhase=Menu;
        ++talks;
        nextEntry=now+600;
        ts->InteractWithObject((NativeObject*)nearest.Address,checkLineOfSight:true);
        game.PluginLog.Information("[EventGuide] 已与幻境村的杰弗瑞交互");
        return 1;
    }
}
