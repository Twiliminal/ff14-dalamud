using System.Diagnostics;
using System.Runtime.InteropServices;

internal static class Program
{
    private static int Main()
    {
        var slots = Enumerable.Range(0, 4).Where(i => Read((uint)i, out _) == 0).ToArray();
        Console.WriteLine("XInput active slots: " + string.Join(",", slots));
        if (slots.Length != 1) return 1;
        uint slot = (uint)slots[0];
        var watch = Stopwatch.StartNew();
        (short x, short y)? last = null;
        Console.WriteLine("utc_ticks,x,y");
        while (watch.Elapsed.TotalSeconds < 40)
        {
            if (Read(slot, out var state) != 0) return 2;
            if (last != (state.LeftX, state.LeftY))
            {
                last = (state.LeftX, state.LeftY);
                Console.WriteLine($"{DateTime.UtcNow.Ticks},{state.LeftX},{state.LeftY}");
            }
            Thread.Sleep(3);
        }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct State
    {
        public uint Packet;
        public ushort Buttons;
        public byte LT;
        public byte RT;
        public short LeftX;
        public short LeftY;
        public short RightX;
        public short RightY;
    }

    [DllImport("xinput1_3.dll", ExactSpelling = true, EntryPoint = "XInputGetState")]
    private static extern uint Read(uint slot, out State state);
}
