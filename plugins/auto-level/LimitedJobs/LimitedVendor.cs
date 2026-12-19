using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

// 每次只创建一张不激活的临时清单。按 GUID 跟踪，不接管现有的自动采购。
internal sealed class LimitedVendor(object manager, Basket basket, Func<uint,uint,bool> sells,
    Func<uint,bool> have, Action<string> note) {
    internal object Manager => manager;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private readonly Type _type = manager.GetType();
    private Guid _id;
    private long _wait, _settle, _progress;
    private uint _zone;
    private long _gil;
    private Vector3 _position;
    private bool _started;
    private static object? Get(object o, string member) => (o.GetType().GetProperty(member) ??
        throw new MissingMemberException(o.GetType().Name, member)).GetValue(o);
    private static uint Number(object o, string member) => Get(o, member) is uint n ? n : throw new InvalidCastException(member);
    private bool Busy => Get(manager, "IsBusy") is not false;
    public bool OwnsRoute => _started && Busy && Own;
    private bool Own => _id != Guid.Empty && Get(manager, "RunningListId") is Guid id && id == _id;
    private bool Ready(string type,string prop) =>
        _type.Assembly.GetType("GatherBuddy.Vulcan.Vendors." + type)?.GetProperty(prop,Static)?.GetValue(null) is true;
    // GBR 的 ForceWalking 只禁止商人导航选择飞行路线。不要切换游戏的走跑模式。
    // 报价及删单都会保存 GBR 配置，所以只在临时清单执行期间借用，恢复后再删单。
    private Action? _restoreRoute;
    private static object? RouteOptions(Assembly assembly) {
        var config = assembly.GetType("GatherBuddy.GatherBuddy")?.GetProperty("Config", Static)?.GetValue(null);
        return config?.GetType().GetProperty("AutoGatherConfig")?.GetValue(config);
    }
    private bool UseGroundRoute() {
        var options = RouteOptions(_type.Assembly);
        var flag = options?.GetType().GetProperty("ForceWalking");
        if (flag?.PropertyType != typeof(bool) || !flag.CanRead || !flag.CanWrite ||
            flag.GetValue(options) is not bool original) return false;
        if (original) return true;
        _restoreRoute = () => {
            if (flag.GetValue(options) is true) flag.SetValue(options, false);
        };
        flag.SetValue(options, true);
        return flag.GetValue(options) is true;
    }
    private void RestoreRoute() {
        _restoreRoute?.Invoke();
        _restoreRoute = null;
    }

    public bool PendingCleanup => _id != Guid.Empty;
    public string? Begin() {
        if (Busy) return "GBR 正在处理其他采购";
        if (!Ready("VendorAutomationRequirements","IsAvailable")) return "自动买装需要 Allagan Tools 或 Allagan Item Search";
        if (_type.GetMethod("EnsureVendorCachesAvailable",Static) == null) return "GBR 商店数据接口不兼容";
        if (_type.GetMethod("TryResolveLiveEntry") == null || _type.GetMethod("DeleteList") == null ||
            _type.GetMethod("Stop", Type.EmptyTypes) == null || _type.GetProperty("RunningListId") == null)
            return "GBR 采购接口不兼容";
        return null;
    }

    private static bool Matches(object row, Armor item) => Number(row,"ItemId") == item.Id &&
        Number(row,"CurrencyItemId") == 1 && Get(row,"ShopType")?.ToString() == "GilShop" &&
        Number(row,"Cost") == item.Cost && item.Cost > 0;
    private bool Validate(object created) {
        var expected = basket.Lines.ToDictionary(x => x.Offer.Id, x => x.Offer);
        foreach (object row in (IEnumerable)Get(created,"Entries")!) {
            if (!expected.Remove(Number(row,"ItemId"), out var item) || !Matches(row,item) ||
                Get(row,"Enabled") is not true || Number(row,"TargetQuantity") != 1 || have(item.Id)) return false;
            object?[] args = [row,null,null,null];
            if (_type.GetMethod("TryResolveLiveEntry")!.Invoke(manager,args) is not true ||
                args[1] is not { } live || args[2] is not { } npc || args[3] is not { } location ||
                !Matches(live,item) || Number(location,"TerritoryId")==0 ||
                Number(npc,"NpcId")!=Number(location,"NpcId") || Get(npc,"MenuShopType")?.ToString()!="GilShop" ||
                !sells(Number(npc,"ShopId"),item.Id)) return false;
        }
        return expected.Count == 0;
    }

    private string? Start() {
        var request = _type.GetNestedType("VendorTargetRequest")!;
        var ctor = request.GetConstructor([typeof(uint),typeof(uint)])!;
        var requests = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(request))!;
        foreach (var l in basket.Lines) requests.Add(ctor.Invoke([l.Offer.Id,1u]));
        var created = _type.GetMethod("CreateList")!.Invoke(manager,["设限特职临时补装",false])!;
        _id = (Guid)Get(created,"Id")!;
        if (_id == Guid.Empty) return "采购清单编号无效";
        var count = _type.GetMethod("TrySetTargets")!.Invoke(manager,[_id, requests, false, false, false]);
        if (count is not int n || n != requests.Count || !Validate(created)) return "商店、价格、库存或路线变更，未下单";
        if (Busy) return "GBR 的其他采购已开始";
        if (!UseGroundRoute()) return "GBR 不支持地面采购，本次未下单";
        var result = _type.GetMethod("Start")!.Invoke(manager,[_id,null])?.ToString();
        if (result != "Started") return $"未能启动本次购买（{result}）";
        _started = true;
        note($"地面采购 {string.Join("、",basket.Lines.Select(x=>x.Offer.Name))}，总价 {basket.Price:N0} 金币");
        return null;
    }

    public ServiceResult Poll(FieldState f, Func<bool> menu, Func<string?> recheck) {
        bool navigating = false;
        try {
            var result = PollOrder(f, menu, recheck);
            navigating = result.State == ServiceState.Waiting && _started && Busy && Own;
            return result;
        } finally {
            if (!navigating) RestoreRoute();
        }
    }

    private ServiceResult PollOrder(FieldState f, Func<bool> menu, Func<string?> recheck) {
        static ServiceResult Wait(string text) => new(ServiceState.Waiting,text);
        static ServiceResult Fail(string text) => new(ServiceState.Failed,text);
        if (!_started) {
            if (Busy || menu() || f.Busy || f.Casting || f.Mounted || f.Flying || f.Diving)
                return Fail("角色未落地或商店正被占用，未购买");
            if (_wait == 0) _wait = f.Now;
            if (f.Now - _wait > 45000) return Fail("GBR 商店或路线数据加载超时");
            if (!Ready("VendorShopResolver","IsInitialized") || !Ready("VendorNpcLocationCache","IsInitialized")) {
                _type.GetMethod("EnsureVendorCachesAvailable",Static)!.Invoke(null,null);
                return Wait("正在核对商店和 NPC 路线");
            }
            if (recheck() is { } reason) return Fail(reason);
            if (Start() is { } issue) return Fail(issue);
        }
        if (Busy) {
            if (!Own && Get(manager,"RunningListId") is Guid) return Fail("其他采购已接管，停止练级");
            if (_progress == 0 || f.Zone != _zone || Vector3.DistanceSquared(f.Position, _position) > 9 ||
                f.Wear.Gil != _gil || f.Casting) {
                _progress = f.Now;
                _zone = f.Zone;
                _position = f.Position;
                _gil = f.Wear.Gil;
            } else if (f.Now - _progress >= 90000) {
                return Fail("采购 90 秒没有进展，请检查传送和商店路线，不会重复下单");
            }
            return Wait($"正在购买 {basket.Lines.Length} 件防具 · {basket.Price:N0} 金币");
        }
        RestoreRoute();
        if (_settle == 0) _settle = f.Now;
        foreach (var l in basket.Lines)
            if (!have(l.Offer.Id)) return f.Now-_settle < 5000 ? Wait("等待防具入库") :
                Fail($"{l.Offer.Name} 未入库，请检查商人路线，不会重复购买");
        if (menu() || f.Busy || f.Casting || f.Flying)
            return f.Now-_settle < 20000 ? Wait("等待离开商店") : Fail("商店未关闭，请检查角色");
        if (!Cleanup()) return Fail("请检查 GBR 临时补装清单");
        return new(ServiceState.Finished,"防具已入库，正在换装");
    }

    public bool Cleanup() {
        if (_id == Guid.Empty) return true;
        if (Busy || Own) return false;
        RestoreRoute();
        if (_type.GetMethod("DeleteList")!.Invoke(manager,[_id]) is not true) return false;
        _id = Guid.Empty;
        return true;
    }
    public void Cancel() {
        RestoreRoute();
        if (Own) _type.GetMethod("Stop", Type.EmptyTypes)!.Invoke(manager,null);
        Cleanup();
    }
}
