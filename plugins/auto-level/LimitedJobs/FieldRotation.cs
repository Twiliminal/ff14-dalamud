using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace AutoLevel.LimitedJobs;

// 野外循环和走位只委托现有插件。收录标记期间暂时只留 BossMod 移动。
internal enum BattleMode { Idle, Beast, Fate, Capture, Blue, BeastEngaged, BlueEngaged, FateClose, BlueFate, BlueApproach, BlueFateClose }
internal interface IFieldAssist {
    bool CbtActive => false;
    bool BlueControlled => false;
    IFateTrip? FlyToFate(System.Numerics.Vector3 point) => null;
    string? Control(BattleMode mode);
    void EndControl();
}

internal interface IRotationApi {
    bool Linked { get; }
    bool RsrReady { get; }
    bool RsrOn { get; }
    void Rsr(bool on);
    bool ForceDisabled { get; }
    void RestoreDisabled();
    List<string> Active();
    List<string> Modules();
    bool Create(string json);
    bool RestorePreset(string json);
    bool Override(string preset, string module, string track, string option);
    void ClearOverride(string preset, string module, string track);
    string? Read(string name);
    bool Activate(string name);
    bool Deactivate(string name);
    bool Delete(string name);
}

internal sealed class FieldRotation(IRotationApi api, CbtFate? cbt = null) {
    public bool CbtActive => cbt?.Active == true;
    public bool CbtOccupied() => cbt?.Occupied() == true;
    private const string Prefix = "BossMod.Autorotation.";
    internal const string Move = Prefix + "MiscAI.NormalMovement";
    internal const string Targeting = Prefix + "MiscAI.AutoTarget";
    internal const string Pull = Prefix + "MiscAI.PassiveAggressive";
    internal const string Close = Prefix + "MiscAI.StayCloseToTarget";
    internal const string Beast = Prefix + "xan.BST";
    internal const string Blue = Prefix + "xan.BLU";
    private readonly Dictionary<BattleMode, (string Name, string[] Modules)> _mine = [];
    private bool _rsr, _restoreDisabled;
    private string? _active;
    public BattleMode Mode { get; private set; }

    public string? Blocker(uint job) {
        if (!api.Linked) return "请启用支持预设的 BossMod，战斗和躲避由它接管";
        if (!_rsr && api.RsrOn) return "RSR 正在运行，未接管";
        if (CbtActive) {
            if (api.Active().Any(x => x != CbtFate.Preset)) return "其他 BossMod 预设已接管，停止练级";
            return null;
        }
        if (_active != null) {
            if (api.ForceDisabled) return "BossMod 已被手动禁用，停止练级";
            var active = api.Active();
            if (active.Any(p => p != _active)) return "其他 BossMod 预设已接管，停止练级";
            // BossMod 可能因死亡或脱战自动撤下预设，由下一帧判断是否还需开启。
            return null;
        }
        if (!api.ForceDisabled && api.Active().Count > 0)
            return "BossMod 正在使用其他预设，未接管";
        return null;
    }

    internal static string Serialize(BattleMode mode, string name, bool rsr) {
        var modules = new Dictionary<string,object[]>();
        if (mode is BattleMode.Fate or BattleMode.FateClose or BattleMode.BlueFate or BattleMode.BlueFateClose)
            modules[Targeting] = [
                new { Track = "FATE", Option = "Enabled" },
                new { Track = "Retarget", Option = "Always" },
                new { Track = "MaxTargets", Value = 1L }
            ];
        // 不启用 FATE 或 Everything。使用 BossMod 的仇恨表和队伍受击优先级，
        // 不给尚未接敌的野怪提权，也不在练级代码里指定攻击者、动作或躲避方向。
        if (mode is BattleMode.BeastEngaged or BattleMode.BlueEngaged)
            modules[Targeting] = [
                new { Track = "Retarget", Option = "Always" },
                new { Track = "MaxTargets", Value = 1L }
            ];
        bool beast = mode is BattleMode.Beast or BattleMode.Fate or BattleMode.FateClose or BattleMode.BeastEngaged;
        if (beast)
            modules[Beast] = [
                new { Track = "Targeting", Option = "Manual" },
                new { Track = "Resummon", Option = "Disabled" },
                new { Track = "Preborrow", Option = "Disabled" }
            ];
        else if (IsBlue(mode) && !rsr)
            modules[Blue] = [new { Track = "Targeting", Option = "Manual" }];
        // 使用 AutoDuty 同款贴近模块，在碰撞圈边缘外 2.5m 内给移动模块一个目标。
        // 只添加目标区域，危险区与追击路线仍由 BossMod 一起判断。
        if (mode is BattleMode.FateClose or BattleMode.Beast or BattleMode.BeastEngaged)
            modules[Close] = [new { Track = "range", Option = "2.5" }];
        // 青魔无法打到已接敌目标时才靠近。12 米在所有可持续远程法术的射程之内。
        if (mode is BattleMode.BlueApproach or BattleMode.BlueFateClose)
            modules[Close] = [new { Track = "range", Option = "12" }];
        // 兽笛需要完成一次读条。让 BossMod 在追击途中用瞬发技能，避免反复取消兽笛。
        modules[Move] = beast
            ? [new { Track = "Destination", Option = "Pathfind" }, new { Track = "Cast", Option = "FinishMove" }]
            : [new { Track = "Destination", Option = "Pathfind" }];
        return JsonSerializer.Serialize(new { Name = name, Modules = modules });
    }

    private (string Name,string[] Modules) Ensure(BattleMode mode, bool rsr) {
        if (_mine.TryGetValue(mode, out var prev)) return prev;
        string name = $"AutoLevel-{mode}-{Guid.NewGuid():N}";
        string json = Serialize(mode, name, rsr);
        using var expected = JsonDocument.Parse(json);
        var wanted = expected.RootElement.GetProperty("Modules");
        if (!api.Create(json)) throw new InvalidOperationException("BossMod 拒绝创建临时预设");
        var made = (name, wanted.EnumerateObject().Select(k => k.Name).ToArray());
        _mine.Add(mode, made);
        // 模块不存在时部分版本会静默省略，必须先回读再激活。
        using var read = JsonDocument.Parse(api.Read(name) ?? "{}");
        if (!read.RootElement.TryGetProperty("Modules",out var actual)) throw new InvalidOperationException("未读到 BossMod 预设");
        foreach (var entry in wanted.EnumerateObject()) {
            if (!actual.TryGetProperty(entry.Name,out var tracks))
                throw new InvalidOperationException($"BossMod 缺少模块 {entry.Name}");
            foreach (var request in entry.Value.EnumerateArray()) {
                if (!tracks.EnumerateArray().Any(track => request.EnumerateObject().All(p =>
                        track.TryGetProperty(p.Name,out var val) && val.ToString()==p.Value.ToString())))
                    throw new InvalidOperationException($"BossMod 不支持 {entry.Name} 的 {request.GetProperty("Track")} 设置");
            }
        }
        return made;
    }

    internal static bool IsBlue(BattleMode mode) => mode is BattleMode.Blue or BattleMode.BlueEngaged
        or BattleMode.BlueFate or BattleMode.BlueApproach or BattleMode.BlueFateClose;

    public string? Set(BattleMode mode) {
        if (mode == BattleMode.Idle) { Pause(); return null; }
        bool fallback = false;
        if (mode == BattleMode.Fate && CbtActive) {
            string? result = cbt!.Poll(out fallback);
            if (!fallback) return result;
        }
        bool rsr = IsBlue(mode) && api.RsrReady;
        if (_active != null && Mode == mode && api.Active().Contains(_active)) {
            if (_rsr && !api.RsrOn) return "RSR 已停止，未重复开启";
            return null;
        }
        Pause();
        if (Blocker(IsBlue(mode) ? LimitedPlan.Blu : LimitedPlan.Bst) is { } issue) return issue;
        if (mode == BattleMode.Fate && !fallback && cbt?.Begin() == true) {
            Mode = mode;
            return null;
        }
        var prepared = Ensure(mode, rsr);
        _restoreDisabled = api.ForceDisabled;
        _active = prepared.Name;
        if (!api.Activate(_active) || !api.Active().Contains(_active) ||
            prepared.Modules.Except(api.Modules()).Any()) return "BossMod 预设未生效，请检查插件";
        Mode = mode;
        if (rsr) {
            if (api.RsrOn) return "RSR 已由其他插件接管";
            _rsr = true;
            api.Rsr(true);
        }
        return null;
    }

    private void Pause() {
        if (CbtActive) {
            cbt!.Stop();
            Mode = BattleMode.Idle;
        }
        try {
            if (_rsr) { api.Rsr(false); _rsr = false; }
        } finally {
            if (_active != null) {
                if (api.Active().Contains(_active) && !api.Deactivate(_active) && api.Active().Contains(_active))
                    throw new InvalidOperationException("BossMod 未解除本次预设");
                if (_restoreDisabled && api.Active().Count == 0) api.RestoreDisabled();
                _active = null;
                _restoreDisabled = false;
                Mode = BattleMode.Idle;
            }
        }
    }

    public void Release() {
        try { try { Pause(); } finally { cbt?.Release(); } }
        finally {
            foreach (var preset in _mine.Values)
                if (!api.Active().Contains(preset.Name)) api.Delete(preset.Name);
            _mine.Clear();
        }
    }
}
