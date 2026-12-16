using System.Reflection;
using System.Reflection.Emit;
using System.Numerics;
using Mono.Cecil;
using Mono.Cecil.Cil;
using EmitOpCode=System.Reflection.Emit.OpCode;
using EmitOpCodes=System.Reflection.Emit.OpCodes;
using CilOpCodes=Mono.Cecil.Cil.OpCodes;
using CecilMethodBody=Mono.Cecil.Cil.MethodBody;

var live=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".xlcore_cn","devPlugins","BossMod","7.5.7.5");
var originalPath=args.Length>0?args[0]:Path.Combine(live,"BossMod.Autorotation.dll");
var corePath=args.Length>1?args[1]:Path.Combine(live,"BossMod.dll");
var patchedPath=args.Length>2?args[2]:null;
using var core=ModuleDefinition.ReadModule(corePath);
using var original=ModuleDefinition.ReadModule(originalPath);
using var patched=ModuleDefinition.ReadModule(patchedPath??originalPath);
if(patchedPath==null)MovementPatch.Apply(patched,core);
Console.WriteLine(patchedPath==null?"Testing in-memory Apply result":"Testing serialized patched artifact: "+Path.GetFileName(patchedPath));
var before=MakeRunner(original,"Original");
var after=MakeRunner(patched,"Patched");
var tests=0;
void Run(string name,Action action){action();tests++;Console.WriteLine("PASS "+name);}
void Equal<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}, got {actual}");}
void Throws<T>(Action action) where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}");}
TestMap Flat(int width=5,int height=5,float fill=-1){var map=new TestMap{Width=width,Height=height,PixelMaxG=Enumerable.Repeat(fill,width*height).ToArray(),MaxG=2};return map;}
int Call(Func<TestMap,int,int,TestHost,int> fn,TestMap map,int x,int y,out TestHost host){host=new TestHost();return fn(map,x,y,host);}
Run("empty map original crashes; patched reaches ordinary movement",()=>{var map=Flat(0,0);Throws<IndexOutOfRangeException>(()=>Call(before,map,0,0,out _));Equal(0,Call(after,map,0,0,out _));});
Run("null storage original crashes; patched reaches ordinary movement",()=>{var map=Flat();map.PixelMaxG=null!;Throws<NullReferenceException>(()=>Call(before,map,2,2,out _));Equal(0,Call(after,map,2,2,out _));});
Run("short backing storage is rejected before cell read",()=>{var map=Flat();map.PixelMaxG=[0f];Throws<IndexOutOfRangeException>(()=>Call(before,map,2,2,out _));Equal(0,Call(after,map,2,2,out _));});
Run("all four corners and every edge bypass grid trap and retain ordinary movement",()=>{for(var x=0;x<5;x++)for(var y=0;y<5;y++){if(x!=0&&y!=0&&x!=4&&y!=4)continue;var map=Flat();map.PixelMaxG[map.GridToIndex(x,y)]=0;Equal(0,Call(after,map,x,y,out var h));Equal<Vector3?>(null,h.Hints.ForcedMovement);}});
Run("original top-left corner reproduces neighbor index exception",()=>{var map=Flat();map.PixelMaxG[0]=0;Throws<IndexOutOfRangeException>(()=>Call(before,map,0,0,out _));});
Run("positions outside map and extreme coordinates retain ordinary movement",()=>{foreach(var (x,y) in new[]{(-1,0),(5,0),(0,-1),(0,5),(-100,200),(int.MinValue,int.MaxValue),(int.MaxValue,int.MinValue)}){Equal(0,Call(after,Flat(),x,y,out var h));Equal<Vector3?>(null,h.Hints.ForcedMovement);}});
Run("small maps have no valid 3x3 neighborhood",()=>{foreach(var (w,h) in new[]{(1,1),(1,5),(5,1),(2,2),(2,8),(8,2)})Equal(0,Call(after,Flat(w,h,0),0,0,out _));});
Run("overflowing declared dimensions cannot pass backing array validation",()=>{var map=new TestMap{Width=int.MaxValue,Height=int.MaxValue,PixelMaxG=[0,0,0],MaxG=2};Equal(0,Call(after,map,1,1,out _));});
Run("negative dimensions cannot pass guard",()=>{var map=new TestMap{Width=-3,Height=-3,PixelMaxG=new float[9],MaxG=2};Equal(0,Call(after,map,1,1,out _));});
Run("interior diagonal escape preserves all four exact original directions",()=>{foreach(var (dx,dy) in new[]{(-1,-1),(-1,1),(1,1),(1,-1)}){var map=Flat();map.PixelMaxG[map.GridToIndex(2,2)]=0;map.PixelMaxG[map.GridToIndex(2+dx,2+dy)]=1;Equal(1,Call(before,map,2,2,out var orig));Equal(1,Call(after,map,2,2,out var fix));Equal<Vector3?>(new Vector3(dx,0,dy),fix.Hints.ForcedMovement);Equal(orig.Hints.ForcedMovement,fix.Hints.ForcedMovement);}});
Run("interior negative center preserves ordinary path",()=>{var map=Flat();Equal(Call(before,map,2,2,out _),Call(after,map,2,2,out _));});
Run("interior center at MaxG preserves ordinary path",()=>{var map=Flat();map.PixelMaxG[12]=map.MaxG;Equal(Call(before,map,2,2,out _),Call(after,map,2,2,out _));});
Run("interior with any free cardinal cell preserves original path",()=>{foreach(var (dx,dy) in new[]{(-1,0),(1,0),(0,-1),(0,1)}){var map=Flat();map.PixelMaxG[12]=0;map.PixelMaxG[map.GridToIndex(2+dx,2+dy)]=1;Equal(0,Call(before,map,2,2,out _));Equal(0,Call(after,map,2,2,out _));}});
Run("interior without free diagonal preserves ordinary path",()=>{var map=Flat();map.PixelMaxG[12]=0;Equal(0,Call(before,map,2,2,out _));Equal(0,Call(after,map,2,2,out _));});
Run("NaN center preserves original comparisons",()=>{var map=Flat();map.PixelMaxG[12]=float.NaN;Equal(Call(before,map,2,2,out _),Call(after,map,2,2,out _));});
Run("larger allocated storage never permits geometric edge wrapping",()=>{var map=Flat();map.PixelMaxG=new float[100];Equal(0,Call(after,map,0,2,out var h));Equal<Vector3?>(null,h.Hints.ForcedMovement);});
Run("exhaustive 3x3 interior maps preserve all local binary patterns",()=>{for(var pattern=0;pattern<512;pattern++){var map=Flat(3,3);for(var i=0;i<9;i++)map.PixelMaxG[i]=((pattern>>i)&1)==0?-1:0;var a=Call(before,map,1,1,out var ha);var b=Call(after,map,1,1,out var hb);Equal(a,b);Equal(ha.Hints.ForcedMovement,hb.Hints.ForcedMovement);}});
Console.WriteLine($"{tests}/{tests} passed (actual original and patched IL fragments; 512 exhaustive interior patterns)");

static Func<TestMap,int,int,TestHost,int> MakeRunner(ModuleDefinition module,string name)
{
 var method=module.GetType("BossMod.Autorotation.MiscAI.NormalMovement").Methods.Single(m=>m.Name=="Execute");
 var instructions=method.Body.Instructions;
 // The trapped-pixel block starts immediately after computing the player's grid index,
 // and every existing failed condition branches to its same ordinary-movement continuation.
 var center=Enumerable.Range(0,instructions.Count-3).First(i=>instructions[i].OpCode==CilOpCodes.Ldloc_S&&instructions[i].Operand is VariableDefinition {Index:18}&&instructions[i+1].OpCode==CilOpCodes.Ldfld&&instructions[i+1].Operand is FieldReference{Name:"PixelMaxG"}&&instructions[i+2].Operand is VariableDefinition {Index:21});
 var gridStore=Enumerable.Range(0,center).Last(i=>instructions[i].OpCode==CilOpCodes.Stloc_S&&instructions[i].Operand is VariableDefinition{Index:21});
 var start=gridStore+1;
 var exit=(Instruction)instructions.Skip(center).First(i=>i.OpCode.Code==Code.Blt_Un).Operand;
 var end=instructions.IndexOf(exit);
 var fragment=instructions.Skip(start).Take(end-start).ToArray();
 var dm=new DynamicMethod("GridTrap"+name,typeof(int),[typeof(TestMap),typeof(int),typeof(int),typeof(TestHost)],typeof(TestHost).Module,true);
 var il=dm.GetILGenerator();
 var locals=new Dictionary<int,LocalBuilder>();
 foreach(var v in method.Body.Variables){if(v.Index is 18 or 19 or 20 or 21 or >=62 and <=69)locals[v.Index]=il.DeclareLocal(MapType(v.VariableType));}
 il.Emit(EmitOpCodes.Ldarg_0);il.Emit(EmitOpCodes.Stloc,locals[18]);
 il.Emit(EmitOpCodes.Ldarg_1);il.Emit(EmitOpCodes.Stloc,locals[19]);
 il.Emit(EmitOpCodes.Ldarg_2);il.Emit(EmitOpCodes.Stloc,locals[20]);
 il.Emit(EmitOpCodes.Ldarg_0);il.Emit(EmitOpCodes.Ldarg_1);il.Emit(EmitOpCodes.Ldarg_2);il.Emit(EmitOpCodes.Callvirt,typeof(TestMap).GetMethod(nameof(TestMap.GridToIndex))!);il.Emit(EmitOpCodes.Stloc,locals[21]);
 var labels=fragment.Append(exit).ToDictionary(i=>i,_=>il.DefineLabel());
 var opcodes=typeof(EmitOpCodes).GetFields(BindingFlags.Public|BindingFlags.Static).Where(f=>f.FieldType==typeof(EmitOpCode)).Select(f=>(EmitOpCode)f.GetValue(null)!).ToDictionary(o=>o.Name!,o=>o);
 foreach(var i in fragment){il.MarkLabel(labels[i]);if(i.OpCode==CilOpCodes.Ldarg_0){il.Emit(EmitOpCodes.Ldarg_3);continue;}if(i.OpCode==CilOpCodes.Ret){il.Emit(EmitOpCodes.Ldc_I4_1);il.Emit(EmitOpCodes.Ret);continue;}var op=opcodes[i.OpCode.Name is "stelem.any" ? "stelem" : i.OpCode.Name is "ldelem.any" ? "ldelem" : i.OpCode.Name];switch(i.Operand){case null:il.Emit(op);break;case VariableDefinition variable:il.Emit(op,locals[variable.Index]);break;case Instruction target:il.Emit(op,labels[target]);break;case int value:il.Emit(op,value);break;case sbyte value:il.Emit(op,value);break;case float value:il.Emit(op,value);break;case TypeReference type:il.Emit(op,MapType(type));break;case FieldReference field:il.Emit(op,MapField(field));break;case MethodReference call:if(call.Name==".ctor")il.Emit(op,MapConstructor(call));else il.Emit(op,MapMethod(call));break;default:throw new Exception("Unsupported IL operand "+i);}}
 il.MarkLabel(labels[exit]);il.Emit(EmitOpCodes.Ldc_I4_0);il.Emit(EmitOpCodes.Ret);
 return dm.CreateDelegate<Func<TestMap,int,int,TestHost,int>>();
}
static Type MapType(TypeReference type)=>type.FullName switch{
 "BossMod.Pathfinding.Map"=>typeof(TestMap),"System.Int32"=>typeof(int),"System.Single"=>typeof(float),"System.Numerics.Vector3"=>typeof(Vector3),
 "System.ValueTuple`2<System.Int32,System.Int32>[]"=>typeof((int,int)[]),"System.ValueTuple`2<System.Int32,System.Int32>"=>typeof((int,int)),
 "System.Nullable`1<System.Numerics.Vector3>"=>typeof(Vector3?),_=>throw new Exception("Unsupported type "+type.FullName)};
static FieldInfo MapField(FieldReference f)=>f.DeclaringType.FullName switch{
 "BossMod.Pathfinding.Map"=>typeof(TestMap).GetField(f.Name)!,"BossMod.AIHints"=>typeof(TestHints).GetField(f.Name)!,
 "System.ValueTuple`2<System.Int32,System.Int32>"=>typeof((int,int)).GetField(f.Name)!,_=>throw new Exception("Unsupported field "+f.FullName)};
static MethodInfo MapMethod(MethodReference m)=>m.DeclaringType.FullName switch{
 "BossMod.Pathfinding.Map"=>typeof(TestMap).GetMethod(m.Name)!,"BossMod.Autorotation.RotationModule" when m.Name=="get_Hints"=>typeof(TestHost).GetMethod(nameof(TestHost.GetHints))!,_=>throw new Exception("Unsupported method "+m.FullName)};
static ConstructorInfo MapConstructor(MethodReference m)=>m.DeclaringType.FullName switch{
 "System.ValueTuple`2<System.Int32,System.Int32>"=>typeof((int,int)).GetConstructor([typeof(int),typeof(int)])!,
 "System.Numerics.Vector3"=>typeof(Vector3).GetConstructor([typeof(float),typeof(float),typeof(float)])!,
 "System.Nullable`1<System.Numerics.Vector3>"=>typeof(Vector3?).GetConstructor([typeof(Vector3)])!,_=>throw new Exception("Unsupported constructor "+m.FullName)};
public sealed class TestMap{public float[] PixelMaxG=[];public float MaxG;public int Width{get;set;}public int Height{get;set;}public int GridToIndex(int x,int y)=>unchecked(y*Width+x);}
public sealed class TestHost{public TestHints Hints=new();public TestHints GetHints()=>Hints;}
public sealed class TestHints{public Vector3? ForcedMovement;}
