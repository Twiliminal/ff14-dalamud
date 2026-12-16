using Mono.Cecil;
using System.Text.Json;
using System.Text.RegularExpressions;
var root="/Users/twiliminal/.xlcore_cn";
using var cfg=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"dalamudConfig.json")));
var names=cfg.RootElement.GetProperty("DefaultProfile").GetProperty("Plugins").GetProperty("$values").EnumerateArray().Where(x=>x.GetProperty("IsEnabled").GetBoolean()).Select(x=>x.GetProperty("InternalName").GetString()!).ToHashSet();
var dirs=new Dictionary<string,string>();
foreach(var row in cfg.RootElement.GetProperty("DevPluginLoadLocations").GetProperty("$values").EnumerateArray())
{
    var path=row.GetProperty("Path").GetString()!.Replace("\\\\","/").Replace('\\','/');if(path.StartsWith("Z:"))path=path[2..];
    var name=Path.GetFileNameWithoutExtension(path);if(names.Contains(name))dirs[name]=Path.GetDirectoryName(path)!;
}
foreach(var name in names.Except(dirs.Keys))
{
    var directory=Directory.GetDirectories(Path.Combine(root,"installedPlugins",name)).OrderByDescending(p=>Version.Parse(Path.GetFileName(p))).First();dirs[name]=directory;
}
var rows=new List<object>();
var wanted=new Regex("Is3DRenderingDisabled|IsRender|RenderFrame|PauseFrame|PictoService::Initialize|Pictomancy.*Initialize|Context.*::(Clear|SetRender|OutputMerger)|Direct3D.*::(Clear|SetRender)|SwapChain::|PresentHook|ResizeBuffers|renderComplete|ClearRenderTarget|set_Visible|HookFrom(Address|Signature|Import|Export|Symbol)|CreateHook|WriteProtected|ApplyPatch|VirtualProtect",RegexOptions.IgnoreCase);
foreach(var (name,directory)in dirs)
{
    foreach(var file in new[]{Path.Combine(directory,name+".dll"),Path.Combine(directory,"NpcTalkAuto.dll")}.Where(File.Exists))
    {
        using var module=ModuleDefinition.ReadModule(file);
        foreach(var m in module.GetTypes().SelectMany(t=>t.Methods).Where(m=>m.HasBody))
        foreach(var i in m.Body.Instructions)
        {
            string? operand=i.Operand switch {MethodReference r=>r.FullName,FieldReference r=>r.FullName,_=>null};
            if(operand!=null&&wanted.IsMatch(operand))rows.Add(new{plugin=name,assembly=Path.GetFileName(file),caller=m.FullName,opcode=i.OpCode.Name,callee=operand});
        }
    }
}
Console.WriteLine(JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
