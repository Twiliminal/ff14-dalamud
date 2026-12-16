namespace NpcTalkAuto.Core;

public enum QuestAnswerKind { YesNo, List }

public sealed record QuestDialogueHint(string Prompt, bool? Yes, string? Answer)
{
    public QuestAnswerKind Kind => Yes.HasValue ? QuestAnswerKind.YesNo : QuestAnswerKind.List;

    public static bool TryParse(string message, string tag, out QuestDialogueHint? hint)
    {
        hint = null;
        if (string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(message) || message.Length > 8192) return false;
        var prefix = $"[{tag}] Question: '";
        if (!message.StartsWith(prefix, StringComparison.Ordinal)) return false;
        const string separator = "', scripted: ";
        var split = message.LastIndexOf(separator, StringComparison.Ordinal);
        if (split < prefix.Length) return false;
        var prompt = message[prefix.Length..split];
        var answer = message[(split + separator.Length)..];
        if (answer is "Yes" or "No")
        {
            if (string.IsNullOrWhiteSpace(prompt)) return false;
            hint = new(prompt, answer == "Yes", null);
            return true;
        }
        if (answer.Length < 3 || answer[0] != '\'' || answer[^1] != '\'') return false;
        var label = answer[1..^1];
        if (string.IsNullOrWhiteSpace(label)) return false;
        hint = new(prompt, null, label);
        return true;
    }
}

/// <summary>One decision bound to a current quest step and a single popup lifetime.</summary>
public sealed class QuestDialogueHints
{
    public const double MaxAgeSeconds = 120;
    private QuestDialogueHint? hint;
    private string scope = string.Empty;
    private string windowKey = string.Empty;
    private double receivedAt;

    public void Remember(QuestDialogueHint decision, string questScope, string popupKey, double now)
    {
        Clear();
        if (string.IsNullOrEmpty(questScope) || string.IsNullOrEmpty(popupKey) || !double.IsFinite(now)) return;
        hint = decision;
        scope = questScope;
        windowKey = popupKey;
        receivedAt = now;
    }

    public bool TryGet(string questScope, string popupKey, string prompt, double now, out QuestDialogueHint? decision)
    {
        decision = null;
        if (hint == null) return false;
        if (!double.IsFinite(now) || now < receivedAt || now - receivedAt > MaxAgeSeconds ||
            !string.Equals(scope, questScope, StringComparison.Ordinal) ||
            !string.Equals(windowKey, popupKey, StringComparison.Ordinal))
        {
            Clear();
            return false;
        }
        if (!string.Equals(hint.Prompt.Trim(), prompt.Trim(), StringComparison.Ordinal)) return false;
        decision = hint;
        return true;
    }

    public void Clear()
    {
        hint = null;
        scope = string.Empty;
        windowKey = string.Empty;
        receivedAt = 0;
    }
}
