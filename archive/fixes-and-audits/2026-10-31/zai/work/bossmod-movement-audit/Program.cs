using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Security.Cryptography;
string path="/Users/twiliminal/.xlcore_cn/devPlugins/BossMod/7.5.7.5";
foreach(var p in Directory.GetFiles(path,"BossMod*.dll")){
 using var asm=AssemblyDefinition.ReadAssembly(p,new ReaderParameters{ReadSymbols=true,ThrowIfSymbolsAreNotMatching=false,SymbolReaderProvider=new DefaultSymbolReaderProvider(false)});
 Console.WriteLine($"{Path.GetFileName(p)} {asm.Name.FullName} sha={Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))} symbols={asm.MainModule.HasSymbols}");
 foreach(var refer in asm.MainModule.AssemblyReferences.Where(x=>x.Name.StartsWith("BossMod"))) Console.WriteLine($"  ref {refer.FullName}");
 if(asm.MainModule.GetType("BossMod.Autorotation.MiscAI.NormalMovement") is {} type){
 var method=type.Methods.Single(m=>m.Name=="Execute");
 foreach(var sp in method.DebugInformation.SequencePoints) if(sp.StartLine>105 && sp.StartLine<135) Console.WriteLine($"SP {sp.Offset:X4}: {sp.StartLine}:{sp.StartColumn}-{sp.EndLine}:{sp.EndColumn}");
 foreach(var doc in method.DebugInformation.SequencePoints.Select(s=>s.Document).Distinct()) {Console.WriteLine($"DOC {doc.Url}"); foreach(var c in doc.CustomDebugInformations) {Console.WriteLine($"CUST {c.GetType().FullName}"); if(c is EmbeddedSourceDebugInformation e)File.WriteAllBytes("work/bossmod-movement-audit/NormalMovement-original.cs", e.Content);}}
 foreach(var v in method.Body.Variables) Console.WriteLine($"LOCAL {v.Index} {v.VariableType.FullName}");
 foreach(var instruction in method.Body.Instructions) { if(instruction.Operand is FieldReference fr && fr.Name=="PixelMaxG") {int ii=method.Body.Instructions.IndexOf(instruction); Console.WriteLine("READBLOCK"); foreach(var bi in method.Body.Instructions.Skip(Math.Max(0,ii-6)).Take(16)) Console.WriteLine(bi);}}
 foreach(var instruction in method.Body.Instructions){var nearest=method.DebugInformation.GetSequencePoint(instruction);if(nearest!=null &&nearest.StartLine==120)Console.WriteLine(instruction);}
 }
}
