using System.Text;

namespace KeyboundAuto.Core.WordAutomation;

/// <summary>Offline fixture source only; never reads a game or upgrades display observations.</summary>
public sealed class MockWordStateReader : IWordStateReader
{
    public WordStateSnapshot Current { get; set; } = WordStateSnapshot.Unavailable(DateTimeOffset.UnixEpoch, "No mock word data.");
    public WordStateSnapshot Read() => Current;
}

public sealed record MockWordInputEvent(string Kind, Rune? Character = null, WordSubmissionAttempt? Attempt = null);

/// <summary>Offline key ownership model. It sends no operating-system or game input and creates no ACKs.</summary>
public sealed class MockWordInputBackend(string id = "MockWordInput") : IWordInputBackend
{
    private Rune? heldRune;
    private WordSubmissionAttempt? heldCommit;
    public string Id => id;
    public string Status => "Offline mock only; no native input.";
    public bool IsAvailable { get; set; } = true;
    public bool FailNextRuneDown { get; set; }
    public bool FailNextRuneUp { get; set; }
    public bool FailNextCommitDown { get; set; }
    public bool FailNextCommitUp { get; set; }
    public bool ThrowOnCancel { get; set; }
    public List<MockWordInputEvent> Events { get; } = [];

    public bool TryRuneDown(Rune character, out string? error)
    {
        error = "Mock Rune down refused.";
        if (!IsAvailable || heldRune != null || heldCommit != null || FailNextRuneDown) { FailNextRuneDown = false; return false; }
        heldRune = character; Events.Add(new("RuneDown", character)); error = null; return true;
    }
    public bool TryRuneUp(Rune character, out string? error)
    {
        error = "Mock Rune up refused.";
        if (heldRune != character || FailNextRuneUp) { FailNextRuneUp = false; return false; }
        heldRune = null; Events.Add(new("RuneUp", character)); error = null; return true;
    }
    public bool TryCommitDown(WordSubmissionAttempt attempt, out string? error)
    {
        error = "Mock commit down refused.";
        if (!IsAvailable || heldRune != null || heldCommit != null || FailNextCommitDown) { FailNextCommitDown = false; return false; }
        heldCommit = attempt; Events.Add(new("CommitDown", Attempt: attempt)); error = null; return true;
    }
    public bool TryCommitUp(WordSubmissionAttempt attempt, out string? error)
    {
        error = "Mock commit up refused.";
        if (heldCommit != attempt || FailNextCommitUp) { FailNextCommitUp = false; return false; }
        heldCommit = null; Events.Add(new("CommitUp", Attempt: attempt)); error = null; return true;
    }
    public void Cancel()
    {
        if (ThrowOnCancel) throw new InvalidOperationException("Mock release failure.");
        if (heldRune is { } rune) Events.Add(new("RuneUp", rune));
        if (heldCommit is { } attempt) Events.Add(new("CommitUp", Attempt: attempt));
        heldRune = null; heldCommit = null; Events.Add(new("Cancel"));
    }
}
