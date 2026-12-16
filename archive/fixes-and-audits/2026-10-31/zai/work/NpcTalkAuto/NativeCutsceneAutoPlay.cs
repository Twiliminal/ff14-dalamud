using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace NpcTalkAuto;

internal enum PlaybackSyncResult { Waiting, Unchanged, Changed, Failed }

/// <summary>Controls native auto-advance so it cannot race the plugin's timed Talk clicks.</summary>
internal sealed class NativeCutsceneAutoPlay
{
    // Discovered by SmartAutoAdvance; verified against the current CN executable.
    // The previous getter signature is obsolete, so state is read through the public Talk number array.
    private const string ToggleSignature = "48 89 5C 24 08 48 89 74 24 10 57 48 83 EC 20 48 8B 49 10 41 0F B6 F0";
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ToggleDelegate(nint agent, uint pauseMode, byte toggleAutoAdvance);
    private readonly ToggleDelegate? toggle;
    private bool faulted;

    public bool IsAvailable => toggle != null && !faulted;

    public NativeCutsceneAutoPlay()
    {
        try
        {
            var address = Services.SigScanner.ScanText(ToggleSignature);
            if (address == nint.Zero) throw new InvalidOperationException("Native cutscene toggle not found.");
            toggle = Marshal.GetDelegateForFunctionPointer<ToggleDelegate>(address);
            Services.Log.Information("Native text auto-advance control is available");
        }
        catch (Exception ex)
        {
            Services.Log.Warning(ex, "Native cutscene autoplay is unavailable; ordinary dialogue remains available");
        }
    }

    public unsafe PlaybackSyncResult Ensure(bool enabled)
    {
        try { return EnsureCore(enabled); }
        catch (Exception ex)
        {
            faulted = true;
            Services.Log.Warning(ex, "Native cutscene autoplay disabled after an error");
            return PlaybackSyncResult.Failed;
        }
    }

    private unsafe PlaybackSyncResult EnsureCore(bool enabled)
    {
        if (!IsAvailable || toggle == null) return PlaybackSyncResult.Failed;
        var agent = AgentCutscene.Instance();
        var stage = AtkStage.Instance();
        if (agent == null || stage == null) return PlaybackSyncResult.Waiting;
        var data = stage->GetNumberArrayData(NumberArrayType.Talk);
        if (data == null || data->IntArray == null || data->Size <= 2) return PlaybackSyncResult.Waiting;
        if (((data->IntArray[2] & 1) != 0) == enabled) return PlaybackSyncResult.Unchanged;
        // Preserve the game's pause bit. Timed dialogue only requests false here,
        // leaving every next-line action to its own scheduler.
        // There is no native success return value, so verify by re-reading the state.
        toggle((nint)agent, 2, 1);
        var fresh = stage->GetNumberArrayData(NumberArrayType.Talk);
        if (fresh == null || fresh->IntArray == null || fresh->Size <= 2) return PlaybackSyncResult.Waiting;
        if ((((fresh->IntArray[2] & 1) != 0) == enabled)) return PlaybackSyncResult.Changed;
        faulted = true;
        return PlaybackSyncResult.Failed;
    }
}
