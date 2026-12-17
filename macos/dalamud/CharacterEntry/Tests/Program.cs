using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;

if (args.Length != 2)
    throw new ArgumentException("Pass candidate Dalamud.dll and original dependencies directory.");

string candidate = Path.GetFullPath(args[0]);
string dependencies = Path.GetFullPath(args[1]);
var context = new AssemblyLoadContext("actual-candidate-validation");
context.Resolving += (_, name) =>
{
    string path = Path.Combine(dependencies, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};

Assembly assembly = context.LoadFromAssemblyPath(candidate);
Type gate = assembly.GetType("Dalamud.Plugin.Internal.DeferredPluginBoot", throwOnError: true)!;
Type framework = assembly.GetType("Dalamud.Plugin.Services.IFramework", throwOnError: true)!;
Type manager = assembly.GetType("Dalamud.Plugin.Internal.PluginManager", throwOnError: true)!;
Type client = assembly.GetType("Dalamud.Game.ClientState.ClientState", throwOnError: true)!;
const BindingFlags instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
ConstructorInfo constructor = gate.GetConstructors(instance).Single();
MethodInfo run = gate.GetMethod("Run", instance)!;
MethodInfo stop = gate.GetMethod("Stop", instance)!;

var fake = NewFramework();
var frameworkReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var loading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int loads = 0;
bool ready = false;
object stableGate = NewGate(fake, frameworkReady.Task, () => ready, () =>
{
    Interlocked.Increment(ref loads);
    return loading.Task;
});
Task result = Run(stableGate);
Check(ReferenceEquals(result, Run(stableGate)), "Run returns one task");
Check(!result.IsCompleted && fake.Adds == 0 && loads == 0, "waits for Framework");
frameworkReady.SetResult();
await fake.Subscribed.Task.WaitAsync(TimeSpan.FromSeconds(3));
Check(fake.Adds == 1, "one Framework subscription");
Delegate stale = fake.Handler!;
fake.Tick();
Check(!result.IsCompleted && loads == 0, "waits for character");
ready = true;
fake.Tick();
await Task.Delay(900);
fake.Tick();
Check(loads == 0, "respects stability interval");
ready = false;
fake.Tick();
ready = true;
fake.Tick();
await Task.Delay(700);
fake.Tick();
Check(!result.IsCompleted && loads == 0, "loss of readiness resets timer");
await Task.Delay(900);
fake.Tick();
stale.DynamicInvoke(fake);
await WaitFor(() => Volatile.Read(ref loads) == 1);
Check(fake.Removes == 1 && fake.Handler is null, "unsubscribes at launch");
Check(!result.IsCompleted, "awaits actual loader completion");
loading.SetResult();
await result.WaitAsync(TimeSpan.FromSeconds(3));
Check(loads == 1 && ReferenceEquals(result, Run(stableGate)), "dispatches once");

var earlyFake = NewFramework();
var earlyReadiness = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
object earlyStop = NewGate(earlyFake, earlyReadiness.Task, () => true, UnexpectedLoad);
Task earlyTask = Run(earlyStop);
Stop(earlyStop);
earlyReadiness.SetResult();
await ExpectCanceled(earlyTask);
Check(earlyFake.Adds == 0, "Stop before Framework prevents subscription");

var stopFake = NewFramework();
object waitingGate = NewGate(stopFake, Task.CompletedTask, () => false, UnexpectedLoad);
Task waitingTask = Run(waitingGate);
await stopFake.Subscribed.Task.WaitAsync(TimeSpan.FromSeconds(3));
Delegate stoppedHandler = stopFake.Handler!;
Stop(waitingGate);
await ExpectCanceled(waitingTask);
stoppedHandler.DynamicInvoke(stopFake);
Check(stopFake.Removes == 1 && stopFake.Handler is null, "Stop detaches waiting callback");

var beforeUnloadFake = NewFramework();
beforeUnloadFake.Unloading = true;
await ExpectCanceled(Run(NewGate(beforeUnloadFake, Task.CompletedTask, () => true, UnexpectedLoad)));
Check(beforeUnloadFake.Adds == 0, "unloading Framework prevents subscription");

var unloadingFake = NewFramework();
Task unloadingTask = Run(NewGate(unloadingFake, Task.CompletedTask, () => true, UnexpectedLoad));
await unloadingFake.Subscribed.Task.WaitAsync(TimeSpan.FromSeconds(3));
unloadingFake.Unloading = true;
unloadingFake.Tick();
await ExpectCanceled(unloadingTask);
Check(unloadingFake.Removes == 1, "unloading on update cancels and detaches");

var callbackFaultFake = NewFramework();
Task faultTask = Run(NewGate(callbackFaultFake, Task.CompletedTask,
    () => throw new InvalidOperationException("readiness failed"), UnexpectedLoad));
await callbackFaultFake.Subscribed.Task.WaitAsync(TimeSpan.FromSeconds(3));
callbackFaultFake.Tick();
try
{
    await faultTask.WaitAsync(TimeSpan.FromSeconds(3));
    throw new Exception("readiness failure unexpectedly succeeded");
}
catch (InvalidOperationException e) when (e.Message == "readiness failed") { }
Check(callbackFaultFake.Removes == 1, "readiness exception is surfaced and detached");

await ExpectCanceled(Run(NewGate(NewFramework(), Task.FromCanceled(new CancellationToken(true)), () => false, UnexpectedLoad)));
var jitMethods = new List<MethodBase>(gate.GetMethods(instance).Where(m => m.DeclaringType == gate));
jitMethods.Add(constructor);
jitMethods.AddRange(manager.GetMethods(instance).Where(m => m.Name is
    "LoadAndStartLoadSyncPlugins" or "ScheduleDeferredPluginBoot" or "GetDeferredBootFramework" or
    "IsCharacterReadyForDeferredPluginBoot" or "LoadPluginsAfterCharacterEntry" ||
    m.Name.EndsWith(".DisposeService", StringComparison.Ordinal)));
jitMethods.Add(client.GetMethod("IsReadyForDeferredPluginBoot", instance)!);
Type orchestration = manager.GetNestedType("<>c__DisplayClass74_0", BindingFlags.NonPublic)!
    .GetNestedType("<<LoadAllPlugins>b__7>d", BindingFlags.NonPublic)!;
jitMethods.Add(orchestration.GetMethod("MoveNext", instance)!);
foreach (var method in jitMethods)
{
    RuntimeHelpers.PrepareMethod(method.MethodHandle);
    Console.WriteLine($"JIT {method.DeclaringType!.Name}.{method.Name}");
}

Console.WriteLine($"PASS sha256={Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(candidate)))} runtime={RuntimeInformation.ProcessArchitecture} jit={jitMethods.Count}");

FrameworkProxy NewFramework() => (FrameworkProxy)DispatchProxy.Create(framework, typeof(FrameworkProxy));

object NewGate(FrameworkProxy proxy, Task available, Func<bool> characterReady, Func<Task> load)
{
    var factory = typeof(FrameworkProxy).GetMethod(nameof(FrameworkProxy.Get))!.MakeGenericMethod(framework);
    Delegate getFramework = factory.CreateDelegate(constructor.GetParameters()[1].ParameterType, proxy);
    return constructor.Invoke([available, getFramework, characterReady, load]);
}

Task Run(object target) => (Task)run.Invoke(target, null)!;
void Stop(object target) => stop.Invoke(target, null);
static Task UnexpectedLoad() => throw new Exception("unexpected load");

static async Task ExpectCanceled(Task task)
{
    try
    {
        await task.WaitAsync(TimeSpan.FromSeconds(3));
        throw new Exception("expected cancellation");
    }
    catch (OperationCanceledException) { }
}

static async Task WaitFor(Func<bool> predicate)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
    while (!predicate())
        await Task.Delay(10, timeout.Token);
}

static void Check(bool condition, string scenario)
{
    if (!condition)
        throw new Exception("FAIL " + scenario);
    Console.WriteLine("OK " + scenario);
}

public class FrameworkProxy : DispatchProxy
{
    public TaskCompletionSource Subscribed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Delegate? Handler { get; private set; }
    public int Adds { get; private set; }
    public int Removes { get; private set; }
    public bool Unloading { get; set; }

    public T Get<T>() where T : class => (this as T)!;

    public void Tick() => Handler?.DynamicInvoke(this);

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        switch (method?.Name)
        {
            case "add_Update":
                Adds++;
                Handler = Delegate.Combine(Handler, (Delegate)args![0]!);
                Subscribed.TrySetResult();
                return null;
            case "remove_Update":
                Removes++;
                Handler = Delegate.Remove(Handler, (Delegate)args![0]!);
                return null;
            case "get_IsFrameworkUnloading":
                return Unloading;
            default:
                throw new NotSupportedException(method?.Name);
        }
    }
}
