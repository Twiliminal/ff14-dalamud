using AutoCollect.LimitedJobs;

internal static partial class Tests {
    // 和本机 CBT 的命令契约相同，stop 也会清掉所有激活的 BossMod 预设。
    private sealed class ToolkitStub(BossStub boss) : ICbtModule {
        private sealed class Grind;
        public bool Enabled { get; set; } = true;
        public bool Ready { get; set; } = true;
        public bool Running { get; set; }
        public object? Task { get; set; }
        public bool IsFate(object task) => task is Grind;
        public int Completed { get; set; }
        public int? Limit { get; set; }
        public bool SpendGemstones { get; set; }
        public bool Reject, NoPreset, WrongLimit, ThrowOnRun, PartialStart;
        public int Starts, Stops;
        public bool RunOne() {
            if (Reject) return false;
            if (!Ready || !Enabled || Task != null || Running)
                throw new InvalidOperationException("Concurrent or invalid task");
            ++Starts;
            Task=new Grind(); Running=true; Completed=0; Limit=WrongLimit ? 2 : 1;
            if (PartialStart) { Task=null; return false; }
            if (!NoPreset) {
                boss.Data[CbtFate.Preset]=FieldRotation.Serialize(BattleMode.Fate,CbtFate.Preset,false)
                    .Replace("\"Modules\":{","\"Modules\":{\""+FieldRotation.Pull+"\":[],");
                boss.Activate(CbtFate.Preset);
            }
            if (ThrowOnRun) throw new InvalidOperationException("dispatch failed after starting");
            return true;
        }
        public void Stop() {
            if (Task != null && !IsFate(Task)) throw new InvalidOperationException("foreign task");
            ++Stops;
            Task=null; Running=false; Limit=null;
            boss.Using.Clear();
        }
        public void Finish() { Completed=1; Stop(); }
    }

    private static void CbtTests() {
        var f=Start(16) with {InsideFate=55,Events=[Site(16,21)],Targets=[Mob(5,80,16,55)]};
        var next=f with {Now=f.Now+900, Combat=true, Selected=5};
        long time=f.Now;
        BossStub b=null!;
        ToolkitStub m=null!;
        World w=null!;
        FieldRotation rotation=null!;
        LimitedSession Begin(bool enabled=true) {
            time=f.Now;
            b=new();
            m=new(b) {Enabled=enabled};
            w=new();
            rotation=new(b,new CbtFate(b,()=>m,()=>time,w.Note));
            w.Rotation=rotation;
            return w.Begin(f,All with {Gear=false,ReturnHome=true});
        }
        var s=Begin(false);
        Check(!m.Enabled && m.Starts==0 && !w.CbtActive,"opening does not start CBT");
        s.Tick(f);
        Check(m.Enabled && m.Starts==1 && m.Running && s.CbtEvent==55 && m.Limit==1,"auto-enable and start one CBT task");
        for (int i=0;i<14;++i) s.Tick(next with {Now=next.Now+250*i});
        Check(m.Starts==1 && b.Active().SequenceEqual([CbtFate.Preset]) && rotation.Blocker(43)==null,
            "single active deathmatch owner");
        string? Setting(string module,string track) => b.Overrides.GetValueOrDefault((CbtFate.Preset,module,track));
        Check(b.Changed==5 && Setting(FieldRotation.Move,"Cast")=="FinishMove","defer horn casts while pursuing");
        Check(Setting(FieldRotation.Pull,"Pull")=="Disabled" && Setting(FieldRotation.Beast,"Targeting")=="Manual",
            "only AutoTarget selects the melee goal, no generic 20m pull");
        Check(Setting(FieldRotation.Beast,"Resummon")=="Disabled" && Setting(FieldRotation.Beast,"Preborrow")=="Disabled" &&
            Setting(FieldRotation.Beast,"Summon")==null,
            "prevent idle pet refresh without turning off normal summons");
        b.Overrides[(CbtFate.Preset,FieldRotation.Targeting,"MaxTargets")]="2";
        s.Stop("manual");s.Stop("double click");
        Check(b.Overrides.Count==1 && Setting(FieldRotation.Targeting,"MaxTargets")=="2",
            "only remove the leased options, keep CBT pull size");
        Check(!m.Enabled && !m.Running && m.Stops==1 && !w.CbtActive && b.Active().Count==0,
            "one stop, restore initially disabled module");

        s=Begin();s.Tick(f);s.Tick(next);
        s.Tick(next with {Now=f.Now+1800,Events=[],InsideFate=0});
        Check(m.Stops==1 && m.Enabled && !m.Running && w.ActiveMode==BattleMode.BeastEngaged &&
            !b.Active().Contains(CbtFate.Preset),"release CBT before handling late aggro");
        var over=f with {Now=f.Now+2800,InsideFate=0,Events=[],Targets=[],Progress=new(16,95)};
        s.Tick(over);
        s.Tick(over with {Now=f.Now+9000});
        Check(s.Running && s.Rounds==1 && b.Active().Count==0,"finish settlement and continue");
        s.Tick(f with {Now=f.Now+11100,Progress=over.Progress,InsideFate=77,
            Events=[Site(16,21,id:77)],Targets=[Mob(4,80,16,77)]});
        Check(m.Starts==2 && s.CbtEvent==77,"new CBT task for next event");
        s.Stop("dispose");
        Check(m.Enabled && m.Stops==2 && !m.Running,"previously enabled module stays available");

        s=Begin();s.Tick(f);s.Tick(next);m.Finish();
        s.Tick(next with {Now=f.Now+2500});
        s.Tick(over);
        s.Stop("stop after completion");
        Check(m.Starts==1 && m.Stops==1,"natural completion never reopens task or stops twice");
        s=Begin();s.Tick(f);s.Tick(next);s.Loading(f.Now+1400);
        Check(m.Stops==1 && !m.Running,"loading ends CBT");
        s=Begin();s.Tick(f);s.Tick(next);s.Tick(next with {Now=f.Now+2000,Job=36});
        Check(m.Stops==1 && !s.Running,"job change releases CBT");
        s=Begin();s.Tick(f);s.Tick(next);
        s.Tick(next with {Now=f.Now+2100,Dead=true,Hp=0});
        Check(m.Stops==1 && !m.Running && s.Running,"KO releases CBT before recovery");
        s=Begin();s.Tick(f);
        s.Tick(f with {Now=f.Now+1100,Busy=true,Events=[],InsideFate=0});
        Check(m.Stops==0,"partial occupied snapshot is not an event end");
        s.LeaveCbtEvent();s.LeaveCbtEvent();
        Check(m.Stops==1,"early leave idempotent");

        s=Begin();s.Tick(f);
        var foreign=new object();m.Task=foreign;
        s.Tick(next);
        Check(!s.Running && m.Stops==0 && m.Task==foreign,"external takeover is never stopped");
        s=Begin();s.Tick(f);m.Limit=7;s.Stop("manual");
        Check(m.Stops==0 && m.Running,"preserve a user-edited run");
        s=Begin();m.Task=foreign;
        Check(rotation.CbtOccupied(),"reject unrelated CBT automation at startup");
        s.Stop("cancel");
        Check(m.Stops==0 && m.Task==foreign,"foreign task left intact");
        s=Begin();s.Tick(f);m.Stop();s.Tick(next);
        Check(!s.Running && m.Stops==1 && m.Starts==1,"manual CBT stop not counteracted");
        s=Begin();s.Tick(f);s.Tick(next);
        b.Activate("outside");
        Check(rotation.Blocker(43)!=null,"detect another BossMod preset");
        s.Stop("release");
        Check(b.Active().SequenceEqual(["outside"]),"preserve unrelated BossMod preset across CBT stop");
        s=Begin();b.ForceDisabled=true;
        const string before="{\"Name\":\"CBT - DwD\",\"Modules\":{},\"User\":true}";
        b.Data[CbtFate.Preset]=before;
        s.Tick(f);s.Stop("restore");
        Check(b.ForceDisabled && b.Read(CbtFate.Preset)==before,"restore force-off and previous CBT preset");

        // 重现僵尸法师在 5.7m 外连续施法，只有魔兽和陆行鸟在削血。
        var caster=Mob(5,20,16,55,5.7f) with {AttackingMe=true};
        FieldState Ranged(int tick) => next with {Now=next.Now+250*tick,Targets=[caster with {Hp=1-.02f*tick}]};
        s=Begin();w.InRange=false;s.Tick(f);
        for (int i=0;i<12;i++) s.Tick(Ranged(i));
        Check(w.CbtActive && m.Stops==0,"allow 3s for ordinary melee pursuit");
        s.Tick(Ranged(12));
        Check(!w.CbtActive && m.Stops==1 && b.Overrides.Count==0 && w.ActiveMode==BattleMode.FateClose,
            "ranged caster still out of reach despite incoming pet damage");
        Check(b.Active().Count==1 && b.Modules().Contains(FieldRotation.Close) && b.Modules().Contains(FieldRotation.Move)
            && b.Modules().Contains(FieldRotation.Targeting) && b.Data[b.Active().Single()].Contains("\"range\",\"Option\":\"2.5\""),
            "BossMod requests a melee goal while it continues evasion and auto-targeting");
        for(int i=13;i<20;i++) s.Tick(Ranged(i));
        Check(m.Starts==1 && m.Stops==1 && w.ActiveMode==BattleMode.FateClose,"no oscillation during the same event");
        s.Tick(over with {Now=f.Now+7500});
        s.Tick(over with {Now=f.Now+13400});
        s.Tick(f with {Now=f.Now+15000,Progress=over.Progress,InsideFate=77,
            Events=[Site(16,21,id:77)],Targets=[Mob(4,80,16,77)]});
        Check(w.CbtActive && m.Starts==2 && b.Active().SequenceEqual([CbtFate.Preset]),"new event returns to CBT after close pursuit");
        s.Stop("stop");
        foreach(string test in new[]{"pursuing","large","casting","switch","wrong event","height","target lost","jumping","unengaged"}) {
            s=Begin();s.Tick(f);
            for(int i=0;i<17;i++) {
                var frame=Ranged(i);
                s.Tick(test switch {
                    "pursuing" => frame with {Position=new(-12+i*.4f,0,0)},
                    "large" => frame with {Targets=[caster with {Radius=3}]},
                    "casting" => frame with {Casting=i>=4 && i<=10},
                    "switch" => frame with {Selected=(ulong)(i%2+5),Targets=[caster,caster with {Id=6}]},
                    "wrong event" => frame with {Targets=[caster with {Fate=88}]},
                    "height" => frame with {Position=new(4,6,0)},
                    "target lost" => frame with {Selected=i==8 ? 0UL : 5UL},
                    "jumping" => frame with {Jumping=i>=2 && i<=7},
                    _ => frame with {Combat=false}
                });
            }
            Check(w.CbtActive && m.Starts==1 && m.Stops==0,"normal movement should retain CBT "+test);
            s.Stop("end");
        }

        // 原牛场景的实测相对位移。按水平距离减去 4m 半径只剩 3.44m，但游戏可能拒绝出斧。
        var onSlope=Mob(5,357,12,55) with {Radius=4, Position=new(2.74f,1.58f,-6.91f)};
        FieldState Slope(int tick) => next with {Combat=false,Now=next.Now+tick*250,Targets=[onSlope]};
        s=Begin();s.Tick(f);w.InRange=false;
        for(int i=0;i<=12;i++) s.Tick(Slope(i) with {Combat=true});
        Check(!w.Walking && w.ActiveMode==BattleMode.FateClose && m.Stops==1,
            "combat uses client melee range and LOS, never vnavmesh");
        s.Stop("end");
        foreach(string outcome in new[]{"engage","switched","reached","timeout","manual","zone","over","detour"}) {
            s=Begin();s.Tick(f);
            if(outcome=="detour") w.FindPath=(from,to,_)=>Task.FromResult(new List<System.Numerics.Vector3>{from,new(55,0,0),to});
            for(int i=0;i<24;i++) s.Tick(Slope(i));
            Check(m.Running && !w.Walking && w.ActiveMode==BattleMode.Fate,"allow normal pursuit first "+outcome);
            s.Tick(Slope(24));s.Tick(Slope(25));
            if(outcome=="detour") {
                Check(!w.Actions.Contains("walk") && w.ActiveMode==BattleMode.FateClose,"reject route crossing outside FATE");
                s.Stop("detour");
                continue;
            }
            Check(!m.Running && m.Stops==1 && w.Walking && b.Active().Count==0 && w.End==onSlope.Position,
                "CBT and BossMod released before bounded vnavmesh approach "+outcome);
            if(outcome=="manual") s.Stop("manual");
            else if(outcome=="zone") s.Loading(Slope(26).Now);
            else s.Tick(outcome switch {
                "engage" => Slope(26) with {Combat=true},
                "switched" => Slope(26) with {Selected=7},
                "reached" => Slope(26) with {Position=new(1,0,-3)},
                "over" => Slope(26) with {Events=[],InsideFate=0},
                _ => Slope(42)
            });
            Check(!w.Walking && m.Starts==1 && w.Actions.Count(a=>a=="stop")==1,"cancel approach "+outcome);
            if(outcome is "engage" or "switched" or "reached" or "timeout") {
                for(int i=43;i<75;i++) s.Tick(Slope(i));
                Check(m.Starts==1 && w.ActiveMode==BattleMode.FateClose && w.Actions.Count(a=>a=="walk")==1,
                    "exactly one handoff per event "+outcome);
            }
            s.Stop("end");
        }

        // 同一场第二只卡在高差处。不能重复开 CBT，也不能把第二只错当作已经补过位。
        s=Begin();s.Tick(f);
        for(int i=0;i<=25;i++) s.Tick(Slope(i));
        s.Tick(Slope(26) with {Combat=true});
        var second=onSlope with {Id=19};
        for(int i=27;i<=52;i++) s.Tick(Slope(i) with {Selected=19,Targets=[second]});
        Check(w.Walking && w.Actions.Count(a=>a=="walk")==2 && m.Starts==1 && m.Stops==1,
            "independent reposition on a second blocked ledge");
        s.Tick(Slope(53) with {Combat=true,Selected=19,Targets=[second]});
        for(int i=54;i<=83;i++)s.Tick(Slope(i));
        Check(!w.Walking && w.Actions.Count(a=>a=="walk")==2 && w.ActiveMode==BattleMode.FateClose,
            "returning to the same target does not loop");
        s.Stop("end");

        // 南部林区「刀刃上的过路费」进度 68%，脱战后距中心约 47m。
        var edgeSite=Site(16,21,x:47);
        edgeSite=edgeSite with {Info=edgeSite.Info with {Progress=68}};
        var edge=next with {Events=[edgeSite],Combat=false,Selected=0,Targets=[]};
        foreach (var outcome in new[]{"engage","target","arrive","timeout","over","manual","detour","close"}) {
            s=Begin(); s.Tick(f);
            if(outcome=="close") {
                w.InRange=false;
                for(int i=0;i<=12;i++)s.Tick(Ranged(i));
            }
            if(outcome=="detour") w.FindPath=(from,to,_)=>Task.FromResult(new List<System.Numerics.Vector3>{from,new(-8,0,0),to});
            var quiet=edge with {Now=f.Now+5000};
            s.Tick(quiet);s.Tick(quiet with {Now=quiet.Now+5900});
            Check(!w.Walking && w.ActiveMode!=BattleMode.Idle,"no movement between quick waves "+outcome);
            s.Tick(quiet with {Now=quiet.Now+6100});s.Tick(quiet with {Now=quiet.Now+6400});
            Check(m.Starts==1 && m.Stops==1 && (outcome=="detour"
                ? !w.Walking && w.ActiveMode==BattleMode.FateClose
                : w.Walking && w.End==edgeSite.Center && w.ActiveMode==BattleMode.Idle),"release before returning "+outcome);
            var done=quiet with {Now=quiet.Now+7100};
            if(outcome=="manual") s.Stop("manual");
            else s.Tick(outcome switch {
                "engage"=>done with {Combat=true},
                "target"=>done with {Targets=[Mob(8,80,16,55,8)]},
                "arrive" or "close"=>done with {Position=new(46,0,0),Events=[edgeSite with {Info=edgeSite.Info with {Distance=1}}]},
                "over"=>done with {Events=[],InsideFate=0},
                _=>done with {Now=quiet.Now+22000}
            });
            Check(!w.Walking && m.Starts==1 && (outcome is "manual" or "over" || w.ActiveMode==BattleMode.FateClose),
                "bounded center recovery "+outcome);
            if(outcome=="timeout") {
                s.Tick(quiet with {Now=quiet.Now+34000});s.Tick(quiet with {Now=quiet.Now+34500});
                Check(!w.Walking && w.Actions.Count(a=>a=="walk")==1,"one return per progress value");
            }
            s.Stop("end");
        }

        s=Begin();s.Tick(f);
        var blocked=edge with {Targets=[Mob(7,82,16,55,5.5f)]};
        s.Tick(blocked);
        s.Tick(blocked with {Now=blocked.Now+10300});
        Check(!w.Walking && w.CbtActive,"allow a short delay for nearby spawns");
        s.Tick(blocked with {Now=blocked.Now+11100});
        s.Tick(blocked with {Now=blocked.Now+11350});
        Check(w.Walking && w.End==edgeSite.Center,"nearby but unreachable actors do not cancel the return");
        s.Tick(blocked with {Now=blocked.Now+11600,Combat=true});
        Check(!w.Walking && w.ActiveMode==BattleMode.FateClose,"stop returning when the player is attacked");
        s.Stop("end");

        foreach (var track in new[]{"Cast","Targeting","Resummon","Preborrow","Pull"}) {
            s=Begin();b.RejectTrack=track;s.Tick(f);s.Tick(next);
            Check(!w.CbtActive && !m.Running && m.Stops==1 && b.Overrides.Count==0 && b.Modules().Contains(FieldRotation.Beast),
                "partial melee options roll back on rejected "+track);
            s.Stop("fallback");
        }
        s=Begin();s.Tick(f);s.Tick(next);
        time+=9000;s.Tick(next with {Now=time});b.Deactivate(CbtFate.Preset);time+=400;s.Tick(next with {Now=time});
        Check(m.Running && b.Overrides.Count==0,"temporary loss releases settings");
        b.Activate(CbtFate.Preset);s.Tick(next with {Now=time+500});
        Check(m.Starts==1 && b.Overrides.Count==5,"reapply on reactivation without a second CBT task");
        s.Stop("end");
        s=Begin();m.PartialStart=true;s.Tick(f);
        Check(!m.Running && !w.CbtActive && m.Stops==1 && b.Modules().Contains(FieldRotation.Beast),"no task after dispatch, reset stale running flag");
        s.Stop("failed start");
        s=Begin();m.NoPreset=true;s.Tick(f);
        time+=7000;s.Tick(next with {Now=time});
        Check(m.Stops==1 && !s.CbtEvent.Equals((ushort)55) && s.Running && w.ActiveMode==BattleMode.Fate &&
            b.Modules().Contains(FieldRotation.Beast),"no preset falls back only after CBT is off");
        s.Tick(next with {Now=time+500});
        Check(m.Starts==1,"no retry loop when preset fails");
        foreach(string why in new[]{"no command","spending","dispatch","limit"}) {
            s=Begin();m.Ready=why!="no command";m.SpendGemstones=why=="spending";
            m.Reject=why=="dispatch";m.WrongLimit=why=="limit";
            s.Tick(f);
            Check(s.Running && !m.Running && !w.CbtActive && b.Modules().Contains(FieldRotation.Beast),
                "safe fallback "+why);
            s.Stop("done");
        }
        s=Begin(false);m.ThrowOnRun=true;
        try { s.Tick(f); } catch(InvalidOperationException) { s.Stop("failed"); }
        Check(m.Stops==1 && !m.Running && !m.Enabled,"partial start cleanup");
        s=Begin();
        s.Tick(f with {InsideFate=0,Events=[Site(16,21,x:40)],Targets=[]});
        Check(m.Starts==0,"travel to the FATE first");
        s=Begin();
        s.Tick(f with {Effective=26});
        Check(m.Starts==0 && w.Actions.Contains("sync55"),"wait until level sync is confirmed");
        s.Tick(f with {Now=f.Now+750});
        Check(m.Starts==1,"automatic handoff after sync");
        s.Stop("end");
        foreach(var mode in new[]{BattleMode.Blue,BattleMode.Capture,BattleMode.Beast,BattleMode.BeastEngaged}) {
            s=Begin();
            Check(rotation.Set(mode)==null && !m.Running && m.Starts==0,"CBT not used for "+mode);
            rotation.Release();
        }
    }
}
