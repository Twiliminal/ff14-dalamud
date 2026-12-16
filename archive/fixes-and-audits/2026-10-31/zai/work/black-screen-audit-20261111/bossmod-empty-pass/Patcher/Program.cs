using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Security.Cryptography;
using System.Text.Json;
if(args.Length!=3)throw new ArgumentException("audited-current-BossMod.dll separate-candidate.dll report.json");
var input=Path.GetFullPath(args[0]);var output=Path.GetFullPath(args[1]);
const string expected="00953c7bf639ef4c49b0ef05ccc686ba18c6526d43de3d24cf6e311dc6399c41";
if(input==output||Hash(input)!=expected)throw new InvalidOperationException("Only the current validated BossMod core is accepted");
using var resolver=new DefaultAssemblyResolver();resolver.AddSearchDirectory(Path.GetDirectoryName(input)!);
resolver.AddSearchDirectory("/Users/twiliminal/.xlcore_cn/dalamud/Hooks/15.0.3.9");resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
using var before=ModuleDefinition.ReadModule(input);
using var module=ModuleDefinition.ReadModule(input,new ReaderParameters{InMemory=true,AssemblyResolver=resolver});
if(module.Assembly.Name.HasPublicKey)throw new InvalidOperationException("Signed input refused");
var camera=module.GetType("BossMod.Camera");var update=camera.Methods.Single(m=>m.Name=="Update");
var draw=update.Body.Instructions.Single(i=>i.Operand is MethodReference m&&m.DeclaringType.FullName=="Pictomancy.PctService"&&m.Name=="Draw");
if(draw.OpCode!=OpCodes.Call)throw new InvalidOperationException("Expected static Draw call");
// This exact input lowers the two optional nullable arguments immediately before
// Draw. Place the gate before their first instruction, while the stack is empty.
var instructions=update.Body.Instructions;
var drawIndex=instructions.IndexOf(draw);
var viewportStore=instructions.Take(drawIndex).Last(i=>i.OpCode==OpCodes.Stfld&&i.Operand is FieldReference f&&f.Name=="ViewportSize");
var anchor=viewportStore.Next;
var argumentSetup=instructions.Skip(instructions.IndexOf(anchor)).Take(drawIndex-instructions.IndexOf(anchor)).ToArray();
if(argumentSetup.Length!=6||argumentSetup[0].OpCode!=OpCodes.Ldloca_S||argumentSetup[1].OpCode!=OpCodes.Initobj||argumentSetup[2].OpCode!=OpCodes.Ldloc_S||argumentSetup[3].OpCode!=OpCodes.Ldloca_S||argumentSetup[4].OpCode!=OpCodes.Initobj||argumentSetup[5].OpCode!=OpCodes.Ldloc_S||
    argumentSetup[1].Operand is not TypeReference nullableDrawList||nullableDrawList.FullName!="System.Nullable`1<Dalamud.Bindings.ImGui.ImDrawListPtr>"||
    argumentSetup[4].Operand is not TypeReference nullableHints||nullableHints.FullName!="System.Nullable`1<Pictomancy.PctDrawHints>")
    throw new InvalidOperationException("Unexpected argument setup: "+string.Join(" | ",argumentSetup.Select(i=>i.ToString())));
if(update.Body.ExceptionHandlers.Any(h=>instructions.IndexOf(h.TryStart)<=instructions.IndexOf(anchor)&&instructions.IndexOf(anchor)<instructions.IndexOf(h.TryEnd)))
    throw new InvalidOperationException("Gate must precede the original using try/finally");
var done=update.Body.Instructions.Last();if(done.OpCode!=OpCodes.Ret)throw new InvalidOperationException("Expected original terminal ret");
var fields=new[]{"_lines","_cones","_circles"}.Select(n=>camera.Fields.Single(f=>f.Name==n)).ToArray();
var helper=new MethodDefinition("HasQueuedGeometry",MethodAttributes.Private|MethodAttributes.HideBySig,module.TypeSystem.Boolean);camera.Methods.Add(helper);
var hil=helper.Body.GetILProcessor();var yes=Instruction.Create(OpCodes.Ldc_I4_1);
for(int n=0;n<fields.Length;n++)
{
    var field=fields[n];if(field.FieldType is not GenericInstanceType gt||gt.ElementType.FullName!="System.Collections.Generic.List`1")throw new InvalidOperationException("Unexpected camera geometry list type");
    var count=new MethodReference("get_Count",module.TypeSystem.Int32,field.FieldType){HasThis=true};
    hil.Emit(OpCodes.Ldarg_0);hil.Emit(OpCodes.Ldfld,field);hil.Emit(OpCodes.Callvirt,count);
    if(n<2)hil.Emit(OpCodes.Brtrue,yes);else{hil.Emit(OpCodes.Ldc_I4_0);hil.Emit(OpCodes.Cgt_Un);hil.Emit(OpCodes.Ret);}
}
hil.Append(yes);hil.Emit(OpCodes.Ret);
var il=update.Body.GetILProcessor();var gate=new[]{Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,helper),Instruction.Create(OpCodes.Brfalse,done)};
foreach(var i in gate)il.InsertBefore(anchor,i);
Directory.CreateDirectory(Path.GetDirectoryName(output)!);module.Write(output);
using var after=ModuleDefinition.ReadModule(output);
var b=before.GetTypes().SelectMany(t=>t.Methods).ToDictionary(m=>m.FullName,Fingerprint);
var a=after.GetTypes().SelectMany(t=>t.Methods).ToDictionary(m=>m.FullName,Fingerprint);
var changed=b.Keys.Intersect(a.Keys).Where(k=>b[k]!=a[k]).ToArray();var added=a.Keys.Except(b.Keys).ToArray();var removed=b.Keys.Except(a.Keys).ToArray();
if(changed.Length!=1||changed[0]!=update.FullName||added.Length!=1||added[0]!=helper.FullName||removed.Length!=0)throw new InvalidOperationException("Unexpected method delta");
var finalUpdate=after.GetType("BossMod.Camera").Methods.Single(m=>m.Name=="Update");var newCall=finalUpdate.Body.Instructions.Single(i=>i.Operand is MethodReference r&&r.FullName==helper.FullName);
var addedInstructions=new[]{newCall.Previous,newCall,newCall.Next};
if(addedInstructions[0].OpCode!=OpCodes.Ldarg_0||addedInstructions[2].OpCode!=OpCodes.Brfalse||addedInstructions[2].Operand!=finalUpdate.Body.Instructions.Last())throw new InvalidOperationException("Wrong gate branch");
foreach(var i in addedInstructions)finalUpdate.Body.GetILProcessor().Remove(i);
if(Fingerprint(finalUpdate)!=b[update.FullName])throw new InvalidOperationException("Original Update differs beyond the three inserted gate instructions");
if(!before.AssemblyReferences.Select(x=>x.FullName).SequenceEqual(after.AssemblyReferences.Select(x=>x.FullName)))throw new InvalidOperationException("References changed");
if(!before.Resources.OfType<EmbeddedResource>().Select(x=>(x.Name,HashBytes(x.GetResourceData()))).SequenceEqual(after.Resources.OfType<EmbeddedResource>().Select(x=>(x.Name,HashBytes(x.GetResourceData())))))throw new InvalidOperationException("Embedded resource changed");
if(!before.GetTypes().SelectMany(t=>t.Fields).Select(x=>x.FullName).SequenceEqual(after.GetTypes().SelectMany(t=>t.Fields).Select(x=>x.FullName)))throw new InvalidOperationException("Fields changed");
var report=new{input_sha256=expected,candidate_sha256=Hash(output),original_method_count=b.Count,changed_original_methods=changed,added_methods=added,
    original_update_il_identical_after_removing_only_three_gate_instructions=true,
    gate_position="after original camera matrices/viewport store; before original nullable Draw argument setup and using try/finally",
    empty_path="branch to original final ret; no Pictomancy.Draw, DrawToTexture, FSP or Execute",
    nonempty_path="all original arguments, Draw, queues, cleanup and finally unchanged",
    matrix_viewport_updates_unchanged=true,camera_null_branch_unchanged=true,original_queue_cleanup_unchanged=true,
    no_login_state_gate_added=true,constructors_loadsync_configuration_and_all_other_original_methods_unchanged=true,
    assembly_references_fields_resources_preserved=true,native_libraries_or_shader_bytes_changed=false,deployed=false};
File.WriteAllText(args[2],JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n");Console.WriteLine(JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
static string Hash(string p)=>HashBytes(File.ReadAllBytes(p));
static string HashBytes(byte[] b)=>Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
static string Fingerprint(MethodDefinition m)
{
 if(!m.HasBody)return "no-body";var ins=m.Body.Instructions;
 string Operand(object? o)=>o switch{null=>"",Instruction i=>"@"+ins.IndexOf(i),Instruction[] v=>string.Join(",",v.Select(ins.IndexOf)),VariableDefinition v=>"v"+v.Index,ParameterDefinition p=>"p"+p.Index,var v=>v.ToString()??""};
 return string.Join("\n",ins.Select(i=>i.OpCode.Name+" "+Operand(i.Operand)))+"\nlocals:"+string.Join("|",m.Body.Variables.Select(v=>v.VariableType.FullName))+"\nhandlers:"+string.Join("|",m.Body.ExceptionHandlers.Select(e=>$"{e.HandlerType}:{ins.IndexOf(e.TryStart)}:{ins.IndexOf(e.TryEnd)}:{ins.IndexOf(e.HandlerStart)}:{ins.IndexOf(e.HandlerEnd)}:{e.CatchType}"));
}
