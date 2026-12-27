using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin;

namespace QuestionableCreditsGuard;

public sealed class Guard : IDisposable
{
    private const string GlobalSignature = "48 8B 3D ?? ?? ?? ?? 44 8B 74 24 50 48 89 AB DC 0D 00 00";
    private const string LoaderSignature = "41 B9 06 00 00 00 48 8D 15 43 94 0C 01 41 B0 01 E9 3B C0 53 FF";
    private static readonly byte[] UpdatePrefix = [0x40, 0x53, 0x48, 0x83, 0xEC, 0x40, 0x0F, 0x29, 0x74, 0x24, 0x20, 0x48, 0x8B, 0xD9, 0x0F, 0x28, 0xF1];
    private static readonly byte[] FaultRead = [0x48, 0x8B, 0x47, 0x40, 0xFF, 0x50, 0x40];
    private static readonly byte[] ResourceName = Encoding.ASCII.GetBytes("CreditStaff\0");
    private readonly nint singletonAddress;
    private readonly nint loaderAddress;
    private int disposed;
    private double nextReportAt;
    private long prevented;

    public Guard(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Services>();
        var scanner = Services.Scanner;
        var moduleBase = scanner.Module.BaseAddress;
        var textBase = moduleBase + checked((nint)scanner.TextSectionOffset);
        var dataBase = moduleBase + checked((nint)scanner.DataSectionOffset);
        var rdataBase = moduleBase + checked((nint)scanner.RDataSectionOffset);
        var instruction = scanner.ScanText(GlobalSignature);
        singletonAddress = scanner.GetStaticAddressFromSig(GlobalSignature);
        loaderAddress = scanner.ScanText(LoaderSignature);
        // These fingerprints are specific to the audited CN build 2026.11.25.0000.0000.
        // Validate every static address before reading it; unsupported builds cannot activate.
        if (!Within(textBase, scanner.TextSectionSize, instruction, 19) ||
            !Within(textBase, scanner.TextSectionSize, loaderAddress, 21) ||
            !Within(dataBase, scanner.DataSectionSize, singletonAddress, IntPtr.Size) ||
            singletonAddress - moduleBase != 0x2A9A768 || loaderAddress - moduleBase != 0x1136AD0)
            throw new InvalidOperationException("Unsupported executable layout for Questionable credits guard");
        var updateAddress = loaderAddress - 0x280;
        var faultAddress = loaderAddress - 0xEE;
        if (!Within(textBase, scanner.TextSectionSize, updateAddress, UpdatePrefix.Length) ||
            !Within(textBase, scanner.TextSectionSize, faultAddress, FaultRead.Length) ||
            !BytesEqual(updateAddress, UpdatePrefix) || !BytesEqual(faultAddress, FaultRead))
            throw new InvalidOperationException("CreditStaff Update fingerprint does not match the audited CN executable");
        var nameAddress = loaderAddress + 13 + Marshal.ReadInt32(loaderAddress, 9);
        if (!Within(rdataBase, scanner.RDataSectionSize, nameAddress, ResourceName.Length) ||
            !BytesEqual(nameAddress, ResourceName))
            throw new InvalidOperationException("CreditStaff resource fingerprint does not match");
        // Identify the native implementation rather than assuming its addon name
        // is identical to the CreditStaff ULD resource name.
        try { Services.Lifecycle.RegisterListener(AddonEvent.PreUpdate, OnPreUpdate); }
        catch
        {
            Services.Lifecycle.UnregisterListener(OnPreUpdate);
            throw;
        }
        Services.Log.Information("QuestionableCreditsGuard 0.1.2 active; singleton RVA=0x{Singleton:X}, loader RVA=0x{Loader:X}; original credits callbacks preserved",
            (long)(singletonAddress - moduleBase), (long)(loaderAddress - moduleBase));
    }

    private void OnPreUpdate(AddonEvent eventType, AddonArgs args)
    {
        if (Volatile.Read(ref disposed) != 0 || eventType != AddonEvent.PreUpdate) return;
        var addon = args.Addon.Address;
        if (addon == nint.Zero) return;
        // Lifecycle replaces slot 43 with its Update trampoline, so use the untouched
        // resource-loader slot 46 to identify the exact CreditStaff implementation.
        var table = Marshal.ReadIntPtr(addon);
        if (table == nint.Zero || Marshal.ReadIntPtr(table, 46 * IntPtr.Size) != loaderAddress) return;
        var activeFlag = (Marshal.ReadByte(addon, 0x1A1) & 1) != 0;
        if (!activeFlag) return;
        var state = unchecked((uint)Marshal.ReadInt32(addon, 0x238));
        if (state is not (1 or 2)) return;
        var dataReady = Marshal.ReadIntPtr(singletonAddress) != nint.Zero;
        if (!GuardPolicy.ShouldPrevent(true, activeFlag, state, dataReady)) return;
        args.PreventOriginal();
        var total = ++prevented;
        var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        // Bound diagnostics globally, including when two credits instances
        // alternate during the parent's teardown.
        if (now >= nextReportAt)
        {
            nextReportAt = now + 15;
            Services.Log.Warning("Credits guard prevented unsafe staff-credits Update; state={State}, prevented updates={Count}", state, total);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try { Services.Lifecycle.UnregisterListener(OnPreUpdate); }
        catch (Exception exception) { Services.Log.Error(exception, "Could not unregister Questionable credits guard"); }
    }

    private static bool Within(nint start, int size, nint address, int count) =>
        size >= 0 && count >= 0 && address >= start && (ulong)(address - start) + (ulong)count <= (ulong)size;

    private static bool BytesEqual(nint address, byte[] expected)
    {
        for (var i = 0; i < expected.Length; i++) if (Marshal.ReadByte(address, i) != expected[i]) return false;
        return true;
    }
}
