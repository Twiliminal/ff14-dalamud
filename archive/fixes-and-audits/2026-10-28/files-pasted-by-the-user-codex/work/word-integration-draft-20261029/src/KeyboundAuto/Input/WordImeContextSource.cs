using System.Runtime.InteropServices;

namespace KeyboundAuto.Input;

public enum WordImeCompositionState { Unknown, Inactive, Active }
public sealed record WordImeObservation(WordImeCompositionState Composition, int? CompositionBytes,
    bool? IsImeOpen, DateTimeOffset ObservedAt, string Detail);
public interface IWordImeContextSource { WordImeObservation Read(DateTimeOffset now); }

/// <summary>
/// Read-only Windows/Wine IMM query. IME open/closed is reported independently from
/// GCS_COMPSTR length. No context or a negative return remains unknown, never inactive.
/// This native observation does not itself validate the game's canonical/composition semantics.
/// </summary>
public sealed class WordImeContextSource(IWin32ControlApi native) : IWordImeContextSource
{
    private const uint GcsCompStr = 0x0008;
    public static WordImeCompositionState InterpretCompositionBytes(int bytes) => bytes < 0
        ? WordImeCompositionState.Unknown : bytes == 0 ? WordImeCompositionState.Inactive : WordImeCompositionState.Active;

    public WordImeObservation Read(DateTimeOffset now)
    {
        WordImeObservation Unknown(string why) => new(WordImeCompositionState.Unknown, null, null, now, why);
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64 || !native.IsSupported)
            return Unknown("IMM composition query requires the Windows x64 game host, including Wine.");
        try
        {
            if (!native.IsGameFocused(out var reason)) return Unknown(reason);
            var window = GetForegroundWindow();
            if (window == 0 || GetWindowThreadProcessId(window, out var pid) == 0 || pid != (uint)Environment.ProcessId)
                return Unknown("The foreground IMM context is not owned by this game process.");
            var context = ImmGetContext(window);
            if (context == 0) return Unknown("No HIMC; absence of an input context is not proof of inactive composition.");
            try
            {
                var open = ImmGetOpenStatus(context);
                var bytes = ImmGetCompositionStringW(context, GcsCompStr, 0, 0);
                return new(InterpretCompositionBytes(bytes), bytes, open, now,
                    bytes < 0 ? $"GCS_COMPSTR returned {bytes}; composition remains unknown."
                    : $"GCS_COMPSTR requires {bytes} bytes. IME open state is separate; no game acceptance is inferred.");
            }
            finally { ImmReleaseContext(window, context); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        { return Unknown($"IMM query failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("imm32.dll")] private static extern nint ImmGetContext(nint window);
    [DllImport("imm32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ImmGetOpenStatus(nint context);
    [DllImport("imm32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int ImmGetCompositionStringW(nint context, uint index, nint buffer, uint bufferBytes);
    [DllImport("imm32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ImmReleaseContext(nint window, nint context);
}
