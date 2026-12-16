using System.Text;
using System.Text.Json;

namespace DiagnosticControl;

public sealed record DiagnosticCommand(int Sequence, string Action, string Plugin, int TimeoutSeconds)
{
    public bool DesiredLoaded => Action == "load";
    public string OfficialCommand => (DesiredLoaded ? "/xlenableplugintemp \"" : "/xldisableplugintemp \"") + Plugin + "\"";
}

public static class CommandPolicy
{
    public const int MaxBytes = 32768;
    public static readonly IReadOnlySet<string> AllowedPlugins = new HashSet<string>(StringComparer.Ordinal)
    {
        "AntiAfkKick-Dalamud", "AutoDuty", "Automaton", "BossMod", "Gearsetter", "GlamourLog", "I-Ching-GL",
        "IINACT", "KeyKing", "KeyboundAuto", "Lifestream", "NecroLens", "PalacePal", "PandorasBox",
        "Questionable", "RotationSolver", "Splatoon", "Stylist", "TextAdvance", "WrathCombo", "vnavmesh",
    };

    public static IReadOnlyList<DiagnosticCommand> Parse(string text)
    {
        if (Encoding.UTF8.GetByteCount(text) > MaxBytes) throw new InvalidDataException("document_too_large");
        using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 8 });
        var root = doc.RootElement;
        ExactKeys(root, ["version", "commands"], []);
        if (root.GetProperty("version").GetInt32() != 1) throw new InvalidDataException("unsupported_version");
        var items = root.GetProperty("commands");
        if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() > 128) throw new InvalidDataException("invalid_commands");
        var result = new List<DiagnosticCommand>();
        int previous = 0;
        foreach (var item in items.EnumerateArray())
        {
            ExactKeys(item, ["sequence", "action", "plugin"], ["timeoutSeconds"]);
            if (!item.GetProperty("sequence").TryGetInt32(out int sequence) || sequence <= previous || sequence > 1000000) throw new InvalidDataException("invalid_sequence");
            string? action = item.GetProperty("action").GetString();
            string? plugin = item.GetProperty("plugin").GetString();
            if (action is not ("load" or "unload")) throw new InvalidDataException("action_not_allowed");
            if (plugin == null || !AllowedPlugins.Contains(plugin)) throw new InvalidDataException("plugin_not_allowed");
            int timeout = item.TryGetProperty("timeoutSeconds", out var value) ? value.GetInt32() : 30;
            if (timeout is < 3 or > 120) throw new InvalidDataException("invalid_timeout");
            result.Add(new(sequence, action, plugin, timeout)); previous = sequence;
        }
        return result;
    }

    private static void ExactKeys(JsonElement value, string[] required, string[] optional)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("expected_object");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in value.EnumerateObject())
            if (!seen.Add(field.Name) || (!required.Contains(field.Name) && !optional.Contains(field.Name))) throw new InvalidDataException("unknown_or_duplicate_field");
        if (required.Any(k => !seen.Contains(k))) throw new InvalidDataException("missing_field");
    }

    public static string ValidateScope(string configDirectory)
    {
        var own = new DirectoryInfo(Path.GetFullPath(configDirectory));
        var parent = own.Parent;
        var root = parent?.Parent;
        if (own.Name != "DiagnosticControl" || parent?.Name != "pluginConfigs" || root == null) throw new InvalidDataException("invalid_test_scope");
        foreach (var directory in new[] { own, parent, root })
            if (!directory.Exists || (directory.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("invalid_test_scope");
        Marker(Path.Combine(own.FullName, "diagnostic-control.allow"), "ISOLATED_TEST_ONLY");
        Marker(Path.Combine(root.FullName, "codex-isolated-test.marker"), "FF14_OFFLINE_DIAGNOSTIC_TESTROOT");
        return own.FullName;
    }

    public static void RegularFileIfExists(string path)
    {
        if (File.Exists(path) && (File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) throw new InvalidDataException("unsafe_control_file");
    }

    private static void Marker(string path, string expected)
    {
        RegularFileIfExists(path);
        if (!File.Exists(path) || new FileInfo(path).Length > 128 || File.ReadAllText(path).Trim() != expected) throw new InvalidDataException("test_marker_missing");
    }
}
