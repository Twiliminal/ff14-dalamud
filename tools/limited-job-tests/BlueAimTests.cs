using AutoLevel.LimitedJobs;
using System.Numerics;

internal static partial class Tests {
    private static void BlueAimChecks() {
        var f=Start(55,36,400) with {InsideFate=731,Events=[Site(54,59,731)],Selected=7,
            BlueSlots=[11385,11394,11406,11423],CompanionSeconds=1500};
        long now=f.Now;
        var wild=Mob(7,3614,55,0,4) with {AttackingMe=true,Free=false};
        var fate=Mob(8,3620,54,731,3) with {AttackingCompanion=true,Free=false};
        var contact=f with {Combat=true,Targets=[wild],Rotation=-MathF.PI/2};
        (World w,LimitedSession s) Open(uint reach=0) {
            var w=new World {BlueControlled=true,ReachCode=reach};
            var s=w.Begin(f,BlueField);
            s.Tick(f);
            return (w,s);
        }
        // 本机 20:56:24 至 20:57:12 的 X、Z 与朝向。普攻持续，飞翎雨回身后水炮才恢复。
        foreach (var (x,z,r,tx,tz,back) in new (float,float,float,float,float,bool)[]{
            (714.02f,489.84f,-3.14f,715.66f,492.67f,true),
            (722.66f,490.96f,1.57f,716.43f,492.24f,true),
            (720.49f,487.79f,3.14f,719.97f,492.29f,true),
            (718.98f,487.38f,-1.57f,721.16f,491.05f,true),
            (722.63f,490.38f,1.57f,721.16f,491.05f,true),
            (722.63f,490.38f,-1.15f,721.16f,491.05f,false)
        }) {
            var (w,s)=Open(back?565u:0u);
            var point=contact with {Position=new(x,0,z),Rotation=r,Targets=[wild with {Position=new(tx,0,tz)}]};
            s.Tick(point with {Now=now+300});
            s.Tick(point with {Now=now+1200});
            Check(w.ActiveMode==BattleMode.Blue && w.Turns.Count==(back?1:0) && w.Actions.Count(a=>a=="11385@7")==1,
                $"target behind after movement: {x} {z} {r}, {string.Join(",",w.Actions)}");
        }
        foreach (uint code in new uint[]{562,563,564,566,568,573,0xFFFFFFFF}) {
            var (w,s)=Open(code);
            var state=contact with {Rotation=MathF.PI/2,Selected=8,Targets=[fate]};
            s.Tick(state with {Now=now+250});s.Tick(state with {Now=now+1300});
            Check(!w.Actions.Contains("11385@8") && !w.Turns.Any() &&
                w.Notes.Any(n=>n.Contains($"范围检查 {code}")),$"respect status {code}, diagnose reason");
        }
        foreach (var guards in new[]{contact with {ActionBusy=true},contact with {Casting=true},
            contact with {BlueGcd=true},contact with {Dead=true,Hp=0},contact with {Selected=90},
            contact with {Targets=[wild with {Sleeping=true}]},contact with {Targets=[wild with {Position=new(33,0,0)}]}}) {
            var (w,s)=Open(565);
            foreach(int ms in new[]{300,1100,2200}) s.Tick(guards with {Now=now+ms});
            Check(!w.Turns.Any() && !w.Actions.Any(a=>a.StartsWith("11385@")),"no turn without verified current actionable target");
        }
        foreach (string tag in new[]{"mixed","neutral","otherFate","sleep","foreign"}) {
            var (w,s)=Open();
            var extra=tag switch {
                "mixed"=>fate,
                "neutral"=>Mob(11,3620,54,731,3),
                "otherFate"=>fate with {Fate=732},
                "sleep"=>fate with {Sleeping=true},
                _=>fate with {AttackingCompanion=false}
            };
            var state=contact with {Targets=[wild,extra]};
            s.Tick(state with {Now=now+300});
            s.Tick(state with {Now=now+1200});
            Check(w.Actions[^1]==(tag=="mixed"?"11394@0":"11385@7"),$"mixed attackers, {tag}");
        }
        foreach (bool known in new[]{true,false}) {
            var (w,s)=Open();
            var run=contact with {BlueSlots=known?[11385,11423]:[11385]};
            for(int i=1;i<=8;++i) s.Tick(run with {Now=now+250*i,Position=new(0,0,i)});
            Check(w.Actions.Count(a=>a=="11423@7")== (known?1:0) && !w.Actions.Contains("11385@7"),
                $"moving only uses equipped instant, equipped {known}");
            var rest=run with {Position=new(0,0,8)};
            for(int i=9;i<=20;++i) s.Tick(rest with {Now=now+250*i});
            Check(w.Actions.Contains("11385@7"),"resume casts when stationary");
        }
        {
            var (w,s)=Open();
            var hurt=contact with {Hp=.38f};
            s.Tick(hurt with {Now=now+200});
            s.Tick(hurt with {Now=now+1100});
            s.Tick(hurt with {Now=now+1350,Casting=true,CastId=11406,BlueGcd=true});
            s.Tick(hurt with {Now=now+1600,Position=Vector3.UnitZ});
            s.Tick(hurt with {Now=now+1900,Position=Vector3.UnitZ});
            Check(w.Actions.Count(a=>a=="11406@0")==1,"no White Wind spam during dodge");
            s.Tick(hurt with {Now=now+3300,Position=Vector3.UnitZ});
            Check(w.Actions.Count(a=>a=="11406@0")==2,"retry White Wind after early cancellation");
        }
    }
}
