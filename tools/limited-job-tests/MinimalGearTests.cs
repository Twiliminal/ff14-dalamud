using AutoCollect.LimitedJobs;

internal static partial class Tests {
    private static void MinimalGearTests() {
        foreach (uint job in new uint[]{43,36}) {
            var f = Start(1,job);
            var w = new World{Plan=One};
            var s = w.Begin(f,Care);
            s.Tick(f);
            // 模拟每级升级时的独立观测，排除寻路因素。
            for(int level=2;level<LimitedPlan.Cap(job);level++) {
                var step = f with {Now=f.Now+level*3000,Progress=new(level,1),Effective=level};
                var sample = new World{Plan=One};
                var run = sample.Begin(step,Care);
                run.Tick(step);
                run.Tick(step);
                Check(!sample.Actions.Any(x=>x.StartsWith("quote")||x.StartsWith("buy")),$"no level spend {job}/{level}");
            }
            Check(w.Actions.SequenceEqual(["gear"+job]),"only owned on entry");
            var item = new World{Plan=One, NextOwnedLevel=7};
            var baseline = Start(1,job,job==43 ? LimitedPlan.BeastCamp(1).Territory : LimitedPlan.BlueCamp(1).Territory);
            var live=item.Begin(baseline,Care);
            live.Tick(baseline);
            live.Tick(baseline with {Progress=new(7,2),Effective=7,Now=baseline.Now+1000});
            live.Tick(baseline with {Progress=new(10,1),Effective=10,Now=baseline.Now+2000});
            Check(item.Actions.Count(a=>a.StartsWith("gear"))==2 && !item.Actions.Any(a=>a.StartsWith("quote")),
                "owned at 7, no scheduled shopping at 10");
        }
        foreach (var scenario in new[]{"coffer","owned","disabled","no-gap","rejected","zero"}) {
            var f=Start(10);
            var w=new World{Plan=One};
            var s=w.Begin(f,Care with {Buy=scenario!="disabled",Budget=scenario=="zero"?0:500});
            var next=Danger(s,f);
            if(scenario=="coffer") w.GearNote="已有装备箱";
            if(scenario=="owned") w.GearResult=EquipResult.Changed;
            if(scenario=="no-gap") w.Plan=new([],8);
            if(scenario=="rejected") w.GearResult=EquipResult.Blocked;
            s.Tick(next);
            Check(!w.Actions.Any(a=>a.StartsWith("buy")) && w.Actions.Count(a=>a.StartsWith("quote"))==(scenario=="no-gap"?1:0),
                $"suppress emergency {scenario} [{string.Join(",",w.Actions)}]");
        }
        foreach (var scenario in new[]{"normal","overlevel","multi","capture","recovery","healthy","single","nohit"}) {
            var f=Start(10);
            var pressure=new FieldStrain();
            for(int i=0;i<2;i++) {
                pressure.Observe(f with {Hp=scenario=="recovery"?0.4f:1},false,null);
                var target=Mob(2,37,scenario=="overlevel"?11:10) with {AttackingMe=true};
                var fight=f with {Combat=true,Hp=scenario=="healthy"&&i==1?0.60f:0.29f,
                    Targets=scenario=="multi"?[target, target with {Id=3}]:[target]};
                for(int n=0;n<16;n++) pressure.Observe(fight,scenario=="capture",scenario=="nohit"?null:target);
                pressure.Observe(f,false,null);
                if(i==0) Check(!pressure.Recheck,"one battle cannot cause spend");
                if(scenario=="single") break;
            }
            Check(pressure.Recheck==(scenario=="normal"),"two separate close fights "+scenario);
        }
        var crowded=new WeaponPlaces(1,[2,4],2);
        Check(crowded.Locate(new(2,[2,4],1))==WeaponPlaces.InBags,"direct weapon swap");
        Check(crowded.Locate(new(1,[2,4,7],2))==7,"only the added armory slot");
        Check(crowded.Locate(new(1,[2,6,7],2))==WeaponPlaces.Wait,"resort ambiguous");
        Check(crowded.Locate(new(1,[2,4],2))==WeaponPlaces.Wait,"never move existing copy");
        Check(crowded.Locate(new(2,[2,4,5],2))==WeaponPlaces.Wait,"two incoming copies");
        Check(WeaponPlaces.Room(1,1) && WeaponPlaces.Room(2,2) && !WeaponPlaces.Room(0,1) &&
            !WeaponPlaces.Room(1,2),"1-2 normal slots, no gathering reserve for weapons");
        var key=new WeaponKey(50732,false,23000,13,64,12,"1","2","3");
        Check(key!=(key with {Hq=true}) && key!=(key with {Condition=100}) && key!=(key with {Bond=0}) &&
            key!=(key with {Creator=2}) && key!=(key with {Glamour=1}) && key!=(key with {Materia="4"}) &&
            key!=(key with {Grades="4"}) && key!=(key with {Stains="4"}),"distinct weapon copies");
    }
}
