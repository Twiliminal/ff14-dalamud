using System.Reflection;
using System.Runtime.InteropServices;
var asm = Assembly.LoadFrom(args[0]);
if (args.Length > 1 && args[1] == "IFACE") { var t = asm.GetType(args[2]); foreach (var m in t.GetMembers()) Console.WriteLine(m.MemberType + " " + m); if (args.Length>3) { var d = asm.GetType(args[3]); foreach (var m in d.GetMethods()) if (m.Name=="Invoke") Console.WriteLine("DELEGATE " + m); } return; }
if (args.Length > 1 && args[1] == "ENUMS") { foreach (var tn in args.Skip(2)) { var t = asm.GetType(tn); if (t == null) { Console.WriteLine("no " + tn); continue; } Console.WriteLine("### " + tn); foreach (var v in Enum.GetValues(t)) Console.WriteLine($"  {Convert.ToInt64(v)} {v}"); } return; }
if (args.Length > 1 && args[1] == "TYPES") { try { foreach (var t in asm.GetTypes()) if (t.FullName!.Contains(args[2])) Console.WriteLine(t.FullName); } catch (ReflectionTypeLoadException e) { foreach (var t in e.Types) if (t != null && t.FullName!.Contains(args[2])) Console.WriteLine(t.FullName); } return; }
foreach (var tn in args.Skip(1)) {
  var t = asm.GetType(tn); if (t == null) { Console.WriteLine("no "+tn); continue; }
  Console.WriteLine("### "+tn);
  foreach (var f in t.GetFields(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)) {
    var off = f.GetCustomAttribute<FieldOffsetAttribute>()?.Value;
    if (f.Name.Contains("k__") || f.Name.StartsWith("_")) {}
    Console.WriteLine($"  0x{off:X} {f.FieldType.Name} {f.Name}");
  }
  foreach (var m in t.GetMethods(BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly)) if (!m.IsSpecialName) Console.WriteLine($"  m {m.ReturnType.Name} {m.Name}({string.Join(",", m.GetParameters().Select(p=>p.ParameterType.Name+" "+p.Name))})");
}
