using AutoCollect.LimitedJobs;

internal static partial class Tests {
    private static void FateSearch() {
        var auto = new Options(true,false,false,false,false,ScoutFates:true,ReturnHome:true);
        var f = Start(25,43,153) with { FreeBagSlots=15,Pets=23,Targets=[Mob(7,23,25)],Events=[Site(40,45)] };
        var tp = f with { Now=f.Now+5000 };
        var arrived = f with { Now=f.Now+12500, Zone=145 };
        var active = arrived with { Events=[Site(26,31,409)], InsideFate=409, Targets=[Mob(18,92,26,409)] };
        foreach(int lv in Enumerable.Range(1,49)) {
            var main=LimitedPlan.FateCamp(lv);
            var alt=LimitedPlan.AlternateFateCamp(lv);
            Check(main.Territory!=alt.Territory && main.Aetheryte!=alt.Aetheryte, $"two maps at Lv{lv}");
            foreach (var (here,there) in new[]{(main,alt),(alt,main)}) {
                var first=Start(lv,43,here.Territory) with { FreeBagSlots=18, Pets=23 };
                var w0=new World();
                var s0=w0.Begin(first,auto);
                s0.Tick(first);
                s0.Tick(first with {Now=first.Now+5000});
                Sequence(w0,$"Lv{lv} from {here.Name} checks {there.Name}",$"tp{there.Aetheryte}");
                var next=first with {Zone=there.Territory, Now=first.Now+15000, Targets=[Mob(18,92,lv)]};
                s0.Tick(next);
                Check(s0.Running && s0.BeastDestination(next)==there && w0.ActiveMode==BattleMode.Beast,
                    $"Lv{lv} fight on the second map {there.Name}");
                s0.Stop("test");
            }
        }

        var w=new World();var s=w.Begin(f,auto);
        s.Tick(f);s.Tick(tp);s.Tick(active);
        Sequence(w,"Lv25 second map FATE outranks farming","tp18","Fate");
        w=new();s=w.Begin(f,auto);s.Tick(f);
        s.Tick(active with {Zone=153, Now=f.Now+4200});
        Sequence(w,"FATE appeared before departure","Fate");

        w=new();s=w.Begin(f,auto);s.Tick(f);s.Tick(tp);s.Tick(arrived);
        Check(w.ActiveMode==BattleMode.Beast && s.Running && w.Actions.First()=="tp18","Lv25 farm after scout");
        s.Tick(active with {Now=f.Now+15000, Combat=true, Targets=arrived.Targets});
        Check(w.ActiveMode==BattleMode.Beast,"finish a real fight before switching to a new FATE");
        var done=active with {Now=f.Now+19000,Progress=new(25,120)};
        s.Tick(done);s.Tick(done with {Now=f.Now+21000});
        Check(s.Running && s.TotalXp==110 && w.ActiveMode==BattleMode.Fate,"XP settled, hand off to FATE");
        w=new();s=w.Begin(f,auto);s.Tick(f);s.Tick(tp);
        s.Tick(arrived with {Targets=[Mob(7,23,25,0,26)]});
        s.Tick(active with {Now=f.Now+14500});
        Check(s.Running && w.ActiveMode==BattleMode.Fate && !w.Walking,"cancel unengaged pursuit for FATE");

        foreach(var set in new[]{auto,auto with {Travel=false},auto with {Trial=true},auto with {ScoutFates=false}}) {
            w=new(){CanTravel=set!=auto};s=w.Begin(f,set);
            s.Tick(f);
            Check(s.Running && w.ActiveMode==BattleMode.Beast && !w.Actions.Any(a=>a.StartsWith("tp")),
                "locked, disabled, trial: skip optional trip and fight immediately");
        }
        w=new(){TeleportOK=false};s=w.Begin(f,auto);s.Tick(f);s.Tick(tp);
        Check(s.Running && w.ActiveMode==BattleMode.Beast,"optional travel refused, farm locally");
        w=new();s=w.Begin(f,auto);s.Tick(f);s.Tick(tp);
        s.Tick(f with {Now=f.Now+36000});s.Tick(f with {Now=f.Now+37000});
        Check(s.Running && w.ActiveMode==BattleMode.Beast && w.Actions.Count(a=>a=="tp18")==1,
            "optional travel timed out, no repeat");
        w=new();s=w.Begin(f,auto);s.Tick(f);s.Tick(tp);
        var low=arrived with {FreeBagSlots=5};
        s.Tick(low);s.Tick(low with {Now=f.Now+304999});
        Sequence(w,"no return trips or extra pulls with five spaces","tp18");
        s.Tick(active with {Now=f.Now+305001,FreeBagSlots=5});
        Check(s.Running && w.ActiveMode==BattleMode.Fate,"new local FATE beats a second search, even with low space");
        w=new(){LockedCrystal=5};
        var remote=f with {Zone=148, Targets=[]};
        s=w.Begin(remote,auto);s.Tick(remote);
        Sequence(w,"use the unlocked backup if first choice locked","tp18");
        s.Tick(arrived);
        Check(s.Running && w.ActiveMode==BattleMode.Beast,"no extra wait on arrival when first choice locked");

        w=new();s=w.Begin(f,auto);s.Tick(f);s.Tick(tp);
        s.Tick(tp with {Now=f.Now+7200,Combat=true,Targets=[Mob(7,23,25) with {AttackingMe=true}]});
        s.Tick(tp with {Now=f.Now+8000,Combat=true,Targets=[Mob(7,23,25) with {AttackingMe=true}]});
        Check(s.Running && w.ActiveMode==BattleMode.Beast && w.Selected==7,"interrupted scout responds to aggro");
        w=new();s=w.Begin(f,auto);s.Tick(f);s.Tick(tp);s.Tick(active);
        var down=arrived with {Now=f.Now+20000, Dead=true, Hp=0};
        s.Tick(down);s.Tick(down with {Now=down.Now+2000});
        var home=arrived with {Now=f.Now+33000, Zone=958, Targets=[]};
        s.Tick(home);s.Tick(home with {Now=home.Now+1000});
        Check(s.Running && w.Actions.Last()=="tp18","after a KO on arrival go back to the scouted map");

        // 推荐地图都未开时，在原地图就近接敌。目标死后视野暂时清空也不能跳到强制传送。
        var offRoute=f with { Zone=140, Targets=[Mob(16,23,23),Mob(17,23,31)] };
        foreach(var set in new[]{auto,auto with {Travel=false}}) {
            w=new(){CanTravel=!set.Travel};s=w.Begin(offRoute,set);
            s.Tick(offRoute);
            Check(s.Running && w.ActiveMode==BattleMode.Beast && w.Selected==16,"nearby hunt when both aetherytes unavailable");
            var clear=offRoute with {Now=f.Now+4000, Targets=[], Progress=new(25,340)};
            s.Tick(clear);s.Tick(clear with {Now=f.Now+5000});
            Check(s.Running && s.TotalXp==330 && !w.Actions.Any(x=>x.StartsWith("tp")),"retain local patrol anchor after a kill");
            s.Tick(clear with {Now=f.Now+7000, Events=[Site(22,27)], InsideFate=55});
            Check(s.Running && w.ActiveMode==BattleMode.Fate,"nearby hunt still takes FATE on non-route map");
        }
        w=new(){CanTravel=false};s=w.Begin(offRoute with {FreeBagSlots=5},auto);
        s.Tick(offRoute with {FreeBagSlots=5});
        Check(s.Running && w.ActiveMode==BattleMode.Idle && s.Status.Contains("背包"),"nearby hunt respects bag reserve");

        // 每次换图的冷却和总次数与战斗轮次、地图和刷新无关。
        w=new();var strict=auto with {FateOnly=true};s=w.Begin(f,strict);
        var frame=f;
        s.Tick(frame);
        for(int i=0;i<8;i++) {
            var now=f.Now+5000+i*300000;
            s.Tick(frame with {Now=now-1});
            Check(w.Actions.Count==i,"respect full scout cooldown");
            s.Tick(frame with {Now=now});
            Check(s.Running && w.Actions.Count==i+1 && w.Actions.Last()==(i%2==0?"tp18":"tp5"),"scout when eligible");
            frame=frame with {Now=now+10000,Zone=i%2==0?145u:153u};
            s.Tick(frame);
        }
        s.Tick(frame with {Now=frame.Now+310000});
        Check(w.Actions.Count==8 && s.Running,"scouting has a separate budget");
        w=new();var blue=Start(5,36,LimitedPlan.BlueCamp(5).Territory) with {Targets=[Mob(7,23,5)]};
        s=w.Begin(blue,auto);s.Tick(blue);
        Check(w.ActiveMode==BattleMode.Blue,"BST scouting leaves BLU route alone");
    }
}
