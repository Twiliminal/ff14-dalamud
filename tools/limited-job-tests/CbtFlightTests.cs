using AutoCollect.LimitedJobs;
using System.Numerics;

internal static partial class Tests {
    private sealed class TestFlight : IFateTrip {
        public TripState State { get; set; } = TripState.Flying;
        public int Stops;
        public void Cancel() { Stops++; }
    }
    private static void CbtTravel() {
        var f=Start(22,43,152) with {Mounted=true,CanFly=true,Events=[Site(23,28,x:110),Site(44,49,68,x:80)]};
        var air=f with {Flying=true,Position=new(79,9,0),Events=[]};
        var inCircle=f with {Position=new(110,0,0),InsideFate=55,Mounted=false,
            Events=[Site(23,28) with { Center=new(110,0,0) }]};
        (World,LimitedSession,TestFlight) Begin(){
            var flight=new TestFlight();
            var w=new World();
            w.Travel = p => {Check(p==new Vector3(110,0,0),"CBT is given only the suitable site");w.Actions.Add("CBT");return flight;};
            var session=w.Begin(f,new(true,false,false,false,false,ReturnHome:true,FateOnly:true));
            session.Tick(f);
            return (w,session,flight);
        }
        var (w,s,trip)=Begin();
        w.Walking=true;
        s.Tick(air with {Now=f.Now+2000});
        s.Tick(inCircle with {Now=f.Now+3000});
        Sequence(w,"CBT during travel has no competing flight or combat","CBT");
        trip.State=TripState.Finished;
        w.Walking=false;
        s.Tick(inCircle with {Now=f.Now+3500});
        s.Tick(inCircle with {Now=f.Now+3900});
        Sequence(w,"confirmed touchdown enables the one-event handoff","CBT","Fate");
        Check(s.Running && trip.Stops==0,"normal arrival is not cancelled");

        (w,s,trip)=Begin();
        s.Stop("manual"); s.Stop("again");
        Check(trip.Stops==1 && !s.Running,"cancel only the owned trip once");
        (w,s,trip)=Begin();
        w.Walking=true;trip.State=TripState.Replaced;
        s.Tick(air with {Now=f.Now+900});
        Check(!s.Running && trip.Stops==0 && w.Walking,"do not stop replacement tasks");

        (w,s,trip)=Begin();
        var ko=air with {Dead=true,Hp=0,Busy=true};
        s.Tick(ko with {Now=f.Now+2000});
        s.Tick(ko with {Now=f.Now+4100});
        Check(s.Running && trip.Stops==1 && w.Actions.Last()=="return","death cancels flight and keeps return");
        (w,s,trip)=Begin();
        s.Loading(f.Now+500);
        Check(trip.Stops==1 && s.Running,"loading releases travel only");
        (w,s,trip)=Begin();
        s.Tick(f with {Now=f.Now+2000,Events=[]});
        Check(trip.Stops==1 && s.Running,"cancel on the ground if the event ends");
        (w,s,trip)=Begin();
        var engaged=inCircle with {Combat=true,Targets=[Mob(13,38,22,55)]};
        s.Tick(engaged with {Now=f.Now+1500});
        Check(trip.Stops==1 && w.ActiveMode==BattleMode.Idle,"wait for travel release before fighting");
        trip.State=TripState.Finished;
        s.Tick(engaged with {Now=f.Now+2100});
        s.Tick(engaged with {Now=f.Now+2600});
        Check(trip.Stops==1 && s.Running && w.ActiveMode==BattleMode.Fate,"fight after aggro and handoff");
        (w,s,trip)=Begin();
        s.Tick(air with {Now=f.Now+1000});
        s.Tick(air with {Now=f.Now+9800});
        s.Tick(air with {Now=f.Now+10100});
        Check(trip.Stops==1 && s.Running && w.Actions.Count==1,"wait for actual release before fallback");
        trip.State=TripState.Finished;
        foreach (var t in new[]{10400,10800,11200})s.Tick(air with {Now=f.Now+t});
        Sequence(w,"resume with native mesh after interrupted CBT flight","CBT","fly");
        (w,s,trip)=Begin();
        s.Tick(f with {Now=f.Now+8900});
        s.Tick(f with {Now=f.Now+12300});
        Check(!s.Running && trip.Stops==1 && w.Actions.Count==1,"no duplicate start if CBT cannot stop");

        (w,s,trip)=Begin();
        trip.State=TripState.Finished;
        foreach(var t in new[]{1000,1500,1900})s.Tick(f with {Now=f.Now+t});
        Sequence(w,"one try per FATE on failed takeoff","CBT","fly");
        w=new World {Travel=_=>throw new InvalidOperationException("blue mage uses no FATE task")};
        var blue=Start(5,36,134) with {Mounted=true,CanFly=true,Targets=[Mob(7,37,5,x:90)]};
        s=w.Begin(blue);
        s.Tick(blue);
        s.Tick(blue with {Now=f.Now+300});
        Check(s.Running && w.Actions.Contains("fly"),"BLU keeps mesh travel separate from CBT");
    }
}
