using Dalamud.Game.Text.SeStringHandling;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KeyboundAuto.Core.Reading;

namespace KeyboundAuto.Detection;

internal sealed record EventValueObservation(int Index, string Type, long? Integer = null,
    ulong? Unsigned = null, double? Number = null, string? Text = null, string? RawHex = null, bool PlainText = true);
internal sealed record AddonLifetimeObservation(string Addon, long Generation, string Event);
internal sealed record AddonEventObservation(string Addon, long Generation, string Event,
    DateTimeOffset ObservedAt, string DataSource, uint ReportedValueCount, EventValueObservation[] Values,
    bool Truncated, string Error = "", string? NativeEventType = null, int? EventParam = null);

/// <summary>Copies callback-owned parameters only while their lifecycle callback is executing.</summary>
internal sealed class AddonEventInspector
{
    private readonly BoundedMemoryReader memory = new();

    public unsafe AddonEventObservation CaptureValues(string addon, long generation, string sourceEvent,
        nint address, uint count, DateTimeOffset now)
    {
        memory.Reset();
        var values = new List<EventValueObservation>();
        var truncated = count > 32;
        var error = "";
        for (var i = 0; i < Math.Min(count, 32); ++i)
        {
            if (!memory.TryRead<AtkValue>(address + i * sizeof(AtkValue), out var value))
            { error = "Callback value copy failed or bounded budget/deadline reached."; break; }
            var type = value.Type.ToString();
            switch (value.Type)
            {
                case AtkValueType.Bool: values.Add(new(i, type, Integer: value.Bool ? 1 : 0)); break;
                case AtkValueType.Int: values.Add(new(i, type, Integer: value.Int)); break;
                case AtkValueType.Int64: values.Add(new(i, type, Integer: value.Int64)); break;
                case AtkValueType.UInt: values.Add(new(i, type, Unsigned: value.UInt)); break;
                case AtkValueType.UInt64: values.Add(new(i, type, Unsigned: value.UInt64)); break;
                case AtkValueType.Float:
                    values.Add(new(i, type, Number: float.IsFinite(value.Float) ? value.Float : null)); break;
                case AtkValueType.String:
                case AtkValueType.ConstString:
                case AtkValueType.ManagedString:
                    if (!memory.TryCString((nint)value.String.Value, out var bytes))
                    {
                        error = "Callback string copy failed or bounded budget/deadline reached.";
                        values.Add(new(i, type, Text: "<unreadable>", PlainText: false));
                        break;
                    }
                    var plain = bytes.Length == 0 || TargetText.TryParseUtf8(bytes, out _, out _);
                    string text;
                    try { text = SeString.Parse(bytes).TextValue; }
                    catch { text = "<invalid UTF-8/SeString>"; plain = false; }
                    values.Add(new(i, type, Text: text, RawHex: Convert.ToHexString(bytes), PlainText: plain));
                    break;
                default: values.Add(new(i, type)); break;
            }
        }
        return new(addon, generation, sourceEvent, now, "Lifecycle callback parameters (not persistent UI state)",
            count, values.ToArray(), truncated, error);
    }
}
