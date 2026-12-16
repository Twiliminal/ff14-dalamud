using Dalamud.Plugin;
using NpcTalkAuto;

var events = new List<string>();
var pluginInterface = new FakeInterface(events);

// Execute the actual patched assembly. No fixture code directly calls Attach/Detach.
for (var cycle = 0; cycle < 2; cycle++)
{
    var host = new TextAdvance.TextAdvance(pluginInterface);
    Assert(HostEntry.ActiveCount == 1, $"cycle {cycle}: exactly one active companion");
    host.Dispose();
    Assert(HostEntry.ActiveCount == 0, $"cycle {cycle}: companion fully detached");
}
Assert(events.SequenceEqual(new[]
{
    "original-ctor", "attach", "detach", "original-dispose",
    "original-ctor", "attach", "detach", "original-dispose",
}), "original constructor precedes attach; detach precedes original disposal on both reload cycles");
Assert(HostEntry.AttachCount == 2 && HostEntry.DetachCount == 2, "one attach and one detach per cycle");

// A second Dispose must not detach the same extension twice: patcher clears its field.
var repeated = new TextAdvance.TextAdvance(pluginInterface);
repeated.Dispose();
repeated.Dispose();
Assert(HostEntry.AttachCount == 3 && HostEntry.DetachCount == 3 && HostEntry.ActiveCount == 0,
    "repeated host disposal does not duplicate companion cleanup");
Console.WriteLine("PASS: patched constructor/dispose lifecycle, two reload cycles, and repeated disposal.");

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

internal sealed class FakeInterface(List<string> events) : IDalamudPluginInterface
{
    public void Record(string action) => events.Add(action);
}
