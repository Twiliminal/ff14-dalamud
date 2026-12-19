using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static void BlueSafeguards() {
        var opt = SeaOptions with { ReturnHome=true, FateOnly=true };
        var field=Start(5,36,134) with { Targets=[Mob(8,37,5)] };
        foreach (int slots in new[]{0,1,5,6,40}) {
            var f=field with {FreeBagSlots=slots};
            var w=new World();
            var s=w.Begin(f,opt);
            s.Tick(f);
            Check(s.Running && (slots<=5 ? s.WaitingForBag && s.NeedsAttention && w.Actions.Count==0 :
                w.ActiveMode==BattleMode.Blue), $"BLU new pull at {slots} slots");
            if(slots<=5) {
                s.Tick(f with {Now=f.Now+870000});
                s.Tick(f with {Now=f.Now+912000,FreeBagSlots=6});
                Check(s.Running && !s.NeedsAttention && w.ActiveMode==BattleMode.Blue,"resume after freeing space");
            }
        }
        {
            var f=field with {FreeBagSlots=6};
            var w=new World();
            var s=w.Begin(f,opt);
            s.Tick(f);
            s.Tick(f with {Now=f.Now+1000,FreeBagSlots=5});
            Check(s.WaitingForBag && !w.Walking && w.ActiveMode==BattleMode.Idle,"cancel stale pull at reserve");
            s.Tick(f with {Now=f.Now+2000,FreeBagSlots=5,Combat=true,Targets=[Mob(9,37,5) with {AttackingMe=true,Free=false}]});
            Check(w.ActiveMode!=BattleMode.Idle && !s.WaitingForBag,"defend at reserve");
            s.Tick(f with {Now=f.Now+6800,FreeBagSlots=5,Progress=new(5,45),Targets=[]});
            s.Tick(f with {Now=f.Now+7600,FreeBagSlots=5});
            Check(s.WaitingForBag && w.ActiveMode==BattleMode.Idle,"reserve after defending");
        }
        {
            var f=Sea() with {FreeBagSlots=6};
            var w=new World();
            var s=w.Begin(f,opt);
            s.Tick(f);
            s.Tick(f with {Now=f.Now+300,FreeBagSlots=5});
            Check(s.WaitingForBag && w.Actions.Count==0,"stop before sleep");
            s.Tick(f with {Now=f.Now+2000});
            s.Tick(f with {Now=f.Now+2400});
            var low=f with {FreeBagSlots=4};
            s.Tick(low with {Now=f.Now+5700,Combat=true,Targets=[Leech with {Sleeping=true,Mine=true,Free=false},Angel]});
            s.Tick(low with {Now=f.Now+8200,Targets=[Angel]});
            s.Tick(low with {Now=f.Now+11000,Targets=[Angel],Progress=new(12,80)});
            s.Tick(low with {Now=f.Now+11700,Progress=new(12,80)});
            Check(s.Rounds==1 && s.WaitingForBag,"finish a committed pair and wait before the next pull");
            Sequence(w,"never leave from a live lure to make bag space","25880@10","11385@20");
        }
        {
            var f=Sea();
            var w=new World();
            var s=w.Begin(f,opt);
            s.Tick(f with {Now=f.Now+300,Combat=true});
            s.Tick(f with {Now=f.Now+5000,Combat=true});
            Check(s.Running && !w.Walking && w.ActiveMode==BattleMode.Idle,"no ordinary aggro on the way to leeches");
            s.Tick(f with {Now=f.Now+6000});
            s.Tick(f with {Now=f.Now+9000});
            s.Tick(f with {Now=f.Now+9300});
            Sequence(w,"resume route on disengage","25880@10");
            s.Tick(f with {Now=f.Now+18000,Combat=true,Targets=[Leech with {Sleeping=true,Mine=false,Free=false},Angel]});
            Check(s.Running && w.Actions.Count==1,"lost claim stops actions but keeps return");
            var down=f with {Dead=true,Hp=0};
            s.Tick(down with {Now=f.Now+19000});
            s.Tick(down with {Now=f.Now+21000});
            var back=f with {Zone=129,Targets=[]};
            s.Tick(back with {Now=f.Now+28000});
            s.Tick(back with {Now=f.Now+29000});
            Sequence(w,"return, then resume Tempest instead of open-world farming","25880@10","return","tp147");
            s.Tick(f with {Now=f.Now+37000,Combat=true});
            s.Tick(down with {Now=f.Now+38000});
            s.Tick(down with {Now=f.Now+40000});
            s.Tick(back with {Now=f.Now+49000});
            Check(s.Running && w.Actions.Last()=="return","recover after the second Tempest death");
            s.Tick(back with {Now=f.Now+60000});
            Check(s.Running && w.Actions.Count(a=>a=="tp147")==2,"return safely to the Tempest after backoff");
        }
        foreach(var lv in new[]{5,8,16,18,22,30,40,49}) {
            var f=Start(lv,43,LimitedPlan.BeastCamp(lv).Territory) with {Pets=20,Events=[Site(lv,lv+5)], InsideFate=55};
            var w=new World();
            var s=w.Begin(f,opt);
            s.Tick(f);
            Sequence(w,$"FATE at level {lv} without job quest travel","Fate");
        }
    }
}
