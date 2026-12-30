using System.Security.Cryptography;
using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;

try
{
    Run(args);
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.GetBaseException().Message);
    return 1;
}

static void Run(string[] args)
{
    if (args.Length != 2)
        throw new ArgumentException("Patch <原版 Sonar 目录> <新输出目录>");
    var source = Path.GetFullPath(args[0]);
    var output = Path.GetFullPath(args[1]);
    if (Path.Exists(output) || output.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        throw new IOException("请使用插件目录以外、尚不存在的输出目录");

    using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(source, "SonarPlugin.json")));
    if (manifest.RootElement.GetProperty("InternalName").GetString() != "SonarPlugin"
        || manifest.RootElement.GetProperty("AssemblyVersion").GetString() != "15.758.0.0")
        throw new InvalidDataException("仅适配 SonarPlugin 15.758.0.0");

    byte[] Original(string file, string sha256)
    {
        var data = File.ReadAllBytes(Path.Combine(source, file));
        if (!SHA256.HashData(data).AsSpan().SequenceEqual(Convert.FromHexString(sha256)))
            throw new InvalidDataException($"{file} 与原版不匹配，未写入");
        return data;
    }

    Original("AG.dll", "07c12a17e87aff5f1768ed4ef592cc2da27ed324e9c0da5949080a31fe694ad5");
    Original("SonarPlugin.dll", "8c30bfb19446c168527dc77a0902ff16a862d45a9331aa7295318cf632ee92d8");
    Original("Sonar.dll", "da2e8f4c9c769fcee2c9ab55b00a796e9490d8f56c295e2509a15ce79a788352");
    using var input = new MemoryStream(Original("SonarUtils.dll",
        "77c52489f69384bf0fccf9d4b7bab12f83f474bb031f79c40fb6918eb90346bf"));
    using var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(source);
    resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
    using var module = ModuleDefinition.ReadModule(input, new ReaderParameters { AssemblyResolver = resolver });
    const string signature = "System.Int32 AG.PrimeUtils::FindNext(System.Int32)";
    var calls = new List<Instruction>();
    foreach (var typeName in new[] { "ConcurrentDictionarySlim`2", "ConcurrentHashSetSlim`1" })
    {
        var type = module.GetType("SonarUtils.Collections." + typeName);
        var resize = type.Methods.Single(m => m.Name == "ResizeIfNeededSlow");
        var found = resize.Body.Instructions.Where(i => i.OpCode == OpCodes.Call
            && i.Operand is MethodReference mr && mr.FullName == signature && mr.DeclaringType.Scope.Name == "AG").ToArray();
        if (found.Length != 2)
            throw new InvalidDataException($"扩容入口与预期不符：{typeName}");
        calls.AddRange(found);
    }

    // The original two containers start empty and request twice their current shard count.
    // Repeat the observed 15.758 capacity sequence, retaining the vendor call for any other input.
    // Do not run AG's startup calibration on the threads building the search indexes.
    int[] sizes = [2, 5, 11, 23, 47, 97, 197, 397, 797, 1597, 3203, 6421, 12853, 25717, 51437];
    var helper = new TypeDefinition("SonarUtils.Collections", "MacShardCapacity",
        TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed, module.TypeSystem.Object);
    module.Types.Add(helper);
    var choose = new MethodDefinition("Next", MethodAttributes.Assembly | MethodAttributes.Static, module.TypeSystem.Int32);
    choose.Parameters.Add(new ParameterDefinition("requested", ParameterAttributes.None, module.TypeSystem.Int32));
    helper.Methods.Add(choose);
    var il = choose.Body.GetILProcessor();
    var request = 0;
    foreach (var size in sizes)
    {
        var next = Instruction.Create(OpCodes.Nop);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4, request);
        il.Emit(OpCodes.Bne_Un_S, next);
        il.Emit(OpCodes.Ldc_I4, size);
        il.Emit(OpCodes.Ret);
        il.Append(next);
        request = 2 * size;
    }
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Call, (MethodReference)calls[0].Operand);
    il.Emit(OpCodes.Ret);
    foreach (var call in calls)
        call.Operand = choose;

    using var buffer = new MemoryStream();
    module.Write(buffer, new WriterParameters { DeterministicMvid = true, Timestamp = 0 });
    Directory.CreateDirectory(output);
    using var file = new FileStream(Path.Combine(output, "SonarUtils.dll"), FileMode.CreateNew, FileAccess.Write);
    buffer.WriteTo(file);
    Console.WriteLine($"Sonar Mac 1.0.0  {Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()))}");
}
