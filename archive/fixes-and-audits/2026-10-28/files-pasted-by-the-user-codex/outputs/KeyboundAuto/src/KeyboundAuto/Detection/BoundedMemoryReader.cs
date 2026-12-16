using System.Runtime.InteropServices;
using System.Diagnostics;

namespace KeyboundAuto.Detection;

/// <summary>Only copies bounded, lifecycle-supplied UI objects in the current process. Never scans addresses.</summary>
internal sealed class BoundedMemoryReader
{
    private int budget;
    private long started;
    public int BytesRead { get; private set; }
    public int ByteBudgetRemaining => budget;
    public bool DeadlineReached { get; private set; }
    public string LastFailureReason { get; private set; } = "";
    public void Reset()
    {
        budget = 96 * 1024; started = Stopwatch.GetTimestamp(); BytesRead = 0;
        DeadlineReached = false; LastFailureReason = "";
    }

    private bool Fail(string reason)
    { if (LastFailureReason.Length == 0) LastFailureReason = reason; return false; }

    public bool TryRead<T>(nint address, out T value) where T : unmanaged
    {
        var count = System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
        if (!TryBytes(address, count, out var bytes)) { value = default; return false; }
        value = MemoryMarshal.Read<T>(bytes);
        return true;
    }

    public bool TryBytes(nint address, int count, out byte[] bytes)
    {
        bytes = [];
        if (!OperatingSystem.IsWindows()) return Fail("Requires a Windows/Wine CLR.");
        if (address < 0x10000 || count < 0 || count > 8192) return Fail("Address or per-read size bound.");
        if (count > budget) return Fail("96 KiB capture byte budget reached.");
        if (Stopwatch.GetElapsedTime(started) > TimeSpan.FromMilliseconds(2))
        { DeadlineReached = true; return Fail("2 ms capture deadline reached."); }
        if ((ulong)address > (ulong)long.MaxValue - (uint)count) return Fail("Address range overflow.");
        budget -= count;
        var buffer = new byte[count];
        if (count > 0 && (!ReadProcessMemory(new nint(-1), address, buffer, (nuint)count, out var read) || read != (nuint)count))
            return Fail($"ReadProcessMemory failed or was partial (Win32 {Marshal.GetLastPInvokeError()}).");
        bytes = buffer;
        BytesRead += count;
        return true;
    }

    public bool TryCString(nint address, out byte[] bytes)
    {
        var result = new List<byte>();
        for (var i = 0; i < 4096;)
        {
            // Small bounded blocks, never across a Windows page boundary. No byte-wise P/Invoke loop.
            var pageRemaining = 4096 - (int)((ulong)(address + i) & 4095);
            var count = Math.Min(Math.Min(64, pageRemaining), 4096 - i);
            if (!TryBytes(address + i, count, out var block)) { bytes = []; return false; }
            var end = Array.IndexOf(block, (byte)0);
            if (end >= 0) { result.AddRange(block.Take(end)); bytes = result.ToArray(); return true; }
            result.AddRange(block);
            i += count;
        }
        bytes = [];
        return Fail("4096-byte string bound reached without a terminator.");
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(nint process, nint address, [Out] byte[] buffer, nuint size, out nuint read);
}
