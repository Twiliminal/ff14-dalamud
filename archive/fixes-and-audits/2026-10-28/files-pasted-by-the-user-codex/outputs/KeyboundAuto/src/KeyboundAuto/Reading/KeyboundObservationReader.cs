using System.Collections.Immutable;
using System.Globalization;
using KeyboundAuto.Core.Reading;
using KeyboundAuto.Detection;
using KeyboundAuto.Diagnostics;

namespace KeyboundAuto.Reading;

/// <summary>A display slot observation. AddonGeneration is diagnostic metadata, never a game target identity.</summary>
public sealed record KeyboundCandidate(string Text, string Path, long AddonGeneration);

/// <summary>Read-only display evidence. Separate Addon timestamps do not constitute an atomic game state.</summary>
public sealed record KeyboundObservation(ImmutableArray<KeyboundCandidate> Candidates,
    string InputDisplayRawText, bool InputDisplayPlain, bool InputDisplayVisible,
    DateTimeOffset ObservedAt, DateTimeOffset? WordObservedAt, DateTimeOffset? InputObservedAt,
    string Status)
{
    // Deliberately cannot be set through a constructor or a with-expression.
    public bool AutomationEligible => false;
}

/// <summary>Only the exact runtime used for the audited real captures is supported by this observation schema.</summary>
public static class KeyboundObservationSchema
{
    public static readonly RuntimeFingerprint KnownCnRuntime = new(
        "2026.10.06.0000.0000", "CN", "ChineseSimplified", "15.0.3.8",
        "71736142-f95d-4d41-b351-44f4e6825baf", "7.57.0.9472", "6bd8c837-cd1b-4d84-929a-32831bfa40dc");
    public static bool Matches(RuntimeFingerprint runtime) => runtime == KnownCnRuntime;
}

/// <summary>
/// Extracts only already-captured display text. Does not implement ITargetReader,
/// create a profile, infer canonical input/progress, or expose a trusted target.
/// </summary>
internal sealed class KeyboundObservationReader(IUiSnapshotSource source, RuntimeFingerprint runtime,
    Func<DateTimeOffset>? clock = null)
{
    private const string WordAddon = "KTGEWord";
    private const string InputAddon = "KTGInput";
    private static readonly TimeSpan MaxAge = TimeSpan.FromMilliseconds(500);

    public KeyboundObservation Read()
    {
        var now = clock?.Invoke() ?? DateTimeOffset.UtcNow;
        if (!KeyboundObservationSchema.Matches(runtime))
            return Empty(now, "观察 schema 与游戏/API/ClientStructs/语言指纹不匹配，未显示候选。");
        try
        {
            var word = GetSnapshot(WordAddon, now, out var wordStatus);
            var input = GetSnapshot(InputAddon, now, out var inputStatus);
            var candidates = ImmutableArray<KeyboundCandidate>.Empty;
            if (word != null)
            {
                var visible = word.Texts.Where(node => node.Visible && node.PlainText && node.NodeId == 20
                    && ComponentPath(node.Path, out _) && TargetText.TryValidate(node.Text, out _, out _)).ToArray();
                if (visible.Select(node => node.Path).Distinct(StringComparer.Ordinal).Count() != visible.Length)
                    wordStatus = "文字槽位路径重复，未显示歧义候选";
                else
                {
                    candidates = visible.OrderBy(node => { ComponentPath(node.Path, out var component); return component; })
                        .ThenBy(node => node.Path, StringComparer.Ordinal)
                        .Select(node => new KeyboundCandidate(node.Text, node.Path, word.Generation)).ToImmutableArray();
                    wordStatus = $"读取到 {candidates.Length} 个候选显示词条";
                }
            }

            var inputText = "";
            var inputPlain = false;
            var inputVisible = false;
            if (input != null)
            {
                var nodes = input.Texts.Where(node => node.Path == "root/7/16" && node.NodeId == 16).ToArray();
                if (nodes.Length == 1 && nodes[0].Text is { Length: <= 4096 } text)
                {
                    inputText = text;
                    inputPlain = nodes[0].PlainText;
                    inputVisible = nodes[0].Visible;
                    inputStatus = "仅取得输入显示节点，未验证规范缓冲区/正确进度";
                }
                else inputStatus = "输入显示节点缺失、重复或超界";
            }
            return new(candidates, inputText, inputPlain, inputVisible, now, word?.ObservedAt, input?.ObservedAt,
                $"观察模式：{wordStatus}；{inputStatus}。跨 Addon 分别采样，非原子状态；槽位不是游戏目标身份，无自动化资格。");
        }
        catch (Exception ex)
        {
            return Empty(now, $"读取观察快照失败（{ex.GetType().Name}）；无自动化资格。");
        }
    }

    private UiSnapshot? GetSnapshot(string name, DateTimeOffset now, out string status)
    {
        var snapshot = source.Find(name);
        status = $"{name} 暂无可用快照";
        if (snapshot == null) return null;
        if (snapshot.Addon != name || snapshot.Generation < 0 || snapshot.Texts == null || snapshot.Texts.Count > 256)
        { status = $"{name} 快照结构不符合有界观察 schema"; return null; }
        if (!snapshot.Visible || snapshot.Truncated || !string.IsNullOrEmpty(snapshot.Error))
        { status = $"{name} 不可见、被截断或有读取失败"; return null; }
        if (snapshot.ObservedAt > now || now - snapshot.ObservedAt > MaxAge)
        { status = $"{name} 快照过期或时间异常"; return null; }
        status = $"{name} 显示快照可用";
        return snapshot;
    }

    private static bool ComponentPath(string? path, out uint component)
    {
        component = 0;
        if (path == null || path.Length > 64) return false;
        var parts = path.Split('/');
        return parts.Length == 3 && parts[0] == "root" && parts[2] == "20"
            && uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out component);
    }

    private static KeyboundObservation Empty(DateTimeOffset now, string status) =>
        new([], "", false, false, now, null, null, status + " 跨 Addon 非原子；AutomationEligible=false。");
}
