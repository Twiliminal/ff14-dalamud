using System.Numerics;
using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static int _checks;
    private static readonly List<string> Failures = [];
    private static void Check(bool ok, string label) {
        ++_checks;
        if (!ok) Failures.Add(label);
    }
    private static void Sequence(World w, string label, params string[] expected) =>
        Check(w.Actions.SequenceEqual(expected), $"{label} [{string.Join(", ", w.Actions)}]");
    private static FieldState Start(int level = 1, uint job = 43, uint zone = 148) => new() {
        Wear=new(30000,0,200000,""), Character=7, Now=1000000, Job=job, Progress=new(level,10), Zone=zone, Position=Vector3.Zero,
        Effective=level, Hp=1, Pets=1, Known=2, BlueSlots=[11385], Mp=10000, BlueGcd=false, ActionBusy=false, CastId=0, BlueEquipmentPending=false, Mounted=false
    };
    private static Target Mob(ulong id = 1, uint name = 37, int level = 1, ushort fate = 0, float x = 1) =>
        new(id, name, level, fate, new(x,0,0), .5f, 1, false, true, false, false, false, 0);
    private static EventSite Site(int level, int max, ushort id = 55, uint icon = 60501, float x = 0) =>
        new(new(id, level, max, 800, 10, x, false, icon), new(x,0,0), 50, "歼灭");
    private static readonly Options All = new(true, true, true, true, true);
    private static int Main(string[] args) {
#if NAVMESH_DATA
        if (args.Length != 2) throw new ArgumentException("请指定游戏 sqpack 和 vnavmesh 的 meshcache 目录");
        ClientSheets(args[0], args[1]);
#elif GAME_DATA
        if (args.Length != 1) throw new ArgumentException("请指定游戏 sqpack 目录");
        ClientSheets(args[0]);
#else
        if (args.Length != 0) throw new ArgumentException("核对客户端需提供 -p:DalamudLibPath");
#endif
        Rules();
        Navigation();
        Beastmaster();
        BlueMage();
        BlueFieldRoutes();
        BlueCombatChecks();
        FieldThreatChecks();
        BlueAimChecks();
        BlueHandoff();
        Boards();
        Safety();
        Flight();
        FatePriority();
        FateSearch();
        Timing();
        Continuation();
        CompanionTests();
        StartupTests();
        AssistTests();
        CbtTests();
        Simulation();
        GearRules();
        GearSessions();
        DeathGearTests();
        VendorFlow();
        RepairFlow();
        SupplyResume();
        TravelResume();
        TravelArriveAfterInterrupt();
        PurchaseResume();
        foreach (var failure in Failures) Console.WriteLine("FAIL " + failure);
        Console.WriteLine($"{_checks-Failures.Count}/{_checks} checks passed");
        return Failures.Count == 0 ? 0 : 1;
    }

    private static void Rules() {
        for (uint i=0; i<=50; i++) {
            Check(LimitedPlan.Supports(i) == (i is 43 or 36), $"limited jobs {i}");
            Check(LimitedPlan.Cap(i) == (i == 43 ? 50 : i == 36 ? 80 : 0), $"cap {i}");
        }
        Check(LimitedPlan.Wild.Select(s => s.Species).Distinct().Count() >= 20, "20 unique species");
        foreach (var s in LimitedPlan.Wild) {
            Check(s.Species is >= 2 and <= 50, $"pet name mapping {s.Name}");
            Check(LimitedPlan.CanMark(s.Species, 2, s.Level, s.Level, false, false), $"uncaptured {s.Name}");
            Check(!LimitedPlan.CanMark(s.Species, 1UL << s.Species, s.Level, s.Level, false, false), $"skip known {s.Name}");
            Check(!LimitedPlan.CanMark(s.Species, 0, s.Level-1, s.Level, false, false), $"skip high {s.Name}");
            Check(!LimitedPlan.CanMark(s.Species, 0, s.Level, s.Level, true, false), $"no fate capture {s.Name}");
            Check(!LimitedPlan.CanMark(s.Species, 0, s.Level, s.Level, false, true), $"marked {s.Name}");
        }
        Check(LimitedPlan.Species(148,14408)==0 && LimitedPlan.Species(138,37)==0, "ignore pets and wrong zone");
        for (int lv=1; lv<50; ++lv) {
            var c = LimitedPlan.BeastCamp(lv);
            Check(c.Territory != 0 && c.Aetheryte > 0 && c.X is > 0 and < 42 && c.Y is > 0 and < 42, $"camp {lv}");
        }
        for (int slot=-1; slot<=15; ++slot)
            Check(LimitedPlan.ArmorSlot(slot) == new[] {2,3,4,6,7,8,9,10,11,12}.Contains(slot), $"armor {slot}");
        var routes=Enumerable.Range(1,49).Select(LimitedPlan.BeastCamp)
            .Concat(Enumerable.Range(1,79).Select(LimitedPlan.BlueCamp))
            .Concat(LimitedPlan.Wild.Select(s=>s.Site)).Append(LimitedPlan.Tempest).Distinct();
        foreach(var c in routes) {
            Check(c.Accepts(c.Position) && Math.Abs(c.Position.Y) < 800,$"floor hint {c.Name}");
            Check(!c.Accepts(c.Position+Vector3.UnitY*5) && !c.Accepts(c.Position-Vector3.UnitY*10) &&
                !c.Accepts(new(float.NaN,0,0)), $"reject other floors {c.Name}");
        }
        var fate = Site(7,12).Info;
        Check(fate.Score(7) > (fate with {Distance=300}).Score(7), "short travel first");
        Check((fate with {Bonus=true}).Score(7) > fate.Score(7), "bonus");
        Check((fate with {Players=2}).Score(7) > fate.Score(7), "other participants");
        foreach (var bad in new[]{fate with {MapIcon=60502,Level=8}, fate with {MapIcon=60504,Level=8}, fate with {MapIcon=60503}, fate with {MapIcon=60505}, fate with {Progress=92},
                 fate with {Seconds=62, Distance=100}, fate with {Level=10}, fate with {Distance=float.NaN}})
            Check(double.IsNegativeInfinity(bad.Score(7)), $"reject event {bad}");
        Check(new ProgressPoint(10,20).GainedFrom(new(8,100), l=>1000)==1920,"level jumps");
        Check(new ProgressPoint(20,1).GainedFrom(new(20,10), l=>1000)==0,"xp rollback");
    }

    private static void Navigation() {
        var w=new World();
        var nav=new FieldNavigation(w);
        var to=new Vector3(20,0,0);
        var from=Vector3.Zero;
        nav.Move(from,to,2,100);
        nav.Move(from,to,2,300);
        nav.Cancel();
        Sequence(w,"own route only","walk","stop");
        w.Actions.Clear();
        w.FindPath=(_,_,_)=>Task.FromResult(new List<Vector3>{from});
        nav.Move(from,to,2,400);
        Check(nav.Move(from,to,2,600)==MoveResult.Failed,"reject partial path");
        Sequence(w,"no partial movement");
        CancellationToken token=default;
        var tcs = new TaskCompletionSource<List<Vector3>>();
        w.FindPath=(_,_,ct)=>{token=ct;return tcs.Task;};
        nav.Move(from,to,2,700);
        nav.Cancel();
        tcs.SetResult([from,to]);
        Check(token.IsCancellationRequested && !nav.Owned,"cancel pending request");
        Sequence(w,"late result ignored");
        w.FindPath=(a,b,_)=>Task.FromResult(new List<Vector3>{a,b});
        nav.Move(from,to,2,1000);
        nav.Move(from,to,2,1100);
        w.End=to*2;
        Check(nav.Move(from,to,2,1150)==MoveResult.TakenOver,"foreign path");
        nav.Cancel();
        Sequence(w,"do not stop foreign path","walk");
        w.Walking=false;
        w.Actions.Clear();
        nav.Move(from,to,2,2000);
        nav.Move(from,to,2,2200);
        Check(nav.Move(from,to,2,12000)==MoveResult.Failed,"stuck");
        Sequence(w,"stuck stop","walk","stop");
    }

    private static void Beastmaster() {
        var w=new World();
        var f=Start() with {Targets=[Mob()]};
        var s=w.Begin(f,All with {Gear=false});
        s.Tick(f);
        s.Tick(f with {Now=f.Now+2700,Combat=true,Targets=[Mob() with {Mine=true, Hp=.61f}]});
        s.Tick(f with {Now=f.Now+3700,Combat=true,Targets=[Mob() with {Mine=true, Hp=.51f, Marked=true}]});
        s.Tick(f with {Now=f.Now+7200,Pets=2,Known=6,Targets=[],Progress=new(1,80)});
        Sequence(w,"handoff then mark then resume","Beast@1","44880@1","Beast@1");
        Check(s.TotalXp==70 && s.Rounds==1 && s.Detail.Contains("收录"),"confirm book and xp");
        w=new();
        f=Start(7) with {Targets=[Mob(2,80,7,55)],InsideFate=55,Events=[Site(7,12),Site(7,12,73,60502)]};
        s=w.Begin(f);
        s.Tick(f);
        s.Tick(f with {Now=f.Now+1000,Combat=true,Selected=2});
        s.Tick(f with {Now=f.Now+5000,Targets=[],Events=[]});
        s.Tick(f with {Now=f.Now+11200,Targets=[],Events=[],Progress=new(8,20)});
        Sequence(w,"fate matching","Fate");
        Check(s.TotalXp==710 && s.Rounds==1,"fate xp after delay");
        w=new();
        f=Start(13) with {Events=[Site(7,12)],InsideFate=55};
        s=w.Begin(f);
        s.Tick(f);
        s.Tick(f with {Now=f.Now+1500});
        s.Tick(f with {Now=f.Now+3000, Effective=12, Targets=[Mob(3,81,7,55)]});
        Sequence(w,"sync once","sync55","Fate");
        w=new();
        f=Start(1) with {Targets=[Mob(1) with {Free=false},Mob(2,37,1,11),Mob(3,37,2),Mob(4)]};
        s=w.Begin(f);
        s.Tick(f);
        Sequence(w,"unclaimed ordinary only","Beast@4");
        w=new();
        f=Start(30);
        s=w.Begin(f,All with {Gear=false,Capture=false});
        s.Tick(f);
        s.Tick(f with {Now=f.Now+1500});
        Sequence(w,"single teleport","tp11");
        s.Tick(f with {Now=f.Now+33000});
        Check(s.Running && w.Notes.Any(n=>n.Contains("传送未完成")),"travel timeout recovers");
        w=new();
        f=Start(5);
        s=w.Begin(f,All with {Gear=false,Capture=false,Travel=false});
        s.Tick(f with {Zone=140});
        Check(!s.Running,"unexpected location");
        Sequence(w,"no purchase");
    }

    private static void Boards() {
        foreach (var b in new[]{Board.First,Board.Second}) {
            Check(b.Missing(b.Level,b.ItemLevel,b.Pets,true)==null,"board gates");
            Check(b.Missing(b.Level-1,b.ItemLevel,b.Pets,true)!=null,"low level");
            Check(b.Missing(b.Level,b.ItemLevel-1,b.Pets,true)!=null,"low ilvl");
            Check(b.Missing(b.Level,b.ItemLevel,b.Pets-1,true)!=null,"few pets");
            Check(b.Missing(b.Level,b.ItemLevel,-1,true)!=null,"unknown book");
            Check(b.Missing(b.Level,b.ItemLevel,b.Pets,false)!=null,"locked board");
        }
        var rates=new RunRates();
        Check(rates.Choose(true,true)==Board.Second,"highest unlocked first");
        rates.Record(1340,1000,200000);
        Check(rates.Choose(true,true)==Board.First,"test another board");
        rates.Record(1339,1000,100000);
        Check(rates.Choose(true,true)==null,"test field");
        rates.Record(0,300,50000);
        Check(rates.Choose(true,true)==Board.First,"higher xp/min");
        rates.Record(1339,0,50000);
        Check(rates.Choose(true,true)==null,"failed route excluded");
        var w=new World();
        var f=Start(40) with {ItemLevel=35,Pets=20,CanFirst=true,CanSecond=true};
        var s=w.Begin(f,All with {Gear=false});
        s.Tick(f);
        s.Tick(f with {Now=f.Now+5000,Zone=1340,Bound=true,Combat=true});
        Sequence(w,"AD owns board","push","run1340");
        w.AdActive=false;
        s.Tick(f with {Now=f.Now+20000});
        s.Tick(f with {Now=f.Now+26000,Progress=new(40,2500)});
        Sequence(w,"restore after board","push","run1340","pop");
        Check(s.Running && !s.OnBoard && s.TotalXp==2490,"board xp");
        w=new(){AdActive=true};
        var br=new BoardRun(w);
        Check(!br.Start(Board.First,100),"busy AD");
        br.Cancel();
        Sequence(w,"preserve AD");
        w=new(){ThrowRun=true};
        br=new(w);
        try { br.Start(Board.First,100); } catch (InvalidOperationException) { }
        Sequence(w,"exception restore","push","pop");
        Check(!br.Active && !w.BoardMode,"not owned after failure");
        w=new(){CanPush=false};
        br=new(w);
        Check(!br.Start(Board.First,100),"push failed");
        Sequence(w,"failed override","push");
        w=new();
        br=new(w);
        br.Start(Board.First,100);
        br.Cancel(); br.Cancel();
        Sequence(w,"single stop","push","run1339","stopAD","pop");
        w=new();
        br=new(w);
        br.Start(Board.First,100);
        w.BoardMode=false;
        Check(br.Poll(148,false,500)==BoardResult.Interrupted,"AD taken over");
        Sequence(w,"no foreign pop","push","run1339");
        w=new();
        br=new(w);
        br.Start(Board.First,100);
        Check(br.Poll(148,false,310000)==BoardResult.Failed,"queue timed out");
        Sequence(w,"timeout stop","push","run1339","stopAD","pop");
    }

    private static void Safety() {
        var f=Start();
        foreach(var stop in new[]{f with {Character=77}, f with {Job=36}, f with {Bound=true}, f with {WaitingDuty=true},
            f with {Dead=true}, f with {Hp=0}, f with {Progress=new(50,0)}, f with {Now=f.Now+910000}}) {
            var w=new World();
            var s=w.Begin(f);
            s.Tick(stop);
            s.Tick(f);
            Check(!s.Running,"stop on "+s.Status);
            Sequence(w,"no action after stop");
        }
        {
            var w=new World(); var s=w.Begin(f);
            s.Tick(f with {Diving=true});
            Check(s.Running && s.Status.Contains("水下"),"diving waits instead of stopping");
            s.Tick(f with {Now=f.Now+2300});
            Check(s.Running && w.Actions.Count>0,"resume after surfacing");
        }
        foreach(var invalid in new[]{Start(100,27),Start(50),Start(80,36),f with {Character=0},f with {Combat=true},
            f with {Busy=true},f with {Casting=true},f with {Bound=true}}) {
            var w=new World();
            var s=w.Begin(invalid);
            Check(!s.Running,"guard at start");
            Sequence(w,"no start action");
        }
        var idle=new World {Walking=true};
        Check(!idle.Begin(f).Running,"busy nav");
        Sequence(idle,"preserve nav");
        var world=new World();
        var session=world.Begin(f,All);
        session.Tick(f);
        session.Stop("stop");
        session.Tick(f);
        Sequence(world,"one upgrade then stop","gear43");
    }
}
