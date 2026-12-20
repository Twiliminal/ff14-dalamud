using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static void BlueCombatChecks() {
        // 国服 55 级，只有飞翎雨正常发动，未装备音爆或陆行鸟陨石。
        uint[] slots=[11385,11395,11396,11394,11404,11403,11412,11426,11397,11401,
                      11398,11407,11393,11417,11406,11411,11408,11423];
        var state=Start(55,36,400) with {BlueSlots=slots, FreeBagSlots=22, Selected=20,
            InsideFate=826, Events=[Site(54,59,826)],Targets=[Mob(20,3571,54,826,21.8f)]};
        static (World w,LimitedSession s) Open(FieldState f) {
            var w=new World { BlueControlled=true };
            var s=w.Begin(f,BlueField);
            s.Tick(f);
            return (w,s);
        }
        var now=state.Now;
        foreach(var id in new ushort[]{826,725}) {
            var f=state with { InsideFate=id, Events=[Site(54,59,id)] };
            var (w,s)=Open(f);
            int requested=-10000, count=0;
            for (int ms=250;ms<=45000;ms+=250) {
                var delta=ms-requested;
                var target=id==826?20UL:ms<8100?20UL:ms<37800?21UL:22UL;
                float distance=id==826?21.3f:target==20?5.3f:target==21?2.8f:1.7f;
                var cast=delta<2000;
                var mob=Mob(target,id==826?3571u:3614u,54,id,distance+.5f) with {Mine=true,Free=false};
                var frame=f with {Now=now+ms, Selected=target,Targets=[mob],Combat=true,
                    BlueGcd=delta<2500, Casting=cast,CastId=cast?11385u:0,
                    ActionBusy=ms%30000>=4000 && ms%30000<4750};
                int last=w.Actions.Count;
                s.Tick(frame);
                if (w.Actions.Count>last && w.Actions.Last()==$"11385@{target}") {
                    Check(!frame.BlueGcd && !frame.ActionBusy && !cast,$"BLU {id} respects real cooldown at {ms}");
                    requested=ms;
                    count++;
                }
            }
            Check(s.Running && count>=15 && w.Notes.Any(note=>note.Contains("已确认读条 水炮")) &&
                w.Actions.All(a=>a.StartsWith("BlueFate") || a.StartsWith("11385@")),
                $"BLU {id} sustained casts despite cooldown-only ability, casts {count}");
            var after=f with {Now=now+46000,Combat=true,Progress=new(55,1973)};
            s.Tick(after);
            Check(s.Running && s.TotalXp==1963,$"BLU {id} recognizes real progress rather than crediting requests");
            s.Stop("manual");
            var old=w.Actions.Count;
            s.Tick(after with {Now=now+51000});
            Check(w.ActiveMode==BattleMode.Idle && w.Actions.Count==old,"no BLU spells after manual stop");
        }
        var close=state with {Combat=true,Targets=[Mob(20,3571,54,826,4) with {Mine=true}]};
        void Expect(FieldState f, string? action, string label, params uint[] blocked) {
            // 先健康进场，第二帧才遭受伤害。低血量脱战启动应当留在圈外等恢复。
            var (w,s)=Open(f with { Combat=false, Hp=1 });
            foreach(var unavailable in blocked) w.Unavailable.Add(unavailable);
            s.Tick(f with {Now=now+1000});
            var cast=w.Actions.Where(a=>char.IsDigit(a[0])).ToArray();
            Check(action==null ? cast.Length==0 : cast.SequenceEqual([action]),$"{label} [{string.Join(",",cast)}]");
        }
        Expect(close,"11385@20","single enemy uses water");
        Expect(close with {Hp=.48f},"11406@0","white wind at low health");
        Expect(close with {Hp=.48f,Mp=900},"11395@20","low MP switches to Blood Drain");
        Expect(close with {Hp=.48f},"11385@20","unavailable White Wind skipped",11406);
        Expect(close with {Hp=.48f,BlueSlots=[11385]},"11385@20","unlearned White Wind skipped");
        Expect(close with {BlueSlots=[18308,11385]},"11385@20","unavailable Sonic Boom skipped",18308);
        Expect(close with {BlueSlots=[18300]},"18300@20","third ranged option, no Water or Sonic Boom");
        Expect(close with {BlueSlots=[11398]},"11398@20","drill as sole ranged attack");
        Expect(close with {BlueSlots=[11385,11407,11408],Hp=.01f},"11385@20","never use suicide spells");
        Expect(close with {BlueSlots=[11385,23284],CompanionSeconds=1800},"23284@20","meteor if equipped and companion active");
        Expect(close with {BlueSlots=[11385,23284]},"11385@20","water if no companion");
        Expect(close with {ActionBusy=true},null,"native queue and animation lock");
        Expect(close with {BlueGcd=true},null,"real GCD not available");
        Expect(close with {Casting=true,CastId=11385},null,"already casting");
        Expect(close with {Selected=50},null,"another target");
        Expect(close with {Targets=[Mob(20,3571,54,826) with {Sleeping=true}]},null,"do not wake targets");
        Expect(close with {Targets=[Mob(20,3571,54,826,29)]},null,"out of range");
        var many=close with {Targets=[close.Targets[0],Mob(21,3571,54,826,5) with {AttackingMe=true}]};
        Expect(many,"11394@0","engaged enemies close together");
        Expect(many with {Targets=[..many.Targets,Mob(22,1,54,0,5)]},"11385@20","no extra neutral pull");
        Expect(many with {Targets=[close.Targets[0],Mob(21,3571,54,826,17) with {Mine=true}]},"11398@20","lined up in drill range");
        Expect(close with {Targets=[close.Targets[0],Mob(21,3571,54,826,12) with {Mine=true}]},"11404@20","lined up in Glower range");
        var danger=state with {BlueSlots=[11407,11408,11401,11426,11406]};
        var refused=Open(danger);
        Check(!refused.s.Running && refused.w.Actions.Count==0,"no safe repeatable spell, no travel or suicide");
        var ordinary=state with {Events=[],InsideFate=0,Targets=[Mob(20,3571,54)],Selected=20};
        var field=new World {BlueControlled=true};
        var run=field.Begin(ordinary,BlueField with {Travel=false});
        run.Tick(ordinary);
        run.Tick(ordinary with {Now=now+1100});
        Check(run.Running && field.Actions.Contains("11385@20"),"ordinary BLU also casts");
        var (failed,task)=Open(state);
        failed.CastOK=false;
        task.Tick(close with {Now=now+1200});
        failed.CastOK=true;
        task.Tick(close with {Now=now+1900,BlueSlots=[18308]});
        Check(task.Running && failed.Actions.Last()=="18308@20" && failed.Notes.All(n=>!n.Contains("已确认读条")),
            "recheck spell slots immediately, unconfirmed cast is not a hit");
        var (recover,combat)=Open(state);
        combat.Tick(close with {Now=now+1000,Hp=.42f});
        combat.Tick(close with {Now=now+1350,Hp=.42f,BlueGcd=true,Casting=true,CastId=11406});
        combat.Tick(close with {Now=now+3800,Hp=.42f});
        Check(recover.Actions.Count(a=>a=="11406@0")==1 && recover.Actions.Last()=="11385@20",
            "damaged after healing, no White Wind spam");
        var (late,wait)=Open(state);
        wait.Tick(close with {Now=now+1000});
        wait.Tick(close with {Now=now+2000});
        Check(late.Actions.Count(a=>a=="11385@20")==1,"one outstanding cast even on delayed response");
        wait.Tick(close with {Now=now+3200});
        Check(late.Actions.Count(a=>a=="11385@20")==2 && late.Notes.Any(n=>n.Contains("未确认水炮")),
            "unconfirmed cast retries without a permanent block");
        var (ineligible,check)=Open(state);
        check.Tick(close with {Now=now+1600,BlueSlots=[11408,11407,11426,11406]});
        Check(ineligible.Actions.All(a=>!a.Contains("11385")),"removed Water Cannon is not submitted");
        var fresh=close with {Combat=false,Hp=.41f};
        var (injured,calm)=Open(fresh);
        calm.Tick(fresh with {Now=now+1800});
        Check(injured.Actions.Count==0 && calm.Running,"out of combat wait for natural recovery");
        BlueBeforeFlight(state);
    }

    private static void BlueBeforeFlight(FieldState baseFrame) {
        var flight=baseFrame with {InsideFate=0,Events=[Site(54,59,826,x:110)],Selected=0,Targets=[],CanFly=true};
        var now=flight.Now;
        var options=BlueField with {Chocobo=true};
        var trip=new TestFlight();
        var w=new World{BirdResponse=BirdResult.Busy,BlueControlled=true};
        w.Travel=_=>{w.Actions.Add("cbt");return trip;};
        var run=w.Begin(flight,options);
        run.Tick(flight);
        run.Tick(flight with {Now=now+300});
        Sequence(w,"no takeoff before feed retry","birdFeed");
        w.BirdResponse=BirdResult.Sent;
        run.Tick(flight with {Now=now+650});
        run.Tick(flight with {Now=now+900});
        Sequence(w,"wait for confirmation, never spend twice","birdFeed","birdFeed");
        var withBird=flight with {CompanionSeconds=1799,CompanionCommand=6};
        run.Tick(withBird with {Now=now+2000});
        var ready=withBird with {CompanionCommand=BirdCare.Free};
        run.Tick(ready with {Now=now+3200});
        run.Tick(ready with {Now=now+6000,Mounted=true});
        Check(w.Actions.SequenceEqual(["birdFeed","birdFeed","birdFree","up","cbt"]),
            $"summon confirmed then free stance before flight [{string.Join(',',w.Actions)}]");
        trip.State=TripState.Finished;
        var hit=baseFrame with {Combat=true,CompanionSeconds=1770,CompanionCommand=4};
        foreach (var dt in new[]{14000,14500,16000}) run.Tick(hit with {Now=now+dt});
        Check(run.Running && w.Actions.Last()=="11385@20" && w.Actions.Count(x=>x=="birdFeed")==2,
            "aggro on landing, already summoned and casts start");
        w=new World{BirdResponse=BirdResult.Busy};
        run=w.Begin(flight,options);
        for(int t=0;t<6000;t+=250) run.Tick(flight with {Now=now+t});
        Check(run.Running && w.Actions.Contains("up") && w.Actions.Count(a=>a=="birdFeed")<=11,
            "permanently unavailable greens do not stall takeoff");
        foreach(var response in new[]{BirdResult.Empty,BirdResult.Locked,BirdResult.Unsupported}) {
            w=new World{BirdResponse=response}; run=w.Begin(flight,options);
            run.Tick(flight);
            Check(run.Running && w.Actions.Last()=="up","depart when unavailable "+response);
        }
        w=new World();run=w.Begin(flight,options);
        run.Tick(flight with {Mounted=true});
        run.Tick(flight with {Now=now+1100});
        Sequence(w,"mounted start dismounts once to feed","down","birdFeed");
        w=new World();run=w.Begin(flight,options);
        run.Tick(ready);
        Check(!w.Actions.Contains("birdFeed"),"already summoned manually, no repeated greens");
        w=new World();run=w.Begin(flight,options with {Chocobo=false});
        run.Tick(flight);
        Check(!w.Actions.Contains("birdFeed"),"chocobo switch off");
    }
}
