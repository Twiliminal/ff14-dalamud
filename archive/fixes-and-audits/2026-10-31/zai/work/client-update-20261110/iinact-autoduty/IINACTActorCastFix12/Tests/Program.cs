using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;

if (args.Length != 3) throw new ArgumentException("Usage: Tests original.dll patched.dll original-plugin-directory");
var tests = 0; var assertions = 0;
void Equal<T>(T expected, T actual) { assertions++; if (!Equals(expected, actual)) throw new Exception($"Expected {expected}, got {actual}"); }
void Throws<T>(Action action) where T : Exception { assertions++; try { action(); } catch (TargetInvocationException e) when (e.InnerException is T) { return; } catch (T) { return; } throw new Exception("Expected " + typeof(T).Name); }
void Run(string name, Action action) { action(); tests++; Console.WriteLine("PASS " + name); }
using var before = new Runner(args[0], args[2]);
using var after = new Runner(args[1], args[2]);
const uint actor = 0x12345678; const ushort ability = 0x98A5;
var positions = new (ushort x, ushort y, ushort z)[] { (0, 0, 0), (32767, 32768, 65535), (65535, 12345, 43210) };
Run("original CN float Rotation reproduces InvalidCastException", () => Throws<InvalidCastException>(() => before.Cn(BitConverter.Int32BitsToSingle(0x079E), actor, ability, 32767, 32768, 65535)));
Run("all 65536 ushort headings retain byte-for-byte original ToString output", () => { for (var i = 0; i <= ushort.MaxValue; i++) Equal(before.Global((ushort)i, actor, ability, 32767, 32768, 65535), after.Global((ushort)i, actor, ability, 32767, 32768, 65535)); });
Run("all 65536 Chinese low-word headings equal original ushort output", () => { for (var i = 0; i <= ushort.MaxValue; i++) Equal(before.Global((ushort)i, actor, ability, 32767, 32768, 65535), after.Cn(BitConverter.Int32BitsToSingle(unchecked((int)0xA5A50000) | i), actor, ability, 32767, 32768, 65535)); });
// Only raw Rotation words from the real error packets are used; no actor or player identity is retained.
uint[] realRotationBits = [0x0000079E, 0x0000F7C6, 0x00000171, 0x0000FA70, 0x0000C028, 0x0000DC0A, 0x000037C9, 0x0000D7C0, 0x00008B35, 0x00006E1F, 0x0000E932, 0x00000C3B, 0x0000909D, 0x0000E287];
Run("real CN packet rotation words preserve ability, actor, xyz ordering and six-field format", () => {
    foreach (var raw in realRotationBits) foreach (var (x,y,z) in positions) {
        var expected = before.Global((ushort)raw, actor, ability, x,y,z);
        var actual = after.Cn(BitConverter.Int32BitsToSingle(unchecked((int)raw)), actor, ability, x,y,z);
        Equal(expected, actual); var f = actual.Split('|'); Equal(6, f.Length); Equal("12345678", f[0]); Equal("98A5", f[1]);
        Equal(true, double.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out _));
    }
});
Run("float raw-bit variants including NaN, infinities and signed zero preserve low-word only", () => {
    uint[] bits = [0,0x80000000,0x7F800000,0xFF800000,0x7FC09876,0xFFC0FEDC,0x3F809ABC,0x00019839,0x0000FFFF,0xFFFF1234];
    foreach(var raw in bits) Equal(before.Global((ushort)raw, actor, ability, 1,2,3),after.Cn(BitConverter.Int32BitsToSingle(unchecked((int)raw)), actor, ability, 1,2,3));
});
Run("unknown boxed rotation types fail explicitly without numeric coercion", () => {
    foreach(var value in new object?[] { null, 1, 1u, 1L, 1.0, "1", (byte)1 }) Throws<InvalidCastException>(() => after.Helper(value));
    Equal((ushort)65535, after.Helper((ushort)65535));
    Equal((ushort)0x1234, after.Helper(BitConverter.Int32BitsToSingle(unchecked((int)0xABCD1234))));
});
Run("InvariantCulture output survives non-English current cultures", () => {
    var saved = CultureInfo.CurrentCulture;
    try { foreach(var culture in new[] {"fr-FR","zh-CN","ar-SA"}) { CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture); Equal(before.Global(32768, actor, ability, 111,222,333), after.Cn(BitConverter.Int32BitsToSingle(32768),actor,ability,111,222,333)); } }
    finally { CultureInfo.CurrentCulture = saved; }
});
Console.WriteLine(JsonSerializer.Serialize(new { test_groups = tests, assertions, actual_original_and_serialized_patched_assemblies = true, exhaustive_global_headings = 65536, exhaustive_chinese_headings = 65536, gameplay_verified = false }, new JsonSerializerOptions {WriteIndented=true}));

sealed class Runner : AssemblyLoadContext, IDisposable
{
    private readonly string directory;
    private readonly Type nested;
    private readonly Type wrapper;
    private readonly Type global;
    private readonly Type cn;
    private readonly MethodInfo stringify;
    public Runner(string dll, string dependencies) : base("ActorCast-"+Guid.NewGuid(), isCollectible:true) {
        directory=Path.GetFullPath(dependencies);
        var asm=LoadFromAssemblyPath(Path.GetFullPath(dll));
        nested=asm.GetType("RainbowMage.OverlayPlugin.NetworkProcessors.LineActorCastExtra+ActorCastExtraPacket", true)!;
        wrapper=nested.BaseType!;
        var machina=LoadFromAssemblyPath(Path.Combine(directory,"Machina.FFXIV.dll"));
        global=machina.GetType("Machina.FFXIV.Headers.Server_ActorCast",true)!;
        cn=machina.GetType("Machina.FFXIV.Headers.Chinese.Server_ActorCast",true)!;
        var init=wrapper.GetMethod("InitTypePropertyMap",BindingFlags.Public|BindingFlags.Static)!;
        init.Invoke(null,[global]);init.Invoke(null,[cn]);
        stringify=nested.GetMethod("ToString",[typeof(long),typeof(uint)])!;
    }
    protected override Assembly? Load(AssemblyName name) {
        var path=Path.Combine(directory,name.Name+".dll");
        return File.Exists(path)?LoadFromAssemblyPath(path):null;
    }
    public string Global(ushort r,uint actor,ushort ability,ushort x,ushort y,ushort z)=>Invoke(global,r,actor,ability,x,y,z);
    public string Cn(float r,uint actor,ushort ability,ushort x,ushort y,ushort z)=>Invoke(cn,r,actor,ability,x,y,z);
    private string Invoke(Type t,object rotation,uint actor,ushort ability,ushort x,ushort y,ushort z) {
        var packet=Activator.CreateInstance(t)!;
        t.GetField("ActionID")!.SetValue(packet,ability);t.GetField("PosX")!.SetValue(packet,x);t.GetField("PosY")!.SetValue(packet,y);t.GetField("PosZ")!.SetValue(packet,z);t.GetField("Rotation")!.SetValue(packet,rotation);
        var instance=Activator.CreateInstance(nested,nonPublic:true)!;
        wrapper.GetField("packetType")!.SetValue(instance,t);wrapper.GetField("packetValue")!.SetValue(instance,packet);
        return (string)stringify.Invoke(instance,[0L,actor])!;
    }
    public ushort Helper(object? value)=>(ushort)nested.GetMethod("ReadRotationUInt16",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[value])!;
    public void Dispose()=>Unload();
}
