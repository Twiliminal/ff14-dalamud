using AutoLevel.LimitedJobs;
using System.Numerics;

internal static partial class Tests {
    private static readonly Wear Full = new(30000, 0, 25000, "主手", 5);

    // 回放 DEVLOG 1.8.2：修理途中再次接敌，保留练级会话，稳定脱战后重新检查耐久。
    private static void SupplyResume() {
        var f = Start(10);
        var low = f with { Wear = Low };
        var opt = Care with { Gear = false, Buy = false };
        var done = new ServiceResult(ServiceState.Finished, "done");

        // 1. 刚脱战就再次接敌：保留会话、只打已接敌目标、稳定脱战后重新修理并继续获得经验。
        {
            var w = new World();
            var s = w.Begin(low, opt);
            s.Tick(low);
            Check(s.Running && s.Servicing && w.Actions.SequenceEqual(["repair"]), "start repair after combat");
            s.Tick(low with { Now = low.Now + 220 });
            Check(s.Servicing && w.Actions.Last() == "check", "repair navigating");
            var fight = low with { Now = low.Now + 900, Combat = true, Targets = [Mob(1, 37, 10) with { AttackingMe = true }] };
            s.Tick(fight);
            Check(s.Running && !s.Servicing && w.Actions.Last() == "suspendService", "combat suspends repair, keeps session");
            s.Tick(fight with { Now = fight.Now + 220 });
            Check(s.Running && w.ActiveMode == BattleMode.Beast && w.Selected == 1, "handles only the attacker");
            for (int i = 1; i <= 9; i++)
                s.Tick(fight with { Now = fight.Now + i * 1000 });
            Check(s.Running && !s.Servicing && w.Actions.Count(x => x == "repair") == 1, "no repair while in combat");
            long t = fight.Now + 10000;
            var calm = low with { Now = t, Targets = [], Progress = new(10, 50) };
            s.Tick(calm);
            Check(s.Running && !s.Servicing && w.Actions.Count(x => x == "repair") == 1, "combat settlement before calm");
            s.Tick(calm with { Now = t + 1000 });
            Check(s.Running && !s.Servicing && s.Rounds == 1, "round settles after combat");
            s.Tick(calm with { Now = t + 1200 });
            Check(s.Running && !s.Servicing && w.Actions.Count(x => x == "repair") == 1, "wait for stable out-of-combat");
            s.Tick(calm with { Now = t + 2300 });
            Check(s.Running && s.Servicing && w.Actions.Count(x => x == "repair") == 2, "retry repair after calm");
            w.Next = done;
            var fixedFrame = calm with { Now = t + 2600, Wear = Full, Targets = [Mob(2, 37, 10)] };
            s.Tick(fixedFrame);
            Check(s.Running && !s.Servicing, "repair finishes");
            var xp = fixedFrame with { Now = fixedFrame.Now + 700, Progress = new(10, 60) };
            s.Tick(xp);
            Check(s.Running && s.TotalXp > 0, "gain xp again");
            s.Tick(xp with { Now = xp.Now + 700 });
            Check(s.Running && w.Actions.Contains("Beast@2"), "resume leveling after repair");
        }

        // 2. 脱战同一帧开始修理，下一帧又进入战斗：仍只挂起补给。
        {
            var w = new World();
            var s = w.Begin(low, opt);
            s.Tick(low);
            Check(s.Servicing, "repair starts right after disengage");
            s.Tick(low with { Now = low.Now + 200, Combat = true });
            Check(s.Running && !s.Servicing && w.Actions.Last() == "suspendService", "re-engage suspends again");
            s.Tick(low with { Now = low.Now + 6000, Combat = true });
            Check(s.Running && w.Actions.Count(x => x == "repair") == 1, "still waiting during combat");
            s.Tick(low with { Now = low.Now + 7000 });
            s.Tick(low with { Now = low.Now + 9100 });
            Check(s.Running && s.Servicing && w.Actions.Count(x => x == "repair") == 2, "restart after stable disengage");
        }

        // 3. 传送发出后遇敌：导航阶段挂起，脱战后重新发起修理。
        {
            var w = new World();
            var s = w.Begin(low, opt);
            s.Tick(low);
            s.Tick(low with { Now = low.Now + 220 });
            s.Tick(low with { Now = low.Now + 440 });
            Check(w.Actions.SequenceEqual(["repair", "check", "check"]), "navigation in progress");
            s.Tick(low with { Now = low.Now + 700, Combat = true, Targets = [Mob(1, 37, 10) with { AttackingMe = true }] });
            Check(s.Running && !s.Servicing && w.Actions.Last() == "suspendService", "teleport interrupted by combat");
            s.Tick(low with { Now = low.Now + 2000, Combat = true, Targets = [Mob(1, 37, 10) with { AttackingMe = true }] });
            s.Tick(low with { Now = low.Now + 3000, Targets = [] });
            s.Tick(low with { Now = low.Now + 5200 });
            Check(s.Running && s.Servicing && w.Actions.Count(x => x == "repair") == 2, "restart navigation after calm");
        }

        // 4. 已请求付款的修理被打断：不重新下单，脱战后只继续确认或收尾。
        {
            var w = new World { SuspendResult = ServicePause.Resume };
            var s = w.Begin(low, opt);
            s.Tick(low);
            s.Tick(low with { Now = low.Now + 220 });
            s.Tick(low with { Now = low.Now + 500, Combat = true, Targets = [Mob(1, 37, 10) with { AttackingMe = true }] });
            Check(s.Running && !s.Servicing && w.Actions.Last() == "suspendService", "pending payment suspended");
            w.Next = done;
            s.Tick(low with { Now = low.Now + 3000, Targets = [] });
            Check(s.Running && !s.Servicing && w.Actions.Count(x => x == "repair") == 1, "do not restart a pending payment");
            s.Tick(low with { Now = low.Now + 5300 });
            Check(s.Running && s.Servicing && w.Actions.Count(x => x == "repair") == 1, "resume confirmation without new order");
            s.Tick(low with { Now = low.Now + 5600, Wear = Full });
            Check(s.Running && !s.Servicing && w.Actions.Last() == "check", "finish pending repair");
            Check(w.Actions.Count(x => x == "repair") == 1, "never order a second repair");
        }

        // 有返回保护时，补给导航遇阻先返回，确认耐久和库存后才继续。付款或非本次导航不能误触。
        foreach (var mode in new[]{"wall","dive","busy","other","paid","purchase"}) {
            var w=new World {OwnsSupplyRoute=mode!="other",Plan=One};
            bool buying=mode=="purchase";
            var s=w.Begin(buying ? f : low,(buying ? Care : opt) with {ReturnHome=true});
            var before=buying ? Danger(s,f) : low;
            s.Tick(before);
            Check(s.Servicing,"service began before recovery "+mode);
            var stuck = before with {Mounted=mode!="dive",Flying=mode!="dive",Diving=mode=="dive"};
            if (mode=="busy") w.Busy=true;
            if (mode=="paid") {
                w.OwnsSupplyRoute=false;
                w.Next=new(ServiceState.Failed,"修理等待回读");
                stuck=before;
            }
            s.Tick(stuck with {Now=before.Now+500});
            var at=before.Now+(mode=="dive" ? 122000 : 10000);
            s.Tick(stuck with {Now=at});
            s.Tick(stuck with {Now=at+500});
            if (mode is "other" or "busy") {
                Check(s.Servicing && s.Running && !w.Actions.Contains("cancelService") && !w.Actions.Contains("recall"),
                    "no false recall on a foreign route or a long query "+mode);
                continue;
            }
            if (mode=="paid") {
                Check(s.Running && !s.Servicing && w.Actions.Count(a=>a=="repair")==1 && !w.Actions.Contains("recall"),
                    "uncertain payment gets a delay, no immediate second request or recall");
            } else {
                Check(s.Running && !s.Servicing && w.Actions.Count(a=>a=="cancelService")==1 &&
                    w.Actions.Count(a=>a=="recall")==1, "cancel only the stalled service and recall "+mode);
                s.Loading(at+1000);
            }
            w.Bought=buying;
            var back=before with {Wear=Full,Targets=[Mob(26,37,10)]};
            s.Tick(back with {Now=at+5000});
            s.Tick(back with {Now=at+9000});
            s.Tick(back with {Now=at+11500});
            var next=back with {Targets=[Mob(26,37,10)],Now=at+26000};
            s.Tick(next);s.Tick(next with {Now=next.Now+400});
            s.Tick(next with {Now=next.Now+4500,Progress=new(10,5000),Targets=[]});
            Check(s.Running && s.TotalXp>0 && w.Actions.Contains("Beast@26") &&
                (buying ? w.Actions.Count(a=>a=="buy283")==1 && w.Actions.Contains("wear2662") : w.Actions.Count(a=>a=="repair")==1),
                $"gain after {mode}, no duplicate request [{s.Status}: {string.Join(",",w.Actions)}]");
        }
        // 5. 未选返回时保留原有边界。
        {
            var w = new World { Plan = One, Next = done };
            var s = new LimitedSession(w, w, w, f, Care, new PurchaseBudget(500));
            var last = Danger(s, f);
            s.Tick(last);
            Check(s.Servicing && s.Remaining == 217, "emergency purchase started");
            s.Tick(last with { Now = last.Now + 100, Combat = true });
            Check(s.Running && !s.Servicing && s.Remaining == 217 && w.Actions.Last() == "suspendService", "purchase suspends on combat (see PurchaseResume)");
        }
        {
            var w = new World();
            var s = w.Begin(low, opt);
            s.Tick(low);
            s.Tick(low with { Now = low.Now + 300, Diving = true });
            Check(s.Running && s.Servicing, "diving waits instead of stopping");
            s.Tick(low with { Now = low.Now + 130000, Diving = true });
            Check(!s.Running && s.Status.Contains("潜水") && w.Actions.Last() == "cancelService", "diving over two minutes stops service");
        }
        {
            var w = new World();
            var s = w.Begin(low, opt);
            s.Tick(low);
            s.Tick(low with { Now = low.Now + 300, Combat = true });
            s.Stop("stop");
            Check(!s.Running && w.Actions.Last() == "cancelService", "manual stop cancels suspended repair");
        }
        {
            var w = new World();
            var s = w.Begin(low, opt);
            s.Tick(low);
            s.Tick(low with { Now = low.Now + 300, Combat = true });
            s.Tick(low with { Now = low.Now + 500, Character = 8 });
            Check(!s.Running && w.Actions.Last() == "cancelService", "character change stays stopped");
        }
        {
            var w = new World();
            var s = w.Begin(low, opt);
            s.Tick(low);
            s.Tick(low with { Now = low.Now + 300, Combat = true, Targets = [Mob(1, 37, 10) with { AttackingMe = true }] });
            s.Tick(low with { Now = low.Now + 6000, Targets = [] });
            w.Walking = true;
            w.End = new Vector3(50, 0, 0);
            s.Tick(low with { Now = low.Now + 6100 });
            Check(!s.Running && s.Status.Contains("接管"), "foreign navigation stops session");
        }

        // 6. 倒地返回开启时，补给途中倒地取消补给并走返回点，而不是整轮停止。
        {
            var w = new World { Response = ReturnRequest.Sent };
            var s = w.Begin(low, opt with { ReturnHome = true });
            s.Tick(low);
            Check(s.Servicing, "servicing before death");
            s.Tick(low with { Now = low.Now + 300, Dead = true, Hp = 0 });
            Check(s.Running && w.Actions.Contains("cancelService"), "death during service cancels service");
            s.Tick(low with { Now = low.Now + 2200, Dead = true, Hp = 0 });
            Check(s.Running && w.Actions.Contains("return"), "death during service requests return");
            var back = low with { Now = low.Now + 5000, Zone = 129, Targets = [] };
            s.Tick(back);
            s.Tick(back with { Now = back.Now + 300 });
            Check(s.Running && s.Servicing, "after revive checks wear and repairs again");
        }
    }
}
