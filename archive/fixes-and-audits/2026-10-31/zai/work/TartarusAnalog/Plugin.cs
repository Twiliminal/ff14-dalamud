using System.Diagnostics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Hooking;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using GameFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace TartarusAnalog;

public sealed unsafe class Plugin : IDalamudPlugin
{
    private const string Command = "/tartarus";
    private const string SupportedVersion = "2026.11.03.0000.0000";
    private const int PadTableOffset = 0x2125C98;
    private const int UpdateOffset = 0xC3D10;
    private const int DeviceManagerPointerOffset = 0x290B930;
    private const int FrameworkPointerOffset = 0x29023B0;

    // CN's Update passes the frame delta in XMM1. Preserve it when calling the original slot.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void UpdatePad(PadDevice* pad, float deltaTime);

    private readonly ICommandManager commands;
    private readonly IChatGui chat;
    private readonly IClientState client;
    private readonly IPluginLog log;
    private readonly IGameInteropProvider interop;
    private readonly string keyPath;
    private Hook<UpdatePad>? hook;
    private UpdatePad? original;
    private StickReceiver? receiver;
    private string status = "正在初始化";
    private int wroteAxes;
    private int frameFault;
    private int disposed;

    public Plugin(IDalamudPluginInterface pluginInterface, IGameInteropProvider interop, IFramework framework,
        IClientState client, ICommandManager commands, IChatGui chat, IPluginLog log)
    {
        this.interop = interop;
        this.client = client;
        this.commands = commands;
        this.chat = chat;
        this.log = log;
        keyPath = Path.Combine(pluginInterface.ConfigFile.DirectoryName!, "TartarusAnalog.key");
        commands.AddHandler(Command, new CommandInfo(ShowStatus) { HelpMessage = "查看 Tartarus 模拟左摇杆状态" });
        _ = framework.RunOnFrameworkThread(Start);
    }

    private void Start()
    {
        if (Volatile.Read(ref disposed) != 0)
            return;

        try
        {
            using var process = Process.GetCurrentProcess();
            using var module = process.MainModule;
            var clientFolder = Path.GetDirectoryName(module?.FileName);
            if (module is null || clientFolder is null || !string.Equals(module.ModuleName, "ffxiv_dx11.exe", StringComparison.OrdinalIgnoreCase) ||
                File.ReadAllText(Path.Combine(clientFolder, "ffxivgame.ver")).Trim() != SupportedVersion)
                throw new InvalidOperationException("当前客户端版本尚未校验。");

            var table = PadDevice.StaticVirtualTablePointer;
            if ((nint)table != module.BaseAddress + PadTableOffset ||
                (nint)InputDeviceManager.StaticAddressPointers.ppInstance != module.BaseAddress + DeviceManagerPointerOffset ||
                (nint)GameFramework.StaticAddressPointers.ppInstance != module.BaseAddress + FrameworkPointerOffset ||
                !IsCompatibleSlot((nint)table->Update, module.BaseAddress + UpdateOffset))
                throw new InvalidOperationException("手柄输入入口与已校验的国服客户端不匹配。");

            var token = Convert.FromHexString(File.ReadAllText(keyPath).Trim());
            receiver = new StickReceiver(token, ex => log.Error(ex, "读取 Tartarus 本地输入失败"));

            // Only intercept PadDevice's Update slot. The existing Dalamud native Update hook remains in place.
            hook = interop.HookFromFunctionPointerVariable<UpdatePad>((nint)(&table->Update), AfterPadUpdate);
            original = hook.Original;
            hook.Enable();
            Volatile.Write(ref status, "等待摇杆输入");
            log.Information("Tartarus 模拟左摇杆已初始化，正等待游戏手柄轮询。");
        }
        catch (Exception ex)
        {
            hook?.Dispose();
            receiver?.Dispose();
            receiver = null;
            Volatile.Write(ref status, "未启用。请查看卫月日志。");
            log.Error(ex, "初始化 Tartarus 模拟左摇杆失败");
        }
    }

    private static bool IsCompatibleSlot(nint entry, nint expected)
    {
        // The Dalamud function-pointer hook leaves a pass-through thunk in the slot after unload.
        // Accept only its known movabs rax / jmp rax shape ending at the original game address.
        for (var depth = 0; entry != 0 && depth < 16; depth++)
        {
            if (entry == expected)
                return true;
            if (Marshal.ReadInt16(entry) != unchecked((short)0xB848) ||
                Marshal.ReadInt16(entry, 10) != unchecked((short)0xE0FF))
                return false;
            entry = Marshal.ReadIntPtr(entry, 2);
        }

        return false;
    }

    private void AfterPadUpdate(PadDevice* pad, float deltaTime)
    {
        original!(pad, deltaTime);
        var source = receiver;
        if (Volatile.Read(ref disposed) != 0 || Volatile.Read(ref frameFault) != 0 || source is null || pad == null)
            return;

        try
        {
            var manager = InputDeviceManager.Instance();
            if (manager == null || manager->PadDevice != pad)
                return;

            source.ObservePoll();

            var sample = source.Current;
            if (sample is null || (sample.X == 0 && sample.Y == 0) || !client.IsLoggedIn)
                return;

            var game = GameFramework.Instance();
            if (game == null || game->WindowInactive || game->IsDestroying || game->IsExiting ||
                (ImGui.GetCurrentContext() != (ImGuiContext*)null && ImGui.GetIO().ConfigFlags.HasFlag(ImGuiConfigFlags.NavEnableGamepad)))
                return;

            ref var input = ref pad->GamepadInputData;
            if (input.LeftStickX != 0 || input.LeftStickY != 0)
                return;

            // The native movement path samples these signed integer axes.
            input.LeftStickX = sample.X;
            input.LeftStickY = sample.Y;
            Volatile.Write(ref wroteAxes, 1);
        }
        catch (Exception ex)
        {
            Volatile.Write(ref frameFault, 1);
            Volatile.Write(ref status, "输入已暂停。请查看卫月日志。");
            log.Error(ex, "Tartarus 模拟左摇杆已停止传入移动轴");
        }
    }

    private void ShowStatus(string command, string arguments)
    {
        var sample = receiver?.Current;
        var padState = receiver?.HasPolled == true ? "已收到游戏手柄轮询" : "游戏尚未轮询手柄";
        var current = sample is null ? "暂无摇杆数据" : $"左摇杆 X={sample.X} Y={sample.Y}";
        var applied = Volatile.Read(ref wroteAxes) == 0 ? "尚未写入移动轴" : "已写入移动轴";
        chat.Print($"Tartarus 模拟左摇杆　{Volatile.Read(ref status)}。{padState}。{current}。{applied}。");
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;

        hook?.Dispose();
        receiver?.Dispose();
        commands.RemoveHandler(Command);
    }
}
