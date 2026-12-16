using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.CompilerServices;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

const string data = "/Users/twiliminal/.xlcore_cn";
const string audit = "/Users/twiliminal/Documents/Codex/2026-10-31/zai/work/client-update-20261110/dalamud/track-reading-audit";
var config = new Dictionary<string,string>();
foreach (var line in File.ReadLines(Path.Combine(data,"launcher.ini")))
{
    var ix=line.IndexOf('='); if(ix<0)continue;
    config[line[..ix].Trim()]=line[(ix+1)..].Trim();
}
string C(string name)=>config.TryGetValue(name,out var value)?value:throw new Exception("Required current setting missing: "+name);
bool B(string name)=>bool.Parse(C(name));
if(C("WineStartupType")!="Managed" || C("WineEnv")!="")throw new Exception("Configured Wine environment changed; re-audit before probe");
AssemblyLoadContext.Default.Resolving+=(_,name)=>
{
    var path=Path.Combine(audit,name.Name=="XIVLauncher.Common"?"XIVLauncher.Common.public-canary.dll":name.Name+".dll");
    return File.Exists(path)?AssemblyLoadContext.Default.LoadFromAssemblyPath(path):null;
};
var unixPath=Path.Combine(audit,"XIVLauncher.Common.Unix.dll");
if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(unixPath))).ToLowerInvariant()!="13c064e6f1c1fd093ffae1849468d3025425e33697fcf7dd6af0efd35ab33261")throw new Exception("Unexpected actual Unix module");
var assembly=AssemblyLoadContext.Default.LoadFromAssemblyPath(unixPath);
var type=assembly.GetType("XIVLauncher.Common.Unix.Compatibility.CompatibilityTools",true)!;
var settingsType=assembly.GetType("XIVLauncher.Common.Unix.Compatibility.WineSettings",true)!;
var startupType=assembly.GetType("XIVLauncher.Common.Unix.Compatibility.WineStartupType",true)!;
var settings=Activator.CreateInstance(settingsType,new object?[]{ Enum.Parse(startupType,C("WineStartupType")),C("WineBinaryPath"),C("WineDebugVars"),new FileInfo(Path.Combine(data,"logs/wine.log")),new DirectoryInfo(Path.Combine(data,"wineprefix")),B("ESyncEnabled"),B("FSyncEnabled"),B("MSyncEnabled"),B("ModernMvkEnabled"),C("WineEnv") })!;
// The normal CompatibilityTools constructor creates directories and truncates
// wine.log. Avoid it; set its existing configured fields without those effects.
var tools=RuntimeHelpers.GetUninitializedObject(type);
void Field(string name,object value)=>type.GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(tools,value);
type.GetProperty("Settings")!.SetValue(tools,settings);
Field("toolDirectory",new DirectoryInfo(Path.Combine(data,"compatibilitytool/beta")));
Field("dxvkDirectory",new DirectoryInfo(Path.Combine(data,"compatibilitytool/dxvk")));
Field("dxmtDirectory",new DirectoryInfo(Path.Combine(data,"compatibilitytool/dxmt")));
Field("hudType",Enum.Parse(type.GetField("hudType",BindingFlags.NonPublic|BindingFlags.Instance)!.FieldType,C("DxvkHudType")));
Field("gamemodeOn",B("GameModeEnabled")); Field("dxvkAsyncOn",B("DxvkAsyncEnabled")?"1":"0");
Field("dxvkFrameLimit",int.Parse(C("DxvkFrameLimit"))); Field("dxmtEnabled",B("DxmtEnabled"));
Field("metalFxEnabled",B("MetalFxEnabled")); Field("metalFxFactor",int.Parse(C("MetalFxFactor")));
var method=type.GetMethods().Single(m=>m.Name=="RunInPrefix"&&m.GetParameters().Length==6&&m.GetParameters()[0].ParameterType==typeof(string));
var clock=Stopwatch.StartNew();
var process=(Process)method.Invoke(tools,new object?[]{"cmd /c dir %userprofile%/Documents > nul","",null,false,false,false})!;
var envNames=new[]{"LANG","MVK_ALLOW_METAL_FENCES","MVK_CONFIG_FULL_IMAGE_VIEW_SWIZZLE","MVK_CONFIG_RESUME_LOST_DEVICE","DOTNET_EnableWriteXorExecute","DXMT_CONFIG","DXMT_METALFX_SPATIAL_SWAPCHAIN","WINEPREFIX","WINEDLLOVERRIDES","WINEDEBUG","XL_WINEONLINUX","XL_WINEONMAC","DXVK_HUD","DXVK_ASYNC","DXVK_STATE_CACHE_PATH","DXVK_LOG_PATH","DXVK_CONFIG_FILE","WINEESYNC","WINEMSYNC","LD_PRELOAD"};
var configuredEnv=envNames.ToDictionary(k=>k,k=>process.StartInfo.Environment[k]);
Console.WriteLine("START "+JsonSerializer.Serialize(new{pid=process.Id,binary=process.StartInfo.FileName,configured_environment_sha256=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(configuredEnv))).ToLowerInvariant(),command_class="cmd directory health probe only",actual_run_in_prefix_method=true,constructor_not_invoked=true}));
Console.Out.Flush();
var exited=process.WaitForExit(12000);
Console.WriteLine("RESULT "+JsonSerializer.Serialize(new{pid=process.Id,exited_within_12_seconds=exited,elapsed_seconds=clock.Elapsed.TotalSeconds,exit_code=exited?process.ExitCode:(int?)null}));
Environment.Exit(exited?0:124);
