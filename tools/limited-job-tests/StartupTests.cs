using AutoCollect.LimitedJobs;

internal static partial class Tests {
    private static void StartupTests() {
        var guard = new WrathGuard();
        int nameReads=0, stateReads=0;
        var combos=new Dictionary<string,Dictionary<string,bool>>();
        Dictionary<string,bool> Flags(bool on,bool auto) => new() {["Enabled"]=on,["AutoMode"]=auto};
        List<string> Names(uint job) {
            nameReads++;
            return job==43 ? ["BST_SimpleMode","BST_Basic_Combo"] : ["BLU_ST_DPS","BLU_AoE_DPS","BLU_ST_Heal"];
        }
        Dictionary<string,bool>? State(string name) { stateReads++;return combos.GetValueOrDefault(name); }
        foreach (var job in new uint[]{43,36}) {
            Check(guard.Check(job,1,false,null,null)==WrathState.Off,"WC absent");
            Check(guard.Check(job,1,false,Names,State)==WrathState.Off,"WC off");
            Check(guard.Check(job,2,true,null,State)==WrathState.Unknown,"missing job IPC");
            Check(guard.Check(job,2,true,Names,null)==WrathState.Unknown,"missing state IPC");
        }
        Check(nameReads==0 && stateReads==0,"no calls without WC or complete interface");
        Check(guard.Check(43,3,true,_=>null,State)==WrathState.Unknown,"no response");
        Check(guard.Check(43,4,true,_=>[],State)==WrathState.Unknown,"no job presets");
        combos["BST_SimpleMode"]=Flags(false,false);
        combos["BST_Basic_Combo"]=Flags(true,false);
        combos["BLU_ST_DPS"]=Flags(false,true);
        combos["BLU_AoE_DPS"]=Flags(false,false);
        combos["BLU_ST_Heal"]=Flags(true,true);
        Check(guard.Check(43,5,true,Names,State)==WrathState.Idle,"other jobs do not block BST");
        combos["BST_SimpleMode"]=Flags(true,true);
        Check(guard.Check(43,225,true,Names,State)==WrathState.Active,"runtime activation without job change");
        combos["BST_SimpleMode"]=Flags(false,true);
        Check(guard.Check(43,445,true,Names,State)==WrathState.Idle,"disabled combo with remembered auto");
        Check(nameReads==1 && stateReads==5,"cache only names");
        Check(guard.Check(36,665,true,Names,State)==WrathState.Active && nameReads==2,"handoff checks even a partial BLU config");
        combos["BLU_ST_Heal"]=Flags(false,false);
        Check(guard.Check(36,885,true,Names,State)==WrathState.Idle,"no BLU autos");
        combos["BLU_AoE_DPS"]=Flags(true,true);
        Check(guard.Check(36,1105,true,Names,State)==WrathState.Active,"aoe only");
        combos["BLU_AoE_DPS"]=new(){["Enabled"]=false};
        Check(guard.Check(36,1325,true,Names,State)==WrathState.Unknown,"incomplete data blocked");
        combos.Remove("BLU_AoE_DPS");
        Check(guard.Check(36,1545,true,Names,State)==WrathState.Unknown,"missing state blocked");
        combos["BLU_AoE_DPS"]=Flags(true,false);
        Check(guard.Check(36,1765,true,Names,State)==WrathState.Idle,"recovered IPC");
        Check(guard.Check(36,32000,true,_=>["new"],State)==WrathState.Unknown,"refresh on changed preset list");

        var notice=new LevelFeedback();
        Check(notice.Set("未接管",true,10) && notice.Error && notice.Text=="未接管","red + chat on error");
        Check(!notice.Set("未接管",true,110) && notice.Error,"no flood");
        notice.Clear();
        Check(notice.Text=="" && !notice.Error,"clear upon fresh start");
        Check(!notice.Set("未接管",true,250) && notice.Error,"suppress same rapid retry only in chat");
        Check(notice.Set("没有套装",true,450),"different reason not suppressed");
        Check(notice.Set("没有套装",true,5450),"alert again later");
        Check(!notice.Set("已手动停止",false,5600) && !notice.Error,"normal cancel");
        var f=Start();
        var w=new World();
        Check(LimitedSession.StartIssue(f,All,w,w)==null && w.Actions.Count==0,"passive preflight");
        foreach(var blocked in new[]{f with {Busy=true},f with {Dead=true},f with {Combat=true},
            f with {WaitingDuty=true},f with {Bound=true},f with {Flying=true},f with {Casting=true}}) {
            string? issue=LimitedSession.StartIssue(blocked,All,w,w);
            var s=w.Begin(blocked,All);
            Check(issue!=null && !s.Running && !s.Completed && s.Status==issue,"same refusal in preflight and startup");
        }
        var finished=w.Begin(Start(49),All);
        finished.Tick(Start(50));
        Check(finished.Completed && finished.Capped,"cap completion isn't an error");
        var trial=w.Begin(f with {Targets=[Mob()]},SeaOptions with {Trial=true});
        trial.Tick(f with {Targets=[Mob()]});
        trial.Tick(f with {Now=f.Now+4000,Progress=new(1,88)});
        Check(trial.Completed && !trial.Capped && !trial.Running,"normal trial isn't an error");
        var failed=w.Begin(f,All);
        failed.Tick(f with {Dead=true});
        Check(!failed.Running && !failed.Completed,"unexpected stop is an error");
    }
}
