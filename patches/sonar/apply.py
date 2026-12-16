import json,shutil,sys,time
p="/Users/twiliminal/.xlcore_cn/pluginConfigs/SonarPlugin.json"
shutil.copy(p, p+".bak-"+time.strftime("%Y%m%d%H%M%S"))
d=json.load(open(p,encoding="utf-8-sig"))
SPECIAL=list(range(196,208))+[505,506]+list(range(902,908))+list(range(1103,1109))+[1431,1432,1464,1763,1855,1871,1922]
NONE,WORLD=1,5  # 5 = Datacenter (大区)
sc=d["SonarConfig"]
sc["LogLevel"]=1  # Debug: log received relays
# hunts: report nothing (B/A/S/SS of every expansion)
for exp,ranks in sc["HuntConfig"]["Jurisdiction"].items():
    if exp=="$type": continue
    for r in ["B","A","S","SSMinion","SS"]:
        ranks[r]=NONE
sc["HuntConfig"]["TrackAll"]=True
# fates: only the server-wide boss fates
fc=sc["FateConfig"]
fc["DefaultJurisdiction"]=NONE
fc["Jurisdiction"]={"$type":fc["Jurisdiction"]["$type"], **{str(i):WORLD for i in SPECIAL}}
d["SendFateToChat"]=SPECIAL
d["EnableFateChatReports"]=True
d["EnableGameChatReports"]=True
json.dump(d,open(p,"w",encoding="utf-8"),ensure_ascii=False,indent=2)
print("ok", len(SPECIAL), "fates")
