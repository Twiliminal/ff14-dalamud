using MacV3Compatibility;
using System.Text.Json;

var root=Path.Combine(Path.GetTempPath(),"Mac V3 bridge "+Guid.NewGuid()); Directory.CreateDirectory(root);
var groups=0;var assertions=0;
void Equal<T>(T a,T b){assertions++;if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
void Throws<T>(Action action)where T:Exception{assertions++;try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
void Group(string name,Action action){action();groups++;Console.WriteLine("PASS "+name);}
const string target="2026.11.03.0000.0000";const string old="2026.10.06.0000.0000";
var json=JsonSerializer.Serialize(new{areas=new[]{new{id="0",must="0.0.0.31"}},packages=new[]{new{to="0.0.0.31",versionView=target+"_7.58"}}});
var game=new DirectoryInfo(Path.Combine(root,"game root with spaces"));Directory.CreateDirectory(Path.Combine(game.FullName,"game"));
var ver=Path.Combine(game.FullName,"game","ffxivgame.ver");
var resources=Path.Combine(root,"app resources");var updater=Path.Combine(resources,"MacV3Updater");Directory.CreateDirectory(updater);
var script=Path.Combine(updater,"v3_update.py");File.WriteAllText(Path.Combine(updater,"mac-vcdiff-cow"),"test fixture, never executed");
void Fake(string body)=>File.WriteAllText(script,"import argparse, pathlib\np=argparse.ArgumentParser();p.add_argument('command');p.add_argument('--game-root');p.add_argument('--work-root');a=p.parse_args()\nassert a.command=='update'\n"+body+"\n");
try{
 Group("current game succeeds without updater files",()=>{File.WriteAllText(ver,target);Equal(false,VersionCheck.EnsureVersion(json,game,false,Path.Combine(root,"missing")));VersionCheck.Validate(json,game,false);});
 Group("outdated game invokes updater safely with spaces then verifies resulting version",()=>{File.WriteAllText(ver,old);Fake("pathlib.Path(a.game_root,'game','ffxivgame.ver').write_text('"+target+"')\npathlib.Path(a.game_root,'arguments.json').write_text(__import__('json').dumps(vars(a)))");Equal(true,VersionCheck.EnsureVersion(json,game,false,resources));Equal(target,File.ReadAllText(ver));var args=JsonDocument.Parse(File.ReadAllText(Path.Combine(game.FullName,"arguments.json")));Equal(game.FullName,args.RootElement.GetProperty("game_root").GetString());Equal(3,args.RootElement.EnumerateObject().Count());});
 Group("nonzero updater exit prevents login and retains version",()=>{File.WriteAllText(ver,old);Fake("raise SystemExit(17)");Throws<InvalidOperationException>(()=>VersionCheck.EnsureVersion(json,game,false,resources));Equal(old,File.ReadAllText(ver));});
 Group("updater success without a real version transition is rejected",()=>{File.WriteAllText(ver,old);Fake("pass");Throws<InvalidOperationException>(()=>VersionCheck.EnsureVersion(json,game,false,resources));Equal(old,File.ReadAllText(ver));});
 Group("force repair is rejected before launching updater",()=>{File.WriteAllText(ver,old);Fake("pathlib.Path(a.game_root,'should-not-run').touch()");Throws<InvalidOperationException>(()=>VersionCheck.EnsureVersion(json,game,true,resources));Equal(false,File.Exists(Path.Combine(game.FullName,"should-not-run")));});
 Group("missing updater fails closed",()=>{File.WriteAllText(ver,old);Throws<FileNotFoundException>(()=>VersionCheck.EnsureVersion(json,game,false,root));Equal(old,File.ReadAllText(ver));});
 Group("malformed and ambiguous official metadata fails closed",()=>{File.WriteAllText(ver,target);Throws<System.Text.Json.JsonException>(()=>VersionCheck.Validate("not json",game,false));Throws<InvalidDataException>(()=>VersionCheck.Validate("{\"areas\":[{\"id\":\"0\",\"must\":\"x\"},{\"id\":\"0\",\"must\":\"x\"}],\"packages\":[]}",game,false));Throws<InvalidDataException>(()=>VersionCheck.Validate("{\"areas\":[{\"id\":\"0\",\"must\":\"x\"}],\"packages\":[{\"to\":\"x\",\"versionView\":\"bad\"}]}",game,false));Throws<InvalidDataException>(()=>VersionCheck.Validate("{\"areas\":[{\"id\":\"0\",\"must\":\"x\"}],\"packages\":[{\"to\":\"x\",\"versionView\":\"2026.11.03.0000.0000\"},{\"to\":\"x\",\"versionView\":\"2026.11.04.0000.0000\"}]}",game,false));});
 Console.WriteLine(JsonSerializer.Serialize(new{groups,assertions,real_python_process_invocation=true,only_temporary_fixture_versions_written=true,game_login_attempted=false},new JsonSerializerOptions{WriteIndented=true}));
}finally{Directory.Delete(root,true);}
