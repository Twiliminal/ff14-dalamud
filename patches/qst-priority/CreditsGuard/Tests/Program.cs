using QuestionableCreditsGuard;

var groups = 0;
var cases = 0;
void Assert(bool value, string message)
{
    cases++;
    if (!value) throw new InvalidOperationException(message);
}
async Task Run(string name, Func<Task> check)
{
    await check();
    groups++;
    Console.WriteLine($"PASS {name}");
}
Task Sync(Action action) { action(); return Task.CompletedTask; }
async Task CheckSameFailure(ValueTask task, Exception expected)
{
    try { await task; }
    catch (Exception ex)
    {
        Assert(ReferenceEquals(ex, expected), $"Failure changed from {expected} to {ex}");
        return;
    }
    throw new InvalidOperationException("Original disposal failure was lost");
}
async Task CheckCancellation(ValueTask task, CancellationToken token)
{
    try { await task; }
    catch (OperationCanceledException ex)
    {
        Assert(ex.CancellationToken == token, "Cancellation token changed");
        return;
    }
    throw new InvalidOperationException("Original disposal cancellation was lost");
}

await Run("only exact addon match, active native gate, dangerous state and missing data can suppress", () => Sync(() =>
{
    foreach (var addonMatches in new[] { false, true })
    foreach (var active in new[] { false, true })
    foreach (var ready in new[] { false, true })
    foreach (var state in new uint[] { 0, 1, 2, 3, 4, 5, 255, uint.MaxValue })
    {
        var expected = addonMatches && active && (state == 1 || state == 2) && !ready;
        Assert(GuardPolicy.ShouldPrevent(addonMatches, active, state, ready) == expected,
            $"Wrong policy for addon={addonMatches}, active={active}, state={state}, dataReady={ready}");
    }
}));
await Run("both reproduced state 1 and analogous state 2 null paths are protected", () => Sync(() =>
{
    Assert(GuardPolicy.ShouldPrevent(true, true, 1, false), "State 1 crash path not protected");
    Assert(GuardPolicy.ShouldPrevent(true, true, 2, false), "State 2 crash path not protected");
}));
await Run("initialization and safe scrolling/cleanup states always retain original update", () => Sync(() =>
{
    foreach (var state in new uint[] { 0, 3, 4 })
    foreach (var dataReady in new[] { false, true })
        Assert(!GuardPolicy.ShouldPrevent(true, true, state, dataReady), $"Safe state {state} was blocked");
}));
await Run("restored credit data immediately allows update without remembered suppression", () => Sync(() =>
{
    foreach (var state in new uint[] { 1, 2 })
    {
        Assert(GuardPolicy.ShouldPrevent(true, true, state, false), "Missing data was not blocked");
        Assert(!GuardPolicy.ShouldPrevent(true, true, state, true), "Restored data remained blocked");
        Assert(GuardPolicy.ShouldPrevent(true, true, state, false), "Second missing-data transition was ignored");
    }
}));
await Run("guard attachment succeeds without changing host interface", () => Sync(() =>
{
    using var guard = HostEntry.Attach(new FakePluginInterface());
    Assert(guard != null, "Guard did not attach for a supported initialization");
}));
await Run("unsupported guard initialization leaves host attach usable", () => Sync(() =>
{
    Guard.ConstructorFailure = new TestFailure("unsupported executable signature");
    try { Assert(HostEntry.Attach(new FakePluginInterface()) == null, "Unsupported guard did not fall back to original host behavior"); }
    finally { Guard.ConstructorFailure = null; }
}));
await Run("completed original disposal releases guard exactly once", async () =>
{
    var guard = new CountingGuard();
    var result = HostEntry.DetachAfter(ValueTask.CompletedTask, guard);
    await result;
    Assert(guard.Count == 1, "Guard was not disposed exactly once");
    Assert(result.IsCompletedSuccessfully, "Original success changed");
});
await Run("incomplete original disposal retains protection until completion", async () =>
{
    var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var guard = new CountingGuard(() => Assert(completion.Task.IsCompleted, "Guard disposed before original completed"));
    var result = HostEntry.DetachAfter(new ValueTask(completion.Task), guard);
    Assert(!result.IsCompleted, "Wrapper completed before original");
    Assert(guard.Count == 0, "Protection removed while original disposal was running");
    completion.SetResult();
    await result;
    Assert(guard.Count == 1, "Guard was not released exactly once after completion");
});
await Run("completed original failure is preserved and still releases guard once", async () =>
{
    var error = new TestFailure("original completed failure");
    var guard = new CountingGuard();
    await CheckSameFailure(HostEntry.DetachAfter(ValueTask.FromException(error), guard), error);
    Assert(guard.Count == 1, "Guard not released after completed failure");
});
await Run("pending original failure keeps protection until fault and preserves same exception", async () =>
{
    var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var error = new TestFailure("original pending failure");
    var guard = new CountingGuard(() => Assert(completion.Task.IsCompleted, "Guard disposed before fault"));
    var result = HostEntry.DetachAfter(new ValueTask(completion.Task), guard);
    Assert(guard.Count == 0, "Protection removed before original faulted");
    completion.SetException(error);
    await CheckSameFailure(result, error);
    Assert(guard.Count == 1, "Guard not released exactly once after pending failure");
});
await Run("completed cancellation preserves its token and releases guard once", async () =>
{
    using var cancel = new CancellationTokenSource();
    cancel.Cancel();
    var guard = new CountingGuard();
    await CheckCancellation(HostEntry.DetachAfter(ValueTask.FromCanceled(cancel.Token), guard), cancel.Token);
    Assert(guard.Count == 1, "Guard not released after completed cancellation");
});
await Run("pending cancellation retains protection until cancellation and preserves token", async () =>
{
    using var cancel = new CancellationTokenSource();
    var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var guard = new CountingGuard(() => Assert(completion.Task.IsCompleted, "Guard disposed before cancellation"));
    var result = HostEntry.DetachAfter(new ValueTask(completion.Task), guard);
    Assert(guard.Count == 0, "Protection removed before original cancellation");
    cancel.Cancel();
    completion.SetCanceled(cancel.Token);
    await CheckCancellation(result, cancel.Token);
    Assert(guard.Count == 1, "Guard not released exactly once after pending cancellation");
});
await Run("absent guard leaves successful and faulted original disposal unchanged", async () =>
{
    await HostEntry.DetachAfter(ValueTask.CompletedTask, null);
    var error = new TestFailure("failure without attached guard");
    await CheckSameFailure(HostEntry.DetachAfter(ValueTask.FromException(error), null), error);
});
await Run("guard cleanup failure cannot replace original success", async () =>
{
    var guard = new CountingGuard(() => throw new TestFailure("guard cleanup failure"));
    await HostEntry.DetachAfter(ValueTask.CompletedTask, guard);
    Assert(guard.Count == 1, "Cleanup attempted more or less than once");
});
await Run("guard cleanup failure cannot mask original failure", async () =>
{
    var error = new TestFailure("original must survive failing cleanup");
    var guard = new CountingGuard(() => throw new TestFailure("secondary cleanup failure"));
    await CheckSameFailure(HostEntry.DetachAfter(ValueTask.FromException(error), guard), error);
    Assert(guard.Count == 1, "Cleanup not attempted exactly once on failed original");
});
await Run("guard cleanup failure cannot mask original cancellation", async () =>
{
    using var cancel = new CancellationTokenSource();
    cancel.Cancel();
    var guard = new CountingGuard(() => throw new TestFailure("secondary cleanup failure"));
    await CheckCancellation(HostEntry.DetachAfter(ValueTask.FromCanceled(cancel.Token), guard), cancel.Token);
    Assert(guard.Count == 1, "Cleanup not attempted exactly once on canceled original");
});

Console.WriteLine($"{groups}/{groups} groups passed; {cases} assertions; compiled actual GuardPolicy.cs and HostEntry.cs");

sealed class CountingGuard(Action? onDispose = null) : IDisposable
{
    public int Count { get; private set; }
    public void Dispose() { Count++; onDispose?.Invoke(); }
}
sealed class TestFailure(string message) : Exception(message);

sealed class FakePluginInterface : Dalamud.Plugin.IDalamudPluginInterface;
