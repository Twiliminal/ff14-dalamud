namespace KeyboundAuto.Detection;

public sealed record TextObservation(string Path, uint NodeId, bool Visible, string Text, string RawHex, bool PlainText);
public sealed record ValueObservation(int Index, string Type, string? Text, long? Integer, string? RawHex = null, bool PlainText = true, double? Number = null);
public sealed record UiCaptureMetrics(int VisitedNodes, int SkippedHiddenComponents, int SkippedHiddenNodes,
    int DuplicatePointers, int FailedReads, int BytesRead, int ByteBudgetRemaining, bool DeadlineReached,
    IReadOnlyList<string> CapReasons, double ElapsedMilliseconds);
public sealed record InputFocusObservation(bool? TextInputActive, bool? TargetInterfaceMatch,
    bool? FocusedNodeMatch, bool GlobalRootsStable, string Status)
{
    public bool HasInputFocus => GlobalRootsStable && TextInputActive == true
        && TargetInterfaceMatch == true && FocusedNodeMatch == true;
}
/// <summary>
/// Copies from a type-checked, lifecycle-owned text input. Raw/evaluated buffers do
/// not prove gameplay acceptance or committed composition. IsActiveCandidate is
/// not a verified focus flag; cursor and selection units are unknown.
/// Callback metadata is raw diagnostic data, not an Enter/ACK interpretation;
/// callback addresses are never retained and no callback is invoked.
/// Null buffers mean that ownership or a bounded read could not be established.
/// </summary>
public sealed record TextInputObservation(string Path, string Type, bool OwnerNodeMatch, bool OwnerAddonMatch,
    string? RawText, string? RawHex, bool RawPlainText, string? EvaluatedText, string? EvaluatedRawHex,
    bool EvaluatedPlainText, bool? IsActiveCandidate, int? CursorPos, int? SelectionStart, int? SelectionEnd,
    string ReadingStatus, int? CallbackEventKind = null, bool? HasCallback = null, InputFocusObservation? Focus = null);
public sealed record UiSnapshot(string Addon, ushort AddonId, long Generation, bool Visible,
    DateTimeOffset ObservedAt, IReadOnlyList<TextObservation> Texts, IReadOnlyList<ValueObservation> Values,
    bool Truncated, string Error = "", UiCaptureMetrics? Metrics = null, string SourceEvent = "",
    IReadOnlyList<TextInputObservation>? TextInputs = null)
{
    public string ContentKey => $"{Visible}|{Error}|{Truncated}|" +
        string.Join('|', Texts.Select(t => $"{t.Path}:{t.Visible}:{t.RawHex}")) + "|" +
        string.Join('|', Values.Select(v => $"{v.Index}:{v.Type}:{v.Integer}:{v.RawHex}:{v.Text}:{v.Number?.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}")) + "|" +
        string.Join('|', (TextInputs ?? Array.Empty<TextInputObservation>()).Select(t =>
            $"{t.Path}:{t.Type}:{t.OwnerNodeMatch}:{t.OwnerAddonMatch}:{t.RawHex}:{t.RawPlainText}:{t.EvaluatedRawHex}:{t.EvaluatedPlainText}:{t.IsActiveCandidate}:{t.CursorPos}:{t.SelectionStart}:{t.SelectionEnd}:{t.ReadingStatus}:{t.CallbackEventKind}:{t.HasCallback}:{t.Focus}"));
}

internal static class ProbeText
{
    // Empty labels are valid probe observations. TargetReader independently rejects empty targets.
    public static bool TryPlainUtf8(ReadOnlySpan<byte> bytes, out string text)
    {
        if (bytes.IsEmpty) { text = string.Empty; return true; }
        return KeyboundAuto.Core.Reading.TargetText.TryParseUtf8(bytes, out text, out _);
    }
}
