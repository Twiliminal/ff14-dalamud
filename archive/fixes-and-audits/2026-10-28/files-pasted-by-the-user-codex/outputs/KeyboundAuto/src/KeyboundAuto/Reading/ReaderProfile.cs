using KeyboundAuto.Diagnostics;
using KeyboundAuto.Core.Reading;

namespace KeyboundAuto.Reading;

/// <summary>All field indices must be established from real captures; no built-in game mapping exists.</summary>
public sealed class ReaderProfile
{
    public string AddonName { get; set; } = "";
    public RuntimeFingerprint? Runtime { get; set; }
    public string Evidence { get; set; } = "";
    public bool SemanticsVerified { get; set; }
    public string TargetNodePath { get; set; } = "";
    public int TargetValueIndex { get; set; } = -1;
    public int EnteredCountIndex { get; set; } = -1;
    public int SessionIndex { get; set; } = -1;
    public int SequenceIndex { get; set; } = -1;
    public int PhaseIndex { get; set; } = -1;
    public int ActiveTargetCountIndex { get; set; } = -1;
    public Dictionary<long, string> PhaseMap { get; set; } = new();
    public bool ProgressIsUnicodeScalarCount { get; set; }

    public bool Validate(RuntimeFingerprint runtime, out string error)
    {
        error = "";
        if (!SemanticsVerified || string.IsNullOrWhiteSpace(Evidence) || Evidence.Length < 12) error = "未提供实机语义验证记录；只探测，不输入。";
        else if (Runtime == null || Runtime != runtime || string.IsNullOrWhiteSpace(runtime.GameVersion) || runtime.GameVersion == "unknown") error = "配置与当前游戏/API/ClientStructs/区服语言指纹不匹配。";
        else if (string.IsNullOrWhiteSpace(AddonName) || AddonName.Length > 128 || AddonName.Any(char.IsControl)) error = "尚未确定真实 Addon 名称。";
        else if (TargetValueIndex is < -1 or >= 128 || (TargetNodePath?.Length ?? 0) > 512) error = "目标文字字段超出有界探测范围。";
        else if ((TargetValueIndex >= 0) == !string.IsNullOrEmpty(TargetNodePath)) error = "必须且只能选一个目标文字来源。";
        else if (!ProgressIsUnicodeScalarCount) error = "必须验证进度计数单位（Unicode scalar）。";
        else if (new[] { EnteredCountIndex, SessionIndex, SequenceIndex, PhaseIndex, ActiveTargetCountIndex }.Any(x => x < 0 || x >= 128)) error = "进度/会话/目标序号/阶段/活跃目标数的实测字段不完整。";
        else if (new[] { EnteredCountIndex, SessionIndex, SequenceIndex, PhaseIndex, ActiveTargetCountIndex }.Distinct().Count() != 5) error = "字段语义有冲突；不允许用进度/文本代替目标身份。";
        else if (TargetValueIndex >= 0 && new[] { EnteredCountIndex, SessionIndex, SequenceIndex, PhaseIndex, ActiveTargetCountIndex }.Contains(TargetValueIndex)) error = "文字和数值状态字段不得重用同一索引。";
        else if (PhaseMap == null || PhaseMap.Count is 0 or > 64 || !PhaseMap.Values.Contains("Active")
                 || PhaseMap.Values.Any(value => !Enum.GetNames<MiniGamePhase>().Contains(value, StringComparer.Ordinal))) error = "缺少有效且已验证的阶段映射（必须使用明确阶段名称）。";
        return error.Length == 0;
    }
}
