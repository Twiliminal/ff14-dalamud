using System.Reflection;
using System.Runtime.Loader;
var paired=Path.GetFullPath("work/QuestionableCreditsHostPatcher/patched");
var refs="/Users/twiliminal/.xlcore_cn/devPlugins/Questionable/15.756.3.2402";
var hooks="/Users/twiliminal/.xlcore_cn/dalamud/Hooks/15.0.3.8";
var context=new SmokeContext(paired,refs,hooks);
try {
 var asm=context.LoadFromAssemblyPath(Path.Combine(paired,"Questionable.dll"));
 var type=asm.GetType("Questionable.QuestionablePlugin",throwOnError:true)!;
 var ctor=type.GetConstructors().Single(c=>c.GetParameters().Length==18);
 var instance=ctor.Invoke(new object?[18]);
 var result=type.GetMethod("DisposeAsync")!.Invoke(instance,null);
 if(result is not ValueTask valueTask)throw new Exception("Unexpected DisposeAsync result");
 await valueTask;
 Console.WriteLine("PASS actual patched Questionable null-service constructor + async disposal; companion resolved with host's existing API reference and no host deps.json");
} catch(Exception error) {
 Console.WriteLine("SMOKE NOT COMPLETED: "+error.GetType().Name+": "+error.Message);
 if(error.InnerException is {} inner)Console.WriteLine("INNER: "+inner.GetType().Name+": "+inner.Message);
 Environment.ExitCode=2;
} finally {context.Unload();}
sealed class SmokeContext(string paired,string refs,string hooks):AssemblyLoadContext(isCollectible:true){
 protected override Assembly? Load(AssemblyName name){
  if(name.Name==null)return null;
  if(name.Name.StartsWith("System.")||name.Name=="System"||name.Name=="netstandard")return null;
  foreach(var dir in new[]{paired,hooks,refs}){var p=Path.Combine(dir,name.Name+".dll");if(File.Exists(p))return LoadFromAssemblyPath(p);}
  return null;
 }
}
