using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

if (args.Length != 3 || RuntimeInformation.ProcessArchitecture != Architecture.X64)
    throw new ArgumentException("Use x64 .NET 10 with candidate file, original plugin folder, Dalamud folder");
var paths = args.Skip(1).Select(Path.GetFullPath).ToArray();
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = paths.Select(p => Path.Combine(p, name.Name + ".dll")).FirstOrDefault(File.Exists);
    return path == null ? null : context.LoadFromAssemblyPath(path);
};
const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
var asm = Assembly.LoadFrom(Path.GetFullPath(args[0]));
if (asm.GetName().Name == "Pictomancy")
{
    var ctor = asm.GetType("Pictomancy.DXDraw.Stroke", true)!.GetConstructors(flags).Single(m => !m.IsStatic);
    RuntimeHelpers.PrepareMethod(ctor.MethodHandle);
    Console.WriteLine("PASS x64 stroke constructor");
}
else
{
    var name = asm.GetType("clib.Extensions.ContentFinderConditionExtensions", true)!.GetMethod("get_NameFormatted", flags)!;
    RuntimeHelpers.PrepareMethod(name.MethodHandle);
    var catches = name.GetMethodBody()!.ExceptionHandlingClauses;
    if (catches.Count != 1 || catches[0].CatchType != typeof(System.Globalization.CultureNotFoundException))
        throw new InvalidDataException("Unexpected fallback");
    var glam = Assembly.Load("GlamourLog");
    var duty = glam.GetType("GlamourLog.Services.CatalogService",true)!.GetMethod("DutyName",flags)!;
    RuntimeHelpers.PrepareMethod(duty.MethodHandle);
    Console.WriteLine("PASS x64 catalog and name fallback");
}
