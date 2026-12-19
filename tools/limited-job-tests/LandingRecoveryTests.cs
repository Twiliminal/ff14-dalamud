using AutoLevel.LimitedJobs;
using System.Numerics;

internal static partial class Tests {
    // 东部林区复现。23:14:32 起飞，约 7 秒旧版已停止，74 秒遇敌，111 秒倒地。
    private static void LandingRecovery() {
        var from = new Vector3(-186.03845f,-1.1394953f,167.88875f);
        var goal = new Vector3(-137.28546f,-1.5027789f,171.52661f);
        var floor = new Vector3(-137.8356f,-1.6134f,171.2734f);
        var start = Start(20,43,152) with { Position=from, Mounted=true, CanFly=true,
            Targets=[Mob(9,38,20) with { Position=goal }] };
        var air = start with { Flying=true, Position=floor+Vector3.UnitY, Targets=[] };
        var contact = start with { Now=start.Now+74000, Mounted=false, Position=floor, Combat=true,
            Targets=[Mob(10,38,20) with { Position=goal, AttackingMe=true, Free=false }] };
        var ko = contact with { Now=start.Now+111000, Dead=true, Hp=0, Busy=true, Targets=[] };
        var back = start with { Zone=958, Now=ko.Now+9500, Mounted=false, Targets=[], CanFly=false };
        (World,LimitedSession) Arrive(bool terrain=false,bool enabled=true) {
            var w=new World();
            if (terrain) w.GroundAt=p=>new(p.X,floor.Y,p.Z);
            var s=w.Begin(start,new(true,false,false,false,false,ReturnHome:enabled));
            s.Tick(start);
            s.Tick(start with {Now=start.Now+300});
            s.Tick(air with {Now=start.Now+3200});
            s.Tick(air with {Now=start.Now+5200});
            s.Tick(air with {Now=start.Now+7300});
            Sequence(w,"two landing attempts at the same endpoint","fly","stop","land","land");
            return (w,s);
        }

        var slope = new Vector3(-38.96f,7.03f,411.57f);
        var previous = slope - 60*Vector3.UnitZ;
        Vector3? Surface(Vector3 pos,float r) => Math.Abs(pos.Z-slope.Z) > 2 ?
            new(pos.X,slope.Y-.18f,pos.Z) : new(pos.X,-40,pos.Z);
        Vector3? Near(Vector3 pos) => pos == slope ? slope+.7f*Vector3.UnitY : new(pos.X,slope.Y-.18f,pos.Z);
        var next = FieldFlight.Alternate(slope,previous,Surface,Near);
        Check(next is { } flat && Math.Abs(flat.Y-slope.Y)<.2f && flat.Z<slope.Z-3,
            "slope above player: ignore the bottom of the map, choose a confirmed flat spot");
        Check(FieldFlight.Alternate(slope,previous,Surface,_=>null)==null,"no alternate without reachable terrain");
        Check(FieldFlight.Alternate(slope,previous,(_,_)=>null,Near)==null,"do not trust an unconfirmed slope");
        Check(FieldFlight.Alternate(slope,previous,(_,_)=>new(0,-40,0),Near)==null,"no descent through the map");
        Check(FieldFlight.Alternate(slope,previous,Surface,p=>p==slope?slope+2*Vector3.UnitY:Near(p))==null,
            "do not ascend toward a different floor");

        var (w,s)=Arrive();
        for (var ms=7600;ms<14000;ms+=300) s.Tick(air with {Now=start.Now+ms});
        Check(s.Running && !s.WaitingForLanding,"hovering switches to recall without ending the session");
        Sequence(w,"unconfirmed landing requests recall, never dismounts in flight",
            "fly","stop","land","land","land","recall","confirmRecall");
        s.Loading(start.Now+15000);
        s.Tick(start with {Now=start.Now+16500,Mounted=false,Position=floor,Targets=[]});
        s.Tick(contact);
        s.Tick(contact with { Now=contact.Now+300 });
        Check(!s.WaitingForLanding && s.Running && w.ActiveMode==BattleMode.Beast &&
            w.Actions.Last()=="Beast@10","after landing choose actual attacker instead of expired target");
        s.Tick(contact with { Now=contact.Now+24000 });
        Check(s.Running && w.ActiveMode==BattleMode.BeastEngaged,"combat timeout retains return and hands off to BossMod");
        s.Tick(ko); s.Tick(ko with {Now=ko.Now+1800}); s.Tick(ko with {Now=ko.Now+4000});
        Check(w.Actions.Count(t=>t=="return")==1 && w.ActiveMode==BattleMode.Idle,"only one return despite ongoing combat");
        s.Loading(ko.Now+5500);
        s.Tick(back with {Hp=.3f});
        Check(s.Running && w.Actions.Last()=="return","wait for health on return");
        s.Tick(back with {Now=back.Now+1200});
        s.Tick(back with {Now=back.Now+1600});
        Check(s.Running && w.Actions.Last()=="tp4","leave Garlemald for East Shroud");
        s.Tick(start with {Now=back.Now+8000, Mounted=false, Position=floor});
        Check(s.Running && w.ActiveMode==BattleMode.Beast && w.Actions.Last()=="Beast@9","continue to level on return to camp");

        // 飞行中没有进行中的降落（状态抖动 / 残留）：原地请求降落，不再「请先落地再继续」停止。
        {
            var ground = Start(20,43,152) with { Position=floor, Mounted=true, CanFly=true, Events=[], Targets=[] };
            var w2 = new World();
            var s2 = w2.Begin(ground, new(true,false,false,false,false));
            s2.Tick(ground);
            var up = ground with { Now=ground.Now+2000, Flying=true, Position=floor+4*Vector3.UnitY, Targets=[] };
            s2.Tick(up);
            s2.Tick(ground with { Now=ground.Now+2300, Position=floor, Mounted=false, Targets=[] });
            var orphan = up with { Now=ground.Now+3000 };
            int before = w2.Actions.Count(x=>x=="land");
            s2.Tick(orphan);
            Check(s2.Running && w2.Actions.Count(x=>x=="land")>before && !s2.Status.Contains("请先落地"), "orphan flight requests landing instead of stopping");
            for (var ms=3300; ms<12000 && w2.Actions.Count(x=>x=="land")<before+2; ms+=300) s2.Tick(orphan with { Now=ground.Now+ms });
            Check(s2.Running && w2.Actions.Count(x=>x=="land")>=before+2, "retry landing while still airborne");
            var down = ground with { Now=ground.Now+12500, Flying=false, Position=floor, Targets=[] };
            s2.Tick(down); s2.Tick(down with { Now=down.Now+300 });
            Check(s2.Running && !s2.Status.Contains("请先落地"), "no stop after recovery");
        }

        (w,s)=Arrive();
        s.Tick(ko with { Flying=true, Mounted=true });
        s.Tick(ko with { Now=ko.Now+1900 });
        Check(!s.WaitingForLanding && w.Actions.Last()=="return","KO outranks stale flying and busy flags");
        s.Tick(back);s.Tick(back with {Now=back.Now+300});
        Check(s.Running && w.Actions.Last()=="tp4","no stale flight after returning home");

        (w,s)=Arrive();
        s.Tick(contact with {Mounted=true});
        w.DismountOK=false;
        s.Tick(contact with {Mounted=true, Now=contact.Now+300});
        s.Tick(contact with {Mounted=true, Now=contact.Now+600});
        w.DismountOK=true;
        s.Tick(contact with {Mounted=true, Now=contact.Now+1600});
        s.Tick(contact with {Now=contact.Now+3000});
        Check(s.Running && w.Actions.Count(x=>x=="down")==2 && w.ActiveMode==BattleMode.Beast,
            "one delayed dismount after temporary rejection on aggro");

        (w,s)=Arrive();
        var mounted=start with {Now=start.Now+8000,Position=floor};
        s.Tick(mounted);
        w.DismountOK=false;
        for (int t=300;t<17000;t+=300) s.Tick(mounted with {Now=mounted.Now+t});
        Check(s.Running && w.Actions.Count(x=>x=="recall")==1 && w.Actions.Count(x=>x=="down")==3,
            "three unsuccessful dismounts request one recall, keep death recovery active");
        s.Tick(ko);s.Tick(ko with {Now=ko.Now+2100});s.Tick(back);s.Tick(back with {Now=back.Now+500});
        Check(!s.MountWarning && s.Running && w.Actions.Count(x=>x=="return")==1 && w.Actions.Last()=="tp4",
            "KO clears dismount hold, returns and resumes");
        (w,s)=Arrive();
        s.Tick(mounted);
        for (int t=300;t<6500;t+=300) s.Tick(mounted with {Now=mounted.Now+t});
        Check(s.Running && w.Actions.Count(x=>x=="recall")==1 && w.Actions.Count(x=>x=="down")==3,
            "successful dispatch alone never proves dismount");
        s.Loading(mounted.Now+12000);
        s.Tick(mounted with {Now=mounted.Now+19000,Mounted=false,Targets=[]});
        s.Tick(contact);
        Check(!s.MountWarning && w.ActiveMode==BattleMode.Beast,"automatic recall resumes combat");

        (w,s)=Arrive(terrain:true);
        s.Tick(air with {Now=start.Now+7600});s.Tick(air with {Now=start.Now+7900});
        Check(w.Walking && w.End is { } p && p.X < floor.X && Vector3.Distance(p,floor) is >3 and <5,
            "choose nearby flat ground toward last safe position");
        var swap=w.End!.Value;
        s.Tick(air with {Now=start.Now+8700,Position=swap+Vector3.UnitY});
        s.Tick(air with {Now=start.Now+10700,Position=swap+Vector3.UnitY});
        s.Tick(air with {Now=start.Now+12900,Position=swap+Vector3.UnitY});
        s.Tick(air with {Now=start.Now+60000,Position=swap+Vector3.UnitY});
        Check(s.Running && !s.WaitingForLanding && !w.Walking,"no more than one alternative approach");
        Sequence(w,"return after both sites fail","fly","stop","land","land","fly","stop","land","land","recall");

        (w,s)=Arrive(terrain:true);
        s.Tick(air with {Now=start.Now+7600,Combat=true});
        Check(s.Running && !w.Walking && s.WaitingForLanding,"encounter before new route prevents flight");
        (w,s)=Arrive(terrain:true);
        s.Tick(air with {Now=start.Now+7600});
        s.Tick(air with {Now=start.Now+7900,Combat=true});
        Check(s.Running && !w.Walking && s.WaitingForLanding,"engaged during route query, discard pending movement");
        (w,s)=Arrive();
        s.Tick(ko);
        w.Response=ReturnRequest.OtherDialog;
        s.Tick(ko with {Now=ko.Now+2200});
        Check(s.Running && s.Status.Contains("跳过其他确认"),"skip unrelated dialogs during return");
        w.Response=ReturnRequest.RaiseOffered;
        s.Tick(ko with {Now=ko.Now+3100});
        Check(s.Running && s.Status.Contains("复活邀请"),"do not override another player's raise");
        int attempts=w.Actions.Count(x=>x=="return");
        s.Tick(back);s.Tick(back with {Now=back.Now+800});
        Check(s.Running && w.Actions.Last()=="tp4" && w.Actions.Count(x=>x=="return")==attempts,
            "already raised, skip pending confirmation and resume");
        (w,s)=Arrive();
        w.Walking=true;w.End=new(100,20,3);
        s.Tick(air with {Now=start.Now+8000});
        Check(s.Running && w.Walking && !w.Actions.Contains("recall"),"yield to external navigation without stealing");
        w.Walking=false;
        s.Tick(contact);s.Tick(contact with {Now=contact.Now+300});
        Check(s.Running && w.ActiveMode==BattleMode.Beast,"resume when external navigation ends");
        (w,s)=Arrive();
        s.Stop("手动停止");s.Tick(contact);s.Tick(ko);s.Tick(ko with {Now=ko.Now+2000});s.Tick(back);
        Check(!s.Running && !w.Actions.Contains("return") && !w.Actions.Contains("tp4"),"manual stop cannot restart");
        (w,s)=Arrive(enabled:false);
        s.Tick(ko);s.Tick(ko with {Now=ko.Now+2000});
        Check(!s.Running && !w.Actions.Contains("return"),"respect disabled return after hold");
    }
}
