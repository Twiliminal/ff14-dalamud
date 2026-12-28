using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

if (args.Length != 2 || RuntimeInformation.ProcessArchitecture != Architecture.X64)
    throw new ArgumentException("Use x64 .NET with the candidate DLL and original dependency directory.");
var dependencies = Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = Path.Combine(dependencies, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
var flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
var helper = asm.GetType("Dalamud.Support.HookLogAddress", true)!.GetMethod("Format", flags)!;
var format = helper.CreateDelegate<Func<nint, string>>();
var register = asm.GetType("Dalamud.Hooking.Internal.HookManager", true)!.GetMethods(flags)
    .Single(m => m.Name == "RegisterUnhooker" && m.GetParameters().Length == 3);
var unhook = asm.GetType("Dalamud.Hooking.Internal.Unhooker", true)!.GetMethod("Unhook", flags)!;
foreach (var method in new[] { helper, register, unhook })
    RuntimeHelpers.PrepareMethod(method.MethodHandle);

foreach (var (address, expected) in new (long, string)[]
{
    (0, "0x0"), (0x14A01F212, "0x14A01F212"), (0x7FFF1234ABCD, "0x7FFF1234ABCD"), (-1, "0xFFFFFFFFFFFFFFFF")
})
    if (format((nint)address) != expected) throw new Exception("Address lost precision");

// Exercise the formatter without the game or Wine module loader. Never execute a real hook.
var gate = new System.Threading.Lock();
var work = Task.Run(() => Parallel.For(0, 20000, i =>
{
    lock (gate)
    {
        if (format((nint)i) != $"0x{i:X}") throw new Exception("Formatting changed");
    }
}));
await work.WaitAsync(TimeSpan.FromSeconds(8));
Console.WriteLine("PASS x64 JIT, address width and 20,000 locked log calls");
