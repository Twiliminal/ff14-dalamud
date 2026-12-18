using AutoCollect.LimitedJobs;
using System.Numerics;

internal static partial class Tests {
    private static readonly Options SeaOptions = new(true, false, false, false, true);
    private static readonly Target Leech=Mob(10,8632,79,0,-11);
    private static readonly Target Angel=Mob(20,8618,79,0,-22);
    private static FieldState Sea() => Start(10,36,818) with {Targets=[Leech,Angel]};

    private static void BlueMage() {
        for (var lv=1;lv<=80;lv++) {
            Check(LimitedPlan.DeepSea(lv,true,true)==(lv is >=10 and <80), $"sea {lv}");
            Check(!LimitedPlan.DeepSea(lv,true,false), $"locked {lv}");
            Check(!LimitedPlan.DeepSea(lv,false,true), $"opt out {lv}");
            var camp=LimitedPlan.BlueCamp(lv);
            Check(camp.Territory>0 && camp.Aetheryte>0 && camp.Territory!=818, $"solo camp {lv}");
            var p=camp.Position;
            Check(Math.Abs(p.X*.02f+camp.Origin-camp.X)<.001 && Math.Abs(p.Z*.02f+camp.Origin-camp.Y)<.001, $"map {lv}");
        }
        var f=Sea();
        bool Picks(FieldState frame, int prior=0) => LimitedPlan.FindPair(frame,_=>prior,_=>false)!=null;
        Check(Picks(f),"safe pairing");
        Check(Picks(f with {Targets=[Leech,Angel with {Growth=1}]}),"one stack");
        foreach (var state in new[]{f with {Job=36, Zone=148}, f with {Progress=new(9,0)}, f with {CompanionSeconds=900},
            f with {Combat=true}, f with {Targets=[Leech with {Free=false},Angel]},
            f with {Targets=[Leech,Angel with {Free=false}]}, f with {Targets=[Leech,Angel with {Growth=2}]},
            f with {Targets=[Leech,Angel with {Growth=-1}]}, f with {Targets=[Leech,Angel with {Growth=3}]},
            f with {Targets=[Leech,Angel with {Name=1}]}, f with {Targets=[Leech,Angel with {Level=80}]},
            f with {Targets=[Leech with {Name=12345},Angel]}, f with {Targets=[Leech with {Fate=7},Angel]},
            f with {Targets=[Leech,Angel, Mob(40,8632,79,0,-15)]},
            f with {Targets=[Leech,Angel, Mob(41,8618,79,0,-16)]},
            f with {Targets=[Leech,Angel with {Position=new(-70,0,0)}]},
            f with {Targets=[Leech,Angel with {Position=new(-23,8,0)}]}})
                Check(!Picks(state),"reject unsafe pair");
        Check(!Picks(f,2),"third leech protection with delayed status");

        var w=new World();
        f=Start(1,36) with {Targets=[Mob(),Mob(2,12,1,22)]};
        var s=w.Begin(f,SeaOptions);
        s.Tick(f);
        Sequence(w,"external rotation for early levels","Blue@1");
        w=new(){CanTravel=false};
        f=Start(10,36,134) with {Targets=[Mob(40,561,10)]};
        s=w.Begin(f,SeaOptions);
        s.Tick(f);
        Check(!s.Running && s.Status.Contains("鳍人潮池"),"locked tempest cannot turn into an ordinary mob farm");
        Sequence(w,"no purchase, teleport or new pulls while locked");
        w=new(){CanTravel=false};
        s=w.Begin(f,SeaOptions with {DeepSea=false});
        s.Tick(f);
        Sequence(w,"explicit ordinary route at level ten","Blue@40");
        BlueSafeguards();
        w=new();
        f=Start(10,36,148);
        s=w.Begin(f,SeaOptions);
        s.Tick(f);
        Sequence(w,"teleport to correct aetheryte","tp147");
        w=new();
        f=Sea() with {CompanionSeconds=900};
        s=w.Begin(f,SeaOptions);
        Check(!s.Running,"chocobo guard");
        Sequence(w,"no cast with companion");
        w=new();
        f=Sea() with {Water=false,Sardine=false};
        s=w.Begin(f,SeaOptions);
        s.Tick(f);
        Check(!s.Running,"no blue spells");
        Sequence(w,"no unlearned action");

        foreach (bool sardine in new[]{false,true}) {
            f=Sea() with {Sardine=sardine};
            w=new();
            s=w.Begin(f,SeaOptions with {Trial=true});
            s.Tick(f);
            s.Tick(f with {Now=f.Now+300});
            s.Tick(f with {Now=f.Now+2000,Casting=true});
            Sequence(w,"sleep first","25880@10");
            s.Tick(f with {Now=f.Now+3600,Combat=true,Targets=[Leech with {Sleeping=true,Mine=true,Free=false}, Angel]});
            Sequence(w,"lure only after sleep","25880@10",sardine?"11423@20":"11385@20");
            s.Tick(f with {Now=f.Now+6100,Targets=[Angel]});
            s.Tick(f with {Now=f.Now+8700,Targets=[Angel],Progress=new(12,80)});
            Check(!s.Running && s.Rounds==1 && s.TotalXp==2170 && s.Status.Contains("试跑"),"trial stops on confirmed xp");
        }

        foreach(var changed in new[]{Angel with {Growth=2}, Angel with {Free=false}, Angel with {Name=999}, Angel with {Fate=25}}) {
            w=new();
            f=Sea();
            s=w.Begin(f,SeaOptions);
            s.Tick(f); s.Tick(f with {Now=f.Now+300});
            s.Tick(f with {Now=f.Now+3500,Targets=[Leech with {Sleeping=true,Mine=true,Free=false},changed]});
            Check(!s.Running,"target revalidation");
            Sequence(w,"do not attack dangerous angel","25880@10");
        }
        w=new();
        f=Sea();
        s=w.Begin(f,SeaOptions);
        s.Tick(f); s.Tick(f with {Now=f.Now+300});
        s.Tick(f with {Now=f.Now+7600, Targets=[Leech with {Sleeping=true,Mine=false,Free=false},Angel]});
        Check(!s.Running,"sleep ownership not confirmed");
        Sequence(w,"no pull before claim","25880@10");

        w=new();
        s=w.Begin(f,SeaOptions);
        for (int i=0; i<2; ++i) {
            var leech=Leech with {Id=Leech.Id+(ulong)i};
            var angel=Angel with {Id=Angel.Id+(ulong)i};
            var a=f with {Now=f.Now+20000*i, Targets=[leech,angel]};
            s.Tick(a); s.Tick(a with {Now=a.Now+300});
            s.Tick(a with {Now=a.Now+3600,Combat=true,Targets=[leech with {Sleeping=true,Mine=true,Free=false},angel]});
            s.Tick(a with {Now=a.Now+6100,Targets=[angel]});
            s.Tick(a with {Now=a.Now+13000,Targets=[angel]});
        }
        Check(!s.Running && s.TotalXp==0 && s.Rounds==2 && s.Status.Contains("经验"),"no experience twice");
        Sequence(w,"two dry attempts","25880@10","11385@20","25880@11","11385@21");
    }
}
