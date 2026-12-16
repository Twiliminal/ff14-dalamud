using Mono.Cecil;
using Mono.Cecil.Cil;
IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> types) { foreach (var t in types) { yield return t; foreach(var n in All(t.NestedTypes)) yield return n; } }
foreach (var path in args) {
 using var a=AssemblyDefinition.ReadAssembly(path);
 foreach(var t in All(a.MainModule.Types)) foreach(var m in t.Methods) if(m.HasBody)
 foreach(var i in m.Body.Instructions) if(i.Operand is MethodReference called && called.Name=="get_CNLanguageClient")
 Console.WriteLine($"{a.Name.Name}\t{m.FullName}\tIL_{i.Offset:x4}");
}
