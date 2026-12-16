using DiagnosticControl;
using System.Text.Json;
int assertions=0;
void Check(bool ok){assertions++;if(!ok)throw new Exception("Assertion "+assertions+" failed");}
void Reject(string json)
{
    try{CommandPolicy.Parse(json);}
    catch(Exception e)when(e is InvalidDataException or JsonException or InvalidOperationException or FormatException){assertions++;return;}
    throw new Exception("Invalid document was accepted");
}
string Document(object[] entries)=>JsonSerializer.Serialize(new{version=1,commands=entries});
Check(CommandPolicy.AllowedPlugins.Count==21);
Check(CommandPolicy.Parse("{\"version\":1,\"commands\":[]}").Count==0);
foreach(string plugin in CommandPolicy.AllowedPlugins)
{
    foreach(string action in new[]{"load","unload"})
    {
        var c=CommandPolicy.Parse(Document([new{sequence=1,action,plugin}])).Single();
        Check(c.Plugin==plugin&&c.Action==action&&c.TimeoutSeconds==30);
        Check(c.OfficialCommand==(action=="load"?"/xlenableplugintemp ":"/xldisableplugintemp ")+"\""+plugin+"\"");
    }
}
foreach(string name in new[]{"DiagnosticControl","MacDeepDungeon","BossMod\" /logout","BossMod\n/logout","bossmod","BossMod ","../BossMod","", "IINACT; exit"})
    Reject(Document([new{sequence=1,action="load",plugin=name}]));
foreach(string action in new[]{"toggle","chat","key","logout","/xlenableplugin","LOAD",""})
    Reject(Document([new{sequence=1,action,plugin="BossMod"}]));
Reject("{\"version\":1,\"version\":1,\"commands\":[]}");
Reject("{\"version\":1,\"commands\":[],\"path\":\"elsewhere\"}");
Reject("{\"version\":1,\"commands\":[{\"sequence\":1,\"sequence\":2,\"action\":\"load\",\"plugin\":\"BossMod\"}]}");
Reject("{\"version\":1,\"commands\":[{\"sequence\":1,\"action\":\"load\",\"plugin\":\"BossMod\",\"command\":\"/logout\"}]}");
foreach(int sequence in new[]{-1,0,1000001})Reject(Document([new{sequence,action="load",plugin="BossMod"}]));
foreach(int timeoutSeconds in new[]{0,2,121})Reject(Document([new{sequence=1,action="load",plugin="BossMod",timeoutSeconds}]));
Reject(Document([new{sequence=2,action="load",plugin="BossMod"},new{sequence=1,action="unload",plugin="BossMod"}]));
Reject(Document([new{sequence=1,action="load",plugin="BossMod"},new{sequence=1,action="unload",plugin="BossMod"}]));
Reject(Document(Enumerable.Range(1,129).Select(sequence=>(object)new{sequence,action="load",plugin="BossMod"}).ToArray()));
Reject(new string(' ',CommandPolicy.MaxBytes)+"{}");
Reject("[]");Reject("{}");Reject("{\"version\":2,\"commands\":[]}");
var root=Path.Combine(Path.GetTempPath(),"diagnostic-control-policy-"+Guid.NewGuid().ToString("N"));
try
{
    var own=Path.Combine(root,"pluginConfigs","DiagnosticControl");Directory.CreateDirectory(own);
    try{CommandPolicy.ValidateScope(own);throw new Exception("No markers accepted");}catch(InvalidDataException){assertions++;}
    File.WriteAllText(Path.Combine(own,"diagnostic-control.allow"),"ISOLATED_TEST_ONLY\n");
    try{CommandPolicy.ValidateScope(own);throw new Exception("One marker accepted");}catch(InvalidDataException){assertions++;}
    File.WriteAllText(Path.Combine(root,"codex-isolated-test.marker"),"FF14_OFFLINE_DIAGNOSTIC_TESTROOT\n");
    Check(CommandPolicy.ValidateScope(own)==Path.GetFullPath(own));
    File.WriteAllText(Path.Combine(own,"diagnostic-control.allow"),"wrong");
    try{CommandPolicy.ValidateScope(own);throw new Exception("Wrong marker accepted");}catch(InvalidDataException){assertions++;}
}
finally{Directory.Delete(root,recursive:true);}
Console.WriteLine(JsonSerializer.Serialize(new{result="PASS",assertions,allowlisted_plugins=21,normal_official_temporary_commands_only=true,
    no_game_services_used=true,all_write_roots_temporary=true,live_touched=false},new JsonSerializerOptions{WriteIndented=true}));
