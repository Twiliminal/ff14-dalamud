using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static void Timing() {
        foreach (var job in new uint[] { 43, 36 }) {
            var w = new World();
            var f = Start(1,job) with { Targets=[Mob()] };
            var s = w.Begin(f);
            s.Tick(f);
            s.Tick(f with { Now=f.Now+1950, Targets=[], Combat=true });
            s.Tick(f with { Now=f.Now+2400, Targets=[], Combat=true, Progress=new(1,32) });
            Check(s.Running && s.TotalXp==22 && s.Rounds==0, $"wait for combat {job}");
            s.Tick(f with { Now=f.Now+2800, Targets=[], Combat=false, Progress=new(1,32) });
            Check(s.Running && s.TotalXp==22 && s.Rounds==1,$"settle after combat {job}");
            Sequence(w,"one action during settlement",job==43 ? "Beast@1" : "Blue@1");

            w = new();
            s = w.Begin(f);
            s.Tick(f with { Combat=true });
            Check(s.Running, "grace for enemy to appear");
            s.Tick(f with { Now=f.Now+600, Combat=true, Targets=[Mob(7) with { AttackingMe=true, Free=false }] });
            Sequence(w,"respond to own attacker",job==43 ? "Beast@7" : "Blue@7");

            w = new();
            s = w.Begin(f);
            s.Tick(f with { Combat=true });
            s.Tick(f with { Now=f.Now+3400, Combat=true });
            var fallback=job==43 ? BattleMode.BeastEngaged : BattleMode.BlueEngaged;
            Check(s.Running && w.ActiveMode==fallback,"keep external combat active after three seconds");
            s.Tick(f with {Now=f.Now+4200,Combat=true,Targets=[Mob(12)]});
            Check(s.Running && w.ActiveMode==fallback && w.Selected==0,"ignore neutral mobs in fallback");
            s.Tick(f with {Now=f.Now+6000,Targets=[]});
            Check(w.ActiveMode==BattleMode.Idle && s.Running,"release combat on disengage");
            Check(w.Actions[0]==$"{fallback}@0" && !w.Actions.Any(x=>x.Contains("@12")),"no fresh pulls in combat");

            w = new();
            s = w.Begin(f);
            s.Loading(f.Now);
            s.Loading(f.Now+92000);
            Check(s.Running && s.Status.Contains("切换地图") && w.Actions.Count==0,"loading keeps waiting");
            s.Tick(f);
            Check(s.Running,"resume after loading");
        }
        var world = new World();
        var frame = Start() with { Targets=[Mob() with {Hp=.51f}] };
        var session = world.Begin(frame,All with { Gear=false });
        session.Tick(frame);
        session.Tick(frame with { Now=frame.Now+2150 });
        session.Tick(frame with { Now=frame.Now+4300 });
        Check(session.Running && session.Detail.Contains("未确认捕获"), "resume after two missing marks");
        Sequence(world, "restore provider after missing mark","44880@1","44880@1","Beast@1");

        // 玩家在原地普攻、魔兽持续造成伤害时，等待期也必须有硬上限。
        world=new() {CastOK=false};
        frame=Start() with {Targets=[Mob()]};
        session=world.Begin(frame,All with {Gear=false});
        session.Tick(frame);
        FieldState Hit(long elapsed, float hp) => frame with {Now=frame.Now+900+elapsed,Combat=true,
            Targets=[Mob() with {Mine=true,Hp=hp}]};
        for(int i=0;i<15;++i) session.Tick(Hit(220*i,.9f-i*.03f));
        Check(world.ActiveMode==BattleMode.Capture,"allow one recast plus latency");
        session.Tick(Hit(3200,.42f));
        var tries=world.Actions.Count;
        Check(world.ActiveMode==BattleMode.Beast && session.Running,"resume rotation after 3.2s despite repeated pet damage");
        world.CastOK=true;
        session.Tick(Hit(4500,.3f));
        Check(world.ActiveMode==BattleMode.Beast && world.Actions.Count==tries,"no fresh window for same enemy");
        session.Tick(frame with {Now=frame.Now+6500,Targets=[],Pets=1,Progress=new(1,45)});
        session.Tick(frame with {Now=frame.Now+11000,Targets=[],Pets=1,Progress=new(1,45)});
        session.Tick(frame with {Now=frame.Now+11500,Targets=[Mob(2) with {Hp=.7f}],Progress=new(1,45)});
        Check(world.Actions.Last()=="44880@2","new target has its own capture window");

        world=new() {InRange=false};
        session=world.Begin(frame,All with {Gear=false});
        session.Tick(frame);
        session.Tick(Hit(0,.8f));
        session.Tick(Hit(4500,.6f));
        Check(world.ActiveMode==BattleMode.Beast && !world.Actions.Contains("44880@1"),"out of range or obstructed, keep pursuing");
        world.InRange=true;
        world.CastOK=false;
        session.Tick(Hit(4900,.55f));
        world.CastOK=true;
        session.Tick(Hit(7400,.43f));
        Check(world.ActiveMode==BattleMode.Capture && world.Actions.Last()=="44880@1","allow actual GCD once in range");
        session.Tick(Hit(8110,.3f) with {Targets=[Mob() with {Mine=true,Marked=true,Hp=.3f}]});
        Check(world.ActiveMode==BattleMode.Beast && !session.Detail.Contains("未确认捕获"),"confirmed mark wins over deadline");

        world=new() {CastOK=false};
        session=world.Begin(frame,All with {Gear=false});
        session.Tick(frame);
        session.Tick(Hit(0,.8f));
        world.InRange=false;
        session.Tick(Hit(900,.7f));
        Check(world.ActiveMode==BattleMode.Beast,"resume immediately on loss of sight");
        world.InRange=true;
        world.CastOK=true;
        session.Tick(Hit(3300,.6f));
        Check(world.ActiveMode==BattleMode.Beast && world.Actions.Count(x=>x=="44880@1")==1,
            "range flicker cannot extend the deadline");

        // 图鉴目标超过普通练级范围，标记失败转回战斗后没经验也不能算成空转。
        world=new() {CastOK=false};
        var trip=Start(11,43,140) with {Known=30,Pets=4,Position=new(326,67.4f,176)};
        session=world.Begin(trip,All with {Gear=false});
        for (int n=0;n<2;n++) {
            var t=trip with {Now=trip.Now+11000*n,Targets=[Mob((ulong)n+1,287,3) with {Position=trip.Position}]};
            session.Tick(t);
            session.Tick(t with {Now=t.Now+6100});
            session.Tick(t with {Now=t.Now+10100,Targets=[]});
        }
        Check(session.Running && session.Rounds==0 && world.Actions.Count(x=>x.StartsWith("Beast@"))==2,
            $"two zero-XP capture attempts cannot stop leveling [{session.Status}, {string.Join(",",world.Actions)}]");

        world = new();
        var board = new BoardRun(world);
        board.Start(Board.First,100);
        world.AdActive=false;
        board.Poll(148,false,2000);
        Check(board.Poll(148,false,8000)==BoardResult.Interrupted,"manual AD stop before entry");
        Sequence(world,"manual AD stop restore","push","run1339","pop");

        world = new();
        frame=Start(40,43,156) with {ItemLevel=40,Pets=20,CanSecond=true};
        session=world.Begin(frame, All with {Gear=false});
        session.Tick(frame);
        session.Tick(frame with {Now=frame.Now+700});
        Sequence(world,"only one paid transfer before AD","tp3");
        session.Tick(frame with {Now=frame.Now+10000,Zone=148});
        Sequence(world,"board launch in central shroud","tp3","push","run1340");
        session.Stop("manual");
        Sequence(world,"release board at stop","tp3","push","run1340","stopAD","pop");
        world = new() {AdAvailable=false};
        session=world.Begin(frame, All with {Gear=false});
        session.Tick(frame);
        Sequence(world,"no paid transfer for missing board");
        world = new();
        session=world.Begin(frame, All with {Gear=false,Travel=false});
        session.Tick(frame);
        Sequence(world,"AD cannot bypass travel opt-out");

        frame=Sea();
        Check(LimitedPlan.FindPair(frame with {Job=43},_=>0,_=>false)==null,"no other job for leech");
        Check(LimitedPlan.FindPair(frame with {Progress=new(80,0)},_=>0,_=>false)==null,"no capped BLU for leech");
        world = new();
        session = world.Begin(frame,SeaOptions);
        session.Tick(frame);
        session.Tick(frame with {Now=frame.Now+300});
        session.Tick(frame with {Now=frame.Now+7700, Targets=[Leech with { Sleeping=true,AttackingMe=true,Free=false }, Angel]});
        Check(!session.Running, "combat alone cannot confirm claim");
        Sequence(world,"no pull based on enmity alone","25880@10");

        world = new();
        session=world.Begin(frame,SeaOptions);
        var targets = new[] {Leech with {Sleeping=true,Mine=true,Free=false},Angel};
        session.Tick(frame);
        session.Tick(frame with {Now=frame.Now+300});
        session.Tick(frame with {Now=frame.Now+3600,Combat=true,Targets=targets});
        var xp = frame with {Targets=targets,Progress=new(10,80)};
        session.Tick(xp with {Now=frame.Now+6100});
        session.Tick(xp with {Now=frame.Now+9400});
        Check(session.Running && session.Rounds==0, "unrelated XP alone does not complete a pull");
        session.Tick(xp with {Now=frame.Now+17500});
        session.Tick(xp with {Now=frame.Now+23400});
        Check(!session.Running && session.Rounds==0, "stop if XP source cannot be confirmed");
    }
}
