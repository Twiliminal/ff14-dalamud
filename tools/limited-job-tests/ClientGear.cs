#if GAME_DATA
using AutoLevel.LimitedJobs;
using Lumina;
using Lumina.Excel.Sheets;

internal static partial class Tests {
    private static void GearSheets(GameData gd) {
        var items = gd.GetExcelSheet<Item>() ?? throw new InvalidDataException("Item");
        var shops = gd.GetSubrowExcelSheet<GilShopItem>() ?? throw new InvalidDataException("GilShopItem");
        var prices = gd.GetExcelSheet<ItemRepairPrice>() ?? throw new InvalidDataException("ItemRepairPrice");
        var available = new HashSet<uint>();
        foreach (var shop in shops)
            foreach (var row in shop)
                if (row.Item.RowId != 0 && BattleGearSheet.StandardRow(row, row.Item.RowId))
                    available.Add(row.Item.RowId);
        var quests = gd.GetExcelSheet<Quest>() ?? throw new InvalidDataException("Quest");
        foreach (var (quest, axe, shield, chest) in new (uint,uint,uint,uint)[] {
            (71026,47470,47472,52649), (71027,50732,50733,0), (71028,50734,50735,0),
            (71029,50736,50737,0), (71030,50738,50739,52650), (71032,50740,50741,52651) }) {
            var rewards=new HashSet<uint>();
            foreach(var r in quests.GetRow(quest).Reward) if(r.RowId>0) rewards.Add(r.RowId);
            Check(rewards.Contains(axe) && rewards.Contains(shield),$"quest weapon or shield {quest}");
            if(chest!=0) Check(rewards.Contains(chest),$"quest coffer {quest}");
            if (quest != 71026) {
                int level=quest switch {71027=>5,71028=>16,71029=>22,71030=>30,71032=>40,_=>-1};
                Check(items.GetRow(axe).LevelEquip==level && items.GetRow(shield).LevelEquip==level,
                    $"job reward equip level {quest}");
            }
        }
        // 箱子内含物按公开清单列出，在本地客户端查基础属性和商店价格。
        foreach (var (level, ids, value) in new (int,uint[],int)[] {
            (1,[50727,50728,50729,50730,50731],0),
            (30,[2753,3100,3597,3367,3827],12854), (40,[2810,3147,3625,3408,3851],18090) }) {
            int cost = 0;
            for(int i=0;i<ids.Length;i++) {
                int slot=GearPolicy.Slots[i];
                var item=items.GetRow(ids[i]);
                Check(BattleGearSheet.Fits(item,43,slot) && item.LevelEquip<=level && item.DefensePhys>0,
                    $"reward usable {item.RowId} {item.Name} {slot}");
                if(level==1) Check(GearPolicy.Starter(item.RowId,slot,43) && !GearPolicy.Starter(item.RowId,slot,36),
                    "starter "+item.RowId);
                else cost+=checked((int)item.PriceMid);
            }
            Check(cost==value,$"avoided price at {level} = {cost}");
            Console.WriteLine($"BST Lv{level} owned kit=0, avoided={cost}");
        }
        foreach(uint job in new uint[]{43,36}) {
            var samples = new List<Gap>();
            int candidates = 0;
            foreach (int slot in GearPolicy.Slots) {
                var catalog = new List<Armor>();
                foreach (uint id in GearPolicy.SurvivalIds(job,slot)) {
                    var item = items.GetRow(id);
                    Check(available.Contains(id) && BattleGearSheet.Ordinary(item,slot,job,item.LevelEquip) &&
                        !BattleGearSheet.Ordinary(item,slot,job,item.LevelEquip-1), $"regular gil NPC and minimum level {job}/{slot}/{id}");
                    catalog.Add(BattleGearSheet.Read(item,slot,job));
                }
                candidates += catalog.Count;
                Check(catalog.Count>0 && catalog.Select(x=>x.Id).Distinct().Count()==catalog.Count,
                    $"distinct survival catalog {job}/{slot}");
                for (int level=1;level<LimitedPlan.Cap(job);level++) {
                    var legal = catalog.Where(x => x.Level<=level).ToList();
                    var offer = GearPolicy.SurvivalUpgrade(legal,null,[]);
                    if (legal.Count==0) {
                        Check(offer==null, $"never buy above player level {job}/{slot}/{level}");
                        continue;
                    }
                    var enough = legal.Where(x => x.Defense*4 >= legal.Max(y=>y.Defense)*3);
                    Check(offer is { } chosen && chosen.Cost==enough.Min(x=>x.Cost) && chosen.Level<=level &&
                        GearPolicy.SurvivalUpgrade(legal,chosen,[])==null && GearPolicy.SurvivalUpgrade(legal,null,[chosen])==null,
                        $"cheapest sufficient NPC armor, no duplicate {job}/{slot}/{level}");
                    if (job==43 && level==32) {
                        var worn=BattleGearSheet.Read(items.GetRow((uint)(50727+Array.IndexOf(GearPolicy.Slots,slot))),slot,job);
                        if (GearPolicy.SurvivalUpgrade(legal,worn,[]) is { } better) samples.Add(new(better,1));
                        var free=BattleGearSheet.Read(items.GetRow(new uint[]{2753,3100,3597,3367,3827}[Array.IndexOf(GearPolicy.Slots,slot)]),slot,job);
                        Check(GearPolicy.SurvivalUpgrade(legal,worn,[free])==null &&
                            GearPolicy.SurvivalUpgrade(legal,free,[])==null,$"use free Lv30 kit, no shop purchase {slot}");
                    }
                }
            }
            Console.WriteLine($"job {job} verified regular NPC survival catalog {candidates} items");
            if (job==43) {
                var bill=GearPolicy.Cheapest(samples,3);
                Check(samples.Count==5 && bill.Lines.Length==1 && bill.Price==844 && bill.Lines[0].Offer.Id==3345,
                    "BST 32 from full starter equipment upgrades only one slot above legacy 500");
                if (bill.Lines.Length>0) Console.WriteLine($"BST Lv32 from starter set: {bill.Lines[0].Offer.Name} at {bill.Price} gil");
            }
            var ids=GearPolicy.EmergencyIds(job);
            var offers=new List<Gap>();
            for(int i=0;i<ids.Length;i++) {
                int slot=GearPolicy.Slots[i];
                var item=items.GetRow(ids[i]);
                Check(BattleGearSheet.Ordinary(item,slot,job,item.LevelEquip) &&
                    !BattleGearSheet.Ordinary(item,slot,job,item.LevelEquip-1),$"level check {item.Name}");
                Check(available.Contains(item.RowId) && item.EquipRestriction.RowId==1,$"ordinary NPC {item.RowId}");
                var offer=BattleGearSheet.Read(item,slot,job);
                Check(GearPolicy.Need(offer,false,false) && !GearPolicy.Need(offer,true,false) &&
                    !GearPolicy.Need(offer,false,true),$"ownership {item.RowId}");
                offers.Add(new(offer,1));
            }
            for(int mask=0;mask<32;mask++) {
                var gaps=offers.Where((_,i)=>(mask & (1<<i))==0).ToArray();
                var bill=GearPolicy.Cheapest(gaps,3);
                Check(mask==31?bill.Lines.Length==0 : bill.Lines.Length==1 && bill.Price==gaps.Min(x=>x.Offer.Cost),
                    $"only one missing {mask} {job}");
            }
            Console.WriteLine($"job {job} emergency price range {offers.Min(x=>x.Offer.Cost)}–{offers.Max(x=>x.Offer.Cost)}");
        }
        foreach (uint axe in new uint[]{47470,50732,50734,50736,50738,50740}) {
            var weapon=items.GetRow(axe);
            Check(BattleGearSheet.Fits(weapon,43,0) && !BattleGearSheet.Fits(weapon,36,0), $"axe {axe}");
            var shield = items.GetRow(axe == 47470 ? 47472 : axe+1);
            Check(BattleGearSheet.Fits(shield,43,1) && !BattleGearSheet.Fits(shield,36,1),$"shield {shield.Name} #{shield.RowId} {shield.Block}/{shield.BlockRate}");
            if(axe>47470) Check(!available.Contains(axe) && !available.Contains(shield.RowId),$"quest gear excluded {axe}");
        }
        // 两件砂轮机均为副手，使用国服实际价格和作业精度回放生产补装。
        var wheels = new List<AutoLevel.GearShop.Opt>();
        foreach (uint id in new uint[]{19583,19520}) {
            var item=items.GetRow(id);
            Check(item.ClassJobCategory.Value.GSM && item.EquipSlotCategory.Value.OffHand>0,"goldsmith wheel "+id);
            wheels.Add(new(id,1,BattleGearSheet.Stat(item,70,false)-123,0,item.PriceMid));
        }
        Check(wheels.Sum(x=>x.Price)==68256 && wheels.Sum(x=>x.GainG)==390,"unfiltered wheel order");
        foreach (long limit in new long[]{40000,70000}) {
            var result=AutoLevel.GearShop.PickCraft(wheels,1296,1899,limit,3);
            Check(result.Total==39744 && result.Items.Count==1 && result.Projected==1531,"one offhand "+limit);
        }
        Check(!BattleGearSheet.Fits(items.GetRow(22746),36,0),"never replace cane");
        Check(Wear.Estimate(12000, prices.GetRow(40).Unknown0)*12 == 864,"40 repair");
        Check(Wear.Estimate(12000, prices.GetRow(70).Unknown0)*11 == 3300,"70 repair");
    }
}
#endif
