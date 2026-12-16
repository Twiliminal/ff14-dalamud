using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 2) throw new ArgumentException("Usage: Patcher original-OverlayPlugin.Core.dll separate-output.dll");
var input = Path.GetFullPath(args[0]);
var output = Path.GetFullPath(args[1]);
if (input == output) throw new InvalidOperationException("Input and output paths must differ");
const string expectedHash = "775a08c05358f03e1847f6926c2eb2b7f46b265ba81a694ab4a3d768c6d39f18";
const string typeName = "RainbowMage.OverlayPlugin.NetworkProcessors.LineActorCastExtra/ActorCastExtraPacket";
const string helperName = "ReadRotationUInt16";
static string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant();
if (Hash(input) != expectedHash) throw new InvalidOperationException("Refusing unrecognized source assembly hash");
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(input)!);
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
if (Environment.GetEnvironmentVariable("DALAMUD_HOME") is { Length: > 0 } dalamud) resolver.AddSearchDirectory(dalamud);
ReaderParameters Reader(bool symbols) => new() { AssemblyResolver = resolver, InMemory = true, ReadSymbols = symbols, SymbolReaderProvider = new DefaultSymbolReaderProvider(true) };
using var original = AssemblyDefinition.ReadAssembly(input, Reader(false));
using var patch = AssemblyDefinition.ReadAssembly(input, Reader(true));
if (!patch.MainModule.HasSymbols) throw new InvalidOperationException("Expected original portable PDB");
if (patch.Name.HasPublicKey) throw new InvalidOperationException("Refusing signed assembly");
var module = patch.MainModule;
var packet = module.GetTypes().Single(t => t.FullName == typeName);
var target = packet.Methods.Single(m => m.Name == "ToString" && m.Parameters.Count == 2);
if (packet.Methods.Any(m => m.Name == helperName)) throw new InvalidOperationException("Helper already exists");
var rotationStrings = target.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == "Rotation").ToArray();
if (rotationStrings.Length != 1) throw new InvalidOperationException("Expected exactly one Rotation read");
var getInstruction = rotationStrings[0].Next;
if (getInstruction.OpCode != OpCodes.Call || getInstruction.Operand is not GenericInstanceMethod get || get.Name != "Get" || get.GenericArguments.Single().MetadataType != MetadataType.UInt16)
    throw new InvalidOperationException("Unexpected original Rotation getter");
// Use the assembly's existing System.Runtime scope. No new assembly reference is introduced.
var helper = new MethodDefinition(helperName, MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig, module.TypeSystem.UInt16);
helper.Parameters.Add(new ParameterDefinition("rotation", ParameterAttributes.None, module.TypeSystem.Object));
packet.Methods.Add(helper);
var bitConverter = new TypeReference("System", "BitConverter", module, module.TypeSystem.Object.Scope);
var bitRead = new MethodReference("SingleToInt32Bits", module.TypeSystem.Int32, bitConverter) { HasThis = false };
bitRead.Parameters.Add(new ParameterDefinition(module.TypeSystem.Single));
var invalidCast = new TypeReference("System", "InvalidCastException", module, module.TypeSystem.Object.Scope);
var exceptionCtor = new MethodReference(".ctor", module.TypeSystem.Void, invalidCast) { HasThis = true };
exceptionCtor.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
var il = helper.Body.GetILProcessor();
var checkFloat = il.Create(OpCodes.Ldarg_0);
var unsupported = il.Create(OpCodes.Ldstr, "ActorCastExtra Rotation must be boxed UInt16 or Single");
il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Isinst, module.TypeSystem.UInt16); il.Emit(OpCodes.Brfalse, checkFloat);
il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Unbox_Any, module.TypeSystem.UInt16); il.Emit(OpCodes.Ret);
il.Append(checkFloat); il.Emit(OpCodes.Isinst, module.TypeSystem.Single); il.Emit(OpCodes.Brfalse, unsupported);
il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Unbox_Any, module.TypeSystem.Single); il.Emit(OpCodes.Call, bitRead); il.Emit(OpCodes.Conv_U2); il.Emit(OpCodes.Ret);
il.Append(unsupported); il.Emit(OpCodes.Newobj, exceptionCtor); il.Emit(OpCodes.Throw);
var boxedGet = new GenericInstanceMethod(get.ElementMethod);
boxedGet.GenericArguments.Add(module.TypeSystem.Object);
getInstruction.Operand = boxedGet;
target.Body.GetILProcessor().InsertAfter(getInstruction, Instruction.Create(OpCodes.Call, helper));
Directory.CreateDirectory(Path.GetDirectoryName(output)!);
// Input has an external portable PDB; retain that form and original sequence points.
patch.Write(output, new WriterParameters { WriteSymbols = true, SymbolWriterProvider = new PortablePdbWriterProvider() });
using var verified = AssemblyDefinition.ReadAssembly(output, Reader(true));
var before = original.MainModule.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName, MethodFingerprint);
var after = verified.MainModule.GetTypes().SelectMany(t => t.Methods).ToDictionary(m => m.FullName, MethodFingerprint);
var removed = before.Keys.Except(after.Keys).ToArray();
var added = after.Keys.Except(before.Keys).ToArray();
var changed = before.Keys.Intersect(after.Keys).Where(k => before[k] != after[k]).ToArray();
if (removed.Length != 0 || added.Length != 1 || !added[0].Contains("::" + helperName + "(") || changed.Length != 1 || changed[0] != target.FullName)
    throw new InvalidOperationException("Unexpected method set or body changes");
var metadataBefore = Metadata(original.MainModule, null);
var metadataAfter = Metadata(verified.MainModule, added[0]);
if (metadataBefore != metadataAfter) throw new InvalidOperationException("Existing types, members, resources or assembly references changed");
if (!verified.MainModule.HasSymbols) throw new InvalidOperationException("Output lost symbols");
var symbolsBefore = DebugSymbols(originalPath: input, resolver);
var symbolsAfter = DebugSymbols(output, resolver, added[0]);
if (symbolsBefore != symbolsAfter) throw new InvalidOperationException("Existing sequence points or local scopes changed");
Console.WriteLine(JsonSerializer.Serialize(new {
    input_sha256 = expectedHash, output_sha256 = Hash(output), output_pdb_sha256 = Hash(Path.ChangeExtension(output, ".pdb")),
    input_method_count = before.Count, original_methods_changed = changed, methods_added = added,
    existing_metadata_resources_references_preserved = true, portable_pdb_preserved = true,
    gameplay_verified = false
}, new JsonSerializerOptions { WriteIndented = true }));

static string MethodFingerprint(MethodDefinition m)
{
    if (!m.HasBody) return "no-body";
    var ins = m.Body.Instructions;
    string Operand(object? o) => o switch {
        null => "", Instruction i => "@" + ins.IndexOf(i), Instruction[] a => string.Join(",", a.Select(ins.IndexOf)),
        VariableDefinition v => "local:" + v.Index, ParameterDefinition p => "arg:" + p.Index,
        float f => f.ToString("R", CultureInfo.InvariantCulture), double d => d.ToString("R", CultureInfo.InvariantCulture), _ => o.ToString() ?? ""
    };
    return string.Join("\n", ins.Select(i => i.OpCode.Name + " " + Operand(i.Operand))) + "\nlocals:" + string.Join("|", m.Body.Variables.Select(v => v.VariableType.FullName))
        + "\nhandlers:" + string.Join("|", m.Body.ExceptionHandlers.Select(h => $"{h.HandlerType}:{ins.IndexOf(h.TryStart)}:{ins.IndexOf(h.TryEnd)}:{ins.IndexOf(h.HandlerStart)}:{ins.IndexOf(h.HandlerEnd)}:{h.CatchType}"));
}

static string Metadata(ModuleDefinition m, string? ignoreMethod)
{
    string Attrs(ICustomAttributeProvider p) => string.Join("|", p.CustomAttributes.Select(a => a.AttributeType.FullName + ":" + Convert.ToHexString(a.GetBlob())));
    var lines = new List<string> { m.Name, m.Kind.ToString(), m.Architecture.ToString(), m.RuntimeVersion, m.Mvid.ToString(), m.Assembly.Name.FullName, Attrs(m), Attrs(m.Assembly) };
    lines.AddRange(m.AssemblyReferences.Select(a => "ref:" + a.FullName));
    foreach (var t in m.GetTypes()) {
        lines.Add($"type:{t.FullName}:{t.Attributes}:{t.BaseType}:{t.PackingSize}:{t.ClassSize}:{Attrs(t)}");
        lines.AddRange(t.Interfaces.Select(i => "interface:" + i.InterfaceType.FullName));
        lines.AddRange(t.Fields.Select(f => $"field:{f.FullName}:{f.Attributes}:{f.Offset}:{f.Constant}:{Convert.ToHexString(f.InitialValue)}:{Attrs(f)}"));
        lines.AddRange(t.Properties.Select(p => $"property:{p.FullName}:{p.Attributes}:{p.GetMethod?.FullName}:{p.SetMethod?.FullName}:{p.Constant}:{Attrs(p)}"));
        lines.AddRange(t.Events.Select(e => $"event:{e.FullName}:{e.Attributes}:{e.AddMethod?.FullName}:{e.RemoveMethod?.FullName}:{Attrs(e)}"));
        foreach (var method in t.Methods.Where(mm => mm.FullName != ignoreMethod)) {
            lines.Add($"method:{method.FullName}:{method.Attributes}:{method.ImplAttributes}:{method.CallingConvention}:{Attrs(method)}:{Attrs(method.MethodReturnType)}");
            lines.AddRange(method.Parameters.Select(p => $"parameter:{p.Name}:{p.ParameterType}:{p.Attributes}:{p.Constant}:{Attrs(p)}"));
            lines.AddRange(method.GenericParameters.Select(p => $"generic:{p.Name}:{p.Attributes}:{string.Join(",", p.Constraints.Select(c => c.ConstraintType.FullName))}:{Attrs(p)}"));
        }
    }
    foreach (var r in m.Resources) {
        lines.Add($"resource:{r.Name}:{r.Attributes}:{r.ResourceType}");
        if (r is EmbeddedResource er) lines.Add(Convert.ToHexString(SHA256.HashData(er.GetResourceData())));
    }
    return string.Join("\n", lines);
}

static string DebugSymbols(string originalPath, IAssemblyResolver resolver, string? ignoreMethod = null)
{
    using var a = AssemblyDefinition.ReadAssembly(originalPath, new ReaderParameters { AssemblyResolver = resolver, ReadSymbols = true, SymbolReaderProvider = new DefaultSymbolReaderProvider(true) });
    var result = new List<string>();
    string Scope(ScopeDebugInformation? s) => s is null ? "" : string.Join("|", s.Variables.Select(v => $"{v.Index}:{v.Name}:{v.Attributes}")) + string.Join("|", s.Constants.Select(c => $"{c.Name}:{c.ConstantType}:{c.Value}")) + string.Join("|", s.Scopes.Select(Scope));
    foreach (var method in a.MainModule.GetTypes().SelectMany(t => t.Methods).Where(mm => mm.FullName != ignoreMethod)) {
        result.Add(method.FullName + ":" + string.Join("|", method.DebugInformation.SequencePoints.Select(s => $"{s.Document.Url}:{s.StartLine}:{s.StartColumn}:{s.EndLine}:{s.EndColumn}:{Convert.ToHexString(s.Document.Hash)}")) + Scope(method.DebugInformation.Scope));
    }
    return string.Join("\n", result);
}
