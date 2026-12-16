using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
if(args.Length!=3)throw new ArgumentException("Tests patched-Pictomancy.dll original-plugin-directory dxbc-directory");
using var load=new TestContext(args[1]);var asm=load.LoadFromAssemblyPath(Path.GetFullPath(args[0]));var type=asm.GetType("Pictomancy.DXDraw.Stroke",true)!;
var helper=type.GetMethod("CompileEmbeddedStroke",BindingFlags.Static|BindingFlags.NonPublic)!;var pars=helper.GetParameters();
int assertions=0;void Assert(bool condition,string message){assertions++;if(!condition)throw new Exception(message);}
object?[] CallArgs(string entry,string profile)=>["original shader literal",entry,profile,Enum.ToObject(pars[3].ParameterType,0),Enum.ToObject(pars[4].ParameterType,0),"unknown",Enum.ToObject(pars[6].ParameterType,0),null];
foreach(var entry in new[]{"vs","gs","ps"}){
 var result=helper.Invoke(null,CallArgs(entry,entry+"_5_0"))!;
 var bytecode=result.GetType().GetProperty("Bytecode")!.GetValue(result)!;
 var data=(byte[])bytecode.GetType().GetProperty("Data")!.GetValue(bytecode)!;
 var expected=File.ReadAllBytes(Path.Combine(args[2],"stroke."+entry+".dxbc"));
 Assert(data.SequenceEqual(expected),entry+" embedded DXBC mismatch");
 Assert(System.Text.Encoding.ASCII.GetString(data,0,4)=="DXBC",entry+" is not DXBC");
 var code=result.GetType().GetProperty("ResultCode")!.GetValue(result)!;
 Assert((int)code.GetType().GetProperty("Code")!.GetValue(code)! == 0,entry+" result not OK");
 Console.WriteLine("PASS "+entry+" exact payload and SharpDX ABI");
 ((IDisposable)result).Dispose();
}
foreach(var pair in new[]{("other","vs_5_0"),("vs","ps_5_0"),("gs","gs_4_0")}){
 try{helper.Invoke(null,CallArgs(pair.Item1,pair.Item2));throw new Exception("Expected invalid entry/profile rejection");}
 catch(TargetInvocationException e) when(e.InnerException is InvalidOperationException){assertions++;}
}
Console.WriteLine(JsonSerializer.Serialize(new{assertions,actual_serialized_candidate_assembly=true,all_three_payloads_match_native_compiled_dxbc=true,gameplay_verified=false}));
sealed class TestContext(string directory):AssemblyLoadContext(isCollectible:true),IDisposable{
 protected override Assembly? Load(AssemblyName name){
  foreach(var dir in new[]{directory,"/Users/twiliminal/.xlcore_cn/dalamud/Hooks/15.0.3.8"}){var p=Path.Combine(dir,name.Name+".dll");if(File.Exists(p))return LoadFromAssemblyPath(Path.GetFullPath(p));}return null;
 }
 public void Dispose()=>Unload();
}
