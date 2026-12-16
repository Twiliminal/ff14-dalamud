using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

internal static unsafe class Program
{
    private const uint ErrorDeviceNotConnected = 1167;
    private const uint AttachedOnly = 1;
    private const uint GameControllerClass = 4;

    private static int Main(string[] args)
    {
        var seconds = 0;
        if (args.Length > 1 || (args.Length == 1 &&
            (!int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out seconds) ||
             seconds is < 0 or > 120)))
        {
            Console.Error.WriteLine("Usage: TartarusWineProbe.dll [sample-seconds 0..120]");
            return 2;
        }

        EnumerateDirectInput();
        PollXInput(seconds);
        return 0;
    }

    private static void EnumerateDirectInput()
    {
        try
        {
            var interfaceId = new Guid("BF798031-483A-4DA2-AA99-5D64ED369700");
            var result = DirectInput8Create(GetModuleHandle(null), 0x0800, in interfaceId, out var input, 0);
            Console.WriteLine($"DirectInput8Create HRESULT=0x{result:X8}");
            if (result < 0 || input == 0)
                return;

            var methods = *(nint**)input;
            var release = (delegate* unmanaged[Stdcall]<nint, uint>)methods[2];
            var enumDevices = (delegate* unmanaged[Stdcall]<nint, uint,
                delegate* unmanaged[Stdcall]<DeviceInstance*, nint, int>, nint, uint, int>)methods[4];
            try
            {
                var count = 0;
                result = enumDevices(input, GameControllerClass, &ReportDevice, (nint)(&count), AttachedOnly);
                Console.WriteLine($"DirectInput attached controllers={count} HRESULT=0x{result:X8}");
            }
            finally
            {
                release(input);
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"DirectInput query failed: {exception.Message}");
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int ReportDevice(DeviceInstance* device, nint context)
    {
        try
        {
            var name = new string(device->InstanceName, 0, 260).TrimEnd('\0');
            var product = new string(device->ProductName, 0, 260).TrimEnd('\0');
            (*(int*)context)++;
            Console.WriteLine($"DirectInput {name} product={product} productGuid={device->ProductGuid:D} instanceGuid={device->InstanceGuid:D}");
            return 1;
        }
        catch
        {
            return 0;
        }
    }

    private static void PollXInput(int seconds)
    {
        var inputVersion = "1_3";
        ReadXInputState readState = XInputGetState13;
        try
        {
            readState(0, out _);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            inputVersion = "1_4";
            readState = XInputGetState14;
        }

        var previous = new XInputState[4];
        var status = new uint[] { uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue };
        var clock = Stopwatch.StartNew();
        do
        {
            for (uint index = 0; index < previous.Length; index++)
            {
                var result = readState(index, out var sample);
                var changed = result != status[index] || (result == 0 &&
                    (sample.LeftX != previous[index].LeftX || sample.LeftY != previous[index].LeftY));
                if (!changed)
                    continue;

                status[index] = result;
                previous[index] = sample;
                var line = result switch
                {
                    0 => $"connected packet={sample.PacketNumber} LX={sample.LeftX} LY={sample.LeftY}",
                    ErrorDeviceNotConnected => "disconnected",
                    _ => $"error={result}",
                };
                Console.WriteLine($"{clock.Elapsed.TotalSeconds:F3}s XInput{inputVersion} slot {index} {line}");
            }

            if (seconds == 0)
                break;
            Thread.Sleep(25);
        } while (clock.Elapsed.TotalSeconds < seconds);
    }

    private delegate uint ReadXInputState(uint userIndex, out XInputState state);

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInstance
    {
        public uint Size;
        public Guid InstanceGuid;
        public Guid ProductGuid;
        public uint DeviceType;
        public fixed char InstanceName[260];
        public fixed char ProductName[260];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short LeftX;
        public short LeftY;
        public short RightX;
        public short RightY;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? moduleName);

    [DllImport("dinput8.dll", ExactSpelling = true)]
    private static extern int DirectInput8Create(nint module, uint version, in Guid interfaceId, out nint result, nint outer);

    [DllImport("xinput1_3.dll", ExactSpelling = true, EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState13(uint userIndex, out XInputState state);

    [DllImport("xinput1_4.dll", ExactSpelling = true, EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState14(uint userIndex, out XInputState state);
}
