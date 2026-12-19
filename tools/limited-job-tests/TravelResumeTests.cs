using AutoLevel.LimitedJobs;
using System.Numerics;

internal static partial class Tests {
    // 传送吟唱期间遇敌只作废本次传送，不终止练级；稳定脱战后重新发起。
    private static void TravelResume() {
        var opt = All with { Gear = false, Capture = false };
        var f = Start(30);
        var w = new World();
        var s = w.Begin(f, opt);
        s.Tick(f);
        s.Tick(f with { Now = f.Now + 1500 });
        Sequence(w, "single teleport", "tp11");

        var fight = f with { Now = f.Now + 2500, Combat = true, Targets = [Mob(5, 37, 30) with { AttackingMe = true }] };
        s.Tick(fight);
        Check(s.Running && w.Actions.Count(a => a == "tp11") == 1, "combat during camp travel keeps session");
        s.Tick(fight with { Now = fight.Now + 220 });
        Check(s.Running && w.ActiveMode == BattleMode.Beast && w.Selected == 5, "fight attacker instead of stopping");
        for (int i = 1; i <= 31; i++)
            s.Tick(fight with { Now = fight.Now + 220 + i * 1000 });
        Check(s.Running && w.Actions.Count(a => a == "tp11") == 1, "long combat during travel keeps waiting");

        long end = fight.Now + 220 + 32000;
        var calm = f with { Now = end, Targets = [], Progress = new(30, 60) };
        s.Tick(calm);
        s.Tick(calm with { Now = end + 700 });
        s.Tick(calm with { Now = end + 1100 });
        Check(s.Running && w.Actions.Count(a => a == "tp11") == 1, "wait for stable disengage before teleporting");
        s.Tick(calm with { Now = end + 2300 });
        s.Tick(calm with { Now = end + 2600 });
        Check(s.Running && w.Actions.Count(a => a == "tp11") == 2, "retry teleport after calm");
        var arrived = calm with { Now = end + 5000, Zone = LimitedPlan.BeastCamp(30).Territory, Targets = [] };
        s.Tick(arrived);
        s.Tick(arrived with { Now = arrived.Now + 300 });
        Check(s.Running && !w.Actions.Contains("stopAD"), "arrived after retry");
    }

    // 2026-12-19 实机：传送时战斗标记抖动被判打断，实际上传送随后到达目标地图。应接受到达，而不是「已手动切换地图」。
    private static void TravelArriveAfterInterrupt() {
        var opt = All with { Gear = false, Capture = false };
        var f = Start(30);
        var w = new World();
        var s = w.Begin(f, opt);
        s.Tick(f);
        s.Tick(f with { Now = f.Now + 1500 });
        var fight = f with { Now = f.Now + 2500, Combat = true, Targets = [Mob(5, 37, 30) with { AttackingMe = true }] };
        s.Tick(fight);
        Check(s.Running && s.Status.Contains("传送被战斗打断"), "combat pauses teleport instead of cancelling");
        var landed = f with { Now = f.Now + 5000, Zone = LimitedPlan.BeastCamp(30).Territory, Targets = [] };
        s.Tick(landed);
        s.Tick(landed with { Now = landed.Now + 300 });
        Check(s.Running && !s.Status.Contains("手动切换地图") && !w.Actions.Contains("stopAD"), "late arrival after interrupted teleport is accepted");
        s.Tick(landed with { Now = landed.Now + 900 });
        Check(s.Running && w.Actions.Count(a => a == "tp11") == 1, "no extra teleport after arrival");
    }
}
