using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;
using static Mono.Cecil.Cil.OpCodes;
using static Mono.Cecil.Cil.Instruction;

// This build already contains the hidden-window render guard and V3 update fixes.
const string Expected = "972a1b31e340bad237eee1acdf22f455922efecb4ac9f3030e508fc1099bdf6c";
if (args.Length != 2 || File.Exists(args[1])) throw new ArgumentException("Input and new output required");
var input = File.ReadAllBytes(args[0]);
if (Convert.ToHexStringLower(SHA256.HashData(input)) != Expected)
    throw new InvalidDataException("Unexpected XIVLauncher.Core.dll");
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0]))!);
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
using var module = ModuleDefinition.ReadModule(new MemoryStream(input), new ReaderParameters { AssemblyResolver = resolver });
var app = module.GetType("XIVLauncher.Core.LauncherApp");
var qr = module.GetType("XIVLauncher.Core.Components.QrEntryPage");
var main = module.GetType("XIVLauncher.Core.Components.MainPage.MainPage");
var page = module.GetType("XIVLauncher.Core.Components.Page");
var show = main.Methods.Single(m => m.Name == "<TryLoginToGame>b__26_1");
var bind = main.Methods.Single(m => m.Name == "<TryLoginToGame>b__26_2");
var wait = app.Methods.Single(m => m.Name == "WaitForQr");
var state = app.Methods.Single(m => m.Name == "set_State");
var cancelled = qr.Methods.Single(m => m.Name == "set_Cancelled");
var qrState = (int)app.NestedTypes.Single(t => t.Name == "LauncherState").Fields.Single(f => f.Name == "QrEntry").Constant;
var invoke = (MethodReference)wait.Body.Instructions.Single(i => i.Operand is MethodReference { Name: "Invoke" }).Operand;
var current = app.Fields.Single(f => f.Name == "state");
var qrPage = app.Fields.Single(f => f.Name == "qrEntryPage");
var handler = new FieldDefinition("pendingQrCancel", FieldAttributes.Private, wait.Parameters.Single().ParameterType);
var original = module.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName, Fingerprint);
app.Fields.Add(handler);

// Register the existing CancelLogin callback before exposing the QR page.
// No Task, timer, sleeping worker or QR polling after the UI changes.
var ask = show.Body.Instructions.Single(i => i.Operand is MethodReference { Name: "AskForQr" });
var loadApp = ask.Previous.Previous;
if (loadApp.OpCode != Ldarg_0 || ask.Next.Next.Operand != bind ||
    !show.Body.Instructions.Any(i => i.Operand is MethodReference {Name:"Start"}) ||
    !wait.Body.Instructions.Any(i => i.Operand is MethodReference {Name:"Yield"}))
    throw new InvalidDataException("Unexpected QR display path");
var il = show.Body.GetILProcessor();
while (ask.Next.OpCode != Ret) il.Remove(ask.Next);
il.InsertBefore(loadApp, Create(Ldarg_0));
il.InsertBefore(loadApp, Create(Call, bind));

cancelled.IsAssembly = true;
wait.Body.Instructions.Clear();
Emit(wait, Create(Ldarg_0), Create(Ldfld, qrPage), Create(Ldc_I4_0), Create(Callvirt, cancelled),
    Create(Ldarg_0), Create(Ldarg_1), Create(OpCodes.Volatile), Create(Stfld, handler), Create(Ret));

// Release any callback when the QR screen closes, including successful login and errors.
var store = state.Body.Instructions.Single(i => i.OpCode == Stfld && i.Operand == current);
var cont = store.Next;
foreach (var op in new[] { Create(Ldarg_1), Create(Ldc_I4, qrState), Create(Beq, cont),
         Create(Ldarg_0), Create(Ldnull), Create(OpCodes.Volatile), Create(Stfld, handler) })
    state.Body.GetILProcessor().InsertBefore(cont, op);

// Only the QR button's setter may consume the callback. Disarm before calling it,
// so a second click or re-entrant page transition cannot cancel a later request.
var click = new MethodDefinition("CancelVisibleQr", MethodAttributes.Assembly, module.TypeSystem.Void);
app.Methods.Add(click);
click.Body.Variables.Add(new VariableDefinition(handler.FieldType));
var done = Create(Ret);
Emit(click, Create(Ldarg_0), Create(OpCodes.Volatile), Create(Ldfld, handler), Create(Stloc_0),
    Create(Ldloc_0), Create(Brfalse, done), Create(Ldarg_0), Create(OpCodes.Volatile), Create(Ldfld, current),
    Create(Ldc_I4, qrState), Create(Bne_Un, done), Create(Ldarg_0), Create(Ldnull), Create(OpCodes.Volatile),
    Create(Stfld, handler), Create(Ldloc_0), Create(Callvirt, invoke), done);
var ret = cancelled.Body.Instructions.Last();
foreach (var op in new[] { Create(Ldarg_1), Create(Brfalse, ret), Create(Ldarg_0),
         Create(Call, page.Methods.Single(m => m.Name == "get_App")), Create(Callvirt, click) })
    cancelled.Body.GetILProcessor().InsertBefore(ret, op);

module.Write(args[1], new WriterParameters { DeterministicMvid = true });
using var after = ModuleDefinition.ReadModule(args[1]);
var written = after.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName, Fingerprint);
var expectedChanges = new[] { show, wait, state, cancelled, click }.Select(m => m.FullName).ToHashSet();
if (written.Count != original.Count + 1 || original.Keys.Except(written.Keys).Any() ||
    !expectedChanges.SetEquals(written.Keys.Where(k => original.GetValueOrDefault(k) != written[k])) ||
    !Resources(module).SequenceEqual(Resources(after)) ||
    !module.AssemblyReferences.Select(a => a.FullName).SequenceEqual(after.AssemblyReferences.Select(a => a.FullName)))
    throw new InvalidDataException("Unexpected change outside QR handling");
Console.WriteLine($"QR callback installed. {original.Count - 4} other methods unchanged.");

static void Emit(MethodDefinition method, params Instruction[] ops)
{
    foreach (var op in ops) method.Body.GetILProcessor().Append(op);
}

static IEnumerable<string> Resources(ModuleDefinition m) => m.Resources.OfType<EmbeddedResource>()
    .Select(r => r.Name + Convert.ToHexString(SHA256.HashData(r.GetResourceData()))).Order();

static string Fingerprint(MethodDefinition m)
{
    if (!m.HasBody) return m.Attributes.ToString();
    var ins = m.Body.Instructions;
    string Arg(object? o) => o switch { Instruction t => "@" + ins.IndexOf(t),
        Instruction[] ts => string.Join(",", ts.Select(Arg)), _ => o?.ToString() ?? "" };
    return m.Attributes + "|" + string.Join("|", ins.Select(i => i.OpCode.Name + " " + Arg(i.Operand))) +
        "|" + string.Join("|", m.Body.Variables.Select(v => v.VariableType.FullName)) +
        "|" + string.Join("|", m.Body.ExceptionHandlers.Select(e =>
            $"{e.HandlerType}/{Arg(e.TryStart)}/{Arg(e.TryEnd)}/{Arg(e.HandlerStart)}/{Arg(e.HandlerEnd)}/{Arg(e.FilterStart)}/{e.CatchType}"));
}
