using System.Numerics;
using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static void MerchantTravel() {
        var stall = new Vector3(-165.38078f,13.91f,-73.41123f);
        var start = new Vector3(-167.12083f,9.869229f,-75.724495f);
        var target = new Vector3(-105.413f,.25f,422.5815f);
        var f = Start(32,43,153) with { Position=start, CanFly=true, FreeBagSlots=10,
            Events=[Site(32,37,624,x:502) with { Center=target }] };
        var pants = new Armor(6,3345,23,23,4,4,57,844,"棉布腿套",57);
        var care = Care with { Budget=GearPolicy.Unlimited, FateOnly=true, ReturnHome=true };
        var mounted = f with { Mounted=true };
        var air = mounted with { Flying=true, Position=stall };
        (World, LimitedSession) Shop(bool interrupted=false) {
            var w = new World { Plan=new([new(pants,1)],10), Next=new(ServiceState.Finished,"已入库") };
            w.Travel = p => { w.Actions.Add("CBT"); return new TestFlight(); };
            var s = w.Begin(f, care);
            s.QueueDeathReview(f);
            s.Tick(f);
            w.Bought=true;
            s.Tick(f with {Now=f.Now+200,Combat=interrupted});
            for(var i=1000; i<=4200; i+=200) s.Tick(f with {Now=f.Now+i});
            return (w,s);
        }
        foreach (bool interrupted in new[]{false,true}) {
            var (w,s)=Shop(interrupted);
            Check(s.Running && w.Walking && w.Actions.Contains("wear3345") && w.Actions.Contains("walk") &&
                !w.Actions.Any(x=>x is "up" or "CBT" or "fly" or "jump"),
                $"leave shop on ground after delivery, interrupted={interrupted} [{string.Join(",",w.Actions)}] {s.Status}");
            var exit=w.End ?? start;
            Check(Vector3.Distance(exit,start) is >25 and <41,"route heads to a local exit, not to the distant FATE");
            s.Tick(f with {Now=f.Now+4800,Position=exit});
            s.Tick(mounted with {Now=f.Now+7300,Position=exit});
            Check(s.Running && w.Actions.TakeLast(3).SequenceEqual(["stop","up","CBT"]),
                $"normal airborne travel resumes beyond the storefront [{string.Join(",",w.Actions)}]");
            s.Tick(f with {Now=f.Now+10000,Position=target,Progress=new(32,410),InsideFate=624});
            Check(s.Running && s.TotalXp==400 && w.Actions.Count(x=>x=="buy844")==1,
                "purchase once, then experience continues");
        }
        {
            var (w,s)=Shop();
            var blocked = w.End;
            for(var i=4500; i<=7000 && w.End==blocked; i+=250) s.Tick(f with {Now=f.Now+i});
            Check(s.Running && w.Walking && w.End!=blocked && !w.Actions.Contains("up"),
                "blocked ground exit switches direction without launching under the roof");
            var reroute=w.End ?? start;
            s.Tick(f with {Now=f.Now+7250,Position=reroute});
            s.Tick(mounted with {Now=f.Now+10000,Position=reroute});
            Check(s.Running && w.Actions.Last()=="CBT" && w.Actions.Count(x=>x=="buy844")==1,
                "second exit leads to the chosen event without another purchase");
        }
        {
            var w=new World();
            var trip=new TestFlight();
            w.Travel = _ => trip;
            var s=w.Begin(mounted,care with { Gear=false,Buy=false });
            s.Tick(mounted);
            w.Walking=true; w.End=target;
            s.Tick(mounted with {Now=f.Now+2800});
            s.Tick(mounted with {Now=f.Now+3100,Flying=true});
            s.Tick(air with {Now=f.Now+3450});
            Check(s.Running && trip.Stops==0 && w.Walking, "mounting time is not hovering time");
        }
        foreach (var foreign in new[]{false,true}) {
            var w=new World();
            var trip=new TestFlight();
            w.Travel = p => { w.Actions.Add("CBT"); return trip; };
            var s=w.Begin(mounted,care with { Gear=false,Buy=false });
            s.Tick(mounted);
            w.Walking=true; w.End=target;
            s.Tick(air with {Now=f.Now+500});
            s.Tick(air with {Now=f.Now+2100});
            Check(s.Running && trip.Stops==1 && !w.Actions.Contains("stop"),
                "CBT has to release the blocked takeoff before the ground recovery");
            trip.State=TripState.Finished;
            w.Busy=true;
            s.Tick(air with {Now=f.Now+2300});
            w.Busy=false;
            if (foreign) w.End=target+Vector3.UnitX*4;
            s.Tick(air with {Now=f.Now+2500});
            s.Tick(air with {Now=f.Now+2700});
            if (foreign) {
                Check(!s.Running && w.Walking && !w.Actions.Contains("stop"),"leave foreign flight running");
                continue;
            }
            s.Tick(air with {Now=f.Now+2900});
            Check(s.Running && w.End==start && w.Actions.Count(x=>x=="stop")==1,
                "release orphan retry and descend to original ground instead of retrying the same destination");
            s.Tick(air with {Now=f.Now+3500,Position=start});
            for (int i=4000;i<=4700;i+=200) s.Tick(f with {Now=f.Now+i});
            Check(s.Running && w.Actions.Last()=="walk" && w.Actions.Count(x=>x=="CBT")==1,
                $"run clear after landing [{string.Join(",",w.Actions)}]");
        }
        {
            var w=new World();
            var s=w.Begin(mounted,care with { Gear=false,Buy=false });
            s.Tick(mounted);
            s.Tick(mounted with {Now=f.Now+250});
            foreach(var i in new[]{500,2000,2250,2500}) s.Tick(air with {Now=f.Now+i});
            Check(s.Running && w.End==start && w.Actions.Contains("stop"),
                "native mesh stops our blocked outbound route before the stuck retry");
        }
    }
}
