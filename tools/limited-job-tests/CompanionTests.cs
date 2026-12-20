using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static void CompanionTests() {
        var options=SeaOptions with {Chocobo=true};
        var baseFrame=Start(1) with {Targets=[Mob()]};
        var active=baseFrame with {CompanionSeconds=1200,CompanionCommand=BirdCare.Free};
        foreach(uint job in new uint[]{43,36}) {
            var f=baseFrame with {Job=job};
            var w=new World();
            var s=w.Begin(f,options);
            for(int i=0;i<6;i++) s.Tick(f with {Now=f.Now+225*i});
            Sequence(w,"only one greens before acknowledgement","birdFeed");
            var arrived=f with {Now=f.Now+1500,CompanionSeconds=1799,CompanionCommand=7};
            s.Tick(arrived);
            s.Tick(arrived with {Now=f.Now+1730});
            Sequence(w,"correct healer to free once","birdFeed","birdFree");
            s.Tick(arrived with {Now=f.Now+2100,CompanionCommand=4});
            Check(s.Running && w.Actions.Count==3 && w.Actions.Last().EndsWith("@1"),"continue fight after free stance");
            s.Stop("stop");
            var oldCount=w.Actions.Count;
            s.Tick(f with {Now=f.Now+1800001});
            Check(w.Actions.Count==oldCount,"no activity after manual stop");
        }
        foreach (var seconds in new float[]{0,1,29,30,30.01f,60,1800,3600}) {
            var w=new World();
            var f=active with {CompanionSeconds=seconds};
            var s=w.Begin(f,options);
            s.Tick(f);
            Check(w.Actions.Count==1 && (seconds<=30 ? w.Actions[0]=="birdFeed": w.Actions[0].EndsWith("@1")),
                "renewal threshold "+seconds);
        }
        foreach (byte stance in new byte[]{0,3,4,5,6,7}) {
            var f=active with {CompanionCommand=stance};
            var w=new World();
            var s=w.Begin(f,options);
            s.Tick(f);
            Check(w.Actions.Single()==(stance==4 ? "Beast@1":"birdFree"),"respect existing free mode "+stance);
        }
        foreach (var reason in new[]{BirdResult.Empty,BirdResult.Locked,BirdResult.Unsupported,BirdResult.Busy}) {
            var w=new World{BirdResponse=reason};
            var s=w.Begin(baseFrame,options);
            s.Tick(baseFrame);
            Check(s.Running && w.Actions.First()=="birdFeed" && w.Actions.Last().EndsWith("@1"),"unavailable item doesn't block "+reason);
        }
        {
            var w=new World{BirdResponse=BirdResult.Empty};
            var care=new BirdCare();
            for(int i=0;i<1000;i++) care.Assist(baseFrame with {Now=baseFrame.Now+100*i},w);
            Check(w.Actions.Count==4 && w.Notes.Count==1,"throttle dry inventory");
            w.BirdResponse=BirdResult.Sent;
            Check(care.Assist(baseFrame with {Now=baseFrame.Now+121000},w),"resume after restock");
        }
        {
            var w=new World();
            var care=new BirdCare();
            for(int i=0;i<100;i++) care.Assist(active with {CompanionSeconds=26,Now=active.Now+10*i},w);
            Check(!care.Assist(active with {Now=active.Now+1300,CompanionSeconds=1825},w),"renewed once");
            Check(care.Assist(active with {Now=active.Now+1799000,CompanionSeconds=29},w),"second renewal");
            Sequence(w,"two distinct expiry windows","birdFeed","birdFeed");
        }
        foreach (var f in new[]{baseFrame with {Mounted=true},baseFrame with {Flying=true},baseFrame with {Diving=true},
            baseFrame with {WaitingDuty=true},baseFrame with {Busy=true},baseFrame with {Dead=true},baseFrame with {Casting=true},
            baseFrame with {Bound=true},baseFrame with {Combat=true},baseFrame with {Zone=818},baseFrame with {Job=27},
            baseFrame with {Character=0},baseFrame with {CompanionSeconds=float.NaN}}) {
            var w=new World();
            Check(!new BirdCare().Assist(f,w) && w.Actions.Count==0,"no bird in unavailable state");
        }
        {
            var w=new World();
            var s=w.Begin(baseFrame,options with {Chocobo=false});
            s.Tick(baseFrame);
            Sequence(w,"no greens with toggle off","Beast@1");
        }
        {
            var w=new World();
            var fate=Start(10) with {InsideFate=55,Events=[Site(10,12)],Targets=[Mob(1,37,10,55)]};
            var s=w.Begin(fate,options);
            s.Tick(fate);
            s.Tick(fate with {Now=fate.Now+500,CompanionSeconds=1799,CompanionCommand=4});
            Check(s.Running && w.Actions.Count==2 && w.Actions[0]=="birdFeed" && w.Actions[1]=="Fate","FATE after summoning");
        }
        {
            var w=new World();
            var f=active with {CompanionSeconds=2};
            var s=w.Begin(f,options);
            s.Tick(f with {Combat=true,Targets=[Mob() with {AttackingMe=true}]});
            Check(w.Actions.All(a=>!a.StartsWith("bird")),"defer renewal while in combat");
            s.Tick(f with {Now=f.Now+4500,Targets=[],Progress=new(1,20),CompanionSeconds=0});
            s.Tick(f with {Now=f.Now+5000,Progress=new(1,20),CompanionSeconds=0});
            Check(s.Running && w.Actions.Last()=="birdFeed","renew once clear");
        }
        {
            var w=new World();
            var f=Start(40) with {ItemLevel=35,Pets=20,CanFirst=true,CanSecond=true,CompanionSeconds=15};
            var s=w.Begin(f,All with {Gear=false,Chocobo=true});
            s.Tick(f);
            s.Tick(f with {Now=f.Now+5000,Zone=1340,Bound=true,Combat=true});
            Sequence(w,"don't feed while AD runs a board","push","run1340");
        }
        {
            var w=new World();
            var care=new BirdCare();
            Check(care.Assist(baseFrame,w),"summon requested");
            Check(!care.Assist(baseFrame with {Now=baseFrame.Now+3700},w),"unconfirmed feed releases fight");
            Check(!care.Assist(baseFrame with {Now=baseFrame.Now+59000},w),"no second greens while pending");
            Sequence(w,"unconfirmed feed is rate limited","birdFeed");
        }
        BirdTransferTests(options);
    }
    private static void BirdTransferTests(Options options) {
        var w=new World();
        var f=Start(50) with {CompanionSeconds=700,CompanionCommand=4};
        string? Equip() {w.Actions.Add("equipBlue");return null;}
        var swap=new JobContinuation(f.Character,f.Now,w);
        foreach(int t in new[]{0,220,450,910,1210}) {
            var status=swap.Advance(f with {Now=f.Now+t,Combat=t==0,Mounted=t==220},Equip);
            Check(status==NextJob.Wait,"safe wait before handoff "+t);
        }
        Sequence(w,"dismount before switch","down");
        swap.Advance(f with {Now=f.Now+2300},Equip);
        swap.Advance(f with {Now=f.Now+2900},Equip);
        Sequence(w,"dismiss before switch","down","birdDismiss");
        swap.Advance(f with {Now=f.Now+3170,CompanionSeconds=0},Equip);
        Check(!w.Actions.Contains("equipBlue"),"one absent reading not enough");
        swap.Advance(f with {Now=f.Now+3800,CompanionSeconds=0},Equip);
        Sequence(w,"only then change sets","down","birdDismiss","equipBlue");
        var blue=Start(12,36) with {Now=f.Now+6000};
        Check(swap.Advance(blue,Equip)==NextJob.StartBlue,"blue follows automatically");
        var s=w.Begin(blue,options);
        s.Tick(blue);
        Check(w.Actions.Last()=="tp147","no resummon after switch");
        w=new();
        f=Sea() with {CompanionSeconds=401, CompanionCommand=6};
        s=w.Begin(f,options);
        s.Tick(f);
        s.Tick(f with {Now=f.Now+400});
        Sequence(w,"no lure before recall","birdDismiss");
        s.Tick(f with {Now=f.Now+800,CompanionSeconds=0});
        s.Tick(f with {Now=f.Now+1300,CompanionSeconds=0});
        s.Tick(f with {Now=f.Now+1600,CompanionSeconds=0});
        Sequence(w,"automatic sleep after confirmation","birdDismiss","25880@10");
        w=new();
        f=Start(9,36,134) with {CompanionSeconds=1200,CompanionCommand=4,Targets=[Mob(9,97,9)]};
        s=w.Begin(f,options);
        s.Tick(f);
        var levelled=f with {Progress=new(10,5),Effective=10,Targets=[]};
        foreach(int t in new[]{2500,3400,3900}) s.Tick(levelled with {Now=f.Now+t});
        Sequence(w,"level ten recall after previous pull","Blue@9","birdDismiss");
        foreach(int t in new[]{4700,5300}) s.Tick(levelled with {Now=f.Now+t,CompanionSeconds=0});
        Check(s.Running && w.Actions.Last()=="tp147","automatic travel after recall");
        w=new();
        f=Start(10,36,134) with {CompanionSeconds=1200,CompanionCommand=4,Targets=[Mob(9,97,10)]};
        s=w.Begin(f,options);
        foreach(int t in new[]{0,300,3100,3600,6200,9100,9500}) s.Tick(f with {Now=f.Now+t});
        Check(s.Running && w.Actions.Count(a=>a=="birdDismiss")==3 && !w.Actions.Contains("tp147") &&
              !w.Actions.Contains("Blue@9"), "no reply => bounded retries and no ordinary fallback");
        s.Tick(f with {Now=f.Now+13000,CompanionSeconds=24});
        Check(s.Running && w.Actions.Count==3,"do not renew a companion waiting to leave");
        s.Tick(f with {Now=f.Now+40000,CompanionSeconds=0});
        Check(s.Running && w.Actions.Last()=="tp147","resume black sea travel on delayed confirmation");
        w=new();
        s=w.Begin(f,options);
        foreach(int dt in new[]{0,3100,6200,9100,55500}) s.Tick(f with {Now=f.Now+dt});
        Check(s.Running && s.SeaDisabled && !w.Actions.Contains("tp147") && w.Actions.Count(x=>x=="birdDismiss")==3,
            "unconfirmed companion withdrawal retires Tempest instead of waiting forever");
        w=new();
        f=Start(10,36,134) with {CompanionSeconds=float.NaN};
        s=w.Begin(f,options);
        s.Tick(f);
        Sequence(w,"unknown timer blocks teleport");
        s.Tick(f with {Now=f.Now+700,CompanionSeconds=300});
        Sequence(w,"recheck when timer is valid","birdDismiss");
        w=new();
        f=Start(50) with {CompanionSeconds=300};
        swap=new JobContinuation(f.Character,f.Now,w);
        foreach(int t in new[]{0,2850,5500,8200,8600}) swap.Advance(f with {Now=f.Now+t},Equip);
        Sequence(w,"recall retry limit preserves blue queue","birdDismiss","birdDismiss","birdDismiss","equipBlue");
        Check(swap.Advance(blue with {Now=f.Now+10300},Equip)==NextJob.StartBlue,"handoff after retry cap");
        w=new();
        f=Start(10,36,134) with {CompanionSeconds=1000,Targets=[Mob(1,37,10) with {AttackingMe=true}]};
        s=w.Begin(f,options);
        s.Tick(f with {Combat=true});
        Sequence(w,"defend before withdrawing for travel","Blue@1");
    }
}
