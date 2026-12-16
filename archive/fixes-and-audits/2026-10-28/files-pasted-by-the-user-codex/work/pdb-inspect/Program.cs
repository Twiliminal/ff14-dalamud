using System.Reflection.Metadata;
using System.Text;
using System.Text.RegularExpressions;
var path = args.Single();
using var file = File.OpenRead(path);
using var provider = MetadataReaderProvider.FromPortablePdbStream(file);
var reader = provider.GetMetadataReader();
Console.WriteLine("Portable PDB metadata only; target assembly never loaded or executed.");
Console.WriteLine("Document count: " + reader.Documents.Count);
foreach (var h in reader.Documents)
{
    var d = reader.GetDocument(h);
    var name = reader.GetString(d.Name);
    name = Regex.Replace(name, @"(?i)([A-Z]:[\\/]Users[\\/])[^\\/]+", "$1<user>");
    Console.WriteLine("Document: " + name);
}
var kinds = new Dictionary<Guid,int>();
var links = 0;
foreach (var h in reader.CustomDebugInformation)
{
    var d = reader.GetCustomDebugInformation(h);
    var kind = reader.GetGuid(d.Kind);
    kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
    if(kind != Guid.Parse("CC110556-A091-4D38-9FEC-25AB9A351A6A")) continue;
    links++;
    Console.WriteLine("SourceLink JSON: " + Encoding.UTF8.GetString(reader.GetBlobBytes(d.Value)));
}
Console.WriteLine("SourceLink records: " + links);
foreach(var (kind,count) in kinds) Console.WriteLine($"CustomDebugInformation kind={kind} count={count}");
