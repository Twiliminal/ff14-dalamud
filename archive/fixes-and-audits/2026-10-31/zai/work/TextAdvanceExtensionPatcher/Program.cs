using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 3) throw new ArgumentException("Usage: patcher original-TextAdvance.dll NpcTalkAuto.dll output.dll");
using var host = AssemblyDefinition.ReadAssembly(args[0], new ReaderParameters { ReadSymbols = false, InMemory = true });
using var companion = AssemblyDefinition.ReadAssembly(args[1], new ReaderParameters { ReadSymbols = false, InMemory = true });
if (host.Name.HasPublicKey) throw new InvalidOperationException("Refusing to rewrite signed assembly");
var module = host.MainModule;
var type = module.GetType("TextAdvance.TextAdvance") ?? throw new InvalidOperationException("Host plugin type missing");
if (type.Fields.Any(f => f.Name == "_npcTalkAutoExtension")) throw new InvalidOperationException("Host is already patched");
var constructor = type.Methods.Single(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 1 &&
    m.Parameters[0].ParameterType.FullName == "Dalamud.Plugin.IDalamudPluginInterface");
var dispose = type.Methods.Single(m => m.Name == "Dispose" && m.Parameters.Count == 0);
var entry = companion.MainModule.GetType("NpcTalkAuto.HostEntry") ?? throw new InvalidOperationException("Companion entry missing");
var attach = module.ImportReference(entry.Methods.Single(m => m.Name == "Attach"));
var detach = module.ImportReference(entry.Methods.Single(m => m.Name == "Detach"));
if (attach.ReturnType.FullName != "System.IDisposable") throw new InvalidOperationException("Unexpected attach return type");
var field = new FieldDefinition("_npcTalkAutoExtension", FieldAttributes.Private, attach.ReturnType);
type.Fields.Add(field);
var returns = constructor.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToArray();
if (returns.Length != 1) throw new InvalidOperationException("Expected exactly one normal constructor exit");
var il = constructor.Body.GetILProcessor();
foreach (var instruction in new[]
{
    il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldarg_1),
    il.Create(OpCodes.Call, attach), il.Create(OpCodes.Stfld, field),
}) il.InsertBefore(returns[0], instruction);
var disposeIl = dispose.Body.GetILProcessor();
var first = dispose.Body.Instructions[0];
foreach (var instruction in new[]
{
    disposeIl.Create(OpCodes.Ldarg_0), disposeIl.Create(OpCodes.Ldfld, field),
    disposeIl.Create(OpCodes.Call, detach), disposeIl.Create(OpCodes.Ldarg_0),
    disposeIl.Create(OpCodes.Ldnull), disposeIl.Create(OpCodes.Stfld, field),
}) disposeIl.InsertBefore(first, instruction);
host.Write(args[2], new WriterParameters { WriteSymbols = false });
using var verified = AssemblyDefinition.ReadAssembly(args[2]);
var patchedType = verified.MainModule.GetType("TextAdvance.TextAdvance");
if (!patchedType.Methods.Single(m => m.IsConstructor && !m.IsStatic).Body.Instructions.Any(i =>
    i.OpCode == OpCodes.Call && i.Operand is MethodReference mr && mr.DeclaringType.FullName == "NpcTalkAuto.HostEntry" && mr.Name == "Attach"))
    throw new InvalidOperationException("Attach verification failed");
if (!patchedType.Methods.Single(m => m.Name == "Dispose").Body.Instructions.Any(i =>
    i.OpCode == OpCodes.Call && i.Operand is MethodReference mr && mr.DeclaringType.FullName == "NpcTalkAuto.HostEntry" && mr.Name == "Detach"))
    throw new InvalidOperationException("Detach verification failed");
Console.WriteLine($"Patched {host.Name.Name} {host.Name.Version}: constructor Attach + pre-disposal Detach verified.");
