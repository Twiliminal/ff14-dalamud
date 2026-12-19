using AutoLevel.LimitedJobs;
using System.Numerics;

internal static partial class Tests {
    // 东拉诺西亚 286：767 米的寻路用了 15.141 秒，旧版在第 8.5 秒放弃，误认自己的延迟结果为外部导航。
    private static void RouteRecovery() {
        var from = new Vector3(-272.15472f,35.339344f,306.55573f);
        var to = new Vector3(495.2612f,11.721142f,306.7404f);
        var site = Site(33,38,286,x:767) with { Center=to };
        var f = Start(33,43,137) with { Position=from,Mounted=true,CanFly=true,Events=[site] };
        var opt = new Options(true,false,false,false,false,ReturnHome:true,FateOnly:true,ScoutFates:true);
        var air = f with { Flying=true,Position=from+new Vector3(216,24,2),Events=[] };
        (World,LimitedSession,TestFlight) Begin() {
            var trip=new TestFlight();
            var w=new World {Travel=p=>{Check(p==to,"start at the recorded event");return trip;}};
            var s=w.Begin(f,opt);
            s.Tick(f);
            w.Busy=true;
            foreach(var ms in new[]{250,8600,9200,15100}) s.Tick(f with {Now=f.Now+ms});
            Check(s.Running && trip.Stops==0 && w.Actions.Count==0 && s.Status.Contains("计算"),
                $"long first route is still computing [{s.Status} {string.Join(",",w.Actions)}]");
            return (w,s,trip);
        }
        void Gain(World world,LimitedSession session,long at) {
            var fresh = Site(33,38,289) with {Center=to};
            var next = f with {Now=at,Mounted=false,Position=to,InsideFate=289,Events=[site,fresh]};
            session.Tick(next);
            session.Tick(next with {Now=at+1500,Progress=new(33,510)});
            Check(session.Running && world.ActiveMode==BattleMode.Fate && session.TotalXp==500 &&
                world.Notes.Any(n=>n.Contains("前往临危受命 289")), $"new FATE engaged and gained XP [{session.Status}]");
        }

        var (w,s,trip)=Begin();
        w.Busy=false;w.Walking=true;w.End=to;
        s.Tick(f with {Now=f.Now+15200});
        s.Tick(air with {Now=f.Now+25000});
        var arrived=f with {Mounted=false,Position=to,InsideFate=286,Events=[Site(33,38,286) with {Center=to}]};
        w.Walking=false;trip.State=TripState.Finished;
        s.Tick(arrived with {Now=f.Now+45000});s.Tick(arrived with {Now=f.Now+45600});
        s.Tick(arrived with {Now=f.Now+48000,Progress=new(33,310)});
        Check(s.Running && trip.Stops==0 && w.ActiveMode==BattleMode.Fate && s.TotalXp==300 &&
            !w.Actions.Contains("recall"),"slow path followed by normal flight and XP");

        foreach (var scenario in new[]{"return","cooldown","foreign","manual","death","combat","noTravel","busy"}) {
            (w,s,trip)=Begin();
            w.Busy=false;w.Walking=true;w.End=to+Vector3.UnitX;
            s.Tick(f with {Now=f.Now+15200});
            s.Tick(air with {Now=f.Now+20200});
            s.Tick(air with {Now=f.Now+21900});
            Check(trip.Stops==1 && w.Walking && s.Running,"let CBT release the obstructed route first "+scenario);
            trip.State=TripState.Finished;
            w.Busy=true;
            s.Tick(air with {Now=f.Now+22400});
            w.Busy=false;
            if (scenario=="foreign") w.End=to+Vector3.UnitZ*10;
            s.Tick(air with {Now=f.Now+22700});
            if (scenario=="foreign") {
                s.Tick(air with {Now=f.Now+23800});
                Check(w.Walking && s.Running && w.Actions.Count==0,"never stop another destination or recall out from under it");
                continue;
            }
            Check(!w.Walking && w.Actions.SequenceEqual(["stop"]),"stop only the stale same-destination walk "+scenario);
            if (scenario=="manual") {
                s.Stop("manual");
                s.Tick(air with {Now=f.Now+23100});
                Check(!s.Running && w.Actions.Count==1,"manual stop cancels pending recall");
                continue;
            }
            if (scenario=="combat") {
                s.Tick(air with {Now=f.Now+22800, Combat=true});
                Check(!w.Actions.Contains("recall") && s.Running,"no recall in combat");
            }
            if (scenario is "cooldown" or "noTravel") w.RecallResult=RecallRequest.Unavailable;
            if (scenario=="noTravel") w.CanTravel=false;
            if (scenario=="busy") w.RecallResult=RecallRequest.Busy;
            s.Tick(air with {Now=f.Now+23100});
            if (scenario=="death") {
                var dead=air with {Dead=true,Hp=0};
                s.Tick(dead with {Now=f.Now+23600});s.Tick(dead with {Now=f.Now+26000});
                Check(s.Running && w.Actions.Last()=="return" && !w.Actions.Contains("confirmRecall"),"death preempts pending recall");
                continue;
            }
            if (scenario=="noTravel") {
                Check(w.Actions.Last()=="land" && !w.Actions.Any(a=>a.StartsWith("tp")),"land when both routes are unavailable");
                w.RecallResult=RecallRequest.Sent;
            }
            if (scenario=="busy") w.RecallResult=RecallRequest.Sent;
            foreach(var ms in new[]{23500,24000,25700,26300,28900}) s.Tick(air with {Now=f.Now+ms});
            if (scenario=="cooldown") {
                Check(w.Actions.Count(a=>a.StartsWith("tp"))==1 && !w.Actions.Contains("confirmRecall"),
                    "return on cooldown uses exactly one permitted camp teleport");
            } else {
                Check(w.Actions.Count(a=>a=="confirmRecall")==1 && !w.Actions.Any(a=>a.StartsWith("tp")),
                    "only one matching recall confirmation "+scenario);
            }
            s.Loading(f.Now+30000);
            s.Tick(f with {Mounted=false,Now=f.Now+32000,Position=to,Events=[]});
            Gain(w,s,f.Now+34000);
        }

        foreach (bool foreign in new[]{false,true}) {
            (w,s,trip)=Begin();
            trip.State=TripState.Finished;
            s.Tick(f with {Now=f.Now+15125});
            w.Busy=false;w.Walking=true;w.End=foreign ? to+10*Vector3.UnitX : to;
            s.Tick(f with {Now=f.Now+15500});
            Check(s.Running && w.Walking==foreign && trip.Stops==0,"resolve late mesh result only for the issued destination");
        }

        foreach (bool foreign in new[]{false,true}) {
            (w,s,trip)=Begin();
            s.Tick(f with {Now=f.Now+36000});
            trip.State=TripState.Finished;
            s.Tick(f with {Now=f.Now+36500});
            s.Tick(f with {Now=f.Now+37000});
            Check(s.Running && w.Actions.SequenceEqual(["recall"]) && trip.Stops==1,
                "timeout starts recall even if the original background computation is still pending");
            w.Busy=false;w.Walking=true;w.End=foreign ? to+8*Vector3.UnitZ : to;
            s.Tick(f with {Now=f.Now+37500});
            Check(w.Walking==foreign && s.Running,"late result after timeout never takes over an unrelated destination");
        }
        // 循环重算、失败和过长的地面路线；不能让 vnavmesh 的残留任务接管。
        var walk=Start(6) with {Targets=[Mob(1,37,6,x:22)]};
        foreach (var fail in new[]{false,true}) {
            w=new World();
            if (fail) w.FindPath=(_,_,_)=>Task.FromResult(new List<Vector3>());
            s=w.Begin(walk,opt with {FateOnly=false,ScoutFates=false});
            if (fail) {
                for (int i=0;i<8 && !w.Actions.Contains("recall");i++) {
                    var at=walk.Now+i*28000;
                    s.Tick(walk with {Now=at});
                    s.Tick(walk with {Now=at+300});
                    s.Tick(walk with {Now=at+600});
                }
            } else {
                s.Tick(walk);
                s.Tick(walk with {Now=walk.Now+250});
                w.Walking=false;w.Busy=true;
                s.Tick(walk with {Now=walk.Now+3000});
                s.Tick(walk with {Now=walk.Now+3300});
                w.Walking=true;w.Busy=false;
                s.Tick(walk with {Now=walk.Now+3900});
            }
            Check(s.Running && w.Actions.Count(a=>a=="recall")==1 && !w.Walking,
                $"native retry returns without a ghost walk, fail={fail} [{s.Status}: {string.Join(",",w.Actions)}]");
        }

        var asyncPath=new TaskCompletionSource<List<Vector3>>();
        w=new World {FindPath=(_,_,_)=>asyncPath.Task};
        var nav=new FieldNavigation(w);
        nav.Move(from,to,2,f.Now,true);
        asyncPath.SetResult([from,to]);
        nav.Move(from,to,2,f.Now+15141,true);
        Check(w.Walking && w.End==to,"native fallback also accepts valid 15.141s route");
        nav.Cancel();
        foreach (var job in new uint[]{43,36}) {
            var stuck=air with {Job=job};
            w=new World();
            s=w.Begin(stuck,opt);
            s.Tick(stuck);
            Check(s.Running && w.Actions.SequenceEqual(["recall"]),"restart full run from a stationary hover "+job);
            Check(!new World().Begin(stuck,opt with {Trial=true}).Running &&
                !new World().Begin(stuck,opt with {ReturnHome=false}).Running,"no automatic recall for trial or disabled option");
        }
        // 断线重进后，35 级驯兽师在东拉诺西亚悬空。重新开始练级后，8.8 秒回到南部林区。
        var resumed=Start(35,43,137) with {Progress=new(35,29291),Flying=true,CanFly=true,Mounted=true,Position=new(160,38,395)};
        w=new World();
        s=w.Begin(resumed,opt with {Repair=true});
        s.Tick(resumed with {Now=resumed.Now+210});
        s.Tick(resumed with {Now=resumed.Now+480,Casting=true});
        s.Loading(resumed.Now+5700);
        var crystal=new Vector3(-229.30049f,21.489235f,361.2843f);
        var spawn=new Vector3(-312.291f,11.75f,615.54f);
        var home=resumed with {Now=resumed.Now+9010,Zone=153,Position=crystal,Mounted=false,Flying=false};
        s.Tick(home);
        var nextSite=Site(34,39,169,x:268) with {Center=spawn};
        trip=new TestFlight();
        w.Travel=pt=>pt==spawn ? trip : null;
        s.Tick(home with {Now=resumed.Now+15356,Events=[nextSite]});
        s.Tick(home with {Now=resumed.Now+17716,Events=[nextSite],Mounted=true});
        Check(s.Running && w.Actions.SequenceEqual(["recall","up"]) &&
            w.Notes.Any(n=>n.Contains("临危受命 169 · CBT")), "return after reconnect did not require a second teleport");
        trip.State=TripState.Finished;
        var landed=home with {Now=resumed.Now+32924,Position=spawn,Events=[nextSite with {Info=nextSite.Info with {Distance=0}}],InsideFate=169};
        s.Tick(landed);
        s.Tick(landed with {Now=landed.Now+265});
        s.Tick(landed with {Now=landed.Now+30000,Progress=new(35,30045)});
        Check(s.Running && w.ActiveMode==BattleMode.Fate && s.TotalXp==754,
            $"after reconnect, continued on a new event [{s.Status} {string.Join(",",w.Actions)}]");
        // 任务结束时耳部耐久 39%，回城修理后自动选中库尔札斯的「冷血」。
        var worn=home with {Now=resumed.Now+130299,Position=spawn,Wear=new(11700,128,25000,"耳部",9),Progress=new(35,50989)};
        s.Tick(worn);
        Check(s.Servicing && s.Running && s.TotalXp==21698,"recovered XP retained when repair starts");
        s.Loading(worn.Now+6100);
        var town=worn with {Zone=130,Now=worn.Now+15018};
        s.Tick(town);
        w.Next=new(ServiceState.Finished,"修理完成");
        var fixedGear=town with {Wear=Full,Now=worn.Now+53475};
        s.Tick(fixedGear);
        s.Tick(fixedGear with {Now=fixedGear.Now+840});
        Check(s.Running && !s.Servicing && w.Actions.Count(a=>a=="repair")==1 && w.Actions.Last()=="tp23",
            $"one repair and one trip back to Coerthas [{s.Status} {string.Join(",",w.Actions)}]");
        var coert=fixedGear with {Zone=155,Now=fixedGear.Now+9790,Events=[Site(35,40,467)],InsideFate=467};
        s.Tick(coert);
        s.Tick(coert with {Now=coert.Now+1500,Progress=new(35,51500)});
        Check(s.Running && s.TotalXp==22209 && w.ActiveMode==BattleMode.Fate &&
            w.Notes.Any(n=>n.Contains("前往临危受命 467")),"another event after return and repair");

        Check(ReturnPrompt.MatchesRecall("要返回吗？",null) &&
            ReturnPrompt.MatchesRecall("要返回到「加雷马」吗？","加雷马") &&
            ReturnPrompt.MatchesRecall("要返回到加雷马吗？","加雷马"),"only valid home prompts");
        foreach (var text in new[]{"要将这里设置为返回点吗？","要返回到格里达尼亚吗？","要返回到加雷马吗？是否购买？",
                     "要返回到吗？","要接受复活吗？","要支付 500 金币吗？","要退出副本吗？"})
            Check(!ReturnPrompt.MatchesRecall(text,"加雷马"),"reject unrelated prompt "+text);
    }
}
