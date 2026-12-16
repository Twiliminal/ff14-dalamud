using System.Reflection;
using System.Runtime.Loader;
using Newtonsoft.Json;

if (args.Length != 2) return 2;
var plugin = Path.GetFullPath(args[0]);
var host = Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    foreach (var directory in new[] { Path.GetDirectoryName(plugin)!, host })
    {
        var path = Path.Combine(directory, name.Name + ".dll");
        if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
    }
    return null;
};
Console.WriteLine("Scope: instantiate only KeyboundAuto.Configuration; no Plugin, Save, game calls, input or settings writes.");
Console.WriteLine("Newtonsoft.Json: " + typeof(JsonConvert).Assembly.GetName().Version);
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(plugin);
var type = assembly.GetType("KeyboundAuto.Configuration", true)!;
if (type.TypeInitializer != null) throw new InvalidOperationException("Pure configuration should not have a static initializer.");
var property = type.GetProperty("RegistrationConfirmVirtualKey")!;
var config = Activator.CreateInstance(type)!;
Check((int)property.GetValue(config)! == 96, "Fresh Configuration defaults to 96 (Numpad0)");
property.SetValue(config, 45);
var json = JsonConvert.SerializeObject(config);
Check(json.Contains("\"RegistrationConfirmVirtualKey\":45", StringComparison.Ordinal), "Serialized JSON includes the selected Insert key (45)");
var roundtrip = JsonConvert.DeserializeObject(json, type)!;
Check((int)property.GetValue(roundtrip)! == 45, "Serialization/deserialization preserves 45 (Insert)");
var old = JsonConvert.DeserializeObject("{\"Version\":1,\"Interval\":1824}", type)!;
Check((int)property.GetValue(old)! == 96, "Legacy JSON missing the field retains default 96");
Console.WriteLine("Configuration checks: 4/4 passed. No Save invocation; no file/config mutation.");
return 0;

static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL " + name);
    Console.WriteLine("PASS " + name);
}
