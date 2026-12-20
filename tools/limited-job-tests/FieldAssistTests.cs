using AutoLevel.LimitedJobs;
using System.Numerics;
using System.Text.Json;

internal static partial class Tests {
    private sealed class BossStub : IRotationApi {
        public bool Linked { get; set; } = true;
        public bool RsrReady { get; set; } = true;
        public bool RsrOn { get; set; }
        public bool ForceDisabled { get; set; }
        public bool DropMovement;
        public string? RejectTrack;
        public int Changed;
        public readonly Dictionary<(string Preset,string Module,string Track),string> Overrides=[];
        public bool Override(string preset,string module,string track,string option) {
            if (RejectTrack==track || !Using.Contains(preset) || !Modules().Contains(module)) return false;
            ++Changed;
            Overrides[(preset,module,track)]=option;
            return true;
        }
        public void ClearOverride(string preset,string module,string track) => Overrides.Remove((preset,module,track));
        public int RsrCount;
        public void Rsr(bool on) { RsrOn=on; RsrCount++; }
        public void RestoreDisabled() => ForceDisabled = true;
        public readonly List<string> Using=[];
        public readonly Dictionary<string,string> Data=[];
        public List<string> Active()=> Using.ToList();
        public List<string> Modules()=> Using.SelectMany(name =>
            JsonDocument.Parse(Data[name]).RootElement.GetProperty("Modules").EnumerateObject().Select(p=>p.Name)).ToList();
        public bool RestorePreset(string json) {
            using var parsed=JsonDocument.Parse(json);
            Data[parsed.RootElement.GetProperty("Name").GetString()!]=json;
            return true;
        }
        public bool Create(string json) {
            using var parsed=JsonDocument.Parse(json);
            return Data.TryAdd(parsed.RootElement.GetProperty("Name").GetString()!, json);
        }
        public string? Read(string name)=> DropMovement ? Data[name].Replace("NormalMovement","OldMovement") : Data.GetValueOrDefault(name);
        public bool Activate(string name) { ForceDisabled=false;Using.Add(name);return true; }
        public bool Deactivate(string name)=>Using.Remove(name);
        public bool Delete(string name)=>Data.Remove(name);
    }

    private static void AssistTests() {
        var boss=new BossStub();
        var lease=new FieldRotation(boss);
        Check(lease.Blocker(43)==null && !boss.RsrOn,"idle external battle service");
        foreach(var mode in new[]{ BattleMode.Beast,BattleMode.Capture,BattleMode.Fate,BattleMode.Blue,BattleMode.BlueFate }) {
            Check(lease.Set(mode)==null && lease.Mode==mode && boss.Active().Count==1,$"activate {mode}");
            Check(lease.Set(mode)==null && boss.Active().Count==1 && lease.Blocker(43)==null,$"reuse {mode}");
            Check(boss.Modules().Contains(FieldRotation.Move),$"automatic movement {mode}");
            Check(boss.Read(boss.Active().Single())!.Contains("FinishMove")==(mode is BattleMode.Beast or BattleMode.Fate),
                "only BST temporary preset lets the horn finish");
            Check(boss.Modules().Contains(FieldRotation.Targeting)==(mode is BattleMode.Fate or BattleMode.BlueFate),$"auto target only in FATE {mode}");
            Check(boss.Modules().Contains(FieldRotation.Beast)==(mode is BattleMode.Beast or BattleMode.Fate),$"BST rotation {mode}");
            Check(boss.Read(boss.Active().Single())!.Contains("\"Track\":\"Resummon\",\"Option\":\"Disabled\"")==
                (mode is BattleMode.Beast or BattleMode.Fate),"only BST disables out-of-combat resummon "+mode);
            Check(boss.Read(boss.Active().Single())!.Contains("\"Track\":\"Preborrow\",\"Option\":\"Disabled\"")==
                (mode is BattleMode.Beast or BattleMode.Fate),"only BST disables pre-borrow "+mode);
            Check(boss.RsrOn==(mode is BattleMode.Blue or BattleMode.BlueFate),$"only external blue rotation {mode}");
            if (mode is BattleMode.Fate or BattleMode.BlueFate)
                Check(boss.Data[boss.Active()[0]].Contains("\"FATE\"") &&
                    boss.Data[boss.Active()[0]].Contains("\"MaxTargets\",\"Value\":1"),"FATE scoped auto target");
        }
        lease.Release();
        Check(boss.Data.Count==0 && boss.Active().Count==0 && !boss.RsrOn && boss.RsrCount==4,"stop owned providers only");
        foreach(var mode in new[]{BattleMode.BeastEngaged,BattleMode.BlueEngaged}) {
            Check(lease.Set(mode)==null && boss.Modules().Contains(FieldRotation.Targeting) &&
                boss.Modules().Contains(FieldRotation.Move),"in-combat targets delegated with movement");
            var json=boss.Data[boss.Active().Single()];
            Check(!json.Contains("\"FATE\"") && !json.Contains("Everything") && json.Contains("Retarget"),
                "no force pull of the next event or neutral mobs");
            Check(boss.RsrOn==(mode==BattleMode.BlueEngaged),"Blue engagement provider");
            lease.Release();
            Check(!boss.RsrOn && boss.Active().Count==0 && boss.Data.Count==0,"release after engagement");
        }
        boss.RsrReady=false;
        Check(lease.Set(BattleMode.Blue)==null && boss.Modules().Contains(FieldRotation.Blue) && !boss.RsrOn,"fallback BLU module");
        boss.Using.Clear();
        Check(lease.Set(BattleMode.Blue)==null && boss.Active().Count==1,"preset automatically cleared outside combat");
        boss.Using.Add("foreign");
        Check(lease.Blocker(36)!=null,"another preset takes over");
        lease.Release();
        Check(boss.Active().SequenceEqual(["foreign"]),"retain foreign preset");
        boss.Using.Clear();
        boss.ForceDisabled=true;
        Check(lease.Set(BattleMode.Beast)==null,"temporary enable while previously off");
        lease.Release();
        Check(boss.ForceDisabled,"preserve previous force-off");
        boss.DropMovement=true;
        bool rejected=false;
        try {lease.Set(BattleMode.Beast);} catch(InvalidOperationException) { rejected=true; }
        lease.Release();
        Check(rejected && boss.Data.Count==0 && boss.Active().Count==0,"incompatible movement rejected before use");
        boss.Linked=false;
        Check(lease.Blocker(43)?.Contains("BossMod")==true,"no hidden battle fallback");

        var w=new World();
        var f=Start(6) with {InsideFate=55,Events=[Site(6,11)],Targets=[Mob(5,80,6,55)]};
        var s=w.Begin(f);
        s.Tick(f);
        var mob=Mob(7,80,6,55) with {Free=false};
        var shared=f with {Now=f.Now+4000,Combat=true,Selected=7,Targets=[mob,Mob(8,80,6,65)]};
        s.Tick(shared);
        s.Tick(shared with {Now=f.Now+6300,Targets=[]});
        s.Tick(shared with {Now=f.Now+7500,Selected=10,Targets=[mob with {Id=10}]});
        Check(w.ActiveMode==BattleMode.Fate && w.Notes.Any(n=>n.Contains("目标 2")),"next wave during lingering combat");
        Check(shared.SelectTarget(55,0,0,_=>false,false)?.Id==7,"same event shared targets");
        Check(shared.SelectTarget(65,0,0,_=>false,false)==null,"no pick from another event");
        Check((shared with {Targets=[mob with {Fate=0}]}).SelectTarget(0,0,0,_=>false,false)==null,"no ordinary claimed target");
        Sequence(w,"no competing movement or forced casts","Fate");
        s.Tick(shared with {Now=f.Now+8000,Events=[]});
        Check(w.ActiveMode==BattleMode.BeastEngaged && s.Running,"engaged when event ends");
        s.Tick(shared with {Now=f.Now+12000,Events=[],InsideFate=0});
        Sequence(w,"one guarded handoff to BossMod","Fate","BeastEngaged@0");
        s.Tick(f with {Now=f.Now+13900,Events=[],Targets=[],InsideFate=0});
        Check(w.ActiveMode==BattleMode.Idle && s.Running,"release after remaining enemies");
        // 「追逐」结束后才受到下一波怪的攻击，普通野怪列表看不到其 FATE 目标。
        w=new();s=w.Begin(f,All with {Gear=false,ReturnHome=true});
        s.Tick(f);
        s.Tick(shared);
        var over=f with {Events=[],Targets=[],InsideFate=0,Progress=new(6,25),Now=f.Now+9000};
        s.Tick(over);
        s.Tick(over with {Now=f.Now+14900});
        Check(w.ActiveMode==BattleMode.Idle && s.Rounds==1,"normal settlement before new engagement");
        var late=over with {Now=f.Now+16000,Combat=true,Targets=[Mob(9,89,6,70) with {AttackingMe=true}]};
        s.Tick(late);
        s.Tick(late with {Now=f.Now+19400});
        Check(w.ActiveMode==BattleMode.BeastEngaged && w.Selected==0 && s.Running,"post-FATE wave remains delegated");
        var dead=late with {Dead=true,Hp=0,Now=f.Now+54000};
        s.Tick(dead);s.Tick(dead with {Now=dead.Now+2500});
        Check(s.Running && w.ActiveMode==BattleMode.Idle && w.Actions.Last()=="return","return survives combat handoff");
        s.Tick(over with {Zone=958,Now=f.Now+71000});
        Check(s.Running && !s.Servicing && w.Actions.Count(x=>x=="return")==1,"resume once after KO");

        w=new();
        f=Start() with {Targets=[Mob(x:10)]};
        s=w.Begin(f);
        s.Tick(f);
        s.Tick(f with {Now=f.Now+220,Targets=[Mob(x:14)]});
        Check(w.Walking && s.Running,"first leg against moving target");
        s.Tick(f with {Now=f.Now+1300,Position=new(4,0,0),Targets=[Mob(x:16)]});
        s.Tick(f with {Now=f.Now+1600,Position=new(5,0,0),Targets=[Mob(x:17)]});
        Check(w.Walking && s.Running && w.End?.X==16,"moving enemy not blacklisted");
        s.Stop("manual");
        Check(!w.Walking && w.Releases==1,"release on manual stop");

        w=new();
        f=Start() with {Targets=[Mob()]};
        s=w.Begin(f, All with { Gear=false });
        s.Tick(f);
        s.Tick(f with {Now=f.Now+950,Combat=true,Targets=[Mob() with {Mine=true,Hp=.65f}]});
        s.Tick(f with {Now=f.Now+1900,Combat=true,Targets=[Mob() with {Mine=true,Marked=true,Hp=.5f}]});
        s.Tick(f with {Now=f.Now+4800,Combat=true,Targets=[Mob() with {Mine=true,Marked=false,Hp=.25f}]});
        Sequence(w,"status flicker cannot duplicate capture","Beast@1","44880@1","Beast@1");

        RecoveryChecks();
    }

    private static void RecoveryChecks() {
        Check(ReturnPrompt.Matches("陷入无法战斗状态。\n要传送到返回点吗？\n当前返回点：格里达尼亚"),"CN Addon 111");
        foreach(var p in new[]{"接受复活吗？","要将这里设置为返回点吗？","陷入无法战斗状态。要传送到返回点吗？当前返回点：","确定修理全部装备吗？",""})
            Check(!ReturnPrompt.Matches(p),"reject dialog "+p);
        foreach(uint job in new uint[]{43,36}) {
            var f=Start(6,job) with {Targets=[Mob(3,80,6)]};
            var opt=new Options(true,false,false,false,false,Repair:true,ReturnHome:true);
            var dead=f with {Dead=true,Hp=0,Now=f.Now+1000};
            var w=new World();
            var s=w.Begin(f,opt);
            s.Tick(f);
            s.Tick(dead);
            Check(s.Running && w.ActiveMode==BattleMode.Idle && !w.Actions.Contains("return"),"death releases combat first");
            s.Tick(dead with {Now=dead.Now+2200});
            s.Tick(dead with {Now=dead.Now+5200});
            s.Loading(dead.Now+6000);
            Check(w.Actions.Count(t=>t=="return")==1,"only one return request");
            var back=f with {Zone=129,Now=dead.Now+10000,Targets=[],Wear=new(9000,0,5000,"主手")};
            s.Tick(back);s.Tick(back with {Now=back.Now+1000});
            Check(s.Running && s.Servicing && w.Actions.Last()=="repair","return to different zone then repair");
            w=new();s=w.Begin(f,opt);
            s.Tick(dead with {Bound=true});
            Check(!s.Running && !w.Actions.Contains("return"),"no duty return");
            w=new();s=w.Begin(f,opt);
            w.Response=ReturnRequest.OtherDialog;
            s.Tick(dead);s.Tick(dead with {Now=dead.Now+92000});
            Check(s.Running && !w.Notes.Contains("已确认返回点"),"wait past 90s, never accept an unrelated prompt");
            w.Response=ReturnRequest.Sent;
            s.Tick(dead with {Now=dead.Now+93000});
            s.Tick(dead with {Now=dead.Now+94000});
            Check(s.Running && w.Notes.Count(x=>x=="已确认返回点")==1,"late matching death prompt only once");
            w=new();s=w.Begin(f,opt);
            for (int n=0;n<3;n++) {
                var at=dead.Now+n*40000;
                s.Tick(dead with {Now=at});s.Tick(dead with {Now=at+2200});s.Tick(f with {Now=at+10000});
            }
            s.Tick(f with {Now=dead.Now+103000,Progress=new(f.Level,30)});
            Check(s.Running && w.Actions.Count(t=>t=="return")==3 && s.TotalXp==20,
                "three returns followed by renewed experience");
        }
    }
}
