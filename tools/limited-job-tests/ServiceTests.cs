using AutoLevel.LimitedJobs;
using GatherBuddy.Vulcan.Vendors;
using Tasks=GatherBuddy.Crafting.CraftingTasks;

internal static partial class Tests {
    private static void VendorFlow() {
        var f=Start(10);
        bool owned=false;
        LimitedVendor Make(FakeManager g) => new(g,One,(shop,id)=>shop==262200 && id==Hat.Id,id=>owned,_=>{});
        ServiceResult Tick(LimitedVendor v) => v.Poll(f,()=>false,()=>null);
        var config=global::GatherBuddy.GatherBuddy.Config;
        var route=(global::GatherBuddy.RouteOptions)config.AutoGatherConfig!;
        foreach(var original in new[]{false,true}) {
            route.ForceWalking=original;
            var g=new FakeManager();
            var v=Make(g);
            Check(Tick(v).State==ServiceState.Waiting && g.GroundAtStart==true && route.ForceWalking,
                "no flight when starting a merchant order");
            g.RunningListId=null;
            owned=true;
            Check(Tick(v).State==ServiceState.Finished && g.GroundAtCleanup==original && route.ForceWalking==original,
                "restore flight preference before saving the cleaned list");
            owned=false;
        }
        route.ForceWalking=false;
        {
            var g=new FakeManager {Scenario="throw"};
            var v=Make(g);
            try { Tick(v); Check(false,"start must fail"); }
            catch(System.Reflection.TargetInvocationException) { Check(!route.ForceWalking,"throw restores flight preference"); }
            v.Cancel();
            config.AutoGatherConfig=new object();
            g=new FakeManager();
            v=Make(g);
            Check(Tick(v).State==ServiceState.Failed && g.Starts==0,"no flight fallback on unsupported vendor options");
            v.Cancel();
            config.AutoGatherConfig=route;
        }
        {
            var g=new FakeManager();
            var v=Make(g);
            Tick(v);
            var different=new global::GatherBuddy.RouteOptions { ForceWalking=true };
            config.AutoGatherConfig=different;
            v.Cancel();
            Check(!route.ForceWalking && different.ForceWalking,"do not overwrite reloaded vendor configuration");
            config.AutoGatherConfig=route;
            foreach (var away in new[]{f with {Flying=true}, f with {Diving=true}, f with {Mounted=true}}) {
                g=new FakeManager();
                v=Make(g);
                Check(v.Poll(away,()=>false,()=>null).State==ServiceState.Failed &&
                    g.Inits==0 && !route.ForceWalking,"only start ground orders while dismounted and on land");
            }
        }
        foreach(var issue in new[]{"extra","no-route","currency","disabled","repeated","switch","other","expensive",
            "moved","lost","npc","rejected","quest","owned"}) {
            var g=new FakeManager{Scenario=issue};
            var v=Make(g); owned=issue=="owned";
            Check(v.Begin()==null && Tick(v).State==ServiceState.Failed && g.Starts==0,"vendor preflight "+issue);
            v.Cancel();
            Check(g.Deletes==1 && g.Stops==0 && !v.PendingCleanup,"discard own quote "+issue);
            owned=false;
        }
        {
            var g=new FakeManager();
            var v=Make(g);
            VendorAutomationRequirements.IsAvailable=false;
            Check(v.Begin()!=null && g.Inits==0,"missing search");
            VendorAutomationRequirements.IsAvailable=true;
            g.RunningListId=Guid.NewGuid();
            Check(v.Begin()!=null && g.Inits==0,"busy foreign list");
            v.Cancel();
            Check(g.Stops==0 && g.Deletes==0,"untouched");
        }
        {
            var g=new FakeManager();
            var v=Make(g);
            VendorNpcLocationCache.IsInitialized=false;
            Check(v.Begin()==null && Tick(v).State==ServiceState.Waiting && FakeManager.Caches>0 && g.Inits==0,"wait location cache");
            Check(v.Poll(f with {Now=f.Now+46000},()=>false,()=>null).State==ServiceState.Failed,"cache timeout");
            VendorNpcLocationCache.IsInitialized=true;
            Check(v.Poll(f,()=>false,()=>"changed").State==ServiceState.Failed && g.Starts==0,"recheck before buy");
        }
        {
            var g=new FakeManager();
            var v=Make(g);
            Check(v.Begin()==null && Tick(v).State==ServiceState.Waiting && g.Starts==1 && g.Quantity==1,"one item");
            Check(Tick(v).State==ServiceState.Waiting && g.Starts==1,"poll only");
            g.RunningListId=null;
            Check(Tick(v).State==ServiceState.Waiting && g.Deletes==0,"wait for bag");
            owned=true;
            Check(Tick(v).State==ServiceState.Finished && g.Deletes==1 && g.Starts==1,"received and cleaned");
            owned=false;
        }
        {
            var g=new FakeManager();
            var v=Make(g);
            Tick(v);
            Check(v.Poll(f with {Now=f.Now+85000,Zone=129},()=>false,()=>null).State==ServiceState.Waiting,"travelling");
            Check(v.Poll(f with {Now=f.Now+110000,Zone=129},()=>false,()=>null).State==ServiceState.Waiting,"zone resets vendor timeout");
            Check(v.Poll(f with {Now=f.Now+175000,Zone=129},()=>false,()=>null).State==ServiceState.Failed,"merchant stalled");
            v.Cancel();
            Check(g.Starts==1 && g.Stops==1 && g.Deletes==1,"no retries on stall");
        }
        foreach(var race in new[]{"race","takeover","cancel","unfilled"}) {
            var g=new FakeManager {Scenario=race};
            var v=Make(g);
            var result=Tick(v);
            if(race=="takeover") {g.RunningListId=Guid.NewGuid(); result=Tick(v);}
            if(race=="unfilled") {
                g.RunningListId=null;
                Tick(v);
                result=v.Poll(f with {Now=f.Now+6000},()=>false,()=>null);
            }
            v.Cancel();
            Check(!route.ForceWalking,"always restore routing on "+race);
            Check(g.Stops==(race=="cancel"?1:0) && g.Starts==1,"no foreign stop "+race);
            Check(race=="cancel" || result.State==ServiceState.Failed,"stop on transfer/loss "+race);
            if(g.IsBusy) {
                Check(v.PendingCleanup && g.Deletes==0,"defer "+race);
                g.RunningListId=null;
            }
            Check(v.Cleanup() && g.Deletes==1,"clean temp "+race);
        }
    }

    private static void RepairFlow() {
        var f=Start(10);
        string? popup=null;
        FieldRepair Make(bool self=false) => new(typeof(Tasks).Assembly,self,false,864,f.Zone,f.Now,()=>popup,_=>{});
        foreach(var self in new[]{false,true}) {
            var r=Make(self);
            Check(r.Begin(self?[]:["missing","npc"])==null,"begin repair");
            ServiceResult result=default;
            for(int n=0;n<16;++n) {
                popup=Tasks.Execution==1 ? (self?"要修理当前所有装备吗？":"要修理下列装备吗？ 费用：864"):null;
                result=r.Poll(f with {Now=f.Now+300*n,Wear=Tasks.Execution<2?Low:f.Wear});
                if(result.State!=ServiceState.Waiting) break;
            }
            Check(result.State==ServiceState.Finished && Tasks.Execution==2 &&
                Tasks.Calls.SequenceEqual(self?["open","dark","dark","close","wait"]:
                new string[]{"move","move","npc","menu","gil","gil","close","wait"}),"repair sequence "+self);
        }
        popup=null;
        {
            var r=Make();
            Check(r.Begin([])!=null,"no repair NPC");
            Tasks._navigator="other";
            Check(r.Begin(["npc"])!=null,"GBR in use");
            Tasks._navigator=null;
            r.Begin(["npc"]); r.Poll(f);
            Tasks._navigator="other";
            Check(r.Poll(f).State==ServiceState.Failed,"navigation changed");
            r.Cancel();
            Check(Tasks._navigator is "other" && !Tasks.Calls.Contains("cancel"),"protect foreign repair");
            Tasks._navigator=null;
            r.Begin(["npc"]); r.Poll(f); r.Cancel();
            Check(Tasks._navigator==null && Tasks.Calls.SequenceEqual(["cancel"]),"cancel my repair");
        }
        {
            var r=Make(true);
            r.Begin([]); r.Poll(f); r.Poll(f);
            popup="是否接受交易？";
            Check(r.Poll(f).State==ServiceState.Failed && Tasks.Execution==1,"unrelated modal");
            popup=null;
            Check(r.Poll(f with {Zone=137}).State==ServiceState.Failed,"unexpected map change");
        }
        {
            // 已请求付款后耐久恢复：无论确认框是否还在都不再点击，直接收尾，避免重复付款。
            popup=null;
            var r=Make(false);
            Check(r.Begin(["npc"])==null && r.Phase==RepairPhase.Navigate,"repair phase navigate");
            ServiceResult result=default;
            for(int n=0;n<10 && Tasks.Execution==0;++n) {
                popup=Tasks.Execution==1 ? "要修理下列装备吗？ 费用：\uE049864" : null;
                result=r.Poll(f with {Now=f.Now+300*n,Wear=Low});
            }
            popup="要修理下列装备吗？ 费用：\uE049864";
            Check(Tasks.Execution==1 && r.Phase==RepairPhase.Pay && result.State==ServiceState.Waiting,"repair phase pay");
            r.Cancel();
            result=default;
            for(int n=0;n<10;++n) {
                popup=r.Phase==RepairPhase.Pay ? "要修理下列装备吗？ 费用：\uE049864" : null;
                result=r.Poll(f with {Now=f.Now+3000+300*n,Wear=f.Wear});
                if(result.State!=ServiceState.Waiting) break;
            }
            Check(result.State==ServiceState.Finished && Tasks.Execution==1 && r.Phase==RepairPhase.Done,
                "no second payment after wear restored");
            popup=null;
        }
    }
}
