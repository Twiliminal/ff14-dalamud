namespace AutoCollect.LimitedJobs;

// 一次进战到脱战只计一次。血量未恢复、越级、捕获和黑风海引怪都不能触发消费。
internal sealed class FieldStrain {
    private bool _ready, _fighting, _eligible, _hit, _danger;
    private int _streak;
    public bool PreferEasy => _streak > 0;
    public bool Recheck => _streak >= 2;
    public void Reset() => _streak = 0;

    public void Observe(FieldState f, bool excluded, Target? target) {
        if (!f.Combat) {
            if (_fighting) {
                _streak = _eligible && _hit && _danger && !excluded ? _streak + 1 : 0;
                _fighting = false;
            }
            _ready = f.Hp >= 0.72f;
            return;
        }
        if (!_fighting) {
            _eligible = _ready;
            _hit = _danger = false;
            _fighting = true;
        }
        if (excluded || f.Effective <= 0) _eligible = false;
        if (target is { } t) {
            if (t.Level < 1 || t.Level > f.Effective) _eligible = false;
            else _hit = true;
        }
        if (!_eligible) return;
        // 被多只怪围住或遭遇更高等级的怪，不能推断单件防具能解决问题。
        int attackers = 0;
        foreach (var mob in f.Targets)
            if (mob.AttackingMe && (mob.Level > f.Effective || ++attackers > 1)) { _eligible = false; return; }
        if (_hit && f.Hp <= 0.30f) _danger = true;
    }
}
