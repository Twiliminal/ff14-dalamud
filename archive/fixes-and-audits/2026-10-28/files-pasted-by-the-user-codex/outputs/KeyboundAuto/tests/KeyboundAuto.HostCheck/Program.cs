using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: KeyboundAuto.HostCheck.dll <plugin.dll> <Dalamud assembly directory>");
    return 2;
}

try
{
    var pluginPath = Path.GetFullPath(args[0]);
    var dalamudPath = Path.GetFullPath(args[1]);
    Console.WriteLine($"Host: OS={RuntimeInformation.OSDescription}; Architecture={RuntimeInformation.ProcessArchitecture}; Is64BitProcess={Environment.Is64BitProcess}");
    Console.WriteLine($"CLR: {RuntimeInformation.FrameworkDescription}");
    Console.WriteLine("Scope: managed type/dependency inspection only; no plugin constructor, service injection, game functions or native input.");
    using (var stream = File.OpenRead(pluginPath))
    using (var pe = new PEReader(stream))
    {
        if (!pe.HasMetadata || pe.PEHeaders.CorHeader is not { } cor)
            throw new BadImageFormatException("Plugin must contain CLI metadata.");
        var metadata = pe.GetMetadataReader();
        var definition = metadata.GetAssemblyDefinition();
        var module = metadata.GetModuleDefinition();
        Console.WriteLine($"Plugin: {metadata.GetString(definition.Name)} {definition.Version}; MVID={metadata.GetGuid(module.Mvid)}");
        Console.WriteLine($"PE: Machine={pe.PEHeaders.CoffHeader.Machine}; CorFlags={cor.Flags}");
        if (pe.PEHeaders.CoffHeader.Machine != Machine.Amd64 || !cor.Flags.HasFlag(CorFlags.ILOnly))
            throw new BadImageFormatException("Expected an x64 IL-only managed plugin, matching the Windows/Wine Dalamud host.");
        foreach (var handle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(handle);
            if (metadata.GetString(type.Name) != "<Module>") continue;
            if (type.GetMethods().Any(h => metadata.GetString(metadata.GetMethodDefinition(h).Name) == ".cctor"))
                throw new InvalidOperationException("Plugin has a module initializer; this constructor-free harness refuses to load it.");
        }
    }
    using (var stream = File.OpenRead(pluginPath))
        Console.WriteLine($"Plugin SHA256: {Convert.ToHexStringLower(SHA256.HashData(stream))}");
    var context = new InspectionLoadContext(Path.GetDirectoryName(pluginPath)!, dalamudPath);
    try
    {
        var assembly = context.LoadFromAssemblyPath(pluginPath);
        // GetTypes and GetInterfaces resolve metadata but do not instantiate plugin classes.
        var types = assembly.GetTypes();
        Console.WriteLine($"Managed types resolved: {types.Length}");
        var pluginTypes = types.Where(t => !t.IsAbstract && t.GetInterfaces().Any(i =>
            i.FullName == "Dalamud.Plugin.IDalamudPlugin" && i.Assembly.GetName().Name == "Dalamud")).ToArray();
        if (pluginTypes.Length != 1 || pluginTypes[0].FullName != "KeyboundAuto.Plugin")
            throw new TypeLoadException("Expected exactly one KeyboundAuto.Plugin implementing Dalamud.Plugin.IDalamudPlugin.");
        var contract = pluginTypes[0].GetInterfaces().Single(i => i.FullName == "Dalamud.Plugin.IDalamudPlugin");
        Console.WriteLine($"Plugin contract: {pluginTypes[0].FullName} implements {contract.FullName}");
        Console.WriteLine($"Dalamud dependency: {contract.Assembly.GetName().Version}; MVID={contract.Assembly.ManifestModule.ModuleVersionId}");
        var structs = context.LoadFromAssemblyName(new("FFXIVClientStructs"));
        Console.WriteLine($"ClientStructs dependency: {structs.GetName().Version}; MVID={structs.ManifestModule.ModuleVersionId}");
        Console.WriteLine($"Resolved local assemblies: {string.Join(", ", context.Assemblies.Select(a => a.GetName().Name).Order())}");
        Console.WriteLine("PASS: x64 managed image, plugin contract and referenced type metadata resolved in this CLR.");
        Console.WriteLine("NOT VERIFIED: Dalamud service injection, plugin construction, GUI, live UI pointers, game target data or character acceptance.");
    }
    finally { context.Unload(); }
    return 0;
}
catch (ReflectionTypeLoadException error)
{
    Console.Error.WriteLine($"FAIL: {error.GetType().Name}: {error.Message}");
    foreach (var loader in error.LoaderExceptions.Where(e => e != null))
        Console.Error.WriteLine($"Loader: {loader!.GetType().Name}: {loader.Message}");
    return 1;
}
catch (Exception error)
{
    Console.Error.WriteLine($"FAIL: {error.GetType().Name}: {error.Message}");
    return 1;
}

sealed class InspectionLoadContext(string pluginDirectory, string dalamudDirectory) : AssemblyLoadContext(isCollectible: true)
{
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        foreach (var directory in new[] { pluginDirectory, dalamudDirectory })
        {
            var candidate = Path.Combine(directory, assemblyName.Name + ".dll");
            if (File.Exists(candidate)) return LoadFromAssemblyPath(candidate);
        }
        // Framework assemblies are supplied by the selected Windows/Wine CLR and runtimeconfig.
        return null;
    }
}
