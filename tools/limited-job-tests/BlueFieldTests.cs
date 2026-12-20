using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static readonly Options BlueField = new(true,false,false,false,false,ReturnHome:true,BlueFates:true);

    private static void BlueFieldRoutes() {
        // 每级从两个方向进图，第二张图没有场次时确认实际打怪、经验增长和后续场次接管。
        for (int level=1;level<80;level++) {
            var main=LimitedPlan.BlueFateCamp(level);
            var other=LimitedPlan.BlueOtherCamp(level);
            Check(main.Territory!=other.Territory && main.Territory!=818 && other.Territory!=818 &&
                main.Aetheryte!=other.Aetheryte,$"BLU distinct safe maps {level}");
            foreach (var (first,second) in new[]{(main,other),(other,main)}) {
                var w=new World();
                var f=Start(level,36,first.Territory) with {FreeBagSlots=16};
                var s=w.Begin(f,BlueField);
                s.Tick(f);
                s.Tick(f with {Now=f.Now+5100});
                Sequence(w,$"BLU {level} scout once from {first.Name}",$"tp{second.Aetheryte}");
                var here=f with {Zone=second.Territory,Now=f.Now+13000,Targets=[Mob(10,1,level)]};
                s.Tick(here);
                Check(s.Running && w.ActiveMode==BattleMode.Blue && w.Selected==10,$"BLU {level} fallback on {second.Name}");
                var more=here with {Now=here.Now+5000,Progress=new(level,70),Targets=[]};
                s.Tick(more);
                var active=more with {Now=more.Now+900,Events=[Site(level,level+4)],InsideFate=55};
                s.Tick(active);
                Check(s.Running && w.ActiveMode==BattleMode.BlueFate && !w.CbtActive && s.TotalXp==60 &&
                    w.Actions.Count(a=>a.StartsWith("tp"))==1,$"BLU {level} XP and new event on {second.Name}");
                s.Stop("manual");
                Check(!s.Running && w.ActiveMode==BattleMode.Idle && !w.Walking,$"BLU manual release {level}");
            }
        }

        var blue=Start(55,36,400) with {FreeBagSlots=20,Water=false,SonicBoom=true};
        var inside=blue with {Events=[Site(49,54)], InsideFate=55};
        var game=new World();
        var session=game.Begin(inside,BlueField);
        session.Tick(inside);
        session.Tick(inside with {Now=inside.Now+500});
        Sequence(game,"BLU level sync once","sync55");
        session.Tick(inside with {Now=inside.Now+2000,Effective=54,Combat=true});
        Check(session.Running && game.ActiveMode==BattleMode.BlueFate,"Sonic Boom can use BLU without Water Cannon");
        var after=blue with {Now=blue.Now+9000,Progress=new(55,941)};
        session.Tick(after);
        session.Tick(after with {Now=after.Now+6000});
        Check(session.Running && session.TotalXp==931 && session.Rounds==1 && game.ActiveMode==BattleMode.Idle,
            "settled FATE releases the BLU preset with observed XP");
        var low=blue with {FreeBagSlots=5,Targets=[Mob(20,1,53)],Events=[Site(55,60,65,FieldEvent.Boss),Site(56,61,66)]};
        game=new(){CanTravel=false};
        session=game.Begin(low,BlueField);
        session.Tick(low);
        Check(session.Running && game.ActiveMode==BattleMode.Idle && !game.Walking &&
            session.Status.Contains("背包"),"BLU avoids wild loot, solo bosses and higher FATE");
        session.Tick(low with {Now=low.Now+2000,Events=[Site(54,59)],InsideFate=55});
        Check(session.Running && game.ActiveMode==BattleMode.BlueFate,"BLU low bag allows a suitable event");
        var clock=blue.Now;
        var trip=new TestFlight();
        game=new(){Travel=_=>trip};
        session=game.Begin(blue,BlueField);
        session.Tick(blue with {Mounted=true,CanFly=true,Events=[Site(53,58,x:110)]});
        trip.State=TripState.Finished;
        var circle=blue with {Now=clock+12000,InsideFate=55,Events=[Site(53,58)],Position=new(110,0,0)};
        session.Tick(circle); session.Tick(circle with {Now=clock+12400,Combat=true});
        Check(session.Running && game.ActiveMode==BattleMode.BlueFate && !game.CbtActive && !game.Walking,
            "CBT delivers BLU to event, no BST preset");
        game=new();
        trip=new TestFlight();
        game.Travel=_=>trip;
        session=game.Begin(blue,BlueField);
        session.Tick(blue with {Mounted=true,CanFly=true,Events=[Site(53,58,x:110)]});
        session.Tick(blue with {Now=clock+1500,Dead=true,Hp=0});
        session.Tick(blue with {Now=clock+3500,Dead=true,Hp=0});
        Check(session.Running && trip.Stops==1 && game.Actions.Count(x=>x=="return")==1,
            "death drops only the owned trip before returning");
        var boss=new BossStub {RsrReady=false};
        var rotation=new FieldRotation(boss);
        Check(rotation.Set(BattleMode.BlueFate)==null && boss.Modules().Contains(FieldRotation.Blue) &&
            !boss.Modules().Contains(FieldRotation.Beast) && boss.Modules().Contains(FieldRotation.Targeting) &&
            boss.Modules().Contains(FieldRotation.Move) && !boss.RsrOn, "BossMod-only blue event has no BST module");
        rotation.Release();

        // 只有战斗插件已选中本场目标、队列空闲且没有可用的常规远程技能时才能补水炮。
        var cast=Start(55,36,400) with {InsideFate=55,Events=[Site(54,59)],Selected=20,Targets=[Mob(20,77,54,55)]};
        foreach (var f in new[]{cast,cast with {SonicBoom=true},cast with {ChocoMeteor=true,CompanionSeconds=1200},
            cast with {Selected=0},cast with {Targets=[Mob(20,77,54,102)]},cast with {Targets=[Mob(20,77,54,55,x:29)]}}) {
            game=new(){BlueQueueIdle=true};
            session=game.Begin(f,BlueField);
            foreach (var dt in new[]{0,1500,1650,1900}) session.Tick(f with {Now=f.Now+dt});
            Check(game.Actions.Count(a=>a=="11385@20")==(f==cast?1:0),"only fill a verified idle BLU target once");
        }
        game=new();
        session=game.Begin(cast,BlueField);
        foreach(var dt in new[]{0,2500,5000}) session.Tick(cast with {Now=cast.Now+dt});
        Check(game.Actions.All(a=>!a.StartsWith("11385")),"no actions while another rotation owns output");
        BlueResupply();
    }

    private static void BlueResupply() {
        // Lv55 途中遇敌，在 10 分钟内倒地两次。第一次返回后就离开黑风海，第二次先补装。
        var f=Start(55,36,818) with {FreeBagSlots=12,ItemLevel=89};
        var options=Care with {Budget=-1,DeepSea=true,ReturnHome=true};
        var gear=new Armor(3,10929,50,115,31,35,67,14208,"虹布咏咒长袍",116);
        var w=new World {Plan=new([new(gear,1)],12),Next=new(ServiceState.Finished,"delivered")};
        var s=w.Begin(f,options);
        s.Tick(f with {Combat=true});
        var down=f with {Dead=true,Hp=0,Combat=true};
        s.Tick(down with {Now=f.Now+3000}); s.Tick(down with {Now=f.Now+5000});
        var back=Start(55,36,153) with {FreeBagSlots=12,Now=f.Now+11000};
        for(int i=0;i<=3;i++) s.Tick(back with {Now=back.Now+500*i});
        Check(s.Running && s.SeaDisabled && !w.Actions.Contains("tp147") && w.Actions.Contains("tp76") &&
            w.QuoteCauses.Count==0,"first death routes to Lv52 map, inventory only");
        var next=back with {Zone=398,Now=back.Now+10000};
        s.Tick(next);
        var again=down with {Zone=398,Now=next.Now+36000};
        s.Tick(again); s.Tick(again with {Now=again.Now+2000});
        Check(s.DeathGearPending && w.QuoteCauses.Count==0 && w.Actions.Count(x=>x=="return")==2,
            "review recorded when down, no commerce during death");
        var alive=back with {Now=again.Now+8500};
        s.Tick(alive);
        w.GearResult=EquipResult.Pending;
        s.Tick(alive with {Now=alive.Now+500});
        Check(s.DeathGearPending && !s.Servicing && w.QuoteCauses.Count==0,"inventory scan before purchase");
        w.GearResult=EquipResult.Ready;
        for(int i=1;i<=6;i++) s.Tick(alive with {Now=alive.Now+i*1000});
        Check(s.Running && !s.Servicing && w.Actions.Contains("wear10929") && w.Actions.Count(x=>x=="buy14208")==1 &&
            w.Actions.Last()=="tp78" && !w.Actions.Contains("tp147"),"buy once, verify and avoid second dangerous map");
        var arrived=alive with {Now=alive.Now+17000,Zone=400,InsideFate=55,Events=[Site(54,59)]};
        s.Tick(arrived);
        s.Tick(arrived with {Now=arrived.Now+4000,Combat=true,Progress=new(55,1205)});
        Check(s.Running && s.TotalXp==1195 && w.ActiveMode==BattleMode.BlueFate && !w.Actions.Contains("tp147"),
            "resume Blue XP after gear check, never return to Tempest");

        // 旧版五次倒地手动停止后补记一次检查，只试跑时不买，正式开始查库存再报价。
        foreach (bool trial in new[]{true,false}) {
            w=new World();
            s=w.Begin(back,BlueField with {Buy=true,Gear=true,Trial=trial});
            s.QueueDeathReview(back);
            for(int i=0;i<5;i++) s.Tick(back with {Now=back.Now+500*i});
            Check(s.Running && w.QuoteCauses.Count==(trial?0:1) && !w.Actions.Any(x=>x.StartsWith("buy")) &&
                !w.Actions.Contains("tp147"),"review on restart never forces buying or returns to Tempest");
        }
    }

    private static void BlueHandoff() {
        var f=Start(50,43,156);
        var previous=f with {Progress=new(49,100),Effective=49};
        var w=new World();
        var s=w.Begin(previous,BlueField);
        s.Tick(f with {Now=f.Now+500,Combat=true});
        Check(s.Running && !s.Capped && w.ActiveMode==BattleMode.BeastEngaged,"last FATE aggro before handoff");
        s.Tick(f with {Now=f.Now+1100,Dead=true,Hp=0});
        s.Tick(f with {Now=f.Now+3200,Dead=true,Hp=0});
        var home=f with {Now=f.Now+11000,Zone=153};
        s.Tick(home); s.Tick(home with {Now=home.Now+400});
        Check(w.Actions.Contains("return") && s.Capped && s.Completed,"revive before changing from capped BST");

        // 11:04:46 满级，49 秒已收鸟，57 秒旧武器确认超时。倒地可能在请求前或请求后发生。
        foreach (bool before in new[]{true,false}) {
            w=new World(); int requests=0;
            string? Equip(){++requests;return null;}
            var handoff=new JobContinuation(f.Character,f.Now,w,true);
            if (!before) handoff.Advance(f with {Now=f.Now+2600},Equip);
            var dead=f with {Now=f.Now+11300,Hp=0,Dead=true,Combat=true,Busy=true,Job=before?43u:36u};
            foreach(int offset in new[]{0,1800,2300,4900}) {
                var state=handoff.Advance(dead with {Now=dead.Now+offset},Equip);
                Check(state==NextJob.Wait,"handoff survives death");
            }
            Check(w.Actions.SequenceEqual(["return"]) && requests==(before?0:1),"return once and no equipment changes while dead");
            var up=home with {Now=home.Now+60000};
            if (before) handoff.Advance(up,Equip);
            var blue=Start(55,36,153) with {Now=up.Now+2500};
            Check(handoff.Advance(blue with {BlueEquipmentPending=true},Equip)==NextJob.Wait,"must confirm BLU gear");
            Check(handoff.Advance(blue with {Now=blue.Now+1000},Equip)==NextJob.StartBlue && requests==1,"late gear read resumes once");
        }
        var tries=0;
        string? Retry(){++tries;return null;}
        var transfer=new JobContinuation(f.Character,f.Now,w,true);
        foreach(int dt in new[]{0,8900,10600,11000}) transfer.Advance(f with {Now=f.Now+dt},Retry);
        Check(tries==2 && transfer.Advance(Start(55,36) with {Now=f.Now+13500},Retry)==NextJob.StartBlue,
            "retry only if still BST after timeout");
        transfer=new(f.Character,f.Now,w,true);
        transfer.Advance(f,Retry);
        transfer.Advance(f with {Now=f.Now+10100},Retry);
        Check(transfer.Advance(Start(55,36) with {Now=f.Now+10400},Retry)==NextJob.StartBlue && tries==3,
            "late BLU acknowledgement between timeout and retry must not equip twice");
        transfer=new(f.Character,f.Now,w,true);
        Check(transfer.Advance(f with {Dead=true,Hp=0,Character=1},Retry)==NextJob.End && tries==3,
            "no returns for another character");
    }
}
