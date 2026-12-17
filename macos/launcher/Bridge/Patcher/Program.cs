using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=3)throw new ArgumentException("input-current-common helper.dll output-common");
var input=Path.GetFullPath(args[0]);var output=Path.GetFullPath(args[2]);if(input==output)throw new InvalidOperationException("Output must be separate");
using var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(Path.GetDirectoryName(input)!);resolver.AddSearchDirectory(Path.GetDirectoryName(args[1])!);resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
using var target=ModuleDefinition.ReadModule(input,new ReaderParameters{AssemblyResolver=resolver,InMemory=true});
using var helper=ModuleDefinition.ReadModule(args[1],new ReaderParameters{AssemblyResolver=resolver});
using var baseline=ModuleDefinition.ReadModule(input);
const string name="MacV3Compatibility.VersionCheck";
var old=target.Types.Single(t=>t.FullName==name);if(old.NestedTypes.Count!=0)throw new InvalidOperationException("Unexpected old helper");target.Types.Remove(old);
var source=helper.Types.Single(t=>t.FullName==name);if(source.NestedTypes.Count!=0)throw new InvalidOperationException("Do not omit generated helper types");
var dest=new TypeDefinition(source.Namespace,source.Name,source.Attributes,target.TypeSystem.Object);target.Types.Add(dest);
var methods=new Dictionary<MethodDefinition,MethodDefinition>();
foreach(var m in source.Methods){var n=new MethodDefinition(m.Name,m.Attributes,target.ImportReference(m.ReturnType));foreach(var p in m.Parameters)n.Parameters.Add(new ParameterDefinition(p.Name,p.Attributes,target.ImportReference(p.ParameterType)));dest.Methods.Add(n);methods[m]=n;}
foreach(var pair in methods){
 var m=pair.Key;var n=pair.Value;n.Body.InitLocals=m.Body.InitLocals;n.Body.MaxStackSize=m.Body.MaxStackSize;
 foreach(var v in m.Body.Variables)n.Body.Variables.Add(new VariableDefinition(target.ImportReference(v.VariableType)));
 var map=m.Body.Instructions.ToDictionary(i=>i,i=>{var x=Instruction.Create(OpCodes.Nop);x.OpCode=i.OpCode;return x;});foreach(var i in m.Body.Instructions)n.Body.Instructions.Add(map[i]);
 foreach(var i in m.Body.Instructions)map[i].Operand=i.Operand switch{
  null=>null,Instruction x=>map[x],Instruction[] branchArray=>branchArray.Select(x=>map[x]).ToArray(),VariableDefinition v=>n.Body.Variables[v.Index],ParameterDefinition p=>n.Parameters[p.Index],
  MethodReference x when x.DeclaringType.FullName==name=>methods[source.Methods.Single(mm=>mm.FullName==x.FullName)],
  MethodReference x=>target.ImportReference(x),FieldReference x=>target.ImportReference(x),TypeReference x=>target.ImportReference(x),var x=>x};
 foreach(var e in m.Body.ExceptionHandlers)n.Body.ExceptionHandlers.Add(new ExceptionHandler(e.HandlerType){CatchType=e.CatchType==null?null:target.ImportReference(e.CatchType),TryStart=map[e.TryStart],TryEnd=e.TryEnd==null?null:map[e.TryEnd],HandlerStart=map[e.HandlerStart],HandlerEnd=e.HandlerEnd==null?null:map[e.HandlerEnd],FilterStart=e.FilterStart==null?null:map[e.FilterStart]});
}
var launcher=target.GetType("XIVLauncher.Common.Game.Launcher");var check=launcher.Methods.Single(m=>m.Name=="CheckGameUpdate"&&m.Parameters.Count==3);
check.Body=new MethodBody(check);var il=check.Body.GetILProcessor();il.Emit(OpCodes.Ldarg_2);il.Emit(OpCodes.Ldarg_3);il.Emit(OpCodes.Call,dest.Methods.Single(m=>m.Name=="Check"));il.Emit(OpCodes.Ret);
Directory.CreateDirectory(Path.GetDirectoryName(output)!);target.Write(output);
using var after=ModuleDefinition.ReadModule(output);
var b=baseline.GetTypes().Where(t=>t.FullName!=name).SelectMany(t=>t.Methods).ToDictionary(m=>m.FullName,Fingerprint);
var a=after.GetTypes().Where(t=>t.FullName!=name).SelectMany(t=>t.Methods).ToDictionary(m=>m.FullName,Fingerprint);
if(!b.Keys.Order().SequenceEqual(a.Keys.Order()))throw new InvalidOperationException("Unrelated method set changed");
var changed=b.Keys.Where(k=>b[k]!=a[k]).ToArray();if(changed.Any(k=>k!=check.FullName))throw new InvalidOperationException("Unrelated methods changed");
var resourcesBefore=baseline.Resources.OfType<EmbeddedResource>().ToDictionary(r=>r.Name,r=>Convert.ToHexString(SHA256.HashData(r.GetResourceData())));
var resourcesAfter=after.Resources.OfType<EmbeddedResource>().ToDictionary(r=>r.Name,r=>Convert.ToHexString(SHA256.HashData(r.GetResourceData())));
if(!resourcesBefore.Keys.Order().SequenceEqual(resourcesAfter.Keys.Order())||resourcesBefore.Any(kv=>resourcesAfter[kv.Key]!=kv.Value))throw new InvalidOperationException("Resources changed");
var refsBefore=baseline.AssemblyReferences.Select(r=>r.FullName).ToHashSet();var newRefs=after.AssemblyReferences.Select(r=>r.FullName).Where(r=>!refsBefore.Contains(r)).ToArray();if(newRefs.Length!=0)throw new InvalidOperationException("New assembly references: "+string.Join(",",newRefs));
Console.WriteLine(JsonSerializer.Serialize(new{input_sha256=Hash(input),output_sha256=Hash(output),unrelated_original_method_count=b.Count,changed_unrelated_methods=changed,version_helper_methods=after.Types.Single(t=>t.FullName==name).Methods.Select(m=>m.Name),resources_preserved=true,assembly_references_preserved=true,game_login_attempted=false},new JsonSerializerOptions{WriteIndented=true}));
static string Hash(string p)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant();
static string Fingerprint(MethodDefinition m){if(!m.HasBody)return "none";var ins=m.Body.Instructions;string Operand(object? o)=>o switch{null=>"",Instruction i=>"@"+ins.IndexOf(i),Instruction[] v=>string.Join(",",v.Select(ins.IndexOf)),VariableDefinition v=>"v"+v.Index,ParameterDefinition p=>"p"+p.Index,var v=>v.ToString()??""};return string.Join("\n",ins.Select(i=>i.OpCode.Name+" "+Operand(i.Operand)))+string.Join("|",m.Body.Variables.Select(v=>v.VariableType.FullName))+string.Join("|",m.Body.ExceptionHandlers.Select(e=>$"{e.HandlerType}:{ins.IndexOf(e.TryStart)}:{ins.IndexOf(e.TryEnd)}:{ins.IndexOf(e.HandlerStart)}:{ins.IndexOf(e.HandlerEnd)}:{e.CatchType}"));}
