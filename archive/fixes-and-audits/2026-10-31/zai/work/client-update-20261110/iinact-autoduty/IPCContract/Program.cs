using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using BossMod;

class Program
{
    static void Main(string[] args)
    {
        AssemblyLoadContext.Default.Resolving+=(ctx,n)=> {
            foreach(var dir in args.Take(2).Select(Path.GetFullPath)) {var p=Path.Combine(dir,n.Name+".dll");if(File.Exists(p))return ctx.LoadFromAssemblyPath(p);}
            return null;
        };
        Run();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run()
    {
        var log=typeof(Service).GetProperty("PluginLog")!;log.SetValue(null,DispatchProxy.Create(log.PropertyType,typeof(NullLog)));
        using var config=new ConfigRoot(new FileInfo(Path.Combine(Path.GetTempPath(),"autoduty395-ipc-"+Guid.NewGuid()+".json")));
        config.Reload([], [typeof(BossModule).Assembly]);
        (string query,string value)[] settings=[
            ("ActionTweaksConfig PreventMovingWhileCasting","true"),
            ("ActionTweaksConfig GTMode","2"),
            ("ActionTweaksConfig DashSafety","true"),
            ("ActionTweaksConfig DashSafetyExtra","true"),
            ("BossmoduleConfig AllowAutomaticActions","true"),
            ("BossmoduleConfig AllowAutomaticInteract","true")
        ];
        var results=new List<object>();
        foreach(var s in settings) {
            var original=config.ConsoleCommand(s.query.AsSpan());
            if(original.Count!=1)throw new Exception("Query failed for "+s.query);
            var set=config.ConsoleCommand((s.query+" "+s.value).AsSpan());
            if(set.Count!=0)throw new Exception("Set failed for "+s.query+": "+string.Join("|",set));
            var changed=config.ConsoleCommand(s.query.AsSpan());
            if(changed.Count!=1)throw new Exception("Readback failed for "+s.query);
            var restore=config.ConsoleCommand((s.query+" "+original[0]).AsSpan());
            if(restore.Count!=0||!config.ConsoleCommand(s.query.AsSpan()).SequenceEqual(original))throw new Exception("Restore failed for "+s.query);
            results.Add(new{configuration=s.query,query_set_readback_restore_passed=true});
        }
        Console.WriteLine(JsonSerializer.Serialize(new{actual_bossmod_core=true,bossmod_version=typeof(BossModule).Assembly.GetName().Version!.ToString(),six_new_autoduty395_setting_contracts=results,live_configuration_read_or_written=false,native_game_calls=false},new JsonSerializerOptions{WriteIndented=true}));
    }
}
public class NullLog:DispatchProxy
{
    protected override object? Invoke(MethodInfo? m,object?[]? args)=>m!.ReturnType.IsValueType&&m.ReturnType!=typeof(void)?Activator.CreateInstance(m.ReturnType):null;
}
