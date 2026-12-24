// Match the Simplified Chinese Addon sheet, including the extra warning in
// 11621/13899. These guards only run inside AutoRevive, while incapacitated.
public static class RescueText
{
    static string Normalize(string text) => (text ?? "").Replace("\r","").Replace("\n","")
        .Replace(" ","").Replace("　","").Replace("\t","").Trim();

    static bool Slot(string body, string start, string end)
    {
        if (!body.StartsWith(start,StringComparison.Ordinal) || !body.EndsWith(end,StringComparison.Ordinal)) return false;
        int n = body.Length-start.Length-end.Length;
        if (n<1 || n>80) return false;
        string slot=body.Substring(start.Length,n);
        return !slot.Contains('？') && !slot.Contains('?') && !slot.Contains('。') && !slot.Contains('※');
    }

    public static bool Return(string text)
    {
        string s = Normalize(text);
        const string info = "※陷入无法战斗状态超过10分钟后将会自动返回开始地点。";
        if (s.EndsWith(info,StringComparison.Ordinal)) s = s.Substring(0,s.Length-info.Length);
        return Slot(s,"确定要回到“","”的开始地点吗？") ||
            Slot(s,"陷入无法战斗状态。要传送到返回点吗？当前返回点：","");
    }

    public static bool Reject(string text, string template)
    {
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (template == null || !template.Contains("开始地点",StringComparison.Ordinal)) return false;
        string s = Normalize(text);
        return !Return(s) && s != "接受复活吗？" && !Slot(s,"接受","发动的“完全复活”吗？");
    }
}
