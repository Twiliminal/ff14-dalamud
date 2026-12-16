using KeyboundAuto.Core.Reading;
using KeyboundAuto.Detection;
using KeyboundAuto.Diagnostics;
using System.Globalization;

namespace KeyboundAuto.Reading;

internal sealed class TargetReader(IUiSnapshotSource detector, RuntimeFingerprint runtime, Func<DateTimeOffset>? clock = null) : ITargetReader
{
    public ReaderProfile? Profile { get; set; }
    public string Status { get; private set; } = "无实测目标字段配置";

    public TargetSnapshot Read()
    {
        var now = clock?.Invoke() ?? DateTimeOffset.UtcNow;
        var profile = Profile;
        if (profile == null) return Unavailable("尚无已验证的 profile.json。", now);
        if (!profile.Validate(runtime, out var error)) return Unavailable(error, now);
        var s = detector.Find(profile.AddonName);
        if (s == null) return Unavailable("等待真实 Addon 生命周期数据。", now);
        if (s.Addon != profile.AddonName || s.Generation < 0 || s.ObservedAt > now || now - s.ObservedAt > TimeSpan.FromMilliseconds(500)
            || !s.Visible || s.Truncated || !string.IsNullOrEmpty(s.Error) || s.Texts == null || s.Values == null)
            return Unavailable("UI 快照不可用、已过期、被截断或有读取失败。", now);
        long? Number(int index)
        {
            var matches = s.Values.Where(v => v.Index == index).ToArray();
            return matches.Length == 1 && matches[0].Type is "Int" or "UInt" or "Int64" or "UInt64" or "Bool"
                ? matches[0].Integer : null;
        }
        var progress = Number(profile.EnteredCountIndex);
        var session = Number(profile.SessionIndex);
        var sequence = Number(profile.SequenceIndex);
        var phase = Number(profile.PhaseIndex);
        var active = Number(profile.ActiveTargetCountIndex);
        if (progress is null or < 0 or > 4096 || session is null or < 0 || sequence is null or < 0 || phase == null || active is null or < 0 or > 32)
            return Unavailable("字段类型/范围不符，停止信任。", now);
        if (!profile.PhaseMap.TryGetValue(phase.Value, out var phaseName) ||
            !Enum.TryParse<MiniGamePhase>(phaseName, false, out var parsedPhase) || !Enum.IsDefined(parsedPhase))
            return Unavailable("未知小游戏阶段，停止信任。", now);
        string? text;
        bool plain;
        if (profile.TargetValueIndex >= 0)
        {
            var matches = s.Values.Where(x => x.Index == profile.TargetValueIndex).ToArray();
            var v = matches.Length == 1 ? matches[0] : null;
            text = v?.Text;
            plain = v?.PlainText == true && v.Type is "String" or "ManagedString" or "ConstString";
        }
        else
        {
            var nodes = s.Texts.Where(x => x.Path == profile.TargetNodePath && x.Visible).ToArray();
            text = nodes.Length == 1 ? nodes[0].Text : null; plain = nodes.Length == 1 && nodes[0].PlainText;
        }
        // Terminal phases can have no target, but must still come from a verified, fresh phase field.
        if (parsedPhase is MiniGamePhase.Completed or MiniGamePhase.Inactive or MiniGamePhase.Failed)
        {
            Status = $"已验证阶段：{parsedPhase}";
            return new(new(session.Value.ToString(CultureInfo.InvariantCulture), s.Generation, sequence.Value), "", 0,
                parsedPhase, true, s.ObservedAt, parsedPhase == MiniGamePhase.Completed, Status, (int)active.Value);
        }
        if (parsedPhase is MiniGamePhase.Active or MiniGamePhase.TargetComplete && active != 1)
            return Unavailable("没有唯一的活跃目标；需要进一步验证目标选择语义。", now);
        if (!plain || !TargetText.TryValidate(text, out var validated, out error))
            return Unavailable("文字含未验证格式载荷/编码或目标来源不明确。", now);
        var result = new TargetSnapshot(new(session.Value.ToString(CultureInfo.InvariantCulture), s.Generation, sequence.Value), validated,
            (int)progress.Value, parsedPhase, true, s.ObservedAt,
            parsedPhase == MiniGamePhase.TargetComplete, "来自版本匹配的实测配置", (int)active.Value);
        if (result.EnteredCharacters > result.CharacterCount) return Unavailable("进度超出目标长度。", now);
        if (result.IsComplete && result.EnteredCharacters != result.CharacterCount)
            return Unavailable("目标完成状态与字符进度不一致。", now);
        Status = result.Detail;
        return result;
    }

    private TargetSnapshot Unavailable(string reason, DateTimeOffset now)
    { Status = reason; return TargetSnapshot.Unavailable(now, reason); }
}
