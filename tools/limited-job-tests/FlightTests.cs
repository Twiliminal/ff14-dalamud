using System.Numerics;
using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static void Flight() {
        LandingRecovery();
        CbtTravel();
        MerchantTravel();
        RouteRecovery();
        CbtFlightContract();
        var w = new World();
        var f = Start(7) with {Mounted=true,CanFly=true,Events=[Site(7,12,x:110)]};
        var s = w.Begin(f);
        s.Tick(f);
        s.Tick(f with {Now=f.Now+300});
        Sequence(w,"mounted flight","fly");
        s.Tick(f with {Now=f.Now+900,Flying=true,Position=new(31,9,0)});
        s.Tick(f with {Now=f.Now+2000,Flying=true,Position=new(60,13,0),Targets=[Mob()]});
        Sequence(w,"no action in flight","fly");
        s.Tick(f with {Now=f.Now+3000,Flying=true,Position=new(110,1,0)});
        s.Tick(f with {Now=f.Now+3500,Flying=true,Position=new(110,1,0)});
        Sequence(w,"one landing attempt","fly","stop","land");
        s.Tick(f with {Now=f.Now+4100,Flying=false,Position=new(110,0,0)});
        s.Tick(f with {Now=f.Now+4500,Flying=false,Position=new(110,0,0),InsideFate=55});
        Sequence(w,"dismount after landing","fly","stop","land","down");

        // Landing success is read from the player, not the general action's return value.
        var above = f with {Flying=true,Position=new(110,1,0)};
        (World,LimitedSession) Hover(Vector3? below = null, bool actionOK = true) {
            var field = new World {LowerFloor=below, LandOK=actionOK};
            var run = field.Begin(f);
            run.Tick(f); run.Tick(f with {Now=f.Now+300});
            run.Tick(above with {Now=f.Now+3000});
            run.Tick(above with {Now=f.Now+4700});
            return (field,run);
        }
        (w,s)=Hover(actionOK:false);
        Sequence(w,"no landing spam when command rejected","fly","stop","land");
        w.LandOK=true;
        s.Tick(above with {Now=f.Now+4900});
        s.Tick(f with {Now=f.Now+5400, Position=new(110,0,0)});
        s.Tick(f with {Now=f.Now+5900, Position=new(110,0,0), InsideFate=55});
        Sequence(w,"one retry, dismount only after landing","fly","stop","land","land","down");
        var valley = new Vector3(113,-9,2.75f);
        (w,s)=Hover(valley);
        s.Tick(above with {Now=f.Now+4900});
        s.Tick(above with {Now=f.Now+7250});
        s.Tick(above with {Now=f.Now+7500});
        s.Tick(above with {Now=f.Now+7800});
        Check(w.End==valley,"reuse mesh floor for short flight");
        s.Tick(above with {Now=f.Now+8600,Position=valley});
        s.Tick(above with {Now=f.Now+10600,Position=valley});
        s.Tick(above with {Now=f.Now+12700,Position=valley});
        Check(s.Running && s.WaitingForLanding && !w.Walking,"stop descent, keep recovery on second failure");
        Sequence(w,"two landing attempts per stop and no more","fly","stop","land","land","fly","stop","land","land");

        (w,s)=Hover(valley);
        s.Tick(above with {Now=f.Now+5100,Position=new(110,2.5f,0)});
        s.Tick(above with {Now=f.Now+7100,Position=new(110,2.5f,0)});
        s.Tick(f with {Now=f.Now+7500,Position=new(110,0,0)});
        Sequence(w,"do not fly again if descent finishes before reroute","fly","stop","land");

        foreach (var floor in new Vector3?[]{null, new(110,2,0),new(110,-24,0),new(120,0,0),new(float.NaN,0,0)}) {
            (w,s)=Hover(floor);
            s.Tick(above with {Now=f.Now+7150});
            Check(s.Running && s.WaitingForLanding && !w.Walking, "reject missing or unsuitable lower mesh without ending session");
            Sequence(w,"never descend blindly","fly","stop","land");
        }
        (w,s)=Hover(valley);
        w.Walking=true; w.End=new(200,0,0);
        s.Tick(above with {Now=f.Now+5100});
        Check(!s.Running && w.Walking,"leave external flight alone");
        (w,s)=Hover(valley);
        s.Tick(above with {Now=f.Now+7300,Combat=true});
        Check(s.Running && s.WaitingForLanding && !w.Walking,"no fresh path while engaged, retain recovery");

        w=new();
        s=w.Begin(f with {CanFly=false});
        s.Tick(f with {CanFly=false}); s.Tick(f with {Now=f.Now+300,CanFly=false});
        Sequence(w,"locked flight uses ground","walk");

        w=new();
        s=w.Begin(f); s.Tick(f); s.Tick(f with {Now=f.Now+300});
        w.Walking=false;
        s.Tick(f with {Now=f.Now+1000,Flying=true,Position=new(20,30,0)});
        Check(s.Running && s.WaitingForLanding && !w.Walking,"lost flight holds until touchdown");
        Sequence(w,"never dismount aloft","fly");
        w=new();
        Check(!w.Begin(f with {Diving=true}).Running,"no start underwater");
        Check(!w.Begin(f with {Flying=true}).Running,"no start midair");
        Sequence(w,"no flight takeover");

        w=new();
        var north=Start(8,43,154) with {Position=new(-32,-41,237),Mounted=true,CanFly=true};
        var goal=new Vector3(271,-21,131);
        Check(FieldFlight.Crossing(north,goal) is { } via && !FieldFlight.Clear(north.Position,goal) &&
            FieldFlight.Clear(new(-24,-36,232),via) && FieldFlight.Clear(via,goal),"safe northern crossing");
        var opt=new Options(true,false,true,false,false,Tour:true,ReturnHome:true);
        s=w.Begin(north,opt);
        for(int i=0;i<3;i++) s.Tick(north with {Now=north.Now+i*300});
        Sequence(w,"check two route segments before takeoff","fly");
        var delayed=new World();
        var foot=north with {Mounted=false,CanFly=false,Known=30,Pets=4};
        var mounting=delayed.Begin(foot,opt);
        mounting.Tick(foot);
        mounting.Tick(foot with {Now=foot.Now+1600});
        Sequence(delayed,"wait for the mount flag instead of dropping the northern route","up");
        for (int i=0;i<3;i++) mounting.Tick(north with {Now=north.Now+2500+300*i});
        Sequence(delayed,"choose high flight after mount transition","up","fly");
        var traveled=new World();
        var before=foot with {Zone=958};
        var trip=traveled.Begin(before,opt);
        trip.Tick(before);
        trip.Tick(foot with {Now=foot.Now+8000});
        Sequence(traveled,"let post-teleport mount status settle","tp7");
        trip.Tick(foot with {Now=foot.Now+9900});
        Sequence(traveled,"mount after loading before northern route","tp7","up");
        var incoming=north with {Now=north.Now+2500,Combat=true,Flying=true,Position=new(33,9,189)};
        s.Tick(incoming);
        var down=north with {Now=north.Now+3000,Hp=0,Dead=true,Mounted=false};
        s.Tick(down);s.Tick(down with {Now=north.Now+5100});
        Check(s.Running && w.Actions.Contains("return"),"flight interruption before KO preserves return");
        w=new();s=w.Begin(down,opt);
        s.Tick(down);s.Tick(down with {Now=down.Now+2000});
        Sequence(w,"explicit resume while already KO","return");
        Check(!w.Begin(down with {Bound=true},opt).Running && !w.Begin(down,opt with {Trial=true}).Running,"no KO launch for trial or in duty");
        w=new();
        var close=Start(7) with {Mounted=true, CanFly=true, Events=[Site(7,12,x:40)]};
        s=w.Begin(close); s.Tick(close); s.Tick(close with {Now=close.Now+300});
        Sequence(w,"fly to nearby event when already mounted","fly");
        w=new();
        var near = close with {Mounted=false};
        s=w.Begin(near); s.Tick(near);
        Sequence(w,"mount before 40m route","up");
        s.Tick(close with {Now=near.Now+2500});
        s.Tick(close with {Now=near.Now+2750});
        Sequence(w,"fly on a 40m route","up","fly");

        w=new();
        w.FindPath=(_,_,_) => Task.FromResult(new List<Vector3>());
        s=w.Begin(close);s.Tick(close);s.Tick(close with {Now=f.Now+300});
        w.FindPath=(a,b,_) => Task.FromResult(new List<Vector3>{a,b});
        s.Tick(close with {Now=f.Now+600});
        s.Tick(close with {Now=f.Now+900});
        Sequence(w,"rejected air route temporarily walks","walk");
        s.Tick(close with {Now=f.Now+8500});
        s.Tick(close with {Now=f.Now+8800});
        Sequence(w,"one rejected flight does not disable the zone","walk","stop","fly");

        var shortTrip = near with {Events=[Site(7,12,x:22)]};
        w=new();s=w.Begin(shortTrip);s.Tick(shortTrip);
        s.Tick(shortTrip with {Now=f.Now+300});
        s.Tick(shortTrip with {Now=f.Now+1700});
        Sequence(w,"mount if a short walking route stalls","walk","stop","up");
        var high = shortTrip with {Position=new(0,-6,0)};
        w=new();s=w.Begin(high);s.Tick(high);
        Sequence(w,"vertical gap can trigger early mount","up");

        var onFoot=shortTrip with {CanFly=false};
        w=new();s=w.Begin(onFoot);s.Tick(onFoot);
        s.Tick(onFoot with {Now=f.Now+300});
        s.Tick(onFoot with {Now=f.Now+1300});
        Sequence(w,"no premature jump","walk");
        s.Tick(onFoot with {Now=f.Now+1700});
        s.Tick(onFoot with {Now=f.Now+1900,Jumping=true,Busy=true});
        s.Tick(onFoot with {Now=f.Now+2900});
        Sequence(w,"one jump on stalled route and keep the path","walk","jump");

        w=new();s=w.Begin(onFoot);s.Tick(onFoot);
        s.Tick(onFoot with {Now=f.Now+300});
        s.Tick(onFoot with {Now=f.Now+1700,Position=new(4,0,0)});
        Sequence(w,"do not jump while moving","walk");
        w.End=new(50,0,0);
        s.Tick(onFoot with {Now=f.Now+3400, Position=new(4,0,0)});
        Sequence(w,"never jump or stop on someone else's route","walk");
    }
}
