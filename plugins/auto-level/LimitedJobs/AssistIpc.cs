using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using System;
using System.Collections.Generic;

namespace AutoLevel.LimitedJobs;

internal sealed partial class LimitedIpc {
    private FieldRotation? _rotation;
    public ICommandManager? Commands { get; init; }
    public Action<string>? WriteLog { get; init; }
    private readonly ICallGateSubscriber<string, bool> _cbtEnabled = pi.GetIpcSubscriber<string, bool>("Automaton.IsTweakEnabled");
    private readonly ICallGateSubscriber<string, bool, object> _cbtSet = pi.GetIpcSubscriber<string, bool, object>("Automaton.SetTweakState");

    private CbtModule? ConnectCbt() {
        if (Commands == null || !_cbtEnabled.HasFunction || !_cbtSet.HasAction ||
            !Commands.Commands.TryGetValue("/cbt", out var main)) return null;
        var owner = main.Handler.Method.Module.Assembly;
        if (owner.GetName().Name != "Automaton") return null;
        bool Matches(string cmd) => Commands.Commands.TryGetValue(cmd, out var info) &&
            info.Handler.Method.Module.Assembly == owner;
        // 模块启用会注册两个命令。已有同名命令属于其他插件时，不能覆盖。
        foreach (string cmd in new[] { "/vfate", "/dwd" })
            if (Commands.Commands.ContainsKey(cmd) && !Matches(cmd)) return null;
        return new CbtModule(owner,
            () => _cbtEnabled.HasFunction && _cbtEnabled.InvokeFunc(CbtModule.Key),
            on => { if (_cbtSet.HasAction && Matches("/cbt")) _cbtSet.InvokeAction(CbtModule.Key, on); },
            () => Matches("/vfate"), cmd => Matches("/vfate") && Commands.ProcessCommand(cmd));
    }
    public IFateTrip? FlyToFate(System.Numerics.Vector3 point) {
        CbtModule? m = null;
        try {
            m = ConnectCbt();
            if (m == null || m.SpendGemstones) return null;
            if (!m.Running && m.Task == null) return m.FlyTo(point);
        } catch (Exception ex) {
            if (m?.Task == null) {
                WriteLog?.Invoke($"CBT 指定地点移动不可用，改用 vnavmesh · {ex.GetBaseException().Message}");
                return null;
            }
            throw;
        }
        throw new InvalidOperationException("CBT 正在执行其他任务，未接管");
    }
    public bool CbtActive => _rotation?.CbtActive == true;
    private readonly ICallGateSubscriber<bool> _hasActions =
        pi.GetIpcSubscriber<bool>("BossMod.Rotation.ActionQueue.HasEntries");
    // 仅在本次青魔托管已生效，未使用 RSR 且能确认 BossMod 队列为空时补水炮。
    public bool BlueQueueIdle {
        get {
            if (_rotation?.Mode is not (BattleMode.Blue or BattleMode.BlueFate or BattleMode.BlueEngaged)) return false;
            try { return !RsrOn && !RsrReady && _hasActions.HasFunction && !_hasActions.InvokeFunc(); }
            catch { return false; }
        }
    }
    public string CbtState() {
        try {
            var m = ConnectCbt();
            return m == null ? "未接入" : m.Running || m.Task != null ? "已占用" :
                !m.Enabled ? "按需开启" : m.Ready ? "已就绪" : "命令未就绪";
        } catch (Exception ex) { return $"接口不匹配 · {ex.GetBaseException().Message}"; }
    }
    internal FieldRotation Rotation => _rotation ??= new(this, Commands == null ? null :
        new CbtFate(this, ConnectCbt, () => Environment.TickCount64, msg => WriteLog?.Invoke(msg)));
    private readonly ICallGateSubscriber<string, bool, bool> _create =
        pi.GetIpcSubscriber<string, bool, bool>("BossMod.Presets.Create");
    private readonly ICallGateSubscriber<string, string> _readPreset =
        pi.GetIpcSubscriber<string, string>("BossMod.Presets.Get");
    private readonly ICallGateSubscriber<string, bool> _activate =
        pi.GetIpcSubscriber<string, bool>("BossMod.Presets.Activate");
    private readonly ICallGateSubscriber<string, bool> _deactivate =
        pi.GetIpcSubscriber<string, bool>("BossMod.Presets.Deactivate");
    private readonly ICallGateSubscriber<string, bool> _deletePreset =
        pi.GetIpcSubscriber<string, bool>("BossMod.Presets.Delete");
    private readonly ICallGateSubscriber<string, string, string, string, bool> _strategy =
        pi.GetIpcSubscriber<string, string, string, string, bool>("BossMod.Presets.AddTransientStrategy");
    private readonly ICallGateSubscriber<string, string, string, bool> _clearStrategy =
        pi.GetIpcSubscriber<string, string, string, bool>("BossMod.Presets.ClearTransientStrategy");
    private readonly ICallGateSubscriber<List<string>> _presets =
        pi.GetIpcSubscriber<List<string>>("BossMod.Presets.GetActiveList");
    private readonly ICallGateSubscriber<List<string>> _modules =
        pi.GetIpcSubscriber<List<string>>("BossMod.Rotation.GetActiveModules");
    private readonly ICallGateSubscriber<bool> _disabled =
        pi.GetIpcSubscriber<bool>("BossMod.Presets.GetForceDisabled");
    private readonly ICallGateSubscriber<bool> _forceOff =
        pi.GetIpcSubscriber<bool>("BossMod.Presets.SetForceDisabled");
    private readonly ICallGateSubscriber<bool> _rsrActive =
        pi.GetIpcSubscriber<bool>("RotationSolverReborn.AutorotationActive");
    private readonly ICallGateSubscriber<byte, object> _rsrMode =
        pi.GetIpcSubscriber<byte, object>("RotationSolverReborn.ChangeOperatingMode");

    public bool Linked => _create.HasFunction && _readPreset.HasFunction && _activate.HasFunction &&
        _deactivate.HasFunction && _deletePreset.HasFunction && _presets.HasFunction &&
        _modules.HasFunction && _disabled.HasFunction && _forceOff.HasFunction;
    public bool RsrReady => _rsrMode.HasAction && _rsrActive.HasFunction;
    public bool RsrOn => _rsrActive.HasFunction && _rsrActive.InvokeFunc();
    // RSR 的 StateCommandType.Manual(3) 只对当前目标输出，Off(0) 只在本次开启后调用。
    public void Rsr(bool on) => _rsrMode.InvokeAction(on ? (byte)3 : (byte)0);
    public bool ForceDisabled => _disabled.InvokeFunc();
    public void RestoreDisabled() => _forceOff.InvokeFunc();
    public List<string> Active() => _presets.InvokeFunc();
    public List<string> Modules() => _modules.InvokeFunc();
    public bool Create(string json) => _create.InvokeFunc(json, false);
    public bool RestorePreset(string json) => _create.InvokeFunc(json, true);
    public bool Override(string preset, string module, string track, string option) =>
        _strategy.HasFunction && _clearStrategy.HasFunction && _strategy.InvokeFunc(preset, module, track, option);
    public void ClearOverride(string preset, string module, string track) {
        if (_clearStrategy.HasFunction) _clearStrategy.InvokeFunc(preset, module, track);
    }
    public string? Read(string name) => _readPreset.InvokeFunc(name);
    public bool Activate(string name) => _activate.InvokeFunc(name);
    public bool Deactivate(string name) => _deactivate.InvokeFunc(name);
    public bool Delete(string name) => _deletePreset.InvokeFunc(name);
    public string? Control(BattleMode mode) => Rotation.Set(mode);
    public void EndControl() => _rotation?.Release();
}
