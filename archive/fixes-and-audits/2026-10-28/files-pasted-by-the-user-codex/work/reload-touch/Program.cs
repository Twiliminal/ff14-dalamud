using System.Security.Cryptography;
var path = args.Single();
var before = SHA256.HashData(File.ReadAllBytes(path));
using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.WriteThrough))
{
    var first = file.ReadByte();
    if (first < 0) throw new IOException("Main plugin file is empty.");
    file.Position = 0;
    file.WriteByte((byte)first);
    file.Flush(true);
}
var after = SHA256.HashData(File.ReadAllBytes(path));
if (!before.SequenceEqual(after)) throw new IOException("File content changed during the equivalent-byte write.");
Console.WriteLine("Emitted a Windows file-write notification after the atomic update; SHA256 unchanged: " + Convert.ToHexString(after).ToLowerInvariant());
