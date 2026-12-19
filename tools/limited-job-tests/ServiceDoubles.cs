// 在独立测试程序集模拟 GBR 对外接口，不实例化游戏或真实插件。
namespace GatherBuddy {
    internal static class GatherBuddy {
        public static Settings Config { get; } = new();
    }
    internal sealed class Settings {
        public object? AutoGatherConfig { get; set; } = new RouteOptions();
    }
    internal sealed class RouteOptions {
        public bool ForceWalking { get; set; }
    }
}
namespace GatherBuddy.Vulcan.Vendors {
    internal static class VendorAutomationRequirements { public static bool IsAvailable {get; set;} = true; }
    internal static class VendorShopResolver { public static bool IsInitialized {get; set;} = true; }
    internal static class VendorNpcLocationCache { public static bool IsInitialized {get; set;} = true; }
    internal sealed record PurchaseRow(uint ItemId, uint TargetQuantity, bool Enabled = true, uint CurrencyItemId = 1,
        string ShopType="GilShop",uint Cost=283);
    internal sealed class Order {
        public Guid Id {get;} = Guid.NewGuid();
        public List<PurchaseRow> Entries {get;} = [];
    }
    internal sealed class FakeManager {
        public readonly record struct VendorTargetRequest(uint ItemId, uint TargetQuantity);
        public readonly Order Order = new();
        public Guid? RunningListId { get; set; }
        public bool IsBusy => RunningListId != null;
        public string Scenario = "ok";
        public int Starts, Stops, Deletes, Inits;
        public bool? GroundAtStart, GroundAtCleanup;
        private static bool? Ground =>
            (global::GatherBuddy.GatherBuddy.Config.AutoGatherConfig as RouteOptions)?.ForceWalking;
        public static int Caches;
        public uint Quantity = 1;
        private static void EnsureVendorCachesAvailable() { ++Caches; }
        public Order CreateList(string name,bool select) {
            if(select) throw new InvalidOperationException();
            ++Inits;
            return Order;
        }
        public int TrySetTargets(Guid id, IReadOnlyList<VendorTargetRequest> requests, bool select, bool open, bool announce) {
            if(select||open||announce||id!=Order.Id) throw new InvalidOperationException();
            if(Scenario=="no-route") return 0;
            foreach(var r in requests) {
                Quantity=r.TargetQuantity;
                Order.Entries.Add(new(Scenario=="switch"?1:r.ItemId,Scenario=="extra"?2:r.TargetQuantity,
                    Scenario!="disabled",Scenario=="currency"?2u:1u,Scenario=="other"?"GrandCompany":"GilShop",Scenario=="expensive"?284u:283u));
            }
            if(Scenario=="repeated") Order.Entries.Add(Order.Entries[0]);
            return requests.Count;
        }
        public bool TryResolveLiveEntry(PurchaseRow row,out object live,out object vendor,out object? location) {
            live=Scenario=="moved" ? row with {Cost=500} : row;
            vendor=new {NpcId=5u,ShopId=Scenario=="quest"?263299u:262200u,MenuShopType="GilShop"};
            location=Scenario=="lost" ? null : new {NpcId=Scenario=="npc"?2u:5u,TerritoryId=130u};
            return Scenario!="rejected";
        }
        public string Start(Guid? id,object? constraints) {
            if(id!=Order.Id || constraints!=null) throw new InvalidOperationException();
            ++Starts;
            GroundAtStart=Ground;
            if(Scenario=="throw") throw new InvalidOperationException("start failed");
            if(Scenario=="race") { RunningListId=Guid.NewGuid(); return "AlreadyRunning"; }
            RunningListId=id;
            return "Started";
        }
        public void Stop() {
            if(RunningListId!=Order.Id)throw new InvalidOperationException("foreign stop");
            ++Stops; RunningListId=null;
        }
        public bool DeleteList(Guid id) {
            if(IsBusy || id!=Order.Id) throw new InvalidOperationException("foreign delete");
            GroundAtCleanup=Ground;
            ++Deletes; return true;
        }
    }
}

namespace GatherBuddy.Crafting {
    internal static class CraftingTasks {
        public static object? _navigator;
        public static readonly List<string> Calls = [];
        public static int Execution;
        public static int Attempts;
        public static void ResetRepairState() { Calls.Clear(); Execution=Attempts=0; }
        public static void StopNavigation() { Calls.Add("cancel"); _navigator=null; }
        public static string TaskNavigateToRepairNPC(object npc) {
            if(_navigator==null) { _navigator=npc; ++Attempts; return "Retry"; }
            _navigator=null; Calls.Add("move");
            return npc.ToString()=="missing" ? "Abort" : "Done";
        }
        public static string TaskInteractWithRepairNPC(){Calls.Add("npc");return "Done";}
        public static string TaskSelectRepairFromMenu(){Calls.Add("menu");return "Done";}
        public static string TaskOpenRepairWindow(){ Calls.Add("open");return "Done"; }
        public static string TaskExecuteRepair(bool self){Calls.Add(self?"dark":"gil");return ++Execution==1?"Retry":"Done";}
        public static string TaskCloseRepairWindow(){ Calls.Add("close");return "Done"; }
        public static string TaskWaitForRepairAutoClose(){ Calls.Add("wait");return "Done"; }
    }
}
