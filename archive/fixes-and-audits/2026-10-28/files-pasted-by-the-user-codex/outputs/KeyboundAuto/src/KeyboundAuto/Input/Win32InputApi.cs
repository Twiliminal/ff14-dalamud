using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KeyboundAuto.Input;

/// <summary>Injectable boundary. No native calls are made by the offline test fake.</summary>
public interface IWin32InputApi
{
    bool IsSupported { get; }
    InputRuntimeDiagnostics Diagnose();
    bool IsGameFocused(out string reason);
    bool HasPressedModifiers();
    uint SendUnicode(ushort[] codeUnits, bool keyUp, out int error);
}

/// <summary>Separate control-key boundary. Only the Return commit key is permitted.</summary>
public interface IWin32ControlApi
{
    bool IsSupported { get; }
    InputRuntimeDiagnostics Diagnose();
    bool IsGameFocused(out string reason);
    bool HasPressedModifiers();
    bool IsReturnPressed();
    uint SendControl(ushort virtualKey, bool keyUp, out int error);
}

public sealed record InputRuntimeDiagnostics(
    string RuntimeOs,
    string Architecture,
    string ProcessName,
    bool IsWine,
    string WineVersion,
    string KeyboardLayout,
    string ImeState,
    bool NativeApiAvailable);

/// <summary>
/// The plugin runs inside a Windows x64 game process, including on macOS through Wine.
/// This API deliberately refuses a native macOS .NET process.
/// </summary>
public sealed class Win32InputApi : IWin32InputApi, IWin32ControlApi
{
    public const ushort ReturnVirtualKey = 0x0D;
    private const uint InputKeyboard = 1;
    private const uint Unicode = 0x0004;
    private const uint KeyUp = 0x0002;
    private static readonly string CurrentProcessName = ReadCurrentProcessName();
    private static readonly Lazy<string> WineVersion = new(ReadWineVersion);
    public bool IsSupported => OperatingSystem.IsWindows()
        && RuntimeInformation.ProcessArchitecture == Architecture.X64;

    public InputRuntimeDiagnostics Diagnose()
    {
        var wineVersion = WineVersion.Value;
        var layout = "Unavailable";
        var imeState = "Unavailable";
        var available = false;
        if (IsSupported)
        {
            try
            {
                var foreground = GetForegroundWindow();
                var thread = GetWindowThreadProcessId(foreground, out _);
                layout = $"0x{GetKeyboardLayout(thread):X}";
                var context = ImmGetContext(foreground);
                if (context != 0)
                {
                    try { imeState = ImmGetOpenStatus(context) ? "Open" : "Closed"; }
                    finally { ImmReleaseContext(foreground, context); }
                }
                else imeState = "No IME context (not proof of layout compatibility)";
                available = Marshal.SizeOf<NativeInput>() == 40;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }
        return new(RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString(),
            CurrentProcessName, wineVersion.Length > 0, wineVersion,
            layout, imeState, available);
    }

    public bool IsGameFocused(out string reason)
    {
        reason = string.Empty;
        if (!IsSupported)
        {
            reason = "Input requires a Windows x64 Dalamud host, including Wine; native macOS is not supported.";
            return false;
        }
        try
        {
            if (!string.Equals(CurrentProcessName, "ffxiv_dx11", StringComparison.OrdinalIgnoreCase))
            {
                reason = "The current process is not ffxiv_dx11; native input is disabled.";
                return false;
            }
            var foreground = GetForegroundWindow();
            if (foreground == 0 || !IsWindow(foreground) || IsIconic(foreground))
            {
                reason = "No visible foreground game window.";
                return false;
            }
            GetWindowThreadProcessId(foreground, out var processId);
            if (processId != (uint)Environment.ProcessId)
            {
                reason = "The foreground window belongs to another process.";
                return false;
            }
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            reason = e.GetType().Name;
            return false;
        }
    }

    public bool HasPressedModifiers()
    {
        if (!IsSupported) return true;
        // These are standard Win32 VK constants, not game offsets or guessed game fields.
        return new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(vk => (GetAsyncKeyState(vk) & 0x8000) != 0);
    }

    public uint SendUnicode(ushort[] codeUnits, bool keyUp, out int error)
    {
        error = 0;
        if (!IsSupported || Marshal.SizeOf<NativeInput>() != 40)
        {
            error = 50; // ERROR_NOT_SUPPORTED
            return 0;
        }
        var inputs = codeUnits.Select(codeUnit => new NativeInput
        {
            Type = InputKeyboard,
            Keyboard = new NativeKeyboardInput { Scan = codeUnit, Flags = Unicode | (keyUp ? KeyUp : 0) },
        }).ToArray();
        var count = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInput>());
        if (count != inputs.Length) error = Marshal.GetLastPInvokeError();
        return count;
    }

    public bool IsReturnPressed() => !IsSupported || (GetAsyncKeyState(ReturnVirtualKey) & 0x8000) != 0;

    /// <summary>VK_RETURN events, never KEYEVENTF_UNICODE or a carriage-return text packet.</summary>
    public uint SendControl(ushort virtualKey, bool keyUp, out int error)
    {
        error = 0;
        if (virtualKey != ReturnVirtualKey)
        {
            error = 87; // ERROR_INVALID_PARAMETER; no general-purpose global key transport.
            return 0;
        }
        if (!IsSupported || Marshal.SizeOf<NativeInput>() != 40)
        {
            error = 50; // ERROR_NOT_SUPPORTED
            return 0;
        }
        var inputs = new[] { CreateCommitInput(keyUp) };
        var count = SendInput(1, inputs, Marshal.SizeOf<NativeInput>());
        if (count != 1) error = Marshal.GetLastPInvokeError();
        return count;
    }

    private static NativeInput CreateCommitInput(bool keyUp) => new()
    {
        Type = InputKeyboard,
        Keyboard = new NativeKeyboardInput { VirtualKey = ReturnVirtualKey, Flags = keyUp ? KeyUp : 0 },
    };

    private static string ReadCurrentProcessName()
    {
        using var process = Process.GetCurrentProcess();
        return process.ProcessName;
    }

    private static string ReadWineVersion()
    {
        if (!OperatingSystem.IsWindows()) return string.Empty;
        try { return Marshal.PtrToStringAnsi(WineGetVersion()) ?? string.Empty; }
        catch (DllNotFoundException) { return string.Empty; }
        catch (EntryPointNotFoundException) { return string.Empty; }
    }

    // Native INPUT is 40 bytes on x64. Its 8-byte-aligned union begins at offset 8;
    // MOUSEINPUT is its largest member (32 bytes). An explicit 40-byte structure
    // prevents accidentally passing a too-small keyboard-only union to SendInput.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct NativeInput
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public NativeKeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeKeyboardInput
    {
        public ushort VirtualKey;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, [In] NativeInput[] inputs, int size);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int virtualKey);
    [DllImport("user32.dll")] private static extern nint GetKeyboardLayout(uint threadId);
    [DllImport("ntdll.dll", EntryPoint = "wine_get_version", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint WineGetVersion();
    [DllImport("imm32.dll")] private static extern nint ImmGetContext(nint window);
    [DllImport("imm32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ImmGetOpenStatus(nint context);
    [DllImport("imm32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ImmReleaseContext(nint window, nint context);
}
