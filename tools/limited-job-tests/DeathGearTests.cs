using AutoLevel.LimitedJobs;

internal static partial class Tests {
    private static void DeathGearTests() {
        var pants = new Armor(6,3345,23,23,4,4,57,844,"棉布腿套",57);
        var kit = pants with { Id=3367, Level=30, ItemLevel=30, Main=5, Vitality=6, Defense=74, MagicDefense=74, Cost=2403 };
        var starter = pants with { Id=50730, Level=1, ItemLevel=1, Main=0, Vitality=0, Defense=26, MagicDefense=26, Cost=0 };
        var cheap = pants with { Id=3337, Defense=49, MagicDefense=49, Cost=675 };
        Armor[] stock = [kit,cheap,pants];
        Check(GearPolicy.SurvivalUpgrade(stock,starter,[]) == pants, "replace weak starter with cheapest adequate upgrade");
        Check(GearPolicy.SurvivalUpgrade(stock,null,[]) == pants, "empty slot bypasses marginal upgrade");
        Check(GearPolicy.SurvivalUpgrade(stock,pants,[]) == null, "no churn on adequate armor");
        Check(GearPolicy.SurvivalUpgrade(stock,starter,[kit]) == null, "better gear in bag/armory prevents a purchase");
        Check(GearPolicy.SurvivalUpgrade(stock,starter,[starter]) == pants, "spare starter gear is not an upgrade");
        Check(GearPolicy.SurvivalUpgrade(stock,starter with { Vitality=7 },[]) == null &&
              GearPolicy.SurvivalUpgrade(stock,starter with { Main=9 },[]) == null &&
              GearPolicy.SurvivalUpgrade(stock,starter with { MagicDefense=80 },[]) == null &&
              GearPolicy.SurvivalUpgrade(stock,starter with { ItemLevel=70 },[]) == null, "no attribute downgrade");
        Check(GearPolicy.SurvivalUpgrade([],starter,[]) == null, "no listed shop item for a low level job");
        var order = new Basket([new(pants,1)],3);
        var open = new PurchaseBudget(GearPolicy.Unlimited);
        open.Reserve(order); open.Release(order);
        Check(open.Left == int.MaxValue && order.Check(3844,open.Left) == null && order.Check(3843,open.Left) != null,
            "remove 500 limit but keep 3000 travel reserve");
        var small = new PurchaseBudget(400);
        small.Release(844);
        Check(small.Left == 400 && order.Check(4000,small.Left) != null, "cannot inflate explicit budget on refund");

        var care = Care with { Budget=GearPolicy.Unlimited, ReturnHome=true };
        var first = Start(32,43,137) with { FreeBagSlots=3 };
        var done = new ServiceResult(ServiceState.Finished,"已到货");
        // 1.9.8 实机 20:46:13 / 20:46:25 / 20:48:13 / 20:48:21，保持多帧倒地只记一次。
        FieldState Pair(World w, LimitedSession s, FieldState f, long gap=120862) {
            s.Tick(f);
            var dead=f with {Now=f.Now+3000,Dead=true,Hp=0};
            s.Tick(dead);
            s.Tick(dead with {Now=dead.Now+2000});
            s.Tick(dead with {Now=dead.Now+6000});
            var up=f with {Now=dead.Now+12151};
            s.Tick(up);
            s.Tick(up with {Now=up.Now+500});
            Check(!s.Servicing && w.QuoteCauses.Count==0 && !s.DeathGearPending, "first death checks owned only");
            var second=dead with {Now=dead.Now+gap};
            s.Tick(second);
            s.Tick(second with {Now=second.Now+2100});
            s.Tick(up with {Now=second.Now+5600,Hp=.3f});
            Check(w.QuoteCauses.Count==0, "no buying while down or recovering");
            var ready=up with {Now=second.Now+8083};
            s.Tick(ready);
            return ready with {Now=ready.Now+500};
        }

        {
            var w=new World { Plan=order, Next=done };
            var s=w.Begin(first,care);
            var up=Pair(w,s,first);
            Check(w.GearResets==2 && s.DeathGearPending, "second revival schedules a fresh scan");
            w.GearResult=EquipResult.Pending;
            s.Tick(up);
            Check(w.QuoteCauses.Count==0 && s.DeathGearPending, "do not quote while changing inventory gear");
            w.GearResult=EquipResult.Ready;
            s.Tick(up with {Now=up.Now+250});
            Check(s.Servicing && !s.DeathGearPending && w.QuoteCauses.SequenceEqual([true]) &&
                w.Actions.TakeLast(3).SequenceEqual(["gear43","quote43-32","buy844"]), "inventory before post-death order");
            s.Tick(up with {Now=up.Now+450});
            s.Tick(up with {Now=up.Now+1100});
            s.Tick(up with {Now=up.Now+1700,Progress=new(32,410)});
            Check(s.Running && !s.Servicing && w.Actions.Contains("wear3345") && s.TotalXp==400 &&
                w.Actions.Count(a=>a=="buy844")==1, "confirm armor, resume gaining experience without double spend");
            var third = up with {Now=up.Now+235000,Dead=true,Hp=0};
            s.Tick(third);
            s.Tick(up with {Now=third.Now+11000});
            s.Tick(up with {Now=third.Now+22000,Progress=new(32,810)});
            Check(s.Running && s.TotalXp==800 && w.Actions.Count(a=>a=="buy844")==1,
                "third revival resumes experience without another order");
        }
        foreach (var scenario in new[]{"sufficient","owned","coffer","poor","full","armory","rejected","disabled","trial","expired","capped","noTravel"}) {
            var w=new World {Plan=order,Next=done};
            var s=w.Begin(first,care with {Buy=scenario!="disabled",Trial=scenario=="trial",
                Travel=scenario!="noTravel",Budget=scenario=="capped"?500:-1});
            var up=Pair(w,s,first,scenario=="expired"?600000:120862);
            if (scenario=="owned") w.GearResult=EquipResult.Changed;
            if (scenario is "sufficient" or "owned") w.Plan=new([],3);
            if (scenario=="coffer") w.GearNote="已有兽驯装备箱";
            if (scenario=="poor") up=up with {Wear=up.Wear with {Gil=3800}};
            if (scenario=="full") w.Plan=order with {Bags=2};
            if (scenario=="armory") w.Plan=new([new(pants,0)],3);
            if (scenario=="rejected") w.Issue="GBR 未就绪";
            s.Tick(up);
            s.Tick(up with {Now=up.Now+800,Progress=new(32,51)});
            Check(s.Running && s.TotalXp==41 && !s.Servicing && !s.DeathGearPending &&
                w.Actions.Count(x=>x=="buy844")== (scenario=="rejected"?1:0) && s.Remaining== (scenario=="capped"?500:int.MaxValue),
                $"resume without spending after {scenario}: {s.Status}");
            if (scenario is "expired" or "disabled" or "coffer" or "trial") Check(w.QuoteCauses.Count==0,"no quote "+scenario);
        }
        {
            var w=new World { Plan=order };
            var s=w.Begin(first,care);
            var up=Pair(w,s,first);
            s.Tick(up);
            s.Tick(up with {Now=up.Now+100,Combat=true});
            s.Tick(up with {Now=up.Now+500});
            s.Tick(up with {Now=up.Now+2900});
            s.Tick(up with {Now=up.Now+3200});
            Check(s.Running && s.Servicing && w.QuoteCauses.SequenceEqual([true,true]) && s.Remaining==int.MaxValue-844,
                "retry after combat retains post-death criteria and exactly one reservation");
        }
        {
            var w=new World { Plan=order, Bought=true };
            var s=w.Begin(first,care);
            s.QueueDeathReview(first);
            s.Tick(first);
            s.Tick(first with {Now=first.Now+100,Combat=true});
            s.Tick(first with {Now=first.Now+600});
            s.Tick(first with {Now=first.Now+2900});
            s.Tick(first with {Now=first.Now+3200});
            Check(s.Running && !s.DeathGearPending && w.Actions.Contains("wear3345") && w.Actions.Count(x=>x=="buy844")==1,
                "saved review on explicit restart, delivery during combat does not reorder");
        }
        {
            var w=new World {Plan=order};
            var s=w.Begin(first,care);
            var up=Pair(w,s,first);
            w.GearResult=EquipResult.Blocked;
            for(int i=0;i<4;i++) s.Tick(up with {Now=up.Now+3100*i});
            Check(s.Running && !s.DeathGearPending && w.QuoteCauses.Count==0,"failed free gear check never falls through to paid order");
        }
        foreach (var sea in new[]{false,true}) {
            var blue=Start(20,36,sea?818u:LimitedPlan.BlueCamp(20).Territory) with {FreeBagSlots=12};
            var w=new World {Plan=One};
            var s=w.Begin(blue,care with {DeepSea=sea});
            var up=Pair(w,s,blue);
            s.Tick(up);
            Check(sea ? s.Running && w.QuoteCauses.Count==0 : s.Running && w.QuoteCauses.SequenceEqual([true]),
                $"blue mage two deaths sea={sea}, {s.Status}");
        }
    }
}
