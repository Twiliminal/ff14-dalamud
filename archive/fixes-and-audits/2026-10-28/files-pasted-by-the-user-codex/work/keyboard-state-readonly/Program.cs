using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

Console.WriteLine("Read-only Wine global asynchronous keyboard state. No input sent; game-internal key state is not inspected.");
var keys = new Dictionary<string,int> { ["Ctrl"]=0x11,["LCtrl"]=0xa2,["RCtrl"]=0xa3,["Shift"]=0x10,["Alt"]=0x12,["Num0"]=0x60 };
string last = "";
for (int i = 0; i < 80; i++)
{
    var states = keys.ToDictionary(x=>x.Key,x=>(Native.GetAsyncKeyState(x.Value) & 0x8000)!=0);
    var foreground = Native.GetForegroundWindow();
    Native.GetWindowThreadProcessId(foreground,out var pid);
    string name;
    try { name = Process.GetProcessById((int)pid).ProcessName; } catch { name="unavailable"; }
    var signature=JsonSerializer.Serialize(new { ForegroundIsGame=name.Equals("ffxiv_dx11",StringComparison.OrdinalIgnoreCase), KeysDown=states });
    if (signature!=last || i==79) Console.WriteLine(DateTimeOffset.UtcNow.ToString("O")+" "+signature);
    last=signature;
    Thread.Sleep(250);
}
internal static class Native
{
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint window,out uint pid);
}
