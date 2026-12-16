#!/usr/bin/env python3
"""Sonar: report ONLY the 11 server-wide boss FATEs (33 FATE ids) to chat, datacenter-wide; mute all hunts.
Run ONLY while Sonar is disabled/unloaded in Dalamud: Sonar writes its in-memory config back on unload."""
import json, os, shutil, time

p = os.path.expanduser("~/.xlcore_cn/pluginConfigs/SonarPlugin.json")   # CN Mac XIVLauncher; adjust if different
shutil.copy(p, p + ".bak-" + time.strftime("%Y%m%d%H%M%S"))
d = json.load(open(p, encoding="utf-8-sig"))

BIG_FATES = (list(range(196, 208))          # 上古斗神——奥丁 (12 variants)
             + [505, 506]                   # 传说的魔兽 / 受伤的魔兽——贝希摩斯
             + list(range(902, 908))        # 长须豹女王 (雷兽/逆袭/幻影)
             + list(range(1103, 1109))      # 伊克西翁 1103-1105, 玉藻御前 1106-1108
             + [1431, 1432,                 # 灾厄的古塔尼亚 (准备决战/深海讨伐战)
                1464,                       # 激斗畏惧装甲之秘密武器
                1763,                       # 兽道诸神信仰：伪神降临
                1855,                       # 侵略兵器召回指令：破坏侵略兵器希
                1871,                       # 蛇王得酷热涅：荒野的死斗
                1922])                      # 亩鼠米卡：盛装巡游皆大欢喜
# Sonar.Enums.SonarJurisdiction: 0 Default 1 None 2 Instance 3 Zone 4 World 5 Datacenter 6 Region 7 Audience 8 All
NONE, DATACENTER = 1, 5

sc = d["SonarConfig"]
sc["LogLevel"] = 1                           # Sonar.Logging.SonarLogLevel: 1 Debug, 3 Warning (default)
for exp, ranks in sc["HuntConfig"]["Jurisdiction"].items():   # mute every hunt rank of every expansion
    if exp == "$type": continue
    for r in ["B", "A", "S", "SSMinion", "SS"]:
        ranks[r] = NONE
fc = sc["FateConfig"]
fc["DefaultJurisdiction"] = NONE                                # all other FATEs: off
fc["Jurisdiction"] = {"$type": fc["Jurisdiction"]["$type"], **{str(i): DATACENTER for i in BIG_FATES}}
d["SendFateToChat"] = BIG_FATES                                 # chat line with clickable map link
d["EnableFateChatReports"] = True
d["EnableGameChatReports"] = True
json.dump(d, open(p, "w", encoding="utf-8"), ensure_ascii=False, indent=2)
print("ok", len(BIG_FATES), "fate ids")
