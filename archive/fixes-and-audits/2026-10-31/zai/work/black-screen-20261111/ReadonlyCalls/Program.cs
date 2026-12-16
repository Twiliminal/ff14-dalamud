using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Text.Json;
using System.Security.Cryptography;
var file = args[0];
using var m = ModuleDefinition.ReadModule(file);
var needles = new[] { "Dalamud.Plugin.Internal.PluginManager::set_SafeMode", "Dalamud.Plugin.Internal.PluginManager::get_SafeMode", "Dalamud.Configuration.Internal.DalamudConfiguration::set_PluginSafeMode" };
var rows = m.GetTypes().SelectMany(t => t.Methods).Where(x => x.HasBody)
    .SelectMany(method => method.Body.Instructions.Where(i => i.Operand is MethodReference mr && needles.Any(s => mr.FullName.Contains(s)))
    .Select(i => new { caller = method.FullName, target = ((MethodReference)i.Operand).FullName })).ToArray();
Console.WriteLine(JsonSerializer.Serialize(new { module_sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant(), calls = rows }, new JsonSerializerOptions { WriteIndented = true }));
