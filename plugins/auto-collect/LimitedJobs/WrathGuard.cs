using System;
using System.Collections.Generic;

namespace AutoCollect.LimitedJobs;

internal enum WrathState { Off, Idle, Active, Unknown }

// GetAutoRotationState 只是总开关。Wrath 只会执行当前职业同时启用、且勾选了自动模式的组合。
// 仅缓存职业的组合名称，状态每次重读，包含其他插件通过租约临时启用的组合。
internal sealed class WrathGuard {
    private uint _job;
    private long _refresh;
    private string[] _names = [];
    public int Count => _names.Length;

    public WrathState Check(uint job, long now, bool enabled,
        Func<uint, List<string>?>? names, Func<string, Dictionary<string, bool>?>? state) {
        if (!enabled) {
            _names = [];
            return WrathState.Off;
        }
        if (!LimitedPlan.Supports(job) || names == null || state == null) return WrathState.Unknown;
        if (job != _job || now >= _refresh || _names.Length == 0) {
            var list = names(job);
            if (list is not { Count: > 0 }) return WrathState.Unknown;
            _job = job;
            _names = list.ToArray();
            _refresh = now + 30000;
        }
        foreach (var name in _names) {
            if (string.IsNullOrWhiteSpace(name) || state(name) is not { } flags ||
                !flags.TryGetValue("Enabled", out bool on) || !flags.TryGetValue("AutoMode", out bool auto)) {
                _names = [];
                return WrathState.Unknown;
            }
            if (on && auto) return WrathState.Active;
        }
        return WrathState.Idle;
    }
}
