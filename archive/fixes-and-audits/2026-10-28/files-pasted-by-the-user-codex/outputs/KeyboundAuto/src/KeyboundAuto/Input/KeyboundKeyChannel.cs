namespace KeyboundAuto.Input;

/// <summary>Only the three keys used by the practical whole-word workflow are permitted.</summary>
public enum KeyboundGameKey : ushort { Return = 13, Control = 17, Numpad0 = 96 }
public interface IKeyboundWindowMessages
{
    bool IsForeground(nint window, out string error);
    /// <summary>False means not dispatched; an exception can mean unknown dispatch status.</summary>
    bool Send(nint window, KeyboundGameKey key, bool release, out string error);
}

/// <summary>One owned down at a time; normal releases run on a later Framework update.</summary>
public sealed class KeyboundKeyChannel(Func<nint> window, IKeyboundWindowMessages messages)
{
    private (nint Window, KeyboundGameKey Key, long Frame)? held;
    private long frame;
    public bool IsBusy => held != null;
    public bool TryPress(KeyboundGameKey key, out string error)
    {
        error = "";
        if (key is not KeyboundGameKey.Return and not KeyboundGameKey.Control and not KeyboundGameKey.Numpad0)
        { error = "Only Return, Control and Numpad0 are supported."; return false; }
        if (held != null) { error = "The previous key is awaiting its later-frame release."; return false; }
        var hwnd = window();
        if (hwnd == 0) { error = "No game window is available."; return false; }
        if (!messages.IsForeground(hwnd, out error)) return false;
        // Retain ownership if native dispatch throws: cancellation must not forget
        // a possibly delivered down. A false result explicitly means no dispatch.
        held = (hwnd, key, frame);
        if (!messages.Send(hwnd, key, false, out error)) { held = null; return false; }
        return true;
    }
    public void Update()
    {
        ++frame;
        if (held is { } h && frame > h.Frame) Release();
    }
    public void Cancel() { if (held != null) Release(); }
    private void Release()
    {
        var h = held!.Value;
        if (!messages.Send(h.Window, h.Key, true, out var error))
            throw new InvalidOperationException($"Owned {h.Key} release failed: {error}");
        held = null;
    }
}
