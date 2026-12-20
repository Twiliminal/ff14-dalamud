using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static void FieldThreatChecks() {
        // 使用自己的搭档实体和仇恨表有效区间，空指针、旁人、旧地图残留不得变成可拉目标。
        static FieldThreat Read(ulong target, uint claim = 0, uint buddy = 8, bool combat = true,
            bool fighting = false, bool listed = false) =>
            FieldThreat.Read(11,7,buddy,target,claim,listed ? [11u] : [],combat,fighting);
        Check(Read(7).Player && Read(8).Companion && Read(8,8).Mine,"player and own companion");
        Check(Read(8,combat:false,fighting:true).Companion,"companion attacked before player flag");
        Check(!Read(8,combat:false).Threat && !Read(7,combat:false,listed:true).Threat,"no stale contact");
        Check(!Read(9).Threat && !Read(9,listed:true).Threat && !Read(7,9,listed:true).Threat &&
            !Read(8,9,listed:true).Threat,"no foreign pet, target or claim");
        foreach (uint empty in new uint[]{0,0xE0000000})
            Check(!Read(empty,buddy:empty).Threat && !Read(empty,buddy:empty).Mine &&
                Read(empty,listed:true).Listed,"empty companion sentinel, real enmity entry");
        Check(FieldThreat.ValidCount(-1,32)==0 && FieldThreat.ValidCount(33,32)==0 &&
            FieldThreat.ValidCount(32,32)==32 && FieldThreat.ValidCount(0,32)==0,"bounded hate entries");
        var field=Start(55,36,400) with {CompanionSeconds=1500,BlueSlots=[11385,11406,11395,11394]};
        var fire=Mob(41,3622,55,0,6) with {Free=false,AttackingMe=true};
        var bird=fire with {AttackingMe=false,AttackingCompanion=true};
        var bystander=Mob(42,3622,55,0,3);
        var cloud=Mob(43,3613,54,0,6) with {Free=false,Listed=true};
        var now=field.Now;
        foreach (var id in new ushort[]{873,732}) {
            // 20:32:35 浓雾火蛟追人，20:32:47 幼龙倒地，20:32:48 改打鸟。
            // 20:41:10 山克芹尼被选中，20:41:13 雷元精倒地，20:41:25 改打鸟。
            var first=Mob(20,id==873?3623u:117u,54,id,5) with {Mine=true,Free=false};
            var intruder=id==873?fire:cloud with {AttackingMe=true};
            var hero=field with {InsideFate=id, Events=[Site(54,59,id)], Selected=first.Id,Targets=[first]};
            var boss=new BossStub { RsrReady=id==732 };
            var w=new World {BlueControlled=true,Rotation=new(boss)};
            var s=w.Begin(hero,BlueField);
            s.Tick(hero);
            s.Tick(hero with {Now=now+1000,Combat=true});
            Check(w.Actions.Contains("11385@20") && w.ActiveMode==BattleMode.BlueFate,$"FATE {id} starts normally");
            var contact=hero with {Now=now+5000, Combat=true, Selected=id==873?first.Id:intruder.Id,
                Targets=[first,intruder,bystander]};
            s.Tick(contact);
            Check(s.Running && (contact.Selected==intruder.Id || w.Selected==intruder.Id) &&
                !boss.Modules().Contains(FieldRotation.Targeting) && boss.Modules().Contains(FieldRotation.Move),
                $"FATE {id} drop retarget, retain BossMod avoidance");
            var onBird=intruder with {AttackingMe=false,AttackingCompanion=true,Listed=false};
            var alone=contact with {Selected=intruder.Id, Targets=[onBird,bystander]};
            int shots=0;
            for (int k=0;k<12;k++) {
                long time=now+6000+k*3000;
                s.Tick(alone with {Now=time, Hp=k==3?.48f:1});
                if (w.Actions[^1]==$"11385@{intruder.Id}") shots++;
                s.Tick(alone with {Now=time+250,Casting=true,CastId=k==3?11406u:11385u, BlueGcd=true});
            }
            Check(shots>=9 && w.Actions.Count(a=>a==$"11385@{intruder.Id}")>=9 && w.Actions.Contains("11406@0") &&
                !w.Actions.Any(a=>a=="11394@0" || a.EndsWith("@42")),$"FATE {id} sustained water, heal and bystander safety");
            var next=hero with {Now=now+42250,Combat=true, Progress=new(55,710)};
            s.Tick(next);
            s.Tick(next with {Now=next.Now+1200});
            Check(s.Running && w.ActiveMode==BattleMode.BlueFate && w.Actions[^1]=="11385@20" &&
                s.TotalXp==700 && w.Notes.Count(n=>n.Contains("前往临危受命"))==1 &&
                w.Notes.Count(n=>n.StartsWith("野外自卫 ·"))==1,$"FATE {id} return without waiting for combat flag");
            s.Stop("manual");
            Check(!boss.RsrOn && boss.Active().Count==0 && !w.Walking,$"FATE {id} releases combat providers");
        }

        var danger=field with {Now=now+220,Combat=true,Targets=[bird,bystander],Selected=bird.Id};
        Check(FieldThreat.Choose(danger with {Combat=false},41)==null &&
            FieldThreat.Choose(danger with {Targets=[bystander,bird with {Hp=0},bird with {Sleeping=true},
                bird with {Fate=732},bird with {Position=new(90,0,0)}]},41)==null,
            "no pull while calm or on dead, sleeping, unrelated FATE, out of area or neutral targets");
        // 被远程怪盯上，先处理够得着的攻击者，再由 BossMod 靠近远处的怪。
        {
            var far=bird with {Position=new(32,0,0)};
            var boss=new BossStub {RsrReady=false};
            var w=new World {BlueControlled=true,Rotation=new(boss),Ready=false};
            var s=w.Begin(field,BlueField);
            var f=danger with {Targets=[far],Selected=41};
            s.Tick(f);
            Check(w.ActiveMode==BattleMode.BlueApproach && boss.Modules().Contains(FieldRotation.Close) &&
                !boss.Modules().Contains(FieldRotation.Targeting) && !w.Walking,"out-of-range defense even before navmesh ready");
            s.Tick(f with {Now=now+1200,Targets=[far,cloud]});
            Check(w.Selected==43 && !w.Actions.Contains("11385@41"),"prioritize nearby attackers");
            s.Tick(f with {Now=now+1800,Selected=43,Targets=[far,cloud]});
            s.Tick(f with {Now=now+3200,Selected=43,Targets=[far,cloud]});
            Check(w.Actions.Contains("11385@43"),"enemy from hate list between swings");
            s.Tick(danger with {Now=now+6000});
            s.Tick(danger with {Now=now+7200});
            Check(w.Actions.Contains("11385@41") && s.Running,"second attacker without a combat break");
            s.Stop("manual");
            int total=w.Actions.Count;
            s.Tick(danger with {Now=now+10000});
            Check(w.Actions.Count==total && w.ActiveMode==BattleMode.Idle,"manual stop during defense");
        }
        {
            var w=new World {BlueControlled=true};
            var s=w.Begin(field,BlueField);
            var f=danger with {Targets=[bird,cloud],Bystanders=[(new(4,0,0),.5f)]};
            s.Tick(f);
            s.Tick(f with {Now=now+1200});
            Check(w.Actions.Contains("11385@41") && !w.Actions.Contains("11394@0"),"protect bystander outside target list");
            w.Walking=true; w.End=new(70,0,12);
            s.Tick(f with {Now=now+2000});
            Check(w.Walking && !w.Actions.Contains("stop") && w.ActiveMode==BattleMode.Idle && s.Running,
                "yield foreign navigation without canceling it");
            w.Walking=false;
            s.Tick(f with {Now=now+3600});
            s.Loading(now+4000);
            Check(w.ActiveMode==BattleMode.Idle && s.Running,"release stale aggro while loading");
        }
        // 20:47:17 和 20:47:32，骨颌火兵距角色 15.2 米，搭档还在输出，角色未能施法。
        foreach (var blocked in new[]{"blocked","failed","fallback","cooldown","already casting","healthy"}) {
            var boss=new BossStub {RsrReady=false};
            var w=new World {BlueControlled=true,Rotation=new(boss)};
            var gun=Mob(21,3573,49,829,15.7f) with {Free=false,AttackingCompanion=true};
            var here=field with {Events=[Site(49,55,829)],InsideFate=829,Targets=[gun],Selected=21};
            var s=w.Begin(here,BlueField);
            s.Tick(here);
            w.InRange=blocked!="blocked";
            if (blocked is "failed" or "fallback") w.Unavailable.Add(11385);
            if (blocked=="failed") w.Unavailable.Add(11395);
            var aggro=here with {Combat=true,BlueGcd=blocked=="cooldown", Casting=blocked=="already casting"};
            for(int i=1;i<=24;i++) s.Tick(aggro with {Now=now+250*i});
            bool close=blocked is "blocked" or "failed";
            if (blocked=="fallback") Check(w.Actions.Contains("11395@21"),"cast equipped backup instead of moving");
            Check(w.ActiveMode==(close?BattleMode.BlueFateClose:BattleMode.BlueFate) &&
                boss.Modules().Contains(FieldRotation.Close)==close && boss.Modules().Contains(FieldRotation.Targeting)
                && !w.Walking && w.Notes.Count(n=>n.Contains("BossMod 靠近"))==(close?1:0),
                $"15.2m gunner with companion, {blocked}, {s.Status} [{string.Join(",",w.Actions)}]");
            w.InRange=true; w.Unavailable.Clear();
            var reachable=here with {Combat=true,Targets=[gun with {Position=new(10,0,0)}]};
            s.Tick(reachable with {Now=now+8500});
            s.Tick(reachable with {Now=now+9700});
            Check(w.Actions.Contains("11385@21"),$"resume spell once reachable, {blocked}");
            s.Tick(here with {Now=now+12600,Combat=true,Selected=22,Targets=[gun with {Id=22}]});
            Check(w.ActiveMode==BattleMode.BlueFate && !boss.Modules().Contains(FieldRotation.Close),
                $"no carry-over to next FATE mob, {blocked}");
        }
        ThreatTravel(field,danger);
    }

    private static void ThreatTravel(FieldState field, FieldState danger) {
        long now=field.Now;
        var at=field with {Events=[Site(54,59,873)],InsideFate=873};
        // 传送、等场、背包保护、步行追怪。战斗中不能再拉原本路过的中立怪。
        foreach (var route in new[]{"scout","bag","walk","rest"}) {
            var w=new World {BlueControlled=true,CanTravel=route=="scout"};
            var f=route switch {
                "walk"=>field with {Targets=[Mob(99,1,55,0,27)]},
                "bag"=>field with {FreeBagSlots=2},
                "rest"=>field with {Hp=.53f},
                _=>field
            };
            var s=w.Begin(f,BlueField);
            s.Tick(f);
            s.Tick(f with {Now=now+5100});
            if (route=="scout") Check(w.Actions.Single().StartsWith("tp"),"one paid scout");
            if (route=="walk") Check(w.Walking,$"pursuit before combat: {s.Status}, {string.Join(",",w.Actions)}");
            foreach (int ms in new[]{5500,5800,6800,8100})
                s.Tick(danger with {Now=now+ms,FreeBagSlots=f.FreeBagSlots,Targets=[..danger.Targets,..f.Targets]});
            Check(s.Running && !w.Walking && w.Actions.Contains("11385@41") && !w.Actions.Contains("11385@99"),
                $"defend companion while {route}");
            foreach (int ms in new[]{9000,11500,11900,12500})
                s.Tick(at with {Now=now+ms,Progress=new(55,510), FreeBagSlots=f.FreeBagSlots});
            Check(s.Running && w.ActiveMode==BattleMode.BlueFate && s.TotalXp==500 &&
                w.Actions.Count(a=>a.StartsWith("tp"))==(route=="scout"?1:0),$"resume {route} after aggro: {s.Status}, {w.ActiveMode}, {string.Join(",",w.Actions)}");
        }
        {
            var trip=new TestFlight();
            var w=new World {BlueControlled=true, Travel=_=>trip};
            var f=field with {Mounted=true,CanFly=true, Events=[Site(54,59,873,x:110)]};
            var s=w.Begin(f,BlueField);
            s.Tick(f);
            s.Tick(f with {Now=now+800,Flying=true,Combat=true});
            Check(!w.Actions.Any() && trip.Stops==0,"no competing inputs while CBT airborne");
            var landed=danger with {Mounted=true,Events=f.Events};
            s.Tick(landed with {Now=now+1200});
            trip.State=TripState.Finished;
            s.Tick(landed with {Now=now+1600});
            s.Tick(landed with {Now=now+2000});
            Check(trip.Stops==1 && w.Actions.SequenceEqual(["down"]),"release own flight, land and dismount once");
            s.Tick(danger with {Now=now+3400,Events=f.Events});
            s.Tick(danger with {Now=now+4500,Events=f.Events});
            s.Tick(at with {Now=now+7000});
            Check(s.Running && w.Actions.Contains("11385@41") && w.ActiveMode==BattleMode.BlueFate,
                "combat on landing, return to original FATE");
        }
        foreach (bool buying in new[]{false,true}) {
            var f=buying?field:field with {Wear=Low};
            var w=new World {BlueControlled=true,Bought=true,Plan=One,SuspendResult=ServicePause.Resume};
            var s=w.Begin(f,Care with {Gear=buying,Buy=buying,BlueFates=true,ReturnHome=true});
            if (buying) s.QueueDeathReview(f);
            s.Tick(f);
            Check(s.Servicing,$"service started, buying {buying}");
            foreach (int ms in new[]{220,500,1700,2300})
                s.Tick(danger with {Now=now+ms,Wear=f.Wear});
            Check(s.Running && !s.Servicing && w.Actions.Contains("11385@41") &&
                w.Actions.Count(a=>a=="suspendService")==1,$"service paused and defended, buying {buying}");
            foreach (int ms in new[]{3000,3900,5300,5800})
                s.Tick(f with {Now=now+ms});
            Check(buying ? w.Actions.Count(a=>a=="buy283")==1 && w.Actions.Contains("own2662") :
                s.Servicing && w.Actions.Count(a=>a=="repair")==1,$"no repeated payment, buying {buying}");
            w.Next=new(ServiceState.Finished,"done");
            foreach (int ms in new[]{6200,6900,9300,10200})
                s.Tick(at with {Now=now+ms,Wear=Full,Progress=new(55,110)});
            Check(s.Running && !s.Servicing && w.ActiveMode==BattleMode.BlueFate && s.TotalXp==100,
                $"resume after interrupted service, buying {buying}");
        }
        {
            var boss=new BossStub();
            var cbt=new ToolkitStub(boss);
            var w=new World {Rotation=new(boss,new CbtFate(boss,()=>cbt,()=>now,_=>{}))};
            var f=Start(16) with {InsideFate=55,Events=[Site(16,21)],Targets=[Mob(5,80,16,55)]};
            var s=w.Begin(f,All with {Gear=false,ReturnHome=true});
            s.Tick(f);
            s.Tick(f with {Now=now+900,Combat=true,Targets=[..f.Targets,danger.Targets[0]]});
            Check(!cbt.Running && w.Selected==41 && w.ActiveMode==BattleMode.Beast &&
                !w.Actions.Any(a=>a.StartsWith("44880")),"BST pauses CBT to defend, no capture");
            s.Tick(f with {Now=now+3000,Combat=true});
            Check(s.Running && w.ActiveMode==BattleMode.Fate && cbt.Running && cbt.Starts==2,
                "BST returns to the same event after defense");
        }
        {
            var w=new World {BlueControlled=true};
            var s=w.Begin(field,BlueField);
            s.Tick(danger);
            var dead=danger with {Now=now+800, Dead=true,Hp=0};
            s.Tick(dead); s.Tick(dead with {Now=now+2900});
            Check(w.ActiveMode==BattleMode.Idle && w.Actions.Count(a=>a=="return")==1,
                "death wins over self defense");
            s.Tick(field with {Now=now+6500});
            var other=LimitedPlan.BlueOtherCamp(field.Level);
            s.Tick(at with {Now=now+9000});
            s.Tick(at with {Now=now+16000,Zone=other.Territory,Progress=new(55,310)});
            Check(s.Running && w.ActiveMode==BattleMode.BlueFate && s.TotalXp==300 &&
                w.Actions.Contains($"tp{other.Aetheryte}"),"avoid death site and resume in alternate zone");
        }
    }
}
