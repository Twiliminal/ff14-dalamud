using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Collections.Concurrent;
using System.Text.Json;

if (args.Length != 1) throw new ArgumentException("official-hooks-directory");
var directory = Path.GetFullPath(args[0]);
var file = Path.Combine(directory, "Dalamud.dll");
var sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
if (sha != "c38dd69fdacad747bf195ff0f2c3c1f55bd2119a8452092b6cef096e113bfa6b") throw new Exception("Unexpected official Dalamud");
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    var path = Path.Combine(directory, name.Name + ".dll");
    return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
};
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
var type = assembly.GetType("Dalamud.IoC.Internal.ServiceContainer", true)!;
var visibility = assembly.GetType("Dalamud.IoC.Internal.ObjectInstanceVisibility", true)!;
var create = type.GetMethod("CreateAsync")!;
var exposed = Enum.Parse(visibility, "ExposedToPlugins");
var reports = new List<object>();
foreach (var serial in new[] { false, true })
{
    Exception? failure = null;
    var phase = new ProbePhase(serial);
    var caller = new Thread(() =>
    {
        try
        {
            phase.CallerThread = Environment.CurrentManagedThreadId;
            DummyPlugin.Phase = phase;
            var container = Activator.CreateInstance(type)!;
            Task Create() => (Task)create.Invoke(container,
                new object?[] { typeof(DummyPlugin), exposed, Array.Empty<object>(), null })!;
            if (serial)
            {
                Create().GetAwaiter().GetResult();
                Create().GetAwaiter().GetResult();
            }
            else
            {
                Task.WhenAll(Create(), Create()).GetAwaiter().GetResult();
            }
        }
        catch (Exception ex) { failure = ex; }
    }) { Name = "probe-owner-caller" };
    caller.Start();
    if (!caller.Join(TimeSpan.FromSeconds(15))) throw new Exception("Probe timeout");
    if (failure != null) throw failure;
    if (phase.Threads.Count != 2 || phase.Threads.Any(t => t.ThreadId == phase.CallerThread)) throw new Exception("Expected independent constructor threads");
    if (phase.MaximumActive != (serial ? 1 : 2)) throw new Exception("Unexpected concurrency");
    reports.Add(new { driver = serial ? "serial await, equivalent PM sync sequence" : "parallel Task.WhenAll, equivalent PM async sequence",
        caller_thread_id = phase.CallerThread, constructor_threads = phase.Threads.ToArray(), maximum_active_constructors = phase.MaximumActive,
        constructors_ran_on_caller = false });
}
Console.WriteLine("PROBE_REPORT " + JsonSerializer.Serialize(new
{
    result = "PASS", actual_official_service_container_invoked = true,
    dalamud_sha256 = sha, runtime_architecture = RuntimeInformation.ProcessArchitecture.ToString(),
    actual_plugins_constructed = false, game_started_or_accessed = false, live_configuration_modified = false,
    notes = "Only ServiceContainer.CreateAsync is executed. Parallel/serial driver models PM ordering; it does not run PluginManager or Framework services.",
    reports
}));

public sealed class ProbePhase
{
    public readonly bool Serial;
    public int CallerThread;
    public int Active;
    public int MaximumActive;
    public readonly ManualResetEventSlim BothStarted = new(false);
    public readonly ConcurrentBag<ThreadRecord> Threads = new();
    public ProbePhase(bool serial) => Serial = serial;
}
public sealed record ThreadRecord(int ThreadId, bool IsThreadPoolThread, string? ThreadName);
public sealed class DummyPlugin
{
    public static ProbePhase Phase = null!;
    public DummyPlugin()
    {
        var phase = Phase;
        var active = Interlocked.Increment(ref phase.Active);
        int old;
        do { old = Volatile.Read(ref phase.MaximumActive); if (old >= active) break; }
        while (Interlocked.CompareExchange(ref phase.MaximumActive, active, old) != old);
        phase.Threads.Add(new ThreadRecord(Environment.CurrentManagedThreadId, Thread.CurrentThread.IsThreadPoolThread, Thread.CurrentThread.Name));
        if (!phase.Serial)
        {
            if (active == 2) phase.BothStarted.Set();
            if (!phase.BothStarted.Wait(TimeSpan.FromSeconds(5))) throw new Exception("Parallel constructor did not start");
        }
        Thread.Sleep(30);
        Interlocked.Decrement(ref phase.Active);
    }
}
