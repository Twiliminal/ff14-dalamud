using System.Collections.Generic;

namespace AutoLevel.LimitedJobs;

internal sealed partial class LimitedSession {
    private const long ScoutCooldown = 300_000;
    private const int MaxScouts = 8; // 保留其余传送给等级换图、补给和复活。
    private long _nextFateNote, _emptySince, _nextScout;
    private uint _emptyZone, _huntZone;
    private int _scouts;
    private bool _scoutPending;
    private Camp? _nearby;
    private bool ScoutEnabled => (Job == LimitedPlan.Blu ? BlueEvents : _options.ScoutFates) && TravelAvailable && !Trial;

    internal Camp BeastDestination(FieldState f) {
        if (!_options.ScoutFates || Trial)
            return WaitForFates(f) ? LimitedPlan.FateCamp(f.Level) : LimitedPlan.BeastCamp(f.Level);
        var main = LimitedPlan.FateCamp(f.Level);
        var other = LimitedPlan.AlternateFateCamp(f.Level);
        if (f.Zone == main.Territory) return main;
        if (f.Zone == other.Territory) return other;
        // 修理或倒地后优先回刚在刷的地图，升级后只在当前等级的两张地图中选择。
        if (ScoutEnabled && (_huntZone == other.Territory || !_game.Unlocked(main.Aetheryte)) &&
            _game.Unlocked(other.Aetheryte)) return other;
        return main;
    }

    // 客户端只有当前地图的实时事件表。刚到场先等几秒同步，空图至多再探一张。
    // 进入冷却立即转打普通怪。击杀、FATE 结算、升一级都不能清掉冷却。
    private bool ScoutForFate(FieldState f, Camp here) {
        if (here.Territory != f.Zone) return false;
        _huntZone = f.Zone;
        if (_emptyZone != f.Zone || _emptySince == 0) {
            _emptyZone = f.Zone;
            _emptySince = f.Now;
        }
        if (!ScoutEnabled || f.Now < _nextScout || _scouts >= MaxScouts || TravelCooling(f.Now)) return false;
        bool blue = Job == LimitedPlan.Blu;
        var other = blue ? LimitedPlan.BlueFateCamp(f.Level) : LimitedPlan.FateCamp(f.Level);
        if (other.Territory == f.Zone) other = blue ? LimitedPlan.BlueOtherCamp(f.Level) : LimitedPlan.AlternateFateCamp(f.Level);
        if (other.Territory == f.Zone || blue && AvoidBlueZone(f, other.Territory) || !_game.Unlocked(other.Aetheryte)) return false;
        _nav.Cancel();
        if (f.Now - _emptySince < 5000) {
            Status = $"确认本图 FATE · 备选{other.Name}";
            return true;
        }
        if (Dismount(f)) return true;
        _nextScout = f.Now + ScoutCooldown;
        _nextFateNote = 0;
        if (!BeginTravel(f, other)) {
            _game.Note($"无法前往{other.Name}，留在{here.Name}继续练级");
            return false;
        }
        _scoutPending = true;
        _scouts++;
        _specimen = null;
        _searchSince = 0;
        _preferred = 0;
        _game.Note($"{here.Name}无适级 FATE · 前往{other.Name}查看 · Lv{f.Level}");
        return true;
    }

    // 在推荐图以外升级或启动，传送不可用时以看得见的合适目标为中心就近练级。
    // 不把主城、复活点等没有练级目标的位置当营地，也不为此绕过背包保护。
    private Camp? NearbyHunt(FieldState f, Camp camp) {
        if (Trial || (Job == LimitedPlan.Blu ? !BlueEvents || f.Zone == LimitedPlan.Tempest.Territory : !_options.ScoutFates) ||
            f.Zone == camp.Territory ||
            TravelAvailable && _game.Unlocked(camp.Aetheryte)) return null;
        var wild = Job == LimitedPlan.Blu ? LimitedPlan.BlueCamp(f.Level) : LimitedPlan.BeastCamp(f.Level);
        if (wild.Territory == f.Zone) return wild;
        if (_nearby is { } local && local.Territory == f.Zone) return local;
        var mob = f.SelectTarget(0, 0, 0, id => _ignore.GetValueOrDefault(id) > f.Now, false);
        if (mob is not { } nearby) return null;
        _nearby = new Camp(f.Zone, 0, "本图附近", nearby.Position);
        return _nearby;
    }

    private bool WaitForFates(FieldState f) =>
        Job == LimitedPlan.Bst ? _options.FateOnly || LowBag(f) : BlueEvents && LowBag(f);

    private void WaitForEvent(FieldState f, Camp camp) {
        if (!InCampZone(f, camp)) return;
        _nav.Cancel();
        _lastGain = f.Now;
        Status = LowBag(f) ? $"背包仅余 {f.FreeBagSlots} 格 · 等待 FATE，不刷野怪"
            : "等待适级 FATE · 不刷野怪";
        if (f.Now >= _nextFateNote) {
            _nextFateNote = f.Now + 60000;
            _game.Note($"{Status} · 区域 {f.Zone} · Lv{f.Level} · 战斗型 {f.Events.Count} 场 · 背包余 {f.FreeBagSlots} 格");
        }
    }
}
