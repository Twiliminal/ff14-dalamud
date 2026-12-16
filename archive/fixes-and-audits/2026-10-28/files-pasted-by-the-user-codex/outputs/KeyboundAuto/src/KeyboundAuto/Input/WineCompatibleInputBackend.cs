using System.Text;
using System.Runtime.InteropServices;
using KeyboundAuto.Core.Input;
using KeyboundAuto.Core.Reading;

namespace KeyboundAuto.Input;

/// <summary>
/// Experimental SendInput/KEYEVENTF_UNICODE transport shared by Windows and Wine.
/// A native successful return is transport evidence only, never acceptance by the game.
/// Readiness is session-only and each Rune must receive exact observed game feedback.
/// </summary>
public sealed class WineCompatibleInputBackend : IInputBackend
{
    private readonly IWin32InputApi native;
    // Replaced as a complete immutable value; the ImGui rendering thread may read diagnostics.
    private Rune[] verified = [];
    private string verifiedCharacters = string.Empty;
    private readonly List<ushort> held = [];
    private Rune? heldRune;
    private CalibrationProbe? probe;
    private (TargetIdentity Identity, int Progress, string Text)? lastProbeAttempt;
    private bool downMayHaveBeenInserted;
    private bool failed;
    private string? verifiedContext;
    private string status = "Uncalibrated: no game-accepted character has been observed.";

    public WineCompatibleInputBackend(IWin32InputApi? native = null) => this.native = native ?? new Win32InputApi();
    public string Id => "SendInput Unicode (experimental Windows/Wine)";
    public string Status => status;
    public bool IsAvailable => native.IsSupported && !failed && verified.Length > 0;
    public string CalibrationStatus { get; private set; } = "Not tested in this plugin session.";
    public bool IsCalibrating => probe is not null;
    public string VerifiedCharacters => verifiedCharacters;
    public InputRuntimeDiagnostics RuntimeDiagnostics => native.Diagnose();
    public bool IsFocused => native.IsGameFocused(out _);
    public bool IsCharacterVerified(Rune character) => verified.Contains(character);

    public bool TryKeyDown(Rune character, out string? error)
    {
        var diagnostics = native.Diagnose();
        if (verifiedContext is not null && verifiedContext != Context(diagnostics))
        {
            ClearCalibrationEvidence(clearProbeAttempt: false);
            error = "Keyboard layout, IME state, or Wine runtime changed; session acceptance evidence was cleared.";
            return false;
        }
        if (!IsAvailable || !verified.Contains(character))
        {
            error = $"Rune U+{character.Value:X} has not been accepted and confirmed in this plugin session.";
            return false;
        }
        return KeyDown(character, out error);
    }

    private bool KeyDown(Rune character, out string? error)
    {
        downMayHaveBeenInserted = false;
        error = null;
        if (held.Count > 0 || heldRune is not null)
        {
            error = "An injected character is still held.";
            return false;
        }
        if (Rune.IsControl(character))
        {
            error = "Control characters are not supported by this text transport.";
            return false;
        }
        if (!native.IsGameFocused(out var focusReason))
        {
            error = focusReason;
            return false;
        }
        if (native.HasPressedModifiers())
        {
            error = "Release Shift/Ctrl/Alt/Windows keys before calibration or automation.";
            return false;
        }
        try
        {
            var units = character.ToString().Select(c => (ushort)c).ToArray();
            // Recheck immediately before entering the shared OS input queue. The OS does
            // not provide an atomic 'only if foreground HWND is X' SendInput operation.
            if (!native.IsGameFocused(out focusReason))
            {
                error = focusReason;
                return false;
            }
            // Keep ownership of all units before the call, including a partial native send.
            // KEYEVENTF_UNICODE sends VK_PACKET and the game may still ignore it.
            held.AddRange(units);
            heldRune = character;
            downMayHaveBeenInserted = true; // An exception after entering native code cannot prove zero insertion.
            var count = native.SendUnicode(units, false, out var nativeError);
            downMayHaveBeenInserted = count > 0;
            if (count != units.Length)
            {
                if (count < units.Length)
                {
                    held.Clear();
                    held.AddRange(units.Take((int)count));
                }
                error = $"SendInput accepted {count}/{units.Length} UTF-16 down events; Win32 error {nativeError}. No retry.";
                failed = true;
                status = error;
                ReleaseOwned(out _);
                return false;
            }
            status = $"Sent U+{character.Value:X}; waiting for release and actual game feedback.";
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            error = $"Native input failed: {e.GetType().Name}: {e.Message}";
            failed = true;
            status = error;
            ReleaseOwned(out _);
            return false;
        }
    }

    public bool TryKeyUp(Rune character, out string? error)
    {
        if (heldRune != character)
        {
            error = "Release does not match the injected character.";
            return false;
        }
        return ReleaseOwned(out error);
    }

    private bool ReleaseOwned(out string? error)
    {
        error = null;
        if (held.Count == 0)
        {
            heldRune = null;
            return true;
        }
        try
        {
            // Cleanup releases only our own VK_PACKET events even after focus loss. No new
            // character down is sent while unfocused, and no physical modifier is released.
            var units = held.ToArray();
            var count = native.SendUnicode(units, true, out var nativeError);
            if (count != units.Length)
            {
                if (count < units.Length && count > 0) held.RemoveRange(0, (int)count);
                error = $"SendInput accepted {count}/{units.Length} release events; Win32 error {nativeError}.";
                failed = true;
                status = error;
                return false;
            }
            held.Clear();
            heldRune = null;
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            error = $"Native release failed: {e.GetType().Name}: {e.Message}";
            failed = true;
            status = error;
            return false;
        }
    }

    public void Cancel()
    {
        if (probe is not null) CalibrationStatus = "Calibration cancelled; no acceptance inferred.";
        probe = null;
        if (!ReleaseOwned(out var error))
            throw new InvalidOperationException(error ?? "Unable to release an owned input event.");
    }

    public void RevokeCalibration() => ClearCalibrationEvidence(clearProbeAttempt: true);

    private void ClearCalibrationEvidence(bool clearProbeAttempt)
    {
        try { Cancel(); }
        finally
        {
            verified = [];
            verifiedCharacters = string.Empty;
            verifiedContext = null;
            if (clearProbeAttempt) lastProbeAttempt = null;
            // A failed release remains a hard failure; do not make a still-held event ready again.
            failed = held.Count != 0;
            CalibrationStatus = "Session acceptance evidence cleared.";
            status = failed ? "Owned release failed; investigate native input diagnostics before retrying cleanup."
                : "Uncalibrated: no game-accepted character has been observed.";
        }
    }

    /// <summary>Caller must stop automation first. Sends only the next verified-reader character.</summary>
    public bool BeginCalibration(TargetSnapshot target, DateTimeOffset now, out string? error)
    {
        error = null;
        if (probe is not null || held.Count != 0 || failed)
        {
            error = "Calibration is busy or a native failure must first be investigated/reset.";
            return false;
        }
        if (!ValidProbeSnapshot(target, now) || target.Phase != MiniGamePhase.Active || target.IsComplete
            || target.EnteredCharacters >= target.CharacterCount)
        {
            error = "A fresh trusted single active target with a reliable identity and remaining text is required.";
            return false;
        }
        if (lastProbeAttempt is { } attempt && attempt.Identity == target.Identity
            && (target.EnteredCharacters <= attempt.Progress || target.Text != attempt.Text))
        {
            error = "Probe progress did not advance or text changed under the same identity. Wait for verified forward game progress/new identity, or explicitly revoke calibration after inspecting the game.";
            return false;
        }
        var diagnostics = native.Diagnose();
        if (!diagnostics.NativeApiAvailable || diagnostics.ImeState == "Open")
        {
            error = "Native API unavailable or IME is open; close the IME before testing.";
            return false;
        }
        if (verifiedContext is not null && verifiedContext != Context(diagnostics)) ClearCalibrationEvidence(clearProbeAttempt: false);
        var character = target.Text.EnumerateRunes().ElementAt(target.EnteredCharacters);
        if (!KeyDown(character, out error))
        {
            if (downMayHaveBeenInserted) lastProbeAttempt = (target.Identity, target.EnteredCharacters, target.Text);
            return false;
        }
        lastProbeAttempt = (target.Identity, target.EnteredCharacters, target.Text);
        probe = new(target, character, now, diagnostics.KeyboardLayout, diagnostics.ImeState);
        CalibrationStatus = $"Single-character probe U+{character.Value:X}: waiting for release and progress +1.";
        return true;
    }

    /// <summary>Run once per Framework update. Does not sleep, wait, or send another character.</summary>
    public void UpdateCalibration(TargetSnapshot target, DateTimeOffset now)
    {
        if (probe is not { } active) return;
        if (now >= active.StartedAt && now - active.StartedAt < TimeSpan.FromMilliseconds(15)
            && ValidProbeSnapshot(target, now) && target.Identity == active.Before.Identity && target.Text == active.Before.Text
            && target.EnteredCharacters >= active.Before.EnteredCharacters
            && target.EnteredCharacters <= active.Before.EnteredCharacters + 1
            && native.IsGameFocused(out _))
        {
            var earlyDiagnostics = native.Diagnose();
            if (earlyDiagnostics.KeyboardLayout == active.KeyboardLayout && earlyDiagnostics.ImeState == active.ImeState)
                return; // Normal release occurs on a later Framework tick, never via sleep.
        }
        if (!ReleaseOwned(out var releaseError))
        {
            probe = null;
            CalibrationStatus = releaseError ?? "Release failed.";
            return;
        }
        if (now < active.StartedAt || now - active.StartedAt > TimeSpan.FromSeconds(2))
        {
            probe = null;
            CalibrationStatus = "Calibration deadline exceeded or clock moved backwards; no acceptance inferred.";
            return;
        }
        if (!native.IsGameFocused(out var focusReason))
        {
            probe = null;
            CalibrationStatus = $"Calibration stopped after focus loss: {focusReason}";
            return;
        }
        var diagnostics = native.Diagnose();
        if (diagnostics.KeyboardLayout != active.KeyboardLayout || diagnostics.ImeState != active.ImeState)
        {
            ClearCalibrationEvidence(clearProbeAttempt: false);
            CalibrationStatus = "Keyboard layout or IME state changed during calibration; all acceptance evidence cleared.";
            return;
        }
        if (!ValidProbeSnapshot(target, now) || target.Identity != active.Before.Identity || target.Text != active.Before.Text)
        {
            probe = null;
            CalibrationStatus = "Target changed or data became untrusted; no acceptance inferred.";
            return;
        }
        var delta = target.EnteredCharacters - active.Before.EnteredCharacters;
        if (delta == 1 && target.ObservedAt > active.Before.ObservedAt && target.ObservedAt > active.StartedAt)
        {
            if (!verified.Contains(active.Character)) verified = [..verified, active.Character];
            verifiedCharacters = string.Concat(verified.OrderBy(r => r.Value).Select(r => r.ToString()));
            verifiedContext = Context(diagnostics);
            probe = null;
            CalibrationStatus = $"Observed exact progress +1 for U+{active.Character.Value:X}; this Rune is allowed for this session only.";
            status = $"{verified.Length} Rune(s) confirmed by game feedback; all other characters remain blocked.";
            return;
        }
        if (delta != 0)
        {
            probe = null;
            CalibrationStatus = "Unexpected progress change; no acceptance inferred.";
        }
    }

    private static bool ValidProbeSnapshot(TargetSnapshot target, DateTimeOffset now) =>
        target.IsTrusted && target.Identity.IsValid && target.ActiveTargetCount == 1
        && target.Phase is MiniGamePhase.Active or MiniGamePhase.TargetComplete
        && TargetText.TryValidate(target.Text, out _, out _)
        && target.EnteredCharacters >= 0 && target.EnteredCharacters <= target.CharacterCount
        && now >= target.ObservedAt && now - target.ObservedAt <= TimeSpan.FromMilliseconds(500);

    private static string Context(InputRuntimeDiagnostics diagnostics) =>
        $"{diagnostics.KeyboardLayout}|{diagnostics.ImeState}|{diagnostics.WineVersion}|{diagnostics.NativeApiAvailable}";

    private sealed record CalibrationProbe(TargetSnapshot Before, Rune Character, DateTimeOffset StartedAt,
        string KeyboardLayout, string ImeState);
}
