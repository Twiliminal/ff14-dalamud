#if GAME_DATA
using AutoLevel.LimitedJobs;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Sheets;

internal static partial class Tests {
    private static void ClientSheets(string sqpack, string? meshDirectory = null) {
        using var gd = new GameData(sqpack, new LuminaOptions {
            DefaultExcelLanguage = Language.ChineseSimplified,
            PanicOnSheetChecksumMismatch = false
        });
        Lumina.Excel.ExcelSheet<T> Sheet<T>() where T: struct,Lumina.Excel.IExcelRow<T> =>
            gd.GetExcelSheet<T>() ?? throw new InvalidDataException(typeof(T).Name);
        GearSheets(gd);
        var greens=Sheet<Item>().GetRow(BirdCare.Greens);
        Check(greens.Name.ExtractText()=="基萨尔野菜" && greens.ItemAction.RowId==309, "chocobo feed item");
        Check(Sheet<Quest>().GetRow(BirdCare.UnlockQuest).Name.ExtractText()=="可靠的搭档","companion unlock");
        var companion=Sheet<BuddyAction>();
        Check(companion.GetRow(BirdCare.Free).Name.ExtractText()=="自由战术","free stance");
        Check(companion.GetRow(BirdCare.Leave).Name.ExtractText()=="离开","withdraw command");
        var jobs=Sheet<ClassJob>();
        Check(jobs.GetRow(43).Abbreviation.ExtractText()=="BST","class job 43");
        Check(jobs.GetRow(36).Abbreviation.ExtractText()=="BLU","class job 36");
        Check(jobs.GetRow(36).ItemSoulCrystal.RowId==22747 &&
            jobs.GetRow(36).ItemSoulCrystal.Value.Name.ExtractText()=="青魔法师之证","BLU gearset stone");
        var cat=Sheet<ClassJobCategory>().GetRow(203);
        Check(cat.Unknown0 && !cat.BLU && cat.Name.ExtractText()==jobs.GetRow(43).Name.ExtractText(),"BST armor category");
        var actions=Sheet<Lumina.Excel.Sheets.Action>();
        foreach (var (id,job,level) in new (uint,uint,int)[]{
            (44879,43,1),(44880,43,1),(44881,43,1),(44883,43,2),(44884,43,4),(44885,43,12),
            (11385,36,1),(11423,36,1),(18308,36,1),(23284,36,1)
        }) {
            var a=actions.GetRow(id);
            Check(a.ClassJob.RowId==job && a.ClassJobLevel==level && !a.IsPvP,$"action {id}");
        }
        foreach (var spell in BlueActions.Attacks.Append(BlueActions.Heal)) {
            var a = actions.GetRow(spell.Id);
            Check(a.Name.ExtractText() == spell.Name && a.ClassJob.RowId == 36 && !a.IsPvP &&
                a.ActionCategory.RowId == 2 && a.CooldownGroup == 58 && a.Recast100ms == 25,
                $"BLU repeatable spell {spell.Id} {spell.Name}");
            Check(a.Range == spell.Range && a.CanTargetSelf == spell.Self && a.CanTargetHostile != spell.Self &&
                !a.TargetArea && !a.AffectsPosition && a.XAxisModifier == spell.Width &&
                a.EffectRange == (spell.Id == 11406 ? 15 : spell.Width > 0 ? spell.Range : spell.Radius),
                $"BLU target, range and width {spell.Id} {spell.Name}");
        }
        var sardine = actions.GetRow(BlueActions.Sardine.Id);
        Check(sardine.Name.ExtractText()==BlueActions.Sardine.Name && sardine.CanTargetHostile &&
            sardine.ClassJob.RowId==36 && sardine.Cast100ms==0 && sardine.CooldownGroup==58 &&
            sardine.Range==25 && sardine.CastType==1 && !sardine.IsPvP, "instant, single-target movement fallback");
        var capture=actions.GetRow(44880);
        Check(capture.Recast100ms==25 && capture.CooldownGroup==actions.GetRow(44879).CooldownGroup &&
            capture.Cast100ms==0 && capture.Range==10,"capture is an instant melee-GCD action with 10m reach");
        var sleep=actions.GetRow(25880);
        Check(sleep.IsRoleAction && sleep.ClassJobLevel==10 && !sleep.IsPvP && sleep.Name.ExtractText()=="催眠","sleep");
        var prompt=Sheet<Addon>().GetRow(111).Text.ExtractText();
        Check(ReturnPrompt.Matches(prompt+"加雷马"), "KO prompt from CN client: "+prompt);
        var ga=Sheet<GeneralAction>();
        Check(ga.GetRow(8).Name.ExtractText()=="返回","CN recall action");
        var recall=Sheet<Addon>().GetRow(196).Text.ExtractText();
        Check(ReturnPrompt.MatchesRecall(Sheet<Addon>().GetRow(117).Text.ExtractText(),null) &&
            ReturnPrompt.MatchesRecall(recall.Replace("到吗","到加雷马吗"),"加雷马") &&
            !ReturnPrompt.MatchesRecall(Sheet<Addon>().GetRow(102303).Text.ExtractText(),"加雷马"),
            "CN recall confirmation excludes changing the home crystal");
        Check(ga.GetRow(2).Name.ExtractText()=="跳跃",$"jump action {ga.GetRow(2).Name.ExtractText()}");
        Check(ga.GetRow(9).Name.ExtractText()=="随机坐骑" && ga.GetRow(23).Name.ExtractText()=="跳下","mount actions");
        foreach(var (id,name) in new (uint,string)[]{(3,"睡眠"),(4626,"待捕获"),(1975,"巨大化"),(1976,"最大化"),(2280,"巨大化"),(2281,"最大化")})
            Check(Sheet<Status>().GetRow(id).Name.ExtractText()==name,$"status {id}");
        var names=Sheet<BNpcName>();
        Check(names.GetRow(LimitedPlan.Angel).Singular.ExtractText()=="冰海天使","clionid");
        Check(names.GetRow(LimitedPlan.Leech).Singular.ExtractText()=="深海水蛭","leech");
        foreach (var s in LimitedPlan.Wild) {
            Check(names.GetRow(s.Name).Singular.ExtractText()==s.Site.Name,$"capture name {s.Name}");
            Check(Sheet<XBMPet>().HasRow((uint)s.Species),$"pet species {s.Species}");
        }
        var camps=Enumerable.Range(1,49).Select(LimitedPlan.BeastCamp)
            .Concat(Enumerable.Range(1,49).Select(LimitedPlan.FateCamp))
            .Concat(Enumerable.Range(1,49).Select(LimitedPlan.AlternateFateCamp))
            .Concat(Enumerable.Range(1,79).Select(LimitedPlan.BlueCamp))
            .Concat(Enumerable.Range(1,79).Select(LimitedPlan.BlueFateCamp))
            .Concat(Enumerable.Range(1,79).Select(LimitedPlan.BlueOtherCamp))
            .Concat(LimitedPlan.Wild.Select(s=>s.Site)).Append(LimitedPlan.Tempest);
        foreach(var c in camps.Distinct()) {
            var a=Sheet<Aetheryte>().GetRow(c.Aetheryte);
            Check(a.Territory.RowId==c.Territory && a.IsAetheryte, $"aetheryte {c}");
            var m=a.Territory.Value.Map.Value;
            Check(Math.Abs(c.Origin-(1f+2048f/m.SizeFactor))<.001 && m.OffsetX==0 && m.OffsetY==0, $"map scale {c}");
        }
        foreach (var (id,board) in new (uint,Board)[]{(1088,Board.First),(1089,Board.Second)}) {
            var c=Sheet<ContentFinderCondition>().GetRow(id);
            Check(c.TerritoryType.RowId==board.Territory && c.Content.RowId==board.Content &&
                c.ClassJobLevelRequired==board.Level && c.ItemLevelRequired==board.ItemLevel,$"crucible {id}");
        }
        foreach(var (id,name) in new (uint,string)[]{(71027,"最初的搭档"),(71028,"与魔兽心意相通"),
            (71029,"露流派的驯兽术"),(71030,"奇盘上的战斗"),(71031,"向师姐学习哥布"),(71032,"同门较量")})
            Check(Sheet<Quest>().GetRow(id).Name.ExtractText().Contains(name),$"quest {id} {name}");
        var fate=Sheet<Fate>();
        Check(fate.GetRow(120).MapIcon==60501 && fate.GetRow(123).MapIcon==60502,"FATE map icons");
        Check(fate.GetRow(152).Icon==60721 && fate.GetRow(218).Icon==60722 &&
            !fate.GetRow(218).SpecialFate && fate.GetRow(218).ClassJobLevel==20, "CN normal FATE and boss icons");
        var pub=fate.GetRow(166);
        Check(pub.ClassJobLevel==22 && pub.MapIcon==60504 && pub.Icon==60724 &&
            FieldEvent.SimpleDefense(pub.Rule,pub.ReqEventItem.RowId,pub.TurnInEventItem.RowId,
                pub.EventItem.RowId,pub.RequiredQuest.RowId),"CN active defense at Buscarron's Druthers");
        Check(fate.GetRow(217).Rule==3 && fate.GetRow(217).MapIcon==60505 &&
            fate.GetRow(172).Rule==2 && fate.GetRow(172).MapIcon==60503,"CN escort and item delivery icons");
        // 用客户端地图绑定的活动位置验证每个练级段。只核对可能刷新的种类，不假设服务器此刻在刷新。
        var eventLocations=fate.Where(x=>x.Location!=0 && !x.SpecialFate && !x.AdventEvent && !x.MoonFaireEvent)
            .ToLookup(x=>x.Location);
        var beastRoutes = Enumerable.Range(1,49).SelectMany(lv=>new[]{
            (lv,camp:LimitedPlan.FateCamp(lv),blue:false),(lv,camp:LimitedPlan.AlternateFateCamp(lv),blue:false)
        });
        var blueRoutes = Enumerable.Range(1,79).SelectMany(lv=>new[]{
            (lv,camp:LimitedPlan.BlueFateCamp(lv),blue:true),(lv,camp:LimitedPlan.BlueOtherCamp(lv),blue:true)
        });
        foreach(var group in beastRoutes.Concat(blueRoutes).GroupBy(p=>p.camp.Territory)) {
            var bg=Sheet<TerritoryType>().GetRow(group.Key).Bg.ExtractText();
            var file=gd.GetFile<Lumina.Data.Files.LgbFile>("bg/"+bg[..(bg.LastIndexOf('/')+1)]+"planevent.lgb")
                ?? throw new InvalidDataException(bg);
            var possible=file.Layers.SelectMany(x=>x.InstanceObjects).SelectMany(x=>eventLocations[x.InstanceId])
                .Where(x=>x.MapIcon!=FieldEvent.Defend || FieldEvent.SimpleDefense(x.Rule,x.ReqEventItem.RowId,
                    x.TurnInEventItem.RowId,x.EventItem.RowId,x.RequiredQuest.RowId))
                .Select(x=>new FieldEvent((ushort)x.RowId,x.ClassJobLevel,x.ClassJobLevelMax,600,0,250,false,
                    FieldEvent.CombatIcon(x.MapIcon,x.Icon))).ToArray();
            foreach(var (lv,_,blue) in group)
                Check(possible.Any(ev=>double.IsFinite(ev.Score(lv)) && (!blue || ev.ForBlue(lv,false))),
                    $"eligible FATE in {group.Key} at level {lv}, blue={blue}");
        }
        Console.WriteLine($"Chinese client sheets checked · {_checks} assertions");
#if NAVMESH_DATA
        if(meshDirectory != null) MeshCheck(gd, camps.Distinct(), new(meshDirectory));
#endif
    }
}
#endif
