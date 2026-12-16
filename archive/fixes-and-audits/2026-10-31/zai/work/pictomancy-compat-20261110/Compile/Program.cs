using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

Console.WriteLine("headless compiler started");
if(args.Length!=3)throw new ArgumentException("Compile.exe native-compiler.dll shader.hlsl output-directory");
var dll=Path.GetFullPath(args[0]); var source=File.ReadAllBytes(args[1]); var dir=Path.GetFullPath(args[2]); Directory.CreateDirectory(dir);
Console.WriteLine("loading native compiler");
var handle=NativeLibrary.Load(dll);
Console.WriteLine("native compiler loaded");
try {
 var compile=Marshal.GetDelegateForFunctionPointer<D3DCompile>(NativeLibrary.GetExport(handle,"D3DCompile"));
 var report=new List<object>();
 foreach(var entry in new[]{"vs","gs","ps"}) {
  Console.WriteLine("compiling "+entry);
  var hr=compile(source,(nuint)source.Length,"Stroke.exact.hlsl",0,0,entry,entry+"_5_0",0,0,out var blob,out var errors);
  string message=errors==0?"":Encoding.UTF8.GetString(ReadBlob(errors)).TrimEnd('\0');
  if(errors!=0)Release(errors);
  if(hr<0)throw new Exception(entry+" compile HRESULT 0x"+hr.ToString("X8")+": "+message);
  var bytes=ReadBlob(blob); Release(blob);
  if(Encoding.ASCII.GetString(bytes,0,4)!="DXBC")throw new Exception("Expected DXBC");
  File.WriteAllBytes(Path.Combine(dir,"stroke."+entry+".dxbc"),bytes);
  report.Add(new{entry,profile=entry+"_5_0",flags1=0,flags2=0,bytes=bytes.Length,sha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),message});
 }
 File.WriteAllText(Path.Combine(dir,"compiler-report.json"),JsonSerializer.Serialize(new{compiler_sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(dll))).ToLowerInvariant(),source_sha256=Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant(),shaders=report},new JsonSerializerOptions{WriteIndented=true}));
 Console.WriteLine(JsonSerializer.Serialize(report));
} finally {NativeLibrary.Free(handle);}

static byte[] ReadBlob(nint blob){
 var table=Marshal.ReadIntPtr(blob);
 var ptr=Marshal.GetDelegateForFunctionPointer<GetBufferPointer>(Marshal.ReadIntPtr(table,3*IntPtr.Size))(blob);
 var len=Marshal.GetDelegateForFunctionPointer<GetBufferSize>(Marshal.ReadIntPtr(table,4*IntPtr.Size))(blob);
 var bytes=new byte[checked((int)len)];Marshal.Copy(ptr,bytes,0,bytes.Length);return bytes;
}
static void Release(nint blob){var table=Marshal.ReadIntPtr(blob);Marshal.GetDelegateForFunctionPointer<ReleaseBlob>(Marshal.ReadIntPtr(table,2*IntPtr.Size))(blob);}
[UnmanagedFunctionPointer(CallingConvention.StdCall,CharSet=CharSet.Ansi)] delegate int D3DCompile(byte[] src,nuint srcSize,string name,nint defines,nint include,string entry,string target,uint flags1,uint flags2,out nint code,out nint errors);
[UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate nint GetBufferPointer(nint self);
[UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate nuint GetBufferSize(nint self);
[UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint ReleaseBlob(nint self);
