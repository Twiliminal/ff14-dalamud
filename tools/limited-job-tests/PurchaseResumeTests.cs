using AutoLevel.LimitedJobs;

internal static partial class Tests {
    // 应急采购途中遇敌：挂起、保留预留额度，稳定脱战后按背包判断是否成交，绝不重复下单。
    // 修理或采购被带到其他地图时遇敌：接受当前地图，之后返回营地，不当成手动切图。
    private static void PurchaseResume() {
        var f = Start(10);
        var waiting = new ServiceResult(ServiceState.Waiting, "running");

        // 打断一次采购：返回脱战后第一帧（尚未满 2 秒）。
        static FieldState Interrupt(LimitedSession s, World w, FieldState at, ulong id) {
            var fight = at with { Now = at.Now + 100, Combat = true, Targets = [Mob(id, 37, 10) with { AttackingMe = true }] };
            s.Tick(fight);
            Check(s.Running && !s.Servicing && w.Actions.Last() == "suspendService", "combat suspends purchase");
            for (int i = 1; i <= 5; i++) s.Tick(fight with { Now = fight.Now + i * 1000 });
            var calm = at with { Now = fight.Now + 6000, Targets = [], Progress = new(10, at.Progress.Xp + 10 * (int)id) };
            s.Tick(calm);
            s.Tick(calm with { Now = calm.Now + 700 });
            s.Tick(calm with { Now = calm.Now + 1100 });
            return calm;
        }

        // 1. 未成交：退回额度，重新报价后只再下一单。
        {
            var w = new World { Plan = One, Next = waiting };
            var s = new LimitedSession(w, w, w, f, Care, new PurchaseBudget(500));
            var last = Danger(s, f);
            s.Tick(last);
            Check(s.Servicing && s.Remaining == 217 && w.Actions.Count(a => a == "buy283") == 1, "purchase started");
            var calm = Interrupt(s, w, last, 9);
            Check(s.Running && s.Remaining == 217 && w.Actions.Count(a => a == "buy283") == 1 &&
                  !w.Actions.Contains("own2662"), "hold reserve and wait for calm");
            s.Tick(calm with { Now = calm.Now + 2300 });
            Check(s.Running && w.Actions.Contains("own2662") && s.Remaining == 500, "release reserve when nothing was bought");
            s.Tick(calm with { Now = calm.Now + 2600 });
            Check(s.Running && s.Servicing && s.Remaining == 217 && w.Actions.Count(a => a == "buy283") == 2, "re-quote and order once more");
            w.Next = new(ServiceState.Finished, "done");
            s.Tick(calm with { Now = calm.Now + 2900 });
            Check(s.Running && !s.Servicing, "retried purchase finishes");
        }

        // 2. 已成交：不再下单，直接换装。
        {
            var w = new World { Plan = One, Next = waiting, Bought = true };
            var s = new LimitedSession(w, w, w, f, Care, new PurchaseBudget(500));
            var last = Danger(s, f);
            s.Tick(last);
            var calm = Interrupt(s, w, last, 9);
            s.Tick(calm with { Now = calm.Now + 2300 });
            Check(s.Running && s.Remaining == 217 && s.Status.Contains("成交"), "bought item keeps reserve");
            s.Tick(calm with { Now = calm.Now + 2600 });
            Check(s.Running && w.Actions.Count(a => a == "buy283") == 1 && w.Notes.Contains("已穿上应急防具"), "equip bought item, never reorder");
        }

        // 3. GBR 临时清单仍在收尾时不下单；连续被打断 3 次后放弃购买但继续练级。
        {
            var w = new World { Plan = One, Next = waiting, Cleaning = true };
            var s = new LimitedSession(w, w, w, f, Care, new PurchaseBudget(500));
            var last = Danger(s, f);
            s.Tick(last);
            var calm = Interrupt(s, w, last, 9);
            s.Tick(calm with { Now = calm.Now + 2300 });
            Check(s.Running && s.Remaining == 217 && s.Status.Contains("收尾"), "wait for GBR list cleanup");
            w.Cleaning = false;
            s.Tick(calm with { Now = calm.Now + 2600 });
            s.Tick(calm with { Now = calm.Now + 2900 });
            Check(s.Running && w.Actions.Count(a => a == "buy283") == 2, "retry after cleanup");
            calm = Interrupt(s, w, calm with { Now = calm.Now + 3000 }, 10);
            s.Tick(calm with { Now = calm.Now + 2300 });
            s.Tick(calm with { Now = calm.Now + 2600 });
            Check(s.Running && w.Actions.Count(a => a == "buy283") == 3, "second retry");
            calm = Interrupt(s, w, calm with { Now = calm.Now + 3000 }, 11);
            s.Tick(calm with { Now = calm.Now + 2300 });
            s.Tick(calm with { Now = calm.Now + 2600 });
            Check(s.Running && !s.Servicing && s.Remaining == 500 && w.Actions.Count(a => a == "buy283") == 3 &&
                  s.Detail.Contains("不再购买"), "give up buying after three breaks, keep leveling");
        }

        // 4. 采购中倒地（开启返回）：保留采购单，复活后按背包核对。
        {
            var w = new World { Plan = One, Next = waiting, Bought = true };
            var s = new LimitedSession(w, w, w, f, Care with { ReturnHome = true }, new PurchaseBudget(500));
            var last = Danger(s, f);
            s.Tick(last);
            s.Tick(last with { Now = last.Now + 100, Dead = true, Hp = 0 });
            Check(s.Running && !s.Servicing && w.Actions.Contains("cancelService"), "death cancels purchase run");
            var up = last with { Now = last.Now + 30000, Hp = 1 };
            s.Tick(up);
            s.Tick(up with { Now = up.Now + 2500 });
            s.Tick(up with { Now = up.Now + 2800 });
            Check(s.Running && w.Actions.Count(a => a == "buy283") == 1 && w.Actions.Contains("own2662"), "check bag after revive, no reorder");
        }

        // 5. 修理被带到别的地图后遇敌：不当成手动切图，脱战后在当地重新修理。
        {
            var low = f with { Wear = Low };
            var w = new World();
            var s = w.Begin(low, Care with { Gear = false, Buy = false });
            s.Tick(low);
            var away = low with { Now = low.Now + 8000, Zone = 129 };
            s.Tick(away);
            var fight = away with { Now = away.Now + 500, Combat = true, Targets = [Mob(3, 37, 10) with { AttackingMe = true }] };
            s.Tick(fight);
            Check(s.Running && w.Actions.Last() == "suspendService", "suspend repair in another zone");
            var calm = away with { Now = fight.Now + 5000, Targets = [], Progress = new(10, low.Progress.Xp + 5) };
            s.Tick(calm);
            s.Tick(calm with { Now = calm.Now + 700 });
            Check(s.Running && !s.Status.Contains("手动切换"), "foreign zone after suspension is accepted");
            s.Tick(calm with { Now = calm.Now + 2300 });
            Check(s.Running && s.Servicing && w.Actions.Count(a => a == "repair") == 2, "restart repair where we are");
        }

        // 6. 部分入库：已入库的照常换装，未入库的退回额度，不补买；没穿上重试后保留现有装备继续练级。
        {
            var w = new World { Plan = One, Next = waiting, Bought = true, Worn = false };
            var s = new LimitedSession(w, w, w, f, Care, new PurchaseBudget(500));
            var last = Danger(s, f);
            s.Tick(last);
            var calm = Interrupt(s, w, last, 9);
            s.Tick(calm with { Now = calm.Now + 2300 });
            Check(s.Running && s.Status.Contains("已入库"), "partial or full arrival equips");
            s.Tick(calm with { Now = calm.Now + 2600 });
            s.Tick(calm with { Now = calm.Now + 2700 });
            Check(s.Running && s.Status.Contains("未穿上") && s.Remaining == 217, "equip retry keeps state");
            s.Tick(calm with { Now = calm.Now + 5700 });
            s.Tick(calm with { Now = calm.Now + 8700 });
            s.Tick(calm with { Now = calm.Now + 8800 });
            Check(s.Running && !s.Servicing && s.Remaining == 217 && w.Actions.Count(a => a == "buy283") == 1 &&
                  s.Detail.Contains("不会重复购买"), "give up equip after retries, keep leveling, never reorder");
        }

        // 7. 挂起后 GBR 已发出的传送才落地：同样接受。
        {
            var low = f with { Wear = Low };
            var w = new World();
            var s = w.Begin(low, Care with { Gear = false, Buy = false });
            s.Tick(low);
            s.Tick(low with { Now = low.Now + 300, Combat = true });
            var landed = low with { Now = low.Now + 4000, Zone = 129 };
            s.Tick(landed);
            Check(s.Running && !s.Status.Contains("手动切换"), "late teleport landing after suspension");
        }
    }
}
