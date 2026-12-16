namespace KeyboundAuto;

internal readonly record struct RegistrationKeyOption(string Label, int VirtualKey);

/// <summary>Explicit user choices for the registration NPC only; never reads or edits game bindings.</summary>
internal static class RegistrationConfirmKey
{
    internal const int DefaultVirtualKey = 0x60;
    internal static IReadOnlyList<RegistrationKeyOption> Options { get; } = Array.AsReadOnly(CreateOptions());

    internal static int Normalize(int virtualKey) => Options.Any(x => x.VirtualKey == virtualKey)
        ? virtualKey : DefaultVirtualKey;

    internal static string Describe(int virtualKey)
    {
        var normalized = Normalize(virtualKey);
        return Options.First(x => x.VirtualKey == normalized).Label;
    }

    private static RegistrationKeyOption[] CreateOptions()
    {
        var options = new List<RegistrationKeyOption>();
        for (var i = 0; i <= 9; i++) options.Add(new($"小键盘 {i}", 0x60 + i));
        for (var i = 1; i <= 12; i++) options.Add(new($"F{i}", 0x70 + i - 1));
        for (var i = 0; i <= 9; i++) options.Add(new($"数字 {i}（主键盘）", 0x30 + i));
        for (var i = 0; i < 26; i++) options.Add(new(((char)('A' + i)).ToString(), 0x41 + i));
        options.AddRange([
            new("空格", 0x20), new("Enter", 0x0D), new("Tab", 0x09), new("Backspace", 0x08),
            new("Insert", 0x2D), new("Delete", 0x2E), new("Home", 0x24), new("End", 0x23),
            new("Page Up", 0x21), new("Page Down", 0x22),
            new("方向键 ↑", 0x26), new("方向键 ↓", 0x28), new("方向键 ←", 0x25), new("方向键 →", 0x27),
        ]);
        return options.ToArray();
    }
}
