using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin.Services;
using QuestionableCreditsGuard;

var flags = BindingFlags.Instance | BindingFlags.NonPublic;
var invoke = typeof(Guard).GetMethod("OnPreUpdate", flags)!;
var lifecycle = new FakeLifecycle(); var log = new FakeLog();
typeof(Services).GetProperty(nameof(Services.Lifecycle))!.SetValue(null, lifecycle);
typeof(Services).GetProperty(nameof(Services.Log))!.SetValue(null, log);
using var buffers = new Buffers();
var guard = (Guard)RuntimeHelpers.GetUninitializedObject(typeof(Guard));
typeof(Guard).GetField("singletonAddress", flags)!.SetValue(guard, buffers.Singleton);
typeof(Guard).GetField("loaderAddress", flags)!.SetValue(guard, Buffers.Loader);
var groups = 0; var assertions = 0;
void Assert(bool value, string message) { assertions++; if (!value) throw new InvalidOperationException(message); }
void Run(string name, Action check) { check(); groups++; Console.WriteLine("PASS " + name); }
bool Call(string name="CreditStaff", uint state=1, byte active=1, bool ready=false, bool matches=true, AddonEvent eventType=AddonEvent.PreUpdate, Buffers? target=null)
{
    var selected = target ?? buffers;
    selected.Set(state, active, ready, matches);
    if (!ReferenceEquals(selected,buffers)) Marshal.WriteIntPtr(buffers.Singleton,ready?(nint)0x77:nint.Zero);
    var before = selected.Snapshot();
    var commonBefore = ReferenceEquals(selected,buffers) ? null : buffers.Snapshot();
    var args = new AddonArgs { AddonName=name, Addon=new AddonAddress(selected.Addon) };
    invoke.Invoke(guard, [eventType, args]);
    Assert(before.SequenceEqual(selected.Snapshot()), "Callback modified native addon/vtable/data buffers");
    if (commonBefore != null) Assert(commonBefore.SequenceEqual(buffers.Snapshot()), "Callback modified shared singleton or other addon buffers");
    return args.Prevented;
}
Run("actual callback protects both dangerous states for exact loader identity regardless of alias", () =>
{
    foreach(var name in new[]{"CreditStaff","Credit","CreditScroll","CreditPlayer","UnknownAlias",""})
    foreach(var state in new uint[]{1,2}) Assert(Call(name,state), $"Unprotected {name}/{state}");
});
Run("all names with wrong implementation remain untouched", () =>
{
    foreach(var name in new[]{"CreditStaff","Credit","CreditScroll","CreditPlayer","Talk","JournalResult","UnknownAlias",""})
        Assert(!Call(name,matches:false), "Wrong loader implementation was blocked");
});
Run("unknown aliases use implementation identity and wrong lifecycle phase remains untouched", () =>
{
    foreach(var name in new[]{"Talk","SelectYesno","JournalResult","CreditOther","creditstaff",""})
        Assert(Call(name), "Exact CreditStaff implementation was missed because of an alias");
    Assert(!Call(eventType:AddonEvent.PostUpdate), "PostUpdate was blocked");
});
Run("data ready, inactive native gate and safe states all retain original update", () =>
{
    foreach(var state in new uint[]{1,2})
    {
        Assert(!Call(state:state,ready:true), "Ready data was blocked");
        Assert(!Call(state:state,active:0), "Inactive native gate was blocked");
        Assert(!Call(state:state,active:2), "Non-bit0 flag was mistaken for active");
    }
    foreach(var state in new uint[]{0,3,4,5,uint.MaxValue})
        Assert(!Call(state:state), "Safe or unrelated native state was blocked");
});
Run("data/state transitions resume without a suppression latch", () =>
{
    Assert(Call(state:1), "Null state1 missing protection");
    Assert(!Call(state:1,ready:true), "Ready state1 did not resume");
    Assert(!Call(state:3), "Scrolling state3 did not resume");
    Assert(Call(state:2), "Null state2 missing protection after transition");
});
Run("same addon diagnostics are limited instead of logging every frame", () =>
{
    typeof(Guard).GetField("nextReportAt", flags)!.SetValue(guard, 0d);
    var before = log.Warnings;
    for(var i=0;i<100;i++) Assert(Call(), "Repeated dangerous update escaped protection");
    Assert(log.Warnings == before+1, "Repeated warning was not limited");
});
Run("alternating target instances share one global diagnostic interval", () =>
{
    using var second = new Buffers();
    Assert(second.Addon != buffers.Addon, "Test addon addresses are not distinct");
    typeof(Guard).GetField("nextReportAt", flags)!.SetValue(guard, 0d);
    var before = log.Warnings;
    for (var i=0;i<100;i++)
        Assert(Call(state:(i&1)==0?1u:2u,target:(i&1)==0?buffers:second), "Alternating dangerous update escaped protection");
    Assert(log.Warnings == before+1, "Alternating addon instances bypassed global warning interval");
});
Run("disposed guard unregisters once and never suppresses further updates", () =>
{
    guard.Dispose(); guard.Dispose();
    Assert(lifecycle.Unregisters == 1, "Guard did not unregister exactly once");
    Assert(!Call(), "Disposed guard still suppressed update");
});
Run("actual new CN PE fingerprints activate the constructor and callback identity", () =>
{
    using var image = new PeScanner(args[0]);
    typeof(Services).GetProperty(nameof(Services.Scanner))!.SetValue(null, image);
    var registered = lifecycle.Registers;
    using var current = new Guard(new PluginStub());
    Assert(lifecycle.Registers == registered + 1, "New executable did not register guard");
    using var target = new Buffers(); target.Set(1,1,false,true);
    Marshal.WriteIntPtr(target.Vtable,46*IntPtr.Size,image.Module.BaseAddress+0x1136AD0);
    var callArgs = new AddonArgs { AddonName="UnknownAlias",Addon=new AddonAddress(target.Addon) };
    var before = target.Snapshot();
    invoke.Invoke(current,[AddonEvent.PreUpdate,callArgs]);
    Assert(callArgs.Prevented,"New executable loader identity was not protected");
    Assert(before.SequenceEqual(target.Snapshot()),"Callback wrote addon bytes");
    Marshal.WriteIntPtr(image.Module.BaseAddress+0x2A9A768,(nint)0x77);
    var readyArgs = new AddonArgs { AddonName="UnknownAlias",Addon=new AddonAddress(target.Addon) };
    invoke.Invoke(current,[AddonEvent.PreUpdate,readyArgs]);
    Assert(!readyArgs.Prevented,"Data-ready native original update did not resume");
});
Run("wrong executable layout is rejected before lifecycle registration", () =>
{
    using var image = new PeScanner(args[0]) { WrongSingleton=true };
    typeof(Services).GetProperty(nameof(Services.Scanner))!.SetValue(null,image);
    var registered = lifecycle.Registers; var threw=false;
    try { using var unexpected = new Guard(new PluginStub()); }
    catch (InvalidOperationException) { threw=true; }
    Assert(threw,"Wrong singleton RVA was accepted");
    Assert(lifecycle.Registers==registered,"Unsupported layout registered callback");
});
Console.WriteLine($"{groups}/{groups} groups passed; {assertions} assertions; actual Guard.cs callback invoked against sentinel native buffers");

sealed class Buffers : IDisposable
{
    public const nint Loader=0x123456;
    public nint Addon { get; }=Marshal.AllocHGlobal(0x300);
    public nint Vtable { get; }=Marshal.AllocHGlobal(0x200);
    public nint Singleton { get; }=Marshal.AllocHGlobal(IntPtr.Size);
    public Buffers()
    {
        Marshal.Copy(Enumerable.Repeat((byte)0xA5,0x300).ToArray(),0,Addon,0x300);
        Marshal.Copy(new byte[0x200],0,Vtable,0x200);
        Marshal.WriteIntPtr(Addon,Vtable);
    }
    public void Set(uint state,byte active,bool ready,bool matches)
    {
        Marshal.WriteInt32(Addon,0x238,unchecked((int)state)); Marshal.WriteByte(Addon,0x1A1,active);
        Marshal.WriteIntPtr(Vtable,46*IntPtr.Size,matches?Loader:Loader+1);
        Marshal.WriteIntPtr(Singleton,ready?(nint)0x77:nint.Zero);
    }
    public byte[] Snapshot()
    {
        var bytes=new byte[0x300+0x200+IntPtr.Size];
        Marshal.Copy(Addon,bytes,0,0x300);Marshal.Copy(Vtable,bytes,0x300,0x200);Marshal.Copy(Singleton,bytes,0x500,IntPtr.Size);return bytes;
    }
    public void Dispose(){Marshal.FreeHGlobal(Addon);Marshal.FreeHGlobal(Vtable);Marshal.FreeHGlobal(Singleton);}
}
sealed class FakeLog : IPluginLog
{
    public int Warnings;
    public void Information(string message,params object[] values){}
    public void Warning(string message,params object[] values){Warnings++;}
    public void Error(Exception exception,string message){}
}
sealed class FakeLifecycle : IAddonLifecycle
{
    public int Unregisters;
    public int Registers;
    public void RegisterListener(AddonEvent type,string[] names,Action<AddonEvent,AddonArgs> listener){}
    public void RegisterListener(AddonEvent type,Action<AddonEvent,AddonArgs> listener){Registers++;}
    public void UnregisterListener(Action<AddonEvent,AddonArgs> listener){Unregisters++;}
}
