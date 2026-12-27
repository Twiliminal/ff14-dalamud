using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using QstPriority;

static void Require(bool test, string label)
{
    if (!test) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS {label}");
}

var journal = new Journal();
ushort[] added = new ushort[4];
Require(journal.Observe([4000, 78, 0, 0], added) == 0, "login is a baseline");
Require(journal.Observe([78, 0, 4000, 0], added) == 0, "slot reshuffle is not acceptance");
Require(journal.Observe([78, 42, 4000, 0], added) == 1 && added[0] == 42, "new ordinary quest in reused slot");
Require(journal.Observe([78, 42, 4000, 0], added) == 0, "no repeat promotion");
Require(journal.Observe([78, 3095, 4000, 0], added) == 1 && added[0] == 3095, "turn-in and follow-up in same frame");
Require(journal.Observe([78, 0, 4000, 0], added) == 0, "removal");
Require(journal.Observe([78, 42, 4000, 555], added) == 2 && added[0] == 42 && added[1] == 555, "two additions including reacceptance");
journal.Reset();
Require(journal.Observe([78, 42, 4000, 0], added) == 0, "reset on logout");
Require(Journal.CanResume(true, true) && !Journal.CanResume(true, false) &&
        !Journal.CanResume(false, true), "resume only across a completed, available transition");
var saved = new List<string>{"3094","3095","4000","42"};
Require(Journal.Remember(saved, "42") && !Journal.Remember(saved, "42") && saved.SequenceEqual(["42","3094","3095","4000"]), "stable resume order");
Require(Journal.Hildibrand.Distinct().Count() == 57 && Journal.Hildibrand[Array.IndexOf(Journal.Hildibrand,(ushort)3094)+1]==3095, "chain");
if (args.Length == 0) return;

// Exercise QST's real priority manager offline. Do not initialize any game or native services.
string[] locations = args.Select(x => Path.GetFullPath(x)).ToArray();
Assembly Load(string name)
{
    string path = locations.Select(x => Path.Combine(x, name + ".dll")).First(File.Exists);
    return AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
}
AssemblyLoadContext.Default.Resolving += (_, name) => locations.Any(x => File.Exists(Path.Combine(x, name.Name + ".dll"))) ? Load(name.Name!) : null;
var qst = Load("Questionable");
var model = Load("Questionable.Model");
var runtime = Load("QstPriority").GetType("QstPriority.Entry",true)!;
const BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
Type TypeOf(string name) => qst.GetType("Questionable." + name,true)!;
object New(Type t) => RuntimeHelpers.GetUninitializedObject(t);
object Id(ushort id) => Activator.CreateInstance(model.GetType("Questionable.Model.Questing.QuestId",true)!, [id])!;
foreach (var method in new[] {runtime.GetMethod("Tick"), runtime.GetMethod("Restore",all), runtime.GetMethod("Promote",all),
    TypeOf("Controller.QuestController").GetMethod("Update"), TypeOf("Windows.PriorityWindow").GetMethod("GetOrCreateBuiltInPresets",all)})
    RuntimeHelpers.PrepareMethod(method!.MethodHandle);
Console.WriteLine("PASS JIT of both QST call sites and runtime methods");
var host = TypeOf("QuestionablePlugin");
var companion = Load("QuestionableCreditsGuard");
var entry = companion.GetType("QuestionableCreditsGuard.HostEntry", true)!;
Require(host.GetField("_creditsGuard", all)?.FieldType == typeof(IDisposable) &&
    host.Assembly.GetReferencedAssemblies().Single(n => n.Name == companion.GetName().Name).Version == companion.GetName().Version,
    "credits guard ABI");
foreach (var method in new MethodBase[] { host.GetConstructors(all).Single(c => !c.IsStatic), host.GetMethod("DisposeAsync",all)!,
    entry.GetMethod("Attach")!, entry.GetMethod("DetachAfter")! })
    RuntimeHelpers.PrepareMethod(method.MethodHandle);
Console.WriteLine("PASS credits host attach and async detach JIT");
var preset = runtime.GetMethod("AddPreset")!;
var presets = (IDictionary)Activator.CreateInstance(preset.GetParameters()[0].ParameterType)!;
preset.Invoke(null,[presets]);
preset.Invoke(null,[presets]);
Require(presets.Count==1 && ((IList)presets["非著名调查员"]!).Count==57,"native preset");
var registry = New(TypeOf("Controller.QuestRegistry"));
var field = registry.GetType().GetField("_quests",all)!;
var quests = (IDictionary)Activator.CreateInstance(field.FieldType)!;
field.SetValue(registry,quests);
foreach (ushort id in new ushort[] {3094,3095,42,43,44,4000})
{
    var q = New(TypeOf("Domain.Quest"));
    q.GetType().GetField("<Id>k__BackingField",all)!.SetValue(q,Id(id));
    quests.Add(Id(id),q);
}
var manager = TypeOf("Controller.QuestPriorityManager");
var priority = Activator.CreateInstance(manager,[registry,null,null])!;
var log = Load("Microsoft.Extensions.Logging.Abstractions").GetType("Microsoft.Extensions.Logging.Abstractions.NullLogger")!.GetProperty("Instance")!.GetValue(null)!;
var cfg = Activator.CreateInstance(TypeOf("Configuration"),true)!;
void Promote(ushort id) => runtime.GetMethod("Promote",all)!.Invoke(null,[priority,Id(id),log,cfg]);
string Order() => (string)manager.GetMethod("Export")!.Invoke(priority,null)!;
foreach(ushort id in new ushort[]{4000,3094,3095,42})
    manager.GetMethod("Insert")!.Invoke(priority,[((IList)manager.GetProperty("Quests")!.GetValue(priority)!).Count, Id(id)]);
Promote(3095);
Require(Order()=="3095;4000;3094;42", "existing follow-up wins over earlier duty");
Promote(42);
Promote(42);
Require(Order()=="42;3095;4000;3094", "ordinary acceptance above investigator, no duplicates");
Promote(43);
Require(Order()=="43;42;3095;4000;3094","new ordinary follow-up inserted first");
manager.GetMethod("MarkAcceptOnly")!.Invoke(priority,[Id(44)]);
Promote(44);
Promote(65530);
Require(Order()=="43;42;3095;4000;3094;44", "accept-only and missing routes remain unchanged");
