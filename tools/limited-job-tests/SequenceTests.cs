using AutoCollect.LimitedJobs;
using System.Numerics;

internal static partial class Tests {
    private static void Continuation() {
        foreach (var j in new uint[]{36,43,8,27})
        foreach (var capped in new[]{false,true})
        foreach (var trial in new[]{false,true})
        foreach (var enabled in new[]{false,true})
            Check(JobContinuation.ShouldSwitch(j,capped,trial,enabled) == (j==43 && capped && !trial && enabled),"manual or trial switch guard");

        int changes=0;
        string? Equip() { ++changes; return null; }
        var f = Start(50);
        var swap = new JobContinuation(f.Character,f.Now);
        Check(swap.Advance(f with {Combat=true},Equip)==NextJob.Wait && changes==0,"wait for combat");
        Check(swap.Advance(f,Equip)==NextJob.Wait && changes==1,"equip blue once");
        Check(swap.Advance(f with {Now=f.Now+500},Equip)==NextJob.Wait && changes==1,"do not spam sets");
        var blue=Start(15,36);
        Check(swap.Advance(blue with {Now=f.Now+1900},Equip)==NextJob.StartBlue && changes==1,"require verified job");
        foreach (var state in new[]{f with {Character=22},f with {Job=20},f with {Dead=true},f with {CompanionSeconds=900},
            f with {WaitingDuty=true},f with {Now=f.Now+50000},Start(49),blue}) {
            swap=new(f.Character,f.Now);
            Check(swap.Advance(state,Equip)==NextJob.End && changes==1, "abort continuation");
        }
        swap=new(f.Character,f.Now);
        Check(swap.Advance(f,()=>"no gearset")==NextJob.End && swap.Message=="no gearset","no set creation");
        swap=new(f.Character,f.Now);
        swap.Advance(f,Equip);
        Check(swap.Advance(f with {Now=f.Now+11000},Equip)==NextJob.End && changes==2, "gear change timeout");
        swap=new(f.Character,f.Now);
        swap.Advance(f,Equip);
        Check(swap.Advance(Start(80,36) with {Now=f.Now+2500},Equip)==NextJob.End && changes==3, "do not start capped blue");
    }

    // 反馈脚本给的等级变化，不假设真实战斗只需击败一只怪。验证连续跨地图至满级的控制流。
    private static void Simulation() {
        foreach (var job in new uint[]{43,36}) {
            var w = new World();
            var cap=LimitedPlan.Cap(job);
            var f=Start(1,job);
            var s=w.Begin(f,new(true,false,false,false,false));
            long now=f.Now;
            for(int level=1;level<cap && s.Running;level++) {
                var camp=job==43? LimitedPlan.BeastCamp(level): LimitedPlan.BlueCamp(level);
                if (f.Zone!=camp.Territory) {
                    f=f with {Now=now, Targets=[],Progress=new(level,10),Effective=level};
                    s.Tick(f);
                    Check(w.Actions.LastOrDefault()=="tp"+camp.Aetheryte,$"transfer {job}/{level} {s.Status}");
                    now+=15000;
                    f=f with {Zone=camp.Territory};
                }
                var target=Mob((ulong)(100+level),40,level);
                f=f with {Now=now, Zone=camp.Territory,Progress=new(level,10),Effective=level,Targets=[target]};
                s.Tick(f);
                Check(w.Actions.LastOrDefault()==(job==43?"Beast":"Blue")+"@"+target.Id,$"attack {job}/{level} {s.Status}");
                now+=50000;
                f=f with {Now=now, Targets=[],Progress=new(level+1,10),Effective=level+1};
                s.Tick(f);
                now+=30000;
            }
            Check(!s.Running && s.Capped && s.Last.Level==cap,$"cap {job} {s.Status} Lv{s.Last.Level}");
            Check(s.TotalXp==((long)cap*(cap-1)/2)*100,$"xp curve {job}");
            int count=w.Actions.Count;
            s.Tick(f);
            Check(w.Actions.Count==count,"no more moves");
        }
    }
}
