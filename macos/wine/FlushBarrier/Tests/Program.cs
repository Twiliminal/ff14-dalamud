using System.Diagnostics;
using System.Runtime.InteropServices;

if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
    throw new PlatformNotSupportedException("Run with Windows x64 dotnet under the staged Wine.");
var elapsed = Stopwatch.StartNew();
using var timeout = new Timer(_ => Environment.Exit(124), null, 60_000, Timeout.Infinite);
Flush();
const int workers = 12, loops = 2000;
using var ready = new Barrier(workers);
var threads = Enumerable.Range(0, workers).Select(id => new Thread(() =>
{
    ready.SignalAndWait();
    for (int i = 0; i < loops; ++i)
    {
        Flush();
        if ((i & 15) == 0) Interlocked.MemoryBarrierProcessWide();
        if ((i & 63) == 0) FlushProcessWriteBuffers();
        if (id == 0 && (i % 200) == 0) GC.Collect();
    }
})).ToList();
foreach (var t in threads) t.Start();
foreach (var t in threads) t.Join();
Console.WriteLine($"OK {workers} workers x {loops} native calls plus kernel32, CLR and GC in {elapsed.ElapsedMilliseconds}ms");

// Store-buffering check: both threads must not see a zero after their barriers.
const int rounds = 5000;
var writes = new int[2];
var reads = new int[2];
using var gate = new Barrier(2);
var peers = Enumerable.Range(0, 2).Select(id => new Thread(() =>
{
    for (int n = 0; n < rounds; ++n)
    {
        Volatile.Write(ref writes[id], 0);
        gate.SignalAndWait();
        Volatile.Write(ref writes[id], 1);
        // Only one thread runs Wine's process-wide barrier.
        if (id == 0) Flush(); else Thread.MemoryBarrier();
        reads[id] = Volatile.Read(ref writes[1 - id]);
        gate.SignalAndWait();
        if (id == 0 && reads[0] == 0 && reads[1] == 0)
            throw new InvalidOperationException($"Both loads observed zero at {n}");
    }
})).ToList();
foreach (var t in peers) t.Start();
foreach (var t in peers) t.Join();
Console.WriteLine($"OK {rounds} ordering rounds, total {elapsed.ElapsedMilliseconds}ms");

static void Flush()
{
    int status = NtFlushProcessWriteBuffers();
    if (status != 0) throw new InvalidOperationException($"NTSTATUS 0x{status:X8}");
}

[DllImport("ntdll.dll")]
static extern int NtFlushProcessWriteBuffers();
[DllImport("kernel32.dll")]
static extern void FlushProcessWriteBuffers();
