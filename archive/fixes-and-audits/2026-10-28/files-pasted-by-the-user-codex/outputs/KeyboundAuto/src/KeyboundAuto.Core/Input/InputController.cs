using System.Text;
using KeyboundAuto.Core.Automation;
using KeyboundAuto.Core.Reading;

namespace KeyboundAuto.Core.Input;

public enum InputStep { Idle, Pressed, Held, Released, AwaitingFeedback, Confirmed, Error }

/// <summary>One in-flight Rune; no queued string and no sleeping or background game access.</summary>
public sealed class InputController
{
    private IInputBackend backend;
    private TargetIdentity identity;
    private string targetText = string.Empty;
    private Rune character;
    private DateTimeOffset pressedAt;
    private DateTimeOffset nextAllowed;
    private bool held;
    private int baseProgress;

    public InputController(IInputBackend backend) => this.backend = backend;
    public bool HasPending { get; private set; }
    public bool IsHoldingKey => held;
    public int? ExpectedProgress => HasPending ? baseProgress + 1 : null;
    public string? Error { get; private set; }
    public long ConfirmedCharacters { get; private set; }

    public InputStep Start(TargetSnapshot snapshot, DateTimeOffset now)
    {
        if (HasPending) return Fail("An input is already pending.");
        if (now < nextAllowed) return InputStep.Idle;
        if (!backend.IsAvailable) return Fail("Input backend is unavailable or not calibrated.");
        if (!snapshot.IsTrusted || !snapshot.Identity.IsValid || snapshot.ActiveTargetCount != 1
            || !TargetText.TryValidate(snapshot.Text, out _, out _) || snapshot.Phase != MiniGamePhase.Active
            || snapshot.IsComplete || snapshot.EnteredCharacters < 0 || snapshot.EnteredCharacters >= snapshot.CharacterCount)
            return Fail("Untrusted or invalid input target.");
        character = snapshot.Text.EnumerateRunes().ElementAt(snapshot.EnteredCharacters);
        identity = snapshot.Identity;
        targetText = snapshot.Text;
        baseProgress = snapshot.EnteredCharacters;
        pressedAt = now;
        try
        {
            if (!backend.TryKeyDown(character, out var error)) return Fail(error ?? "Key down failed.");
        }
        catch (Exception ex) { return Fail($"Input backend key down exception: {ex.GetType().Name}: {ex.Message}"); }
        held = true;
        HasPending = true;
        Error = null;
        return InputStep.Pressed;
    }

    public InputStep Tick(TargetSnapshot snapshot, DateTimeOffset now, AutomationOptions options)
    {
        if (!HasPending) return InputStep.Idle;
        if (!backend.IsAvailable) return Fail("Input backend became unavailable.");
        if (!snapshot.IsTrusted || snapshot.Identity != identity || snapshot.Text != targetText)
            return Fail("Target identity or text changed while input was pending.");
        if (snapshot.EnteredCharacters < baseProgress || snapshot.EnteredCharacters > baseProgress + 1)
            return Fail("Unexpected game progress; refusing to guess or resend.");
        if (snapshot.EnteredCharacters == baseProgress + 1 && snapshot.ObservedAt <= pressedAt)
            return Fail("The progress observation predates the injected character; it cannot confirm acceptance.");
        if (now < pressedAt) return Fail("Clock moved backwards during input.");
        if (held)
        {
            if (now - pressedAt < options.KeyHold) return InputStep.Held;
            try
            {
                if (!backend.TryKeyUp(character, out var error)) return Fail(error ?? "Key up failed.");
            }
            catch (Exception ex) { return Fail($"Input backend key up exception: {ex.GetType().Name}: {ex.Message}"); }
            held = false;
            return InputStep.Released;
        }
        if (snapshot.EnteredCharacters == baseProgress + 1)
        {
            HasPending = false;
            ConfirmedCharacters++;
            nextAllowed = now + options.CharacterInterval;
            return InputStep.Confirmed;
        }
        if (now - pressedAt >= options.FeedbackTimeout)
            return Fail("Game did not confirm the character before timeout; no retry was sent.");
        return InputStep.AwaitingFeedback;
    }

    public bool ChangeBackend(IInputBackend replacement)
    {
        if (!Cancel()) return false;
        backend = replacement;
        return true;
    }

    /// <summary>Clears pending work even if native cleanup throws; caller must treat a cleanup error as fatal.</summary>
    public bool Cancel()
    {
        HasPending = false;
        held = false;
        nextAllowed = default;
        try { backend.Cancel(); return true; }
        catch (Exception ex) { Error = $"Input cancellation failed: {ex.GetType().Name}: {ex.Message}"; return false; }
    }

    private InputStep Fail(string message)
    {
        Error = message;
        var cleanup = Cancel();
        if (cleanup) Error = message;
        return InputStep.Error;
    }
}
