using System;
using System.Linq;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

internal sealed partial class LimitedSession {
    private IFieldSupply? _supply => _game as IFieldSupply;
    private readonly PurchaseBudget _budget;
    internal int Remaining => _budget.Left;
    internal bool Servicing { get; private set; }
    private readonly FieldStrain _strain = new();
    private bool _checkedEmergency;
    // 低血量时查过空位也不影响倒地复查。每个职业每次练级只允许一笔采购。
    private bool _purchasePlaced, _retryAfterDeaths;
    internal bool DeathGearPending { get; private set; }

    internal void QueueDeathReview(FieldState f) {
        if (!Running || Trial || !_options.Gear || _purchasePlaced) return;
        if (Job == LimitedPlan.Blu) {
            _cautiousUntil = f.Now + 600000;
            RetireSea("近期连续倒地，先复查装备");
        }
        DeathGearPending = true;
        _gearLevel = 0;
    }
    private int _nextOwned;
    private readonly WearTrend _wearTrend = new();
    internal int? BeforeRepair => _wearTrend.Left;
    private const long CalmMs = 2000;
    private long _serviceAt, _noWearSince, _calmSince;
    private bool _serviceWait, _serviceResume;
    private bool _warnedWear;
    private int _serviceFailures;
    // 采购被战斗或倒地打断：_buyWait 等稳定脱战后核对背包；_buyRetry 表示确认未成交、准备重新报价。
    private bool _buyWait, _buyRetry;
    private int _buyBreaks;
    private const int MaxBuyBreaks = 3;
    // 换装失败（被占用、未生效、买到的防具没穿上）先间隔重试，仍不行就保留现有装备继续练级。
    private int _equipTries;
    private const int MaxEquipTries = 3;
    private const long EquipRetryMs = 3000;
    private long _supplyStill, _nextRepair;
    private uint _supplyZone;
    private Vector3 _supplyAnchor;
    // 补给可以短时经过水下。没有开启返回的单轮仍保留原有上限。
    private long _divingSince;
    private const long DiveLimitMs = 120000;
    private Basket? _order;
    private Camp? _return;

    private bool Calm(FieldState f) => _calmSince != 0 && f.Now - _calmSince >= CalmMs;

    private Camp FieldCamp(FieldState f) => Job == LimitedPlan.Bst ? BeastDestination(f) :
        DeepRoute(f) ? LimitedPlan.Tempest : BlueDestination(f);

    private bool CanReturn(FieldState f) => TravelAvailable && _game.Unlocked(FieldCamp(f).Aetheryte);

    private bool CheckWear(FieldState f) {
        var w = f.Wear;
        _wearTrend.Observe(w, Rounds, _options.Threshold);
        if (w.Raw < 0) {
            _nav.Cancel();
            if (_noWearSince == 0) _noWearSince = f.Now;
            Status = "等待装备和耐久数据";
            if (f.Now - _noWearSince > 5000) {
                // 耐久数据暂不可用（换装、读图延迟）：提示一次后继续等，数据恢复后照常检查。
                if (!_warnedWear) { _warnedWear = true; _game.Note("暂时无法读取装备耐久，继续练级并在可读后检查"); }
                _noWearSince = f.Now;
            }
            return true;
        }
        _noWearSince = 0;
        _warnedWear = false;
        if (_buyWait || _buyRetry) return false;
        if (_serviceResume) {
            // 已请求付款的修理被战斗打断：不重新下单，稳定脱战后只继续确认或收尾。
            if (!Calm(f)) {
                if (_enemy != 0) return false;
                Status = "已脱战，确认稳定后继续修理";
                return true;
            }
            _serviceResume = false;
            Servicing = true;
            _serviceAt = f.Now;
            Status = "继续完成修理确认";
            _game.Note(Status);
            return true;
        }
        if (!w.Low(_options.Threshold)) {
            _nextRepair = _serviceFailures = 0;
            _serviceWait = false;
            return false;
        }
        if (f.Now < _nextRepair && !_serviceResume) {
            if (_enemy != 0) return false;
            Status = "等待修理条件恢复，稍后重新核对耐久";
            return true;
        }
        if (_serviceWait) {
            if (!Calm(f)) {
                if (_enemy != 0) return false;
                Status = "已脱战，确认稳定后继续修理";
                return true;
            }
            _serviceWait = false;
        }
        if (_nav.Owned) { _nav.Cancel(); return true; }
        if (_fate != 0) EndFate(f, false);
        ClearTarget();
        if (!_options.Repair || Trial || _supply == null) {
            Stop($"{w.Slot}耐久 {w.Percent}%，请修理后再开始");
            return true;
        }
        if (Dismount(f)) return true;
        Servicing = true;
        _serviceAt = f.Now;
        Status = $"{w.Slot}耐久 {w.Percent}%，开始修理";
        _game.Note(Status);
        if (_supply.Repair(f, CanReturn(f)) is { } error) {
            if (AutoReturn) DeferService(f,error,false);
            else Stop(error);
        }
        return true;
    }

    private bool OwnedDue(FieldState f) => _gearLevel == 0 || f.Level >= _nextOwned;

    private bool PrepareEquipment(FieldState f, bool beforeRepair = false) {
        if (_buyWait || _buyRetry) return false;
        bool buy = _options.Buy && !Trial && Remaining > 0;
        bool emergency = !beforeRepair && !_purchasePlaced && (DeathGearPending || _strain.Recheck && !_checkedEmergency);
        if ((_options.Gear || buy) && (OwnedDue(f) || emergency)) {
            if (_nav.Owned) { _nav.Cancel(); return true; }
            if (Dismount(f)) return true;
            Status = "优先使用身上、背包和兵装库的装备";
            var result = _game.Upgrade(f.Now, Job);
            if (result == EquipResult.Pending) return true;
            if (result == EquipResult.Blocked) {
                RetryEquipment(f, _game.GearNote ?? "换装未确认");
                return true;
            }
            if (_order != null) {
                foreach (var line in _order.Lines) {
                    if (_supply?.Equipped(line.Offer) == true) continue;
                    RetryEquipment(f, $"未穿上{line.Offer.Name}");
                    return true;
                }
                _game.Note("已穿上应急防具");
                _order = null;
            }
            _equipTries = 0;
            _gearLevel = f.Level;
            _nextOwned = _game.NextOwnedLevel > f.Level ? _game.NextOwnedLevel : int.MaxValue;
            if (_game.GearNote is { } hint) Detail = hint;
            if (result == EquipResult.Changed) {
                _strain.Reset();
                if (!DeathGearPending) return true;
                _game.Note("已换上库存装备，核对剩余防具缺口");
            }
            if (emergency) {
                bool afterDeaths = DeathGearPending;
                DeathGearPending = false;
                _checkedEmergency = true;
                if (_game.GearNote is { } coffer) { _game.Note(coffer); return true; }
                if (buy && _supply != null) TryEmergency(f, _supply, afterDeaths);
                else if (afterDeaths) SkipPurchase("已核对库存，采购未启用或额度不足");
                else Detail = "连续两战血量偏低，优先选择较弱目标";
            }
            return true;
        }
        if (_return is { } camp) {
            if (!InCampZone(f, camp)) return true;
            _return = null;
        }
        return false;
    }

    // _gearLevel 保持不变，下次仍会重新换装；连续失败后放弃本级换装，保留现有装备继续练级，下一级再试。
    private void RetryEquipment(FieldState f, string why) {
        if (++_equipTries < MaxEquipTries) {
            Status = $"{why}，{EquipRetryMs / 1000} 秒后重试换装";
            _nextAction = f.Now + EquipRetryMs;
            return;
        }
        _equipTries = 0;
        _gearLevel = f.Level;
        _nextOwned = f.Level + 1;
        DeathGearPending = false;
        _checkedEmergency = true;   // 穿不上就不再为同一缺口花钱
        _strain.Reset();
        bool paid = _order != null;
        _order = null;
        Detail = paid ? $"{why}，已买的防具留在背包，不会重复购买；保留现有装备继续练级" :
            $"{why}，保留现有装备继续练级，升级后再试";
        _game.Note(Detail);
    }

    private void SkipPurchase(string reason) {
        Detail = $"{reason}，跳过购买，继续练级";
        _game.Note(Detail);
    }

    private void TryEmergency(FieldState f, IFieldSupply supply, bool afterDeaths) {
        var plan = supply.Quote(Job, f.Level, afterDeaths);
        if (plan.Check(f.Wear.Gil, Remaining) is { } reason) { SkipPurchase(reason); return; }
        if (plan.Lines.Length == 0) {
            SkipPurchase(afterDeaths ? "库存已核对，无需补装或没有合适的升级" : "没有需要购买的空位");
            return;
        }
        if (!CanReturn(f)) { SkipPurchase($"无法确认返回{FieldCamp(f).Name}的路线"); return; }
        if (supply.Buy(plan) is { } error) { SkipPurchase(error); return; }
        Servicing = true;
        _serviceAt = f.Now;
        _purchasePlaced = true;
        _order = plan;
        _budget.Reserve(plan);
        var cause = afterDeaths ? "10 分钟内倒地两次" : "连续两战低血量";
        Status = $"{cause}，补装 {plan.Lines[0].Offer.Name}，预留 {plan.Price} 金币";
        _game.Note(Status);
    }

    // 付款阶段只等回读。导航阶段只收回自己的任务，保留采购清单，返回后先查库存和耐久。
    private void DeferService(FieldState f,string reason,bool recall) {
        RestartService(f);
        _supplyStill = _divingSince = 0;
        if (_order == null) _nextRepair = f.Now + (recall ? 8000 : 20000);
        if (recall) BeginEscape(f,reason);
        else {
            Status = $"{reason}，稍后重新核对";
            _game.Note(Status);
        }
    }

    private bool SupplyStalled(FieldState f) {
        if (!AutoReturn || f.Combat || f.Casting || f.Busy || !f.Flying && !_path.Walking ||
            _path.Busy || _supply?.OwnsSupplyRoute != true) {
            _supplyStill = 0;
            return false;
        }
        if (_supplyStill == 0 || _supplyZone != f.Zone || Vector3.DistanceSquared(_supplyAnchor,f.Position) > 16) {
            _supplyAnchor = f.Position;
            _supplyZone = f.Zone;
            _supplyStill = f.Now;
        }
        return f.Now - _supplyStill >= 8500;
    }

    private void PollService(FieldState f) {
        if (SupplyStalled(f)) { DeferService(f,"补给路线受阻",true); return; }
        if (f.Diving && !f.Combat) {
            if (_divingSince == 0) { _divingSince = f.Now; _game.Note("补给路线经过水下，继续等待上岸"); }
            if (f.Now - _divingSince > DiveLimitMs) {
                if (AutoReturn) DeferService(f,"补给途中长时间未上岸",true);
                else Stop("补给途中潜水超过 2 分钟没有上岸，请检查角色位置");
                return;
            }
        } else _divingSince = 0;
        if (f.Combat) {
            // 修理和购买遇敌都只挂起本次补给，保留练级会话；只处理已接敌目标，稳定脱战后再判断。
            var pause = ServicePause.Restart;
            try { pause = _supply!.Suspend(f); }
            catch (Exception ex) {
                _game.Note($"暂停补给失败。{ex.Message}");
                try { _supply!.Cancel(); } catch (Exception inner) { _game.Note($"补给收尾失败。{inner.Message}"); }
            }
            Servicing = false;
            _calmSince = 0;
            LeaveServiceZone(f);
            if (_order != null) {
                // 不重复下单：保留预留额度，脱战后按背包判断是否已成交。
                _buyWait = true;
                Status = "购买途中遇敌，脱战后核对背包，不会重复下单";
            } else {
                _serviceResume = pause == ServicePause.Resume;
                _serviceWait = true;
                Status = _serviceResume ? "修理确认被战斗打断，脱战后继续" : "修理途中遇敌，脱战后重新检查耐久";
            }
            _game.Note(Status);
            return;
        }
        if (f.Now - _serviceAt > 360000) {
            // 补给太久没结果：收尾本次，退回之前的状态重新判断，不终止练级。
            if (AutoReturn) DeferService(f,"补给超时",_supply?.OwnsSupplyRoute == true);
            else RestartService(f);
            return;
        }
        var result = _supply!.Poll(f);
        Status = result.Message;
        if (result.State == ServiceState.Waiting) return;
        if (result.State == ServiceState.Failed) {
            if (AutoReturn) {
                DeferService(f,Status,_supply.OwnsSupplyRoute);
                return;
            }
            if (++_serviceFailures >= 3) { Stop(Status); return; }
            _game.Note($"{Status}，稍后重试（第 {_serviceFailures} 次）");
            RestartService(f);
            return;
        }
        _supplyStill = _serviceFailures = 0;
        bool bought = _order != null;
        if (!bought && (f.Wear.Raw < 0 || f.Wear.Low(_options.Threshold))) {
            if (AutoReturn) DeferService(f,"修理后耐久尚未恢复",false);
            else Stop("修理后耐久仍不足，已停止");
            return;
        }
        if (f.Busy || f.Casting || f.Flying || f.Diving) return;
        Servicing = false;
        _serviceWait = _serviceResume = false;
        _game.Note(Status);
        _blockedSince = 0;
        if (bought) LeaveMerchant(f);
        LeaveServiceZone(f);
        _currentCamp = null;
        _floors.Clear();
        _ignore.Clear();
        _badPaths = 0;
        _searchAt = _atCamp = 0;
        _nextAction = f.Now + 600;
    }

    private bool ServicePaused => _serviceWait || _serviceResume || _buyWait || _buyRetry;

    // 补给失败或超时：停止本次补给，修理回退为稳定脱战后重试，采购回退为核对背包（已买不再买）。
    private void RestartService(FieldState f) {
        try { _supply?.Cancel(); }
        catch (Exception ex) { _game.Note($"补给收尾失败。{ex.Message}"); }
        Servicing = false;
        _calmSince = 0;
        if (_order != null) _buyWait = true;
        else { _serviceWait = true; _serviceResume = false; }
    }

    // 补给（GBR 寻路、传送）可能把角色带到别的地图。接受当前地图，之后再回练级营地，而不是当成手动切图。
    private void LeaveServiceZone(FieldState f) {
        if (f.Zone == _zone) return;
        _return = FieldCamp(f);
        _zone = f.Zone;
        _currentCamp = null;
        _floors.Clear();
        _ignore.Clear();
        _badPaths = 0;
    }

    // 被打断的采购：稳定脱战后按背包判断。已入库就照常换装；完全没入库才退回额度、重新报价（报价会排除已有和已穿的部位）。
    private bool ResumePurchase(FieldState f) {
        if (_buyRetry) {
            if (_nav.Owned) { _nav.Cancel(); return true; }
            if (Dismount(f)) return true;
            _buyRetry = false;
            Status = "重新核对防具缺口";
            if (_supply != null) TryEmergency(f, _supply, _retryAfterDeaths);
            return true;
        }
        if (!_buyWait) return false;
        if (_order == null || _supply == null) { _buyWait = false; return false; }
        if (!Calm(f)) {
            if (_enemy != 0) return false;
            Status = "已脱战，确认稳定后核对背包";
            return true;
        }
        var arrived = _order.Lines.Where(line => _supply.Owns(line.Offer)).ToArray();
        if (arrived.Length > 0) {
            // 已入库的照常换装；未入库的部分退回额度，不补买（无法判断是否还在路上）。
            int unpaid = _order.Lines.Where(line => !arrived.Contains(line)).Sum(line => line.Offer.Cost);
            if (unpaid > 0) _budget.Release(unpaid);
            _order = _order with { Lines = arrived };
            _buyWait = false;
            _blockedSince = 0;
            LeaveMerchant(f);
            Status = unpaid > 0 ? $"部分防具已入库，正在换装；未入库部分已退回 {unpaid:N0} 金币额度" : "采购已成交，防具已入库，正在换装";
            _game.Note(Status);
            return true;
        }
        if (_supply.Cleaning) { Hold(f.Now, "等待上次采购清单收尾"); return true; }
        _buyWait = false;
        _blockedSince = 0;
        _retryAfterDeaths = _order.AfterDeaths;
        _budget.Release(_order);
        _order = null;
        if (++_buyBreaks >= MaxBuyBreaks) {
            Detail = $"补装被打断 {MaxBuyBreaks} 次，本次练级不再购买，优先选择较弱目标";
            _game.Note(Detail);
            return false;
        }
        _buyRetry = true;
        _game.Note("采购未成交，背包没有新防具，已退回额度，重新核对后补买");
        return true;
    }
}
