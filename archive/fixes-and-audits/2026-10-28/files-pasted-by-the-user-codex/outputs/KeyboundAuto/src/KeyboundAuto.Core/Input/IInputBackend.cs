using System.Text;

namespace KeyboundAuto.Core.Input;

/// <summary>All methods must return immediately. Implementations own and release only their own injected keys.</summary>
public interface IInputBackend
{
    string Id { get; }
    string Status { get; }
    bool IsAvailable { get; }
    bool TryKeyDown(Rune character, out string? error);
    bool TryKeyUp(Rune character, out string? error);
    void Cancel();
}

public readonly record struct MockInputEvent(string Operation, Rune? Character);

public sealed class MockInputBackend : IInputBackend
{
    private Rune? held;
    public MockInputBackend(string id = "Mock") => Id = id;
    public string Id { get; }
    public string Status => IsAvailable ? "Offline mock only" : "Mock unavailable";
    public bool IsAvailable { get; set; } = true;
    public bool FailNextDown { get; set; }
    public bool FailNextUp { get; set; }
    public List<MockInputEvent> Events { get; } = [];

    public bool TryKeyDown(Rune character, out string? error)
    {
        if (!IsAvailable || FailNextDown || held is not null)
        {
            FailNextDown = false;
            error = "Mock refused key down.";
            return false;
        }
        held = character;
        Events.Add(new("Down", character));
        error = null;
        return true;
    }

    public bool TryKeyUp(Rune character, out string? error)
    {
        if (FailNextUp)
        {
            FailNextUp = false;
            error = "Mock refused key up.";
            return false;
        }
        if (held != character)
        {
            error = "Mock key release does not match held key.";
            return false;
        }
        Events.Add(new("Up", character));
        held = null;
        error = null;
        return true;
    }

    public void Cancel()
    {
        if (held is { } character)
        {
            Events.Add(new("Up", character));
            held = null;
        }
        Events.Add(new("Cancel", null));
    }
}
