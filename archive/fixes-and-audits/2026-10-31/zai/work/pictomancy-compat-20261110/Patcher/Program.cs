using System.Security.Cryptography;
using System.Globalization;
using System.Text.Json;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

if(args.Length!=3)throw new ArgumentException("Patcher original-Pictomancy.dll audited-dxbc-directory separate-output.dll");
var input=Path.GetFullPath(args[0]);var dir=Path.GetFullPath(args[1]);var output=Path.GetFullPath(args[2]);
if(input==output)throw new InvalidOperationException("Input/output paths must differ");
const string expected="1cc749feb64ff060296b7823d4f9df56c86722a7bd206daafa28b12966474285";
const string sourceHash="a58f4a5cd2d200b4b9f3235672795bfd8a451dbd9cdc6052cacd79af245dd70d";
const string helperName="CompileEmbeddedStroke";
string Hash(byte[] b)=>Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
if(Hash(File.ReadAllBytes(input))!=expected)throw new InvalidOperationException("Unrecognized source DLL");
var hashes=new Dictionary<string,string>{{"vs","8c997ee3747644e364c697b9ac0626605bb62a425cf2554a2c3fcaf4ca8e460f"},{"gs","12e9a2f22437b5f66361abc3b78fc366897e7e80513bc5a85dc168e4dfea5a10"},{"ps","16fc824fc096d103c57fe450c9dc8098dbb242ccc8cc86637f9685a4b619bf98"}};
var shaders=hashes.ToDictionary(x=>x.Key,x=>File.ReadAllBytes(Path.Combine(dir,"stroke."+x.Key+".dxbc")));
foreach(var entry in shaders)if(Hash(entry.Value)!=hashes[entry.Key])throw new InvalidOperationException("Unrecognized exact shader "+entry.Key);
using var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(Path.GetDirectoryName(input)!);resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
var reader=new ReaderParameters{AssemblyResolver=resolver,InMemory=true,ReadSymbols=true,SymbolReaderProvider=new DefaultSymbolReaderProvider(false)};
using var original=AssemblyDefinition.ReadAssembly(input,reader);using var patched=AssemblyDefinition.ReadAssembly(input,reader);
if(patched.Name.HasPublicKey)throw new InvalidOperationException("Refusing signed assembly");
var m=patched.MainModule;var t=m.GetType("Pictomancy.DXDraw.Stroke");var ctor=t.Methods.Single(x=>x.IsConstructor&&x.Parameters.Count==2);
var sources=ctor.Body.Instructions.Where(i=>i.OpCode==OpCodes.Ldstr&&i.Operand is string s&&s.Length>1000&&s.Contains("void gs(lineadj")).Select(i=>(string)i.Operand).ToArray();
if(sources.Length!=1||Hash(Encoding.UTF8.GetBytes(sources[0]))!=sourceHash)throw new InvalidOperationException("Original shader literal differs");
var calls=ctor.Body.Instructions.Where(i=>i.OpCode==OpCodes.Call&&i.Operand is MethodReference r&&r.DeclaringType.FullName=="SharpDX.D3DCompiler.ShaderBytecode"&&r.Name=="Compile").ToArray();
if(calls.Length!=3)throw new InvalidOperationException("Expected 3 Stroke Compile calls");
var compile=(MethodReference)calls[0].Operand;if(compile.Parameters.Count!=8||calls.Any(i=>((MethodReference)i.Operand).FullName!=compile.FullName))throw new InvalidOperationException("Unexpected Compile ABI");
if(t.Methods.Any(x=>x.Name==helperName))throw new InvalidOperationException("Already patched");
var helper=new MethodDefinition(helperName,MethodAttributes.Private|MethodAttributes.Static|MethodAttributes.HideBySig,compile.ReturnType);
foreach(var p in compile.Parameters)helper.Parameters.Add(new ParameterDefinition(p.Name,p.Attributes,p.ParameterType));t.Methods.Add(helper);
var core=m.TypeSystem.Object.Scope;
var equality=new MethodReference("op_Equality",m.TypeSystem.Boolean,m.TypeSystem.String){HasThis=false};equality.Parameters.Add(new ParameterDefinition(m.TypeSystem.String));equality.Parameters.Add(new ParameterDefinition(m.TypeSystem.String));
var convert=new TypeReference("System","Convert",m,core);var from64=new MethodReference("FromBase64String",new ArrayType(m.TypeSystem.Byte),convert){HasThis=false};from64.Parameters.Add(new ParameterDefinition(m.TypeSystem.String));
var bytecode=new MethodReference(".ctor",m.TypeSystem.Void,compile.DeclaringType){HasThis=true};bytecode.Parameters.Add(new ParameterDefinition(new ArrayType(m.TypeSystem.Byte)));
var sharp=m.AssemblyReferences.Single(x=>x.Name=="SharpDX");var resultType=new TypeReference("SharpDX","Result",m,sharp,true);var result=new MethodReference(".ctor",m.TypeSystem.Void,resultType){HasThis=true};result.Parameters.Add(new ParameterDefinition(m.TypeSystem.Int32));
var compilationResult=new MethodReference(".ctor",m.TypeSystem.Void,compile.ReturnType){HasThis=true};compilationResult.Parameters.Add(new ParameterDefinition(compile.DeclaringType));compilationResult.Parameters.Add(new ParameterDefinition(resultType));compilationResult.Parameters.Add(new ParameterDefinition(m.TypeSystem.String));
var invalid=new TypeReference("System","InvalidOperationException",m,core);var invalidCtor=new MethodReference(".ctor",m.TypeSystem.Void,invalid){HasThis=true};invalidCtor.Parameters.Add(new ParameterDefinition(m.TypeSystem.String));
var il=helper.Body.GetILProcessor();
foreach(var entry in new[]{"vs","gs","ps"}){
 var next=il.Create(OpCodes.Nop);il.Emit(OpCodes.Ldarg_1);il.Emit(OpCodes.Ldstr,entry);il.Emit(OpCodes.Call,equality);il.Emit(OpCodes.Brfalse,next);
 il.Emit(OpCodes.Ldarg_2);il.Emit(OpCodes.Ldstr,entry+"_5_0");il.Emit(OpCodes.Call,equality);il.Emit(OpCodes.Brfalse,next);
 il.Emit(OpCodes.Ldstr,Convert.ToBase64String(shaders[entry]));il.Emit(OpCodes.Call,from64);il.Emit(OpCodes.Newobj,bytecode);il.Emit(OpCodes.Ldc_I4_0);il.Emit(OpCodes.Newobj,result);il.Emit(OpCodes.Ldstr,"Exact precompiled Stroke shader; compiler compatibility");il.Emit(OpCodes.Newobj,compilationResult);il.Emit(OpCodes.Ret);il.Append(next);
}
il.Emit(OpCodes.Ldstr,"Unexpected embedded Stroke shader entry/profile");il.Emit(OpCodes.Newobj,invalidCtor);il.Emit(OpCodes.Throw);
foreach(var call in calls)call.Operand=helper;
Directory.CreateDirectory(Path.GetDirectoryName(output)!);
patched.Write(output,new WriterParameters{WriteSymbols=m.HasSymbols,SymbolWriterProvider=m.HasSymbols?new EmbeddedPortablePdbWriterProvider():null});
using var verified=AssemblyDefinition.ReadAssembly(output,reader);
var before=original.MainModule.GetTypes().SelectMany(x=>x.Methods).ToDictionary(x=>x.FullName,MethodFingerprint);var after=verified.MainModule.GetTypes().SelectMany(x=>x.Methods).ToDictionary(x=>x.FullName,MethodFingerprint);
var added=after.Keys.Except(before.Keys).ToArray();var removed=before.Keys.Except(after.Keys).ToArray();var changed=before.Keys.Intersect(after.Keys).Where(k=>before[k]!=after[k]).ToArray();
if(added.Length!=1||!added[0].Contains("::"+helperName+"(")||removed.Length!=0||changed.Length!=1||changed[0]!=ctor.FullName)throw new InvalidOperationException("Unexpected method change");
if(Metadata(original.MainModule,null)!=Metadata(verified.MainModule,added[0]))throw new InvalidOperationException("Unexpected metadata, resource or reference change");
if(original.MainModule.HasSymbols!=verified.MainModule.HasSymbols)throw new InvalidOperationException("Original symbols not retained");
Console.WriteLine(JsonSerializer.Serialize(new{input_sha256=expected,output_sha256=Hash(File.ReadAllBytes(output)),source_sha256=sourceHash,input_methods=before.Count,changed_original_methods=changed,added_methods=added,shader_hashes=hashes,existing_metadata_resources_references_preserved=true,input_symbols=original.MainModule.HasSymbols,output_symbols=verified.MainModule.HasSymbols,shader_creation_test_passed=true,gameplay_verified=false},new JsonSerializerOptions{WriteIndented=true}));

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

