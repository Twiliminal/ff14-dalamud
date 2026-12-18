using AutoCollect.LimitedJobs;

internal static partial class Tests {
    private static void FatePriority() {
        var settings = new Options(true,false,true,false,false,Tour:true,ReturnHome:true,FateOnly:true);
        var f = Start(21,43,152) with { FreeBagSlots=17, Targets=[Mob(7,223,20)], Pets=11 };
        var w = new World();
        var s = w.Begin(f,settings);
        var boss = Site(20,25,218,60502);
        var slay = Site(20,25,152,60501);
        Check(FieldEvent.CombatIcon(0,60722)==60502 && FieldEvent.CombatIcon(60505,60721)==60505 &&
            FieldEvent.CombatIcon(0,60721)==60501, "match CN combat icons without promoting escorts");
        Check(boss.Info.Score(21)>double.NegativeInfinity && boss.Info.Score(21)<slay.Info.Score(21),
            "a normal boss is eligible below the player and a similar slay wins");
        Check(double.IsNegativeInfinity(boss.Info.Score(19)) && double.IsNegativeInfinity(boss.Info.Score(28))
            && double.IsNegativeInfinity((boss.Info with {Progress=96}).Score(21)), "overlevel, underlevel and nearly done boss excluded");

        var defend = Site(22,27,166,60504);
        Check(FieldEvent.CombatIcon(0,60724)==60504 && double.IsFinite(defend.Info.Score(22)) &&
            defend.Info.Score(22)<Site(22,27).Info.Score(22) && double.IsNegativeInfinity(defend.Info.Score(21)),
            "eligible defense without taking priority over an equivalent slay");
        Check(FieldEvent.SimpleDefense(4,0,0,0,0) && !FieldEvent.SimpleDefense(3,0,0,0,0) &&
            !FieldEvent.SimpleDefense(4,1,0,0,0) && !FieldEvent.SimpleDefense(4,0,1,0,0) &&
            !FieldEvent.SimpleDefense(4,0,0,1,0) && !FieldEvent.SimpleDefense(4,0,0,0,1),
            "exclude escort, items and quest requirements");
        var pub=Start(22,43,153) with { Events=[defend, Site(23,28,153,60502),Site(21,26,217,60505)],
            InsideFate=166,Targets=[Mob(10,37,22,166)] };
        var scene=new World();
        var site=scene.Begin(pub,settings);
        site.Tick(pub);
        Sequence(scene,"South Shroud active defense is not discarded as an escort","Fate");
        site.Stop("test");

        // 东部林区的野怪、未收录图鉴和非战斗 FATE 同时存在。等待超过 15 分钟也不巡逻。
        var idle = f with { Events=[Site(21,26,217,60505), Site(41,46,691,60502),Site(23,28,213,60501)] };
        w.CanTravel=false;
        for (int i=0;i<=960;i++) s.Tick(idle with {Now=f.Now+i*1000});
        Check(s.Running && s.Status.Contains("等待适级") && w.Notes.Count<20, "idle time doesn't trip no-XP guard or flood logs");
        Sequence(w,"no grind, cross-map capture or patrol during wait");
        var go = f with {Now=f.Now+961000,Events=[boss],InsideFate=218,Targets=[Mob(9,40,20,218)]};
        s.Tick(go);
        Check(w.ActiveMode==BattleMode.Fate && w.Notes.Any(x=>x.Contains("前往临危受命 218")), "accept newly spawned boss");
        s.Tick(go with {Now=go.Now+600,InsideFate=0,Events=[],Targets=f.Targets});
        s.Tick(f with {Now=go.Now+1200});
        Check(s.Running && w.ActiveMode==BattleMode.Idle && !w.Walking && !w.Actions.Contains("Beast@7"),
            "failed event returns to wait without attacking bystanders");
        w=new();s=w.Begin(f,settings);
        s.Tick(f with {Events=[boss,slay],InsideFate=152});
        Check(w.ActiveMode==BattleMode.Fate && w.Notes.Any(x=>x.Contains("前往临危受命 152")),"slay at equivalent range before boss");

        w=new();s=w.Begin(f,settings);
        s.Tick(idle);
        s.Tick(idle with {Now=f.Now+2000,Combat=true,Targets=[Mob(7,223,20) with {AttackingMe=true}]});
        Check(w.ActiveMode==BattleMode.BeastEngaged && w.Selected==0,"defend only, no normal acquisition");
        s.Tick(idle with {Now=f.Now+3000});
        Check(w.ActiveMode==BattleMode.Idle && s.Running && !w.Walking,"release defense after combat");
        var death=f with {Now=f.Now+4500,Dead=true,Hp=0};
        s.Tick(death);s.Tick(death with {Now=death.Now+2000});
        Check(s.Running && w.Actions.Last()=="return","preserve death recovery while idle");
        s.Tick(f with {Now=f.Now+12000,Zone=958});
        s.Tick(f with {Now=f.Now+13000,Zone=958});
        Check(w.Actions.Last()=="tp4","return to FATE map after recovery");

        var roam=settings with {FateOnly=false, Capture=false,Tour=false};
        foreach(var slots in new[]{0,1,5,6,24}) {
            var frame = f with {FreeBagSlots=slots};
            w=new();s=w.Begin(frame,roam);s.Tick(frame);
            Check(s.Running && (slots<=5 ? w.Actions.Count==0 && s.Status.Contains("背包") : w.ActiveMode==BattleMode.Beast),
                $"ordinary mob opt-in respects reserve {slots}");
        }
        var low=f with {FreeBagSlots=5};
        w=new();s=w.Begin(low,roam);
        s.Tick(low with {InsideFate=152,Events=[slay]});
        Check(w.ActiveMode==BattleMode.Fate,"no extra mobs but FATE available with low space");
        w=new();s=w.Begin(f,roam);
        s.Tick(f);
        s.Tick(low with {Now=f.Now+1000});
        Check(s.Running && !w.Walking && w.ActiveMode==BattleMode.Idle,"stop an unengaged ordinary pull at reserve");
        var blue=Start(5,36,LimitedPlan.BlueCamp(5).Territory) with {FreeBagSlots=6,Targets=[Mob(8,37,5)]};
        w=new();s=w.Begin(blue,settings);s.Tick(blue);
        Check(w.ActiveMode==BattleMode.Blue,"BLU leveling not affected by BST preference");
        foreach(var lev in new[]{20,21,22}) {
            var east=Start(lev,43,152) with {FreeBagSlots=18,Events=[Site(49,50,620)],Targets=[Mob(4,3,lev)]};
            w=new();s=w.Begin(east,settings with {ScoutFates=true});
            s.Tick(east);s.Tick(east with {Now=east.Now+4999});
            Sequence(w,"do not change zones early");
            s.Tick(east with {Now=east.Now+5000});
            Sequence(w,"scout south shroud after event sync","tp5");
            var south=east with {Zone=153,Now=east.Now+190000};
            s.Tick(south);s.Tick(south with {Now=east.Now+292000});
            Sequence(w,"do not loop between aetherytes","tp5");
            s.Tick(south with {Now=east.Now+293000,Events=[Site(21,26,167)],InsideFate=167});
            Check(s.Running && w.ActiveMode==BattleMode.Fate,"acquire event on alternate map");
            foreach(var o in new[]{settings with {Travel=false},settings with {Trial=true}}) {
                w=new();s=w.Begin(east,o with {ScoutFates=true});
                s.Tick(east);s.Tick(east with {Now=east.Now+240000});
                Sequence(w,"travel disabled or trial disables alternate zone");
            }
        }
        Check(double.IsFinite(Site(3,8,227).Info.Score(1)) && double.IsNegativeInfinity(Site(3,8,178,60502).Info.Score(1))
            && double.IsNegativeInfinity(Site(3,8,999).Info.Score(1)), "only known beginner slays may exceed level by two");
        var board=Start(30) with {ItemLevel=35,Pets=20,CanFirst=true,Events=[Site(30,35)],InsideFate=55};
        w=new();s=w.Begin(board,settings with {Boards=true});s.Tick(board);
        Check(!s.OnBoard && w.ActiveMode==BattleMode.Fate,"eligible field event before optional board");
        s.Stop("手动停止");s.Tick(board with {Now=board.Now+1000});
        Check(!s.Running && w.ActiveMode==BattleMode.Idle && !w.Walking,"manual stop releases control");
    }
}
