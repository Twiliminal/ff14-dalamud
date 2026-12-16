using KeyboundAuto.Core.Input;
using KeyboundAuto.Core.Reading;

namespace KeyboundAuto.Core.Automation;

/// <summary>
/// Framework-thread state machine. Call Tick once per frame with the current focus state.
/// Enabling, resuming and recovering from an error always require a deliberate caller action.
/// </summary>
public sealed class AutomationStateMachine
{
    private readonly ITargetReader reader;
    private IInputBackend backend;
    private readonly HashSet<TargetIdentity> retiredIdentities = [];
    private TargetIdentity? currentIdentity;
    private string currentText = string.Empty;
    private int confirmedProgress;
    private DateTimeOffset? lastTick;
    private DateTimeOffset? lastObservedAt;
    private DateTimeOffset? freshAfter;
    private bool establishFreshBarrier;

    public AutomationStateMachine(ITargetReader reader, IInputBackend backend, AutomationOptions? options = null)
    {
        this.reader = reader;
        this.backend = backend;
        Options = options ?? new();
        Input = new(backend);
    }

    public AutomationOptions Options { get; }
    public InputController Input { get; }
    public bool Enabled { get; private set; }
    public AutomationState State { get; private set; } = AutomationState.IDLE;
    public string Status { get; private set; } = "Automatic input is disabled.";
    public TargetSnapshot? LastSnapshot { get; private set; }
    public string BackendId => backend.Id;

    public void Enable()
    {
        if (!Input.Cancel()) { Fail(Input.Error ?? "Cancellation failed."); return; }
        ResetTarget();
        retiredIdentities.Clear();
        lastTick = null;
        lastObservedAt = null;
        freshAfter = null;
        establishFreshBarrier = true;
        Enabled = true;
        Set(AutomationState.DETECTING, "Waiting for trusted game data and a calibrated backend.");
    }

    public void Pause(string reason = "Paused by user.")
    {
        if (!Enabled || State is AutomationState.ERROR or AutomationState.COMPLETED) return;
        if (!Input.Cancel()) { Fail(Input.Error ?? "Cancellation failed."); return; }
        Set(AutomationState.PAUSED, reason);
    }

    public void Resume()
    {
        if (!Enabled || State != AutomationState.PAUSED) return;
        // A cancelled down event can still have been consumed. Adopt a fresh game count on resume.
        ResetTarget();
        lastTick = null;
        lastObservedAt = null;
        freshAfter = null;
        establishFreshBarrier = true;
        Set(AutomationState.DETECTING, "Resumed; validating a fresh target snapshot.");
    }

    public void Stop()
    {
        Enabled = false;
        if (!Input.Cancel()) { Fail(Input.Error ?? "Cancellation failed."); return; }
        ResetTarget();
        retiredIdentities.Clear();
        freshAfter = null;
        establishFreshBarrier = false;
        Set(AutomationState.IDLE, "Stopped; all pending input has been cancelled.");
    }

    public void ChangeBackend(IInputBackend replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        if (!Input.ChangeBackend(replacement)) { Fail(Input.Error ?? "Cancellation failed."); return; }
        backend = replacement;
        ResetTarget();
        if (Enabled) Set(AutomationState.PAUSED, "Backend changed. Resume explicitly after verifying the new backend.");
    }

    public void Tick(DateTimeOffset now, bool gameHasFocus)
    {
        if (!Enabled || State is AutomationState.ERROR or AutomationState.COMPLETED) return;
        if (State == AutomationState.PAUSED) return;
        if (lastTick is { } previousTick && now < previousTick) { Fail("Clock moved backwards; input cancelled."); return; }
        lastTick = now;
        if (!Options.IsValid) { Fail("Invalid timing options."); return; }
        if (!gameHasFocus) { Pause("Game focus was lost. Resume explicitly after returning to the game."); return; }
        TargetSnapshot snapshot;
        try { snapshot = reader.Read(); }
        catch (Exception ex) { Fail($"Target reader failed: {ex.GetType().Name}: {ex.Message}"); return; }
        LastSnapshot = snapshot;
        if (!snapshot.IsTrusted)
        {
            if (currentIdentity is not null || Input.HasPending) Fail($"Game data lost trust: {snapshot.Detail}");
            else Set(AutomationState.DETECTING, $"No trusted target: {snapshot.Detail}");
            return;
        }
        if (snapshot.ObservedAt > now + TimeSpan.FromMilliseconds(250) || now - snapshot.ObservedAt > Options.MaxSnapshotAge)
        { Fail("Game snapshot is stale or has an invalid timestamp."); return; }
        if (lastObservedAt is { } previousObservation && snapshot.ObservedAt < previousObservation)
        { Fail("Game observation timestamp moved backwards; refusing an older capture."); return; }
        lastObservedAt = snapshot.ObservedAt;
        // A release cannot retract an already queued OS key-down. Each explicit start or
        // resume establishes a barrier on its first Framework tick and waits for a capture
        // made AFTER it. Stop followed by Enable cannot bypass this resynchronization.
        if (establishFreshBarrier)
        {
            freshAfter = now;
            establishFreshBarrier = false;
            Set(AutomationState.DETECTING, "Waiting for a new game capture after this explicit start/resume.");
            return;
        }
        if (freshAfter is { } barrier)
        {
            if (snapshot.ObservedAt <= barrier)
            {
                Set(AutomationState.DETECTING, "The cached capture predates start/resume; waiting for fresh progress.");
                return;
            }
            freshAfter = null;
        }
        if (snapshot.Phase == MiniGamePhase.Completed)
        {
            if (!Input.Cancel()) { Fail(Input.Error ?? "Cancellation failed."); return; }
            Enabled = false;
            Set(AutomationState.COMPLETED, "Game reports completion.");
            return;
        }
        if (snapshot.Phase == MiniGamePhase.Failed) { Fail("Game reports a failed or incorrect-input state."); return; }
        if (snapshot.Phase is MiniGamePhase.Unknown or MiniGamePhase.Inactive or MiniGamePhase.Preparing)
        {
            if (currentIdentity is not null || Input.HasPending) Fail("Active game state disappeared without a verified completion.");
            else Set(AutomationState.DETECTING, "Waiting for the active game phase.");
            return;
        }
        if (!snapshot.Identity.IsValid || snapshot.ActiveTargetCount != 1)
        { Fail("Target identity is missing or multiple active targets are ambiguous."); return; }
        if (!TargetText.TryValidate(snapshot.Text, out _, out var error)) { Fail(error ?? "Invalid target text."); return; }
        if (snapshot.EnteredCharacters < 0 || snapshot.EnteredCharacters > snapshot.CharacterCount)
        { Fail("Game progress is outside the target character bounds."); return; }
        if ((snapshot.IsComplete || snapshot.Phase == MiniGamePhase.TargetComplete) && snapshot.EnteredCharacters != snapshot.CharacterCount)
        { Fail("Target completion flag disagrees with the observed character count."); return; }
        if (!backend.IsAvailable) { Fail($"Backend unavailable: {backend.Status}"); return; }

        if (currentIdentity != snapshot.Identity)
        {
            if (Input.HasPending)
            {
                Fail("Target changed before the pending character was confirmed. A queued OS key-down cannot be retracted; inspect current game progress and enable explicitly.");
                return;
            }
            if (retiredIdentities.Contains(snapshot.Identity)) { Fail("An older target identity reappeared; refusing stale data."); return; }
            if (currentIdentity is { } old)
            {
                retiredIdentities.Add(old);
                if (retiredIdentities.Count > 4096) { Fail("Target history bound reached. Stop and enable a new session."); return; }
            }
            if (!Input.Cancel()) { Fail(Input.Error ?? "Cancellation failed."); return; }
            currentIdentity = snapshot.Identity;
            currentText = snapshot.Text;
            confirmedProgress = snapshot.EnteredCharacters;
            Set(snapshot.EnteredCharacters == snapshot.CharacterCount ? AutomationState.WAITING_NEXT : AutomationState.READY,
                "Adopted a new observed target identity; old input was cancelled.");
            return;
        }
        if (snapshot.Text != currentText) { Fail("Text changed without a new target identity."); return; }
        if (Input.HasPending)
        {
            var step = Input.Tick(snapshot, now, Options);
            switch (step)
            {
                case InputStep.Error: Fail(Input.Error ?? "Input failed."); break;
                case InputStep.Held: Set(AutomationState.TYPING, "Character is pressed; release is scheduled for a later frame."); break;
                case InputStep.Released:
                case InputStep.AwaitingFeedback: Set(AutomationState.VERIFYING, "Waiting for game progress to confirm this character."); break;
                case InputStep.Confirmed:
                    confirmedProgress = snapshot.EnteredCharacters;
                    Set(confirmedProgress == snapshot.CharacterCount ? AutomationState.WAITING_NEXT : AutomationState.READY,
                        "Game confirmed one character.");
                    break;
            }
            return;
        }
        if (snapshot.EnteredCharacters != confirmedProgress)
        { Fail("Progress changed without a pending character; resynchronize explicitly before continuing."); return; }
        if (snapshot.EnteredCharacters == snapshot.CharacterCount)
        { Set(AutomationState.WAITING_NEXT, "Waiting for a new target identity or an explicit game completion."); return; }
        if (snapshot.IsComplete || snapshot.Phase != MiniGamePhase.Active)
        { Fail("Target is not in an input-ready phase."); return; }
        var start = Input.Start(snapshot, now);
        if (start == InputStep.Error) Fail(Input.Error ?? "Input failed.");
        else if (start == InputStep.Pressed) Set(AutomationState.TYPING, "One character sent; no next character will be sent without feedback.");
        else Set(AutomationState.READY, "Waiting for the configured character interval.");
    }

    private void Fail(string error)
    {
        if (!Input.Cancel() && Input.Error is { } cleanupError && !error.Contains(cleanupError, StringComparison.Ordinal))
            error += $" Cleanup: {cleanupError}";
        Enabled = false;
        Set(AutomationState.ERROR, error);
    }

    private void ResetTarget()
    {
        currentIdentity = null;
        currentText = string.Empty;
        confirmedProgress = 0;
    }

    private void Set(AutomationState state, string message) { State = state; Status = message; }
}
