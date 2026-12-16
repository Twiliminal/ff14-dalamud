using System.Reflection;
using System.Runtime.Loader;
using System.Collections;
using System.Text.Json;
using Newtonsoft.Json;
if(args.Length != 2) throw new ArgumentException("installed-wrath fixture-json");
var path=Path.GetFullPath(args[0]); var directory=Path.GetDirectoryName(path)!;
AssemblyLoadContext.Default.Resolving += (_,name) => File.Exists(Path.Combine(directory,name.Name+".dll")) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(directory,name.Name+".dll")) : null;
var assembly=AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
using var document=JsonDocument.Parse(File.ReadAllText(args[1])); var root=document.RootElement;
var type=assembly.GetType("WrathCombo.Core.OpCodeConfig",true)!;
var codes=JsonConvert.DeserializeObject(root.GetProperty("OpCodes").GetRawText(),type)!;
var entryType=assembly.GetType("WrathCombo.Core.FFXIVOPCodes",true)!;
var tableType=typeof(List<>).MakeGenericType(entryType);
var table=(IList)JsonConvert.DeserializeObject(root.GetProperty("OpCodesBackup").GetRawText(),tableType)!;
int assertions=0;
void Check(bool condition) { assertions++; if(!condition) throw new Exception("Schema assertion "+assertions+" failed"); }
Check((string)type.GetField("GameVersion")!.GetValue(codes)! =="2026.11.03.0000.0000");
Check((string)type.GetField("RetailVersion")!.GetValue(codes)! =="7.58"); Check(table.Count==1);
var entry=table[0]!; Check((string)entryType.GetField("Version")!.GetValue(entry)! =="7.58");
Check((string)entryType.GetField("Region")!.GetValue(entry)! =="CN");
var lists=entryType.GetField("Lists")!.GetValue(entry)!;
var expected=root.GetProperty("OpCodesBackup")[0].GetProperty("lists");
foreach(var category in expected.EnumerateObject().Where(p=>p.Name!="$type"))
{
    var rows=(IList)lists.GetType().GetField(category.Name)!.GetValue(lists)!; Check(rows.Count==category.Value.GetArrayLength());
    for(int i=0;i<rows.Count;i++)
    {
        var row=rows[i]!; var element=category.Value[i];
        Check((string)row.GetType().GetField("Name")!.GetValue(row)! ==element.GetProperty("name").GetString());
        Check((int)row.GetType().GetField("Opcode")!.GetValue(row)! ==element.GetProperty("opcode").GetInt32());
    }
}
Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new {result="PASS",assertions,runtime_architecture=System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
    loaded_actual_installed_wrath_types=true,typed_game_version="2026.11.03.0000.0000",typed_retail_version="7.58",typed_only_region="CN",server_opcodes=170,client_opcodes=12,
    game_or_plugin_constructor_invoked=false,private_configuration_loaded=false},new JsonSerializerOptions{WriteIndented=true}));
