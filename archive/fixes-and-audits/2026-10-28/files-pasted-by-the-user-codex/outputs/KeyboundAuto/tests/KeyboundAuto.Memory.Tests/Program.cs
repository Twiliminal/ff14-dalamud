using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using KeyboundAuto.Detection;

if (!OperatingSystem.IsWindows())
{
    Console.WriteLine($"SKIP: Windows/Wine ReadProcessMemory boundary tests require a Windows CLR; current OS={RuntimeInformation.OSDescription}, architecture={RuntimeInformation.ProcessArchitecture}.");
    Console.WriteLine("No memory boundary test is counted as passed on this host.");
    return 0;
}

Console.WriteLine($"Memory test host: {RuntimeInformation.OSDescription}; {RuntimeInformation.ProcessArchitecture}; {RuntimeInformation.FrameworkDescription}");
Console.WriteLine("Scope: own allocations in this test process only. No game process, game pointers, other-process reads or input APIs.");

const int PageSize = 4096;
using var readable = new OwnedPages(PageSize * 3, Native.PageReadWrite);
using var noAccess = new OwnedPages(PageSize, Native.PageNoAccess);
using var guarded = new OwnedPages(PageSize * 2, Native.PageReadWrite);
if (!Native.VirtualProtect(guarded.Address + PageSize, PageSize, Native.PageNoAccess, out _))
    throw new InvalidOperationException($"VirtualProtect on own test page failed: {Marshal.GetLastPInvokeError()}");

var filled = Enumerable.Repeat((byte)'x', PageSize * 3).ToArray();
Marshal.Copy(filled, 0, readable.Address, filled.Length);
Marshal.WriteInt64(readable.Address + 100, 0x0123456789ABCDEF);
var utf8 = Encoding.UTF8.GetBytes("A中!\0");
Marshal.Copy(utf8, 0, readable.Address + 200, utf8.Length);
Marshal.Copy(new byte[] { (byte)'A', (byte)'B', (byte)'C', 0 }, 0, readable.Address + PageSize - 2, 4);
Marshal.Copy(new byte[] { (byte)'A', (byte)'B', 0 }, 0, guarded.Address + PageSize - 3, 3);

// Warm every production read shape before measuring the 2 ms per-capture deadline.
// The first JIT/PInvoke path must not turn a correct fast read into a deadline failure.
for (var i = 0; i < 20; i++)
{
    var warm = new BoundedMemoryReader();
    warm.Reset(); _ = warm.TryBytes(readable.Address, 8192, out _);
    warm.Reset(); _ = warm.TryRead<long>(readable.Address + 100, out _);
    warm.Reset(); _ = warm.TryCString(readable.Address + 200, out _);
    warm.Reset(); _ = warm.TryBytes(noAccess.Address, 1, out _);
    warm.Reset(); _ = warm.TryCString(readable.Address + PageSize - 2, out _);
    warm.Reset(); _ = warm.TryCString(guarded.Address + PageSize - 3, out _);
}

var tests = new (string Name, Action Test)[]
{
    ("Self-owned committed buffer roundtrips bytes", () =>
    {
        var r = Fresh(); var ok = r.TryBytes(readable.Address + 200, utf8.Length, out var bytes);
        Assert(ok && bytes.SequenceEqual(utf8));
    }),
    ("Unmanaged scalar is copied from own buffer", () =>
    {
        var r = Fresh(); var ok = r.TryRead<long>(readable.Address + 100, out var value);
        Assert(ok && value == 0x0123456789ABCDEF);
    }),
    ("NULL address is rejected with empty output", () => RejectBytes(0, 1)),
    ("Low address guard rejects before any native read", () => RejectBytes(1, 1)),
    ("Negative address is rejected", () => RejectBytes(-1, 1)),
    ("Negative byte count is rejected", () => RejectBytes(readable.Address, -1)),
    ("One read cannot exceed 8192 bytes", () => RejectBytes(readable.Address, 8193)),
    ("Maximum single read of 8192 bytes succeeds", () =>
    {
        var r = Fresh(); var ok = r.TryBytes(readable.Address, 8192, out var bytes);
        Assert(ok && bytes.Length == 8192);
    }),
    ("Zero byte read of an owned address returns an empty buffer", () =>
    {
        var r = Fresh(); Assert(r.TryBytes(readable.Address, 0, out var bytes) && bytes.Length == 0);
    }),
    ("Address overflow is rejected before any native read", () => RejectBytes(new nint(long.MaxValue - 1), 8)),
    ("Own PAGE_NOACCESS page is rejected without dereference crash", () => RejectBytes(noAccess.Address, 1)),
    ("Read crossing from own readable into own NOACCESS page is rejected", () => RejectBytes(guarded.Address + PageSize - 1, 2)),
    ("CString preserves UTF8 bytes and removes the first terminator", () =>
    {
        var r = Fresh(); var ok = r.TryCString(readable.Address + 200, out var bytes);
        Assert(ok && bytes.SequenceEqual(utf8.AsSpan(0, utf8.Length - 1).ToArray()));
    }),
    ("Empty CString succeeds with empty bytes", () =>
    {
        var r = Fresh(); var ok = r.TryCString(readable.Address + 200 + utf8.Length - 1, out var bytes);
        Assert(ok && bytes.Length == 0);
    }),
    ("CString stops before inaccessible next page", () =>
    {
        var r = Fresh(); var ok = r.TryCString(guarded.Address + PageSize - 3, out var bytes);
        Assert(ok && Encoding.UTF8.GetString(bytes) == "AB");
    }),
    ("CString continues across own readable page boundary", () =>
    {
        var r = Fresh(); var ok = r.TryCString(readable.Address + PageSize - 2, out var bytes);
        Assert(ok && Encoding.UTF8.GetString(bytes) == "ABC");
    }),
    ("CString on own NOACCESS page fails with empty output", () =>
    {
        var r = Fresh(); Assert(!r.TryCString(noAccess.Address, out var bytes) && bytes.Length == 0);
    }),
    ("CString without NUL within 4096-byte bound is rejected", () =>
    {
        // An all-x range in our second/third readable pages; NUL is exactly beyond the bound.
        Marshal.Copy(Enumerable.Repeat((byte)'x', 4097).ToArray(), 0, readable.Address + PageSize + 128, 4097);
        Marshal.WriteByte(readable.Address + PageSize + 128 + 4096, 0);
        var r = Fresh(); Assert(!r.TryCString(readable.Address + PageSize + 128, out var bytes) && bytes.Length == 0);
    }),
    ("CString permits a NUL at byte 4095 without reading byte 4096", () =>
    {
        Marshal.WriteByte(readable.Address + PageSize + 128 + 4095, 0);
        var r = Fresh(); var ok = r.TryCString(readable.Address + PageSize + 128, out var bytes);
        Assert(ok && bytes.Length == 4095 && bytes.All(b => b == (byte)'x'));
    }),
    ("Capture byte budget rejects a thirteenth 8192-byte read", () =>
    {
        var r = Fresh();
        for (var i = 0; i < 12; i++) Assert(r.TryBytes(readable.Address, 8192, out _));
        Assert(!r.TryBytes(readable.Address, 1, out var bytes) && bytes.Length == 0);
    }),
    ("Reset restores capture budget", () =>
    {
        var r = Fresh();
        for (var i = 0; i < 12; i++) Assert(r.TryBytes(readable.Address, 8192, out _));
        r.Reset(); Assert(r.TryBytes(readable.Address, 1, out var bytes) && bytes.Length == 1);
    }),
    ("Expired 2ms capture deadline refuses an otherwise readable address", () =>
    {
        var r = Fresh(); Thread.Sleep(10);
        Assert(!r.TryBytes(readable.Address, 1, out var bytes) && bytes.Length == 0);
    }),
    ("Reset restores an expired capture deadline", () =>
    {
        var r = Fresh(); Thread.Sleep(10); r.Reset();
        Assert(r.TryBytes(readable.Address, 1, out var bytes) && bytes.Length == 1);
    }),
};

var failed = 0;
foreach (var (name, test) in tests)
{
    try { test(); Console.WriteLine($"PASS {name}"); }
    catch (Exception error) { failed++; Console.WriteLine($"FAIL {name}: {error.Message}"); }
}
Console.WriteLine($"Memory boundary tests: {tests.Length - failed}/{tests.Length} passed. Only this process's own allocated pages were read; no live game verification.");
return failed == 0 ? 0 : 1;

static BoundedMemoryReader Fresh() { var result = new BoundedMemoryReader(); result.Reset(); return result; }
static void Assert(bool condition) { if (!condition) throw new InvalidOperationException("Assertion failed."); }
static void RejectBytes(nint address, int count)
{
    var r = Fresh(); Assert(!r.TryBytes(address, count, out var bytes) && bytes.Length == 0);
}

sealed class OwnedPages : IDisposable
{
    public nint Address { get; }
    public OwnedPages(int size, uint protection)
    {
        Address = Native.VirtualAlloc(0, (nuint)size, Native.MemReserve | Native.MemCommit, protection);
        if (Address == 0) throw new InvalidOperationException($"VirtualAlloc for own test pages failed: {Marshal.GetLastPInvokeError()}");
    }
    public void Dispose()
    {
        if (!Native.VirtualFree(Address, 0, Native.MemRelease))
            throw new InvalidOperationException($"VirtualFree for own test pages failed: {Marshal.GetLastPInvokeError()}");
    }
}

static class Native
{
    public const uint MemCommit = 0x1000, MemReserve = 0x2000, MemRelease = 0x8000;
    public const uint PageNoAccess = 0x01, PageReadWrite = 0x04;
    [DllImport("kernel32.dll", SetLastError = true)] public static extern nint VirtualAlloc(nint address, nuint size, uint allocation, uint protection);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool VirtualFree(nint address, nuint size, uint freeType);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool VirtualProtect(nint address, nuint size, uint protection, out uint oldProtection);
}
