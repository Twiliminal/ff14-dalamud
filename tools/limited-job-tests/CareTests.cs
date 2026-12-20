using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static readonly Armor Hat = new(2,2662,10,10,1,1,24,283,"青铜角盔");
    private static readonly Basket One = new([new(Hat,1)],3);
    private static readonly Wear Low = new(12000,864,25000,"主手",5);
    private static readonly Options Care = new(true,true,false,false,false,Repair:true,Buy:true,Budget:500);
    private static void GearRules() {
        Check(Wear.Estimate(0,120)==120 && Wear.Estimate(30000,120)==0 && Wear.Estimate(58000,120)==0,"repair caps");
        Check(Wear.Estimate(29999,120)==1 && Wear.Estimate(12000,120)==72,"repair rounding");
        Check(Low.Low(40) && !(Low with {Raw=12001}).Low(40) && !(Low with {Raw=12001}).Low(39),"exact threshold");
        Check(GearPolicy.RepairBlock(Low,false,true)==null && GearPolicy.RepairBlock(Low with {Gil=3863},false,true)!=null,
            "reserve funds for repair trip");
        Check(GearPolicy.RepairBlock(Low with {Gil=0},true,true)==null && GearPolicy.RepairBlock(Low with {Gil=863},false,false)!=null,"free self repair");
        Check(!GearPolicy.EnoughMatter([0,3],[0,1]), "one matter is not three");
        Check(GearPolicy.EnoughMatter([0,3,1],[0,1,3]),"higher matter substitutes");
        Check(!GearPolicy.EnoughMatter([0,1,4],[0,5,3]),"lower matter cannot substitute");
        Check(!GearPolicy.EnoughMatter([1,1],[0,9]) && !GearPolicy.EnoughMatter([0,1],[0]),"invalid grade");
        Check(GearPolicy.RepairPrompt("要修理当前所有装备吗？\n费用： 3,300",false,3300),"gil prompt");
        Check(GearPolicy.RepairPrompt("要修理下列装备吗？ 费用：864",false,864),"repair prompt");
        // 2026-12-19 国服实机截图：金币图标在数字之后。
        Check(GearPolicy.RepairPrompt("要修理当前所有装备吗？\n费用：42\uE049",false,GearPolicy.RepairAllowance(42,1600501)),"cn live prompt, icon after amount");
        Check(GearPolicy.RepairPrompt("要修理当前所有装备吗？\n费用：\uE04942",false,42) &&
            GearPolicy.RepairPrompt("要修理当前所有装备吗？费用：1,234\uE049",false,1234),"icon before / thousands");
        Check(GearPolicy.RepairAllowance(42,1600501)==92 && GearPolicy.RepairAllowance(864,1600501)==1296 &&
            GearPolicy.RepairAllowance(864,500)==500,"allowance capped by gil");
        Check(!GearPolicy.RepairPrompt("要修理当前所有装备吗？费用：93\uE049",false,GearPolicy.RepairAllowance(42,1600501)),"reject far above estimate");
        Check(GearPolicy.Visible("费用：42\uE049")=="费用：42\\uE049","log shows glyph code");
        Check(GearPolicy.RepairPrompt("要修理当前所有装备吗？",true,0) &&
            GearPolicy.RepairPrompt("要修理下列装备吗？ 消耗：1级暗物质",true,0),"self prompts");
        foreach(var text in new[]{"确定要接连将装备中、兵装库、物品分页内所有可以修理的装备都修好吗？费用：32",
            "要出售当前所有装备吗？费用：1","要修理当前所有装备吗？费用：865","要修理当前所有装备吗？费用：",
            "确定要接受修理请求吗？","要修理当前所有装备吗？费用：-1","要修理当前所有装备吗？费用：0",""})
            Check(!GearPolicy.RepairPrompt(text,false,864) && !GearPolicy.RepairPrompt(text,true,864),"reject "+text);
        Check(!GearPolicy.RepairPrompt("要修理下列装备吗？费用：100",true,0),"no gil when self-repairing");
        Check(new PurchaseBudget(50000).Left==50000 && new PurchaseBudget(-1).Left==int.MaxValue &&
            new PurchaseBudget(-2).Left==0 && new PurchaseBudget(0).Left==0,"explicit, unlimited and disabled budgets");
        Check(GearPolicy.EmergencyIds(27).Length==0, "unsupported job has no shop");
        Check(GearPolicy.WeaponHint(5,1)!.Contains("最初") && GearPolicy.WeaponHint(16,16)==null &&
            GearPolicy.WeaponHint(48,30)!.Contains("同门"),"job quest hint");
        Check(GearPolicy.Coffer(43,1,x=>x==52649)=="兽牧装备箱" && GearPolicy.Coffer(43,30,_=>true)=="兽驯装备箱" &&
            GearPolicy.Coffer(43,40,_=>true)=="兽卫装备箱" && GearPolicy.Coffer(36,40,_=>true)==null, "coffer preference");
        Check(GearPolicy.Need(Hat, false, false),"truly empty");
        Check(!GearPolicy.Need(Hat,true,false) && !GearPolicy.Need(Hat,false,true), "owned or equipped blocks spending");
        Check(GearPolicy.Need(Hat with {Cost=501},false,false) && !GearPolicy.Need(Hat with {Vitality=0},false,false),
            "regular offers can exceed 500 but must be defensive");
        Check(GearPolicy.Cheapest([new(Hat,1),new(Hat with {Cost=270,Slot=6},1)],6).Price==270,"only cheapest missing");
        Check(One.Check(3283,283)==null && One.Check(3282,283)!=null && One.Check(100000,282)!=null,"boundary buy");
        Check((One with {Bags=2}).Check(50000,500)!=null && new Basket([new(Hat,0)],12).Check(50000,500)!=null,"bag and box");
        Check(new Basket([new(Hat,2),new(Hat,2)],12).Check(50000,10000)!=null,"duplicate entry");
        Check(new Basket([new(Hat with {Slot=0},3)],12).Check(50000,500)!=null,"no weapons");
        AutoLevel.GearShop.Opt[] options=[new(1,1,235,0,39744),new(2,1,155,0,28512),
            new(3,3,80,0,15000),new(4,2,50,0,14000),new(5,4,10,0,1000)];
        foreach (int amount in new[]{1000,28512,30000,40000,50000,70000}) {
            var cart=AutoLevel.GearShop.PickCraft(options,1296,1899,amount,3);
            Check(cart.Items.Count<=3 && cart.Items.Select(x=>x.Slot).Distinct().Count()==cart.Items.Count,
                "craft unique slot "+amount);
            Check(cart.Total<=amount && cart.Projected==1296+cart.Items.Sum(x=>x.GainG),
                "craft actual cost "+amount);
        }
        Check(AutoLevel.GearShop.PickCraft(options,1296,1296,70000,3).Items.Count==0,"craft already adequate");
        var trend = new WearTrend();
        foreach (var (round,raw) in new[]{(0,30000),(1,29850),(2,29700)}) {
            trend.Observe(Low with {Raw=raw},round,40);
            Check(trend.Left==null,"don't forecast from two rounds");
        }
        trend.Observe(Low with {Raw=29100},3,40);
        Check(trend.Left==57,"observed three rounds, one percent each");
        trend.Observe(Low with {Raw=29000,Item=47470},4,40);
        Check(trend.Left==null,"replace weapon");
        trend.Observe(Low with {Raw=29000,Item=47470},200,40);
        Check(trend.Left==null,"no loss");
        trend.Observe(Low with {Raw=50000,Item=47470},201,40);
        Check(trend.Left==null,"repair resets samples");
        var budget = new PurchaseBudget(500);
        budget.Reserve(One);
        Check(budget.Left==217,"subtract once");
        try { budget.Reserve(One); Check(false,"reserve twice"); }
        catch (InvalidOperationException) { Check(budget.Left==217,"reject overdraft"); }
    }

    private static FieldState Danger(LimitedSession session, FieldState f) {
        session.Tick(f);
        for(int n=1;n<=2;n++) {
            var mob = Mob((ulong)n,37,f.Level);
            session.Tick(f with {Targets=[mob],Now=f.Now+2100});
            var fight = f with {Targets=[mob with {AttackingMe=true}],Now=f.Now+2250,Combat=true,Hp=0.25f};
            session.Tick(fight);
            session.Tick(fight with {Now=f.Now+2350});
            f=f with {Now=f.Now+6400,Progress=new(f.Level, f.Progress.Xp+10)};
            session.Tick(f);
            Check(!session.Servicing,"no spending during combat or before settling");
        }
        return f with {Now=f.Now+1000};
    }

    private static void GearSessions() {
        MinimalGearTests();
        var f=Start(10);
        var low=f with {Wear=Low};
        var done=new ServiceResult(ServiceState.Finished,"done");
        foreach (var options in new[]{default(Options),Care with {Trial=true}}) {
            var w=new World(); var s=w.Begin(low,options); s.Tick(low);
            Check(!s.Running && s.Status.Contains("耐久") && w.Actions.Count==0,"no spending when disabled or trial");
        }
        {
            var w=new World(); var s=w.Begin(f,Care);
            s.Tick(f with {Wear=Wear.Unknown});
            Check(s.Running && w.Actions.Count==0,"wait for equipment after zoning");
            s.Tick(f with {Wear=Wear.Unknown,Now=f.Now+6000});
            Check(s.Running && w.Actions.Count==0 && w.Notes.Any(n=>n.Contains("装备耐久")),"warn instead of stopping on unloaded equipment");
        }
        {
            var f2=Start(65,36) with {BlueSlots=[]};
            var w=new World{Plan=One}; var s=w.Begin(f2,Care); s.Tick(f2);
            Check(!s.Running && w.Actions.Count==0,"no spending without blue spells");
        }
        {
            var w=new World {CanTravel=false}; var s=w.Begin(f,Care);
            s.Tick(low with {Mounted=true}); s.Tick(low with {Now=f.Now+1100}); s.Tick(low with {Now=f.Now+1200});
            s.Stop("stop");
            Sequence(w,"return point locked, own cleanup","down","gear43","local","cancelService");
        }
        {
            var w = new World(); var s=w.Begin(f,Care);
            s.Tick(low with {Casting=true}); s.Tick(low with {Busy=true}); s.Tick(low);
            s.Tick(low with {Now=f.Now+100});
            Check(s.Servicing,"starts repair");
            s.Tick(low with {Zone=129, Busy=true});
            w.Next=done;
            s.Tick(f with {Zone=129,Now=f.Now+10000});
            s.Tick(f with {Zone=129,Now=f.Now+11000});
            s.Tick(f with {Zone=129,Now=f.Now+12000});
            Check(s.Running && !s.Servicing,"repair finished");
            Sequence(w,"repair and return","gear43","repair","check","check","tp3");
        }
        {
            var w=new World(); var s=w.Begin(f,Care);
            s.Tick(low with {Combat=true,Targets=[Mob(1,37,10) with {AttackingMe=true}]});
            Check(!s.Servicing && !w.Actions.Contains("repair"),"never repair in battle");
            s.Tick(low with {Now=f.Now+6000});
            Check(s.Servicing,"repair when threat clears");
        }
        {
            var w=new World(); var s=w.Begin(f,Care with {Gear=false,Buy=false});
            s.Tick(f with {Events=[Site(10,12)],InsideFate=55,Targets=[Mob(1,37,10,55)]});
            s.Tick(low with {Now=f.Now+5000,Events=[Site(10,12)],InsideFate=55});
            Check(s.Servicing && w.Actions.Last()=="repair","stop chasing a FATE between pulls");
        }
        {
            var w=new World{GearResult=EquipResult.Changed};
            var s=w.Begin(low,Care);
            s.Tick(low); s.Tick(f with {Now=f.Now+250});
            Check(s.Running && w.Actions.First()=="gear43" && !w.Actions.Contains("repair"),
                "do not repair replaced weapon");
        }
        // 遇敌不再终止会话（见 SupplyResume）；其余中断条件仍必须停止并取消补给。
        foreach(var scenario in new[]{"foreign","changed","dead","duty","error"}) {
            var w=new World{Next=done}; var s=w.Begin(low,Care);
            s.Tick(low); s.Tick(low);
            s.Tick(scenario switch {
                "foreign"=>f with {Character=8}, "changed"=>f with {Job=36},
                "dead"=>f with {Dead=true}, "duty"=>f with {WaitingDuty=true},
                _=>f with {Bound=true}
            });
            Check(!s.Running && w.Actions.Last()=="cancelService","repair stop "+scenario);
        }
        {
            var w=new World{Next=done}; var s=w.Begin(low,Care);
            s.Tick(low); s.Tick(low);
            s.Tick(f with {Now=f.Now+360001});
            Check(s.Running && w.Actions.Last()=="cancelService","repair timeout retries");
            s.Tick(f with {Now=f.Now+362000});
            Check(s.Running,"repair retry keeps running");
        }
        {
            var w=new World{Plan=One,Next=done}; var ledger=new PurchaseBudget(500);
            var s=new LimitedSession(w,w,w,f,Care,ledger);
            var last = Danger(s, f);
            w.Actions.Clear();
            s.Tick(last);
            Check(s.Servicing && s.Remaining==217,"reserve once");
            s.Tick(last with {Zone=129,Now=last.Now+100});
            s.Tick(last with {Zone=129,Now=last.Now+1100});
            s.Tick(last with {Zone=129,Now=last.Now+1400});
            Sequence(w,"purchase then verify, return","gear43","quote43-10","buy283","check","gear43","wear2662","tp3");
            s.Stop("end");
            var b=Start(10,36,LimitedPlan.BlueCamp(10).Territory);
            var blue=new LimitedSession(w,w,w,b,Care,ledger);
            blue.Tick(Danger(blue,b));
            Check(blue.Running && blue.Detail.Contains("217") && w.Actions.Count(x=>x=="buy283")==1,"no second budget on job change");
        }
        foreach(var scenario in new[]{"missing","blocked","unaffordable","inventory","travel","service"}) {
            var w = new World{Plan=One,Next=done};
            var s = w.Begin(f,Care);
            if(scenario=="inventory") w.Plan=One with {Bags=1};
            if(scenario=="travel") w.CanTravel=false;
            if(scenario=="service") w.Issue="unavailable";
            var last=Danger(s,f);
            s.Tick(scenario=="unaffordable" ? last with {Wear=f.Wear with {Gil=100}} : last);
            if(scenario=="missing") w.Worn=false;
            if(scenario=="blocked") w.GearResult=EquipResult.Blocked;
            for(int i=1;i<=6;i++) s.Tick(last with {Now=last.Now+i*1000});
            Check(s.Running && w.Actions.Count(x=>x=="buy283")== (scenario is "missing" or "blocked" or "service"?1:0),
                "no second order after "+scenario);
        }
        foreach (var scenario in new[]{"trial","sea","early","disabled"}) {
            var w=new World{Plan=One}; var start=scenario switch {"sea"=>Start(15,36,818),"early"=>Start(9),_=>f};
            var s=w.Begin(start,Care with {Trial=scenario=="trial",DeepSea=scenario=="sea",Buy=scenario!="disabled"});
            s.Tick(start); s.Tick(start);
            Check(!w.Actions.Any(x=>x.StartsWith("quote")||x.StartsWith("buy")),"no shop "+scenario);
        }
    }
}
