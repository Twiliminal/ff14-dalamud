using System.Reflection;
using System.Runtime.Loader;
var dir = "/Users/twiliminal/.xlcore_cn/dalamud/Hooks/15.0.3.8";
var paths=Directory.GetFiles(dir,"*.dll").Concat(Directory.GetFiles(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(),"*.dll")).GroupBy(Path.GetFileName).Select(x=>x.First());
using var context=new MetadataLoadContext(new PathAssemblyResolver(paths));
foreach(var spec in args) {
var parts=spec.Split(':',2); var asm=context.LoadFromAssemblyPath(Path.Combine(dir,parts[0]+".dll"));
var t=asm.GetType(parts[1]); if(t==null){Console.WriteLine("MISSING "+spec);continue;}
Console.WriteLine("TYPE "+t.FullName+" size="+t.StructLayoutAttribute?.Size);
foreach(var m in t.GetMembers(BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly)) {
try{Console.WriteLine(m.MemberType+" "+m);}catch(Exception e){Console.WriteLine(m.Name+" "+e.GetType().Name);}
}
}
