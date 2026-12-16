using System.Text;

namespace KeyboundAuto.Core.Reading;

/// <summary>
/// Parses already extracted plain text. SeString payload interpretation belongs to the Dalamud reader.
/// No case folding, trimming, punctuation replacement or guessed display-tag removal is performed.
/// </summary>
public static class TargetText
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly UnicodeEncoding StrictUtf16 = new(false, false, true);

    public static bool TryParseUtf8(ReadOnlySpan<byte> bytes, out string text, out string? error)
    {
        try { return TryValidate(StrictUtf8.GetString(bytes), out text, out error); }
        catch (DecoderFallbackException) { text = string.Empty; error = "Invalid UTF-8."; return false; }
    }

    public static bool TryValidate(string? source, out string text, out string? error)
    {
        text = string.Empty;
        if (string.IsNullOrEmpty(source)) { error = "Target is empty."; return false; }
        if (source.Length > 4096) { error = "Target exceeds the bounded text limit."; return false; }
        try { _ = StrictUtf16.GetByteCount(source); }
        catch (EncoderFallbackException) { error = "Invalid UTF-16."; return false; }
        foreach (var rune in source.EnumerateRunes())
        {
            if (Rune.IsControl(rune) || rune.Value is 0xFFFD)
            {
                error = "Target contains a control, raw SeString payload or replacement character.";
                return false;
            }
        }
        text = source;
        error = null;
        return true;
    }
}
