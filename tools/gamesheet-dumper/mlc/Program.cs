using System.Reflection;
var dir = args[0];
var paths = Directory.GetFiles(dir, "*.dll").Concat(Directory.GetFiles(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "*.dll"));
var r = new PathAssemblyResolver(paths);
using var mlc = new MetadataLoadContext(r);
var asm = mlc.LoadFromAssemblyPath(Path.Combine(dir, args[1]));
foreach (var tn in args.Skip(2)) {
  var t = asm.GetType(tn); if (t == null) { Console.WriteLine("no " + tn); continue; }
  Console.WriteLine("### " + tn);
  foreach (var i in t.GetInterfaces()) Console.WriteLine("  iface " + i.FullName);
  foreach (var m in t.GetMembers()) { try { Console.WriteLine("  " + m.MemberType + " " + m); } catch (Exception e) { Console.WriteLine("  ? " + e.Message); } }
}
