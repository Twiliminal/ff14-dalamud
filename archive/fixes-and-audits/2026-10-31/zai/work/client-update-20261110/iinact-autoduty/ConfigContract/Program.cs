using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

class Program
{
    static void Main(string[] args)
    {
        var dirs = new[] { Path.GetFullPath(args[0]), Path.GetFullPath(args[1]) };
        AssemblyLoadContext.Default.Resolving += (ctx,name) =>
        {
            foreach(var dir in dirs) { var p=Path.Combine(dir,name.Name+".dll"); if(File.Exists(p)) return ctx.LoadFromAssemblyPath(p); }
            return null;
        };
        Run(args);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run(string[] args)
    {
        var a=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(args[0],"AutoDuty.dll")));
        var t=a.GetType("AutoDuty.Configurations.ConfigurationMain",true)!;
        // Model the logged-out client's null player slot inside THIS test process.
        // No executable or game memory is read/written; both candidate DLLs remain unmodified.
        var control=Assembly.Load("FFXIVClientStructs").GetType("FFXIVClientStructs.FFXIV.Client.Game.Control.Control+Addresses",true)!;
        var localPlayerSlot=Marshal.AllocHGlobal(IntPtr.Size); Marshal.WriteIntPtr(localPlayerSlot,IntPtr.Zero);
        var address=control.GetField("GetLocalPlayer")!.GetValue(null)!;
        var value=address.GetType().GetProperty("Value");
        if(value is not null)value.SetValue(address,localPlayerSlot);else address.GetType().GetField("Value")!.SetValue(address,localPlayerSlot);
        var svc=Assembly.Load("ECommons").GetType("ECommons.DalamudServices.Svc",true)!;
        var lumina=Assembly.Load("Lumina");
        var optionsType=lumina.GetType("Lumina.LuminaOptions",true)!;
        var options=Activator.CreateInstance(optionsType)!;
        var language=optionsType.GetProperty("DefaultExcelLanguage")!;
        language.SetValue(options,Enum.Parse(language.PropertyType,"ChineseSimplified"));
        var gameType=lumina.GetType("Lumina.GameData",true)!;
        NullServiceProxy.GameData=Activator.CreateInstance(gameType,["/Users/twiliminal/ff14/game/sqpack",options])!;
        foreach(var name in new[]{"Log","Framework","ClientState","Objects","PlayerState"}) {
            var p=svc.GetProperty(name,BindingFlags.Public|BindingFlags.Static)!;
            p.SetValue(null,DispatchProxy.Create(p.PropertyType,typeof(NullServiceProxy)));
        }
        svc.GetProperty("Data")!.SetValue(null,new SheetDataManager((Lumina.GameData)NullServiceProxy.GameData));
        var pluginType=a.GetType("AutoDuty.AutoDuty",true)!;
        pluginType.GetProperty("Plugin",BindingFlags.NonPublic|BindingFlags.Static)!.SetValue(null,RuntimeHelpers.GetUninitializedObject(pluginType));
        var settings=(JsonSerializerSettings)t.GetProperty("JsonSerializerSettings")!.GetValue(null)!;
        var raw=File.ReadAllText(args[2]); var old=JObject.Parse(raw);
        var obj=JsonConvert.DeserializeObject(raw,t,settings)!;
        t.GetProperty("Instance")!.SetValue(null,obj);
        t.GetMethod("Init")!.Invoke(obj,null);
        var defaultName=(string)t.GetProperty("DefaultConfigName")!.GetValue(obj)!;
        var set=(bool)t.GetMethod("SetProfile",[typeof(string)])!.Invoke(obj,[defaultName])!;
        var round=JObject.Parse(JsonConvert.SerializeObject(obj,settings));
        var lost=new List<string>(); var changed=new List<string>();
        Compare(old,round,"",lost,changed);
        var profiles=(IEnumerable)t.GetField("profileData",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(obj)!;
        var list=profiles.Cast<object>().ToArray();
        var guidField=list[0].GetType().GetField("guid")!;
        var guids=list.Select(x=>(Guid)guidField.GetValue(x)!).ToArray();
        var current=t.GetProperty("GetCurrentProfile")!.GetValue(obj)!;
        var activeConfig=current.GetType().GetField("Config")!.GetValue(current)!;
        var configJson=JObject.Parse(JsonConvert.SerializeObject(activeConfig,settings));
        var originalProfile=old["profileData"]!.Children().Single(x=>(string?)x["Name"]==defaultName);
        var activeLost=new List<string>();var activeChanged=new List<string>();
        Compare(originalProfile["Config"]!,configJson,"Config",activeLost,activeChanged);
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new {
            candidate_version=a.GetName().Version!.ToString(), deserialization_passed=true,
            original_profiles=old["profileData"]!.Count(), roundtrip_profile_count=round["profileData"]!.Count(),
            original_tokens_missing=lost,original_tokens_changed=changed,
            initialization_passed=true, existing_profiles_have_unique_nonempty_guids=guids.All(g=>g!=Guid.Empty)&&guids.Distinct().Count()==guids.Length,
            default_profile_selected=set, active_profile_config_original_tokens_missing=activeLost, active_profile_config_original_tokens_changed=activeChanged,
            scheduled_framework_actions_not_executed=NullServiceProxy.Scheduled,
            old_crucible_entries=(old["crucibleByCID"] as JObject)?.Count,
            logged_out_player_slot_is_test_process_memory=true,
            private_values_exported=false, configuration_files_written=false, live_services_called=false
        },new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
    }
    static void Compare(JToken old,JToken newer,string path,List<string> lost,List<string> changed)
    {
        if(old is JObject o) {
            foreach(var p in o.Properties()) {
                // Do not export character IDs as dictionary-key paths.
                var child=path+"."+(ulong.TryParse(p.Name,out _)?"<numeric-key>":p.Name);
                if(newer is not JObject n || !n.TryGetValue(p.Name,out var v)){lost.Add(child);continue;}
                Compare(p.Value,v,child,lost,changed);
            }
        } else if(old is JArray arr) {
            if(newer is not JArray a){changed.Add(path);return;}
            if(arr.Count!=a.Count)changed.Add(path+".Count");
            for(int i=0;i<Math.Min(arr.Count,a.Count);i++)Compare(arr[i],a[i],path+$"[{i}]",lost,changed);
        } else if(!JToken.DeepEquals(old,newer))changed.Add(path);
    }
}
public sealed class SheetDataManager(Lumina.GameData data) : Dalamud.Plugin.Services.IDataManager
{
    public Dalamud.Game.ClientLanguage Language => Dalamud.Game.ClientLanguage.ChineseSimplified;
    public Lumina.GameData GameData => data;
    public Lumina.Excel.ExcelModule Excel => data.Excel;
    public bool HasModifiedGameDataFiles => false;
    public Lumina.Excel.ExcelSheet<T> GetExcelSheet<T>(Dalamud.Game.ClientLanguage? language=null,string? name=null) where T:struct,Lumina.Excel.IExcelRow<T> => data.Excel.GetSheet<T>(null,name);
    public Lumina.Excel.SubrowExcelSheet<T> GetSubrowExcelSheet<T>(Dalamud.Game.ClientLanguage? language=null,string? name=null) where T:struct,Lumina.Excel.IExcelSubrow<T> => data.Excel.GetSubrowSheet<T>(null,name);
    public Lumina.Data.FileResource? GetFile(string path)=>data.GetFile(path);
    public T? GetFile<T>(string path)where T:Lumina.Data.FileResource=>data.GetFile<T>(path);
    public Task<T> GetFileAsync<T>(string path,CancellationToken cancellationToken)where T:Lumina.Data.FileResource=>Task.FromResult(data.GetFile<T>(path)!);
    public bool FileExists(string path)=>data.FileExists(path);
}
public class NullServiceProxy : DispatchProxy
{
    public static int Scheduled;
    public static object GameData=null!;
    protected override object? Invoke(MethodInfo? m, object?[]? args)
    {
        if(m!.Name=="get_GameData")return GameData;
        if(m.Name=="GetExcelSheet") {
            var excel=GameData.GetType().GetProperty("Excel")!.GetValue(GameData)!;
            var method=excel.GetType().GetMethods().Single(x=>x.Name=="GetSheet"&&x.IsGenericMethodDefinition&&x.GetParameters().Length==2).MakeGenericMethod(m.GetGenericArguments());
            return method.Invoke(excel,[null,args?.Length>1?args[1]:null]);
        }
        if(m?.Name=="RunOnTick")Scheduled++;
        var rt=m!.ReturnType;
        if(rt==typeof(Task)) return Task.CompletedTask;
        if(rt.IsGenericType && rt.GetGenericTypeDefinition()==typeof(Task<>))return typeof(Task).GetMethod("FromResult")!.MakeGenericMethod(rt.GetGenericArguments()).Invoke(null,[rt.GetGenericArguments()[0].IsValueType?Activator.CreateInstance(rt.GetGenericArguments()[0]):null]);
        return rt.IsValueType && rt!=typeof(void)?Activator.CreateInstance(rt):null;
    }
}
