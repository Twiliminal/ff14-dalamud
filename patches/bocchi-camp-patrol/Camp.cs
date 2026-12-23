using System.Reflection;
using System.Numerics;
using System.Collections;
public static class CampPatrol {
 public static object Filler;
 static bool camp,ce,seen,failed,lower;
 static int point,level;
 static long next,empty,calm,lastCe,started,lastLevel;
 static MethodInfo knowledge;
 const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static object Field(object o,string n)=>o.GetType().GetField("<"+n+">P",flags).GetValue(o);
 static object Get(object o,string n){
  var p=o.GetType().GetProperty(n,flags);
  if(p!=null)return p.GetValue(o);
  foreach(var i in o.GetType().GetInterfaces()){p=i.GetProperty(n);if(p!=null)return p.GetValue(o);}
  throw new MissingMemberException(n);
 }
 static object Call(object o,string n)=>o.GetType().GetMethod(n,flags).Invoke(o,null);
 static bool Any(object list){foreach(object x in (IEnumerable)list)return true;return false;}
 static void Log(string s){try{File.AppendAllText(Path.Combine(Path.GetDirectoryName(typeof(CampPatrol).Assembly.Location),"BOCCHI-Camp.log"),DateTime.Now.ToString("s")+" "+s+"\n");}catch{}}
 static Vector3 Anchor(int p)=>p==0?new Vector3(741.15f,67.25f,-706.9f):p==1?new Vector3(773.842f,67.919f,-681.948f):new Vector3(749.795f,66.942f,-694.585f);
 static void Move(object spot,int p,long now){
  point=p;
  spot.GetType().GetProperty("Origin",flags).SetValue(spot,Anchor(p));
  spot.GetType().GetProperty("NeedsApproach",flags).SetValue(spot,true);
  lower=false;empty=0;started=now;Log("camp point "+p.ToString());
 }
 public static bool Accept(int l,int max){
  if(!camp||ce)return l<=max;
  return l>0&&l<=level&&(l>=level||lower);
 }
 public static bool Locked()=>camp&&!ce;
 public static void Reset(){lower=camp=ce=seen=false;empty=calm=lastLevel=0;level=0;}
 public static void Tick(object f,bool fighting){
  long now=Environment.TickCount64;
  if(failed||now<next)return;
  next=now+300;
  try{
   if(!(bool)Get(f,"Running")&&!ce){Reset();return;}
   var spot=Field(f,"spots");
   if(Convert.ToUInt32(Get(Field(spot,"client"),"TerritoryType"))!=1252){Reset();return;}
   var player=Field(spot,"player");
   var pos=(Vector3)Get(player,"Position");
   var scan=Field(f,"scanner");
   var objects=Field(scan,"objects");
   var local=Get(objects,"LocalPlayer");
   if(local==null||Convert.ToUInt32(Get(local,"CurrentHp"))==0){empty=calm=0;return;}
   if(!camp){
    if(Vector3.Distance(pos,Anchor(2))>112||Get(spot,"Current")!=null)return;
    camp=true;spot.GetType().GetProperty("Origin",flags).SetValue(spot,Anchor(2));point=2;started=now;Log("camp on");
   }
   var filler=Filler;
   var auto=filler==null?null:Field(filler,"automator");
   bool combat=fighting||(!ce&&Any(Get(scan,"InCombat")));
   if(ce){
    if(auto==null||!(bool)Get(auto,"IsIllegalMode")||(bool)Get(f,"Running")){Reset();return;}
    string state=Get(auto,"CurrentState")?.ToString();
    if(state=="InCriticalEncounter")seen=true;
    if(combat||state!="Idle"&&state!="ChoosingActivity"&&state!="Entry"&&state!="Returning"){calm=0;return;}
    if((bool)Call(Field(filler,"startableActivities"),"HasStartableCriticalEncounter")){calm=0;return;}
    if(calm==0)calm=now;
    if(now-calm<(seen?4000:15000)||Convert.ToDouble(Get(local,"CurrentHp"))<0.95*Convert.ToDouble(Get(local,"MaxHp")))return;
    Call(auto,"Toggle");
    if((bool)Get(auto,"IsIllegalMode")){Reset();return;}
    ce=false;lastCe=now;calm=0;
    Call(f,"Toggle");
    if((bool)Get(f,"Running"))Move(spot,point,now);else Reset();
    return;
   }
   if((bool)Get(f,"Suspended")){empty=0;return;}
   if(lastLevel==0||now-lastLevel>=2000){
    lastLevel=now;
    if(knowledge==null&&filler!=null){
     var a=Field(filler,"hunter").GetType().Assembly;
      var k=a.GetType("BOCCHI.Treasure.Services.KnowledgeThreat");
      if(k!=null){
       var method=k.GetMethod("TryGetPlayerForayLevel",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static);
       if(method!=null&&method.GetParameters()[0].ParameterType.IsInstanceOfType(objects)){knowledge=method;}
      }
    }
    int l=knowledge==null?0:Convert.ToInt32(knowledge.Invoke(null,new object[]{objects}));
    if(l<=0||l>40)l=Convert.ToInt32(Get(Field(spot,"config"),"MaxMobLevel"));
    if(level!=l){level=l;lower=false;Log("level "+level.ToString());}
   }
   if(combat||Get(f,"Phase").ToString()!="Waiting"){if(combat)lower=false;empty=0;return;}
   if(Convert.ToDouble(Get(local,"CurrentHp"))<0.95*Convert.ToDouble(Get(local,"MaxHp"))){empty=0;return;}
   if(auto!=null&&now-lastCe>30000&&!(bool)Get(auto,"IsActive")&&(bool)Get(Field(filler,"automatorConfig"),"ShouldDoCriticalEncounters")&&(bool)Call(Field(filler,"startableActivities"),"HasStartableCriticalEncounter")){
    lastCe=now;Call(auto,"Toggle");
    ce=(bool)Get(auto,"IsIllegalMode")&&!(bool)Get(f,"Running");
    seen=false;calm=empty=0;Log("CE handoff "+ce.ToString());return;
   }
   if((bool)Get(spot,"NeedsApproach")){
    if(now-started>180000){Call(f,"Toggle");Reset();Log("travel timeout");}
    return;
   }
   if(Vector3.Distance(pos,Anchor(2))>115){Move(spot,point,now);return;}
   if(Any(Get(scan,"NotInCombat"))){empty=0;return;}
   if(empty==0)empty=now;
   if(now-empty>=3500)lower=true;
   if(now-empty>=10000)Move(spot,(point+1)%3,now);
  }catch(Exception e){Log(e.ToString());Reset();failed=true;}
 }
}
