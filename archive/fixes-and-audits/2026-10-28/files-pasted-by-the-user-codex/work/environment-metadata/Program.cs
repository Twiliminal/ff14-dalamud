using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
foreach (var path in args) {
 using var file=File.OpenRead(path);
 using var pe=new PEReader(file);
 var reader=pe.GetMetadataReader();
 var a=reader.GetAssemblyDefinition(); var module=reader.GetModuleDefinition();
 Console.WriteLine($"{Path.GetFileName(path)}|Assembly={reader.GetString(a.Name)}|Version={a.Version}|MVID={reader.GetGuid(module.Mvid)}|Machine={pe.PEHeaders.CoffHeader.Machine}|Flags={pe.PEHeaders.CorHeader?.Flags}");
 foreach(var h in a.GetCustomAttributes()){
  var attr=reader.GetCustomAttribute(h);
  if(attr.Constructor.Kind!=HandleKind.MemberReference)continue;
  var member=reader.GetMemberReference((MemberReferenceHandle)attr.Constructor);
  if(member.Parent.Kind!=HandleKind.TypeReference)continue;
  var type=reader.GetTypeReference((TypeReferenceHandle)member.Parent);
  var name=reader.GetString(type.Name);
  if(name is not "AssemblyInformationalVersionAttribute" and not "AssemblyFileVersionAttribute" and not "TargetFrameworkAttribute") continue;
  var blob=reader.GetBlobReader(attr.Value); blob.ReadUInt16();Console.WriteLine($"  {name}={blob.ReadSerializedString()}");
 }
}
