#!/usr/bin/env python3
"""Sonar: 大型 FATE 全大区+全服播报、带声音；狩猎全部静音。只能在 Sonar 关闭时运行。"""
import json, os, shutil, time

p = os.path.expanduser("~/.xlcore_cn/pluginConfigs/SonarPlugin.json")
shutil.copy(p, p + ".bak-" + time.strftime("%Y%m%d%H%M%S"))
d = json.load(open(p, encoding="utf-8-sig"))

# 所有"世界BOSS标记"的 FATE（游戏 Fate 表 Unknown8=True）都在这里，含版本更新后新增的
BIG = ([196,197,198,199,200,201,202,203,204,205,206,207]   # 奥丁
     + [505,506]                                           # 贝希摩斯
     + [649,650]                                           # 水生动物/暴食怪鸟
     + list(range(651,659))                                # 雷光降世 4 组
     + list(range(680,691))                                # 黑色恶魔
     + list(range(902,908))                                # 长须豹女王
     + list(range(1103,1109))                              # 伊克西翁 / 玉藻御前
     + [1431,1432,1464,1763,1855,1871,1922]                # 古塔尼亚/畏惧装甲/伪神/侵略兵器/蛇王/亩鼠
     + [1330,1349,1350,1667,1710,1711,1856,1857]           # 节日类（一般不出现）
     + list(range(2042,2046)))                             # 特别露天公演

# SonarJurisdiction: 0 Default 1 None 2 Instance 3 Zone 4 World 5 Datacenter 6 Region 7 Audience 8 All
NONE, ALL = 1, 8

sc = d["SonarConfig"]
sc["LogLevel"] = 1
for exp, ranks in sc["HuntConfig"]["Jurisdiction"].items():
    if exp == "$type": continue
    for r in ["B","A","S","SSMinion","SS"]:
        ranks[r] = NONE
sc["HuntConfig"]["TrackAll"] = True

fc = sc["FateConfig"]
fc["DefaultJurisdiction"] = NONE
fc["Jurisdiction"] = {"$type": fc["Jurisdiction"]["$type"], **{str(i): ALL for i in BIG}}
fc["TrackAll"] = True

sc["Contribute"]["ReceiveJurisdiction"] = ALL   # 别的服务器/大区的也收
d["SendFateToChat"] = BIG                        # 聊天播报
d["SendFateToSound"] = BIG                       # 声音提醒
d["SoundFileFatesConfig"] = {"$type": "SonarPlugin.Sounds.SoundConfig, SonarPlugin", "Enabled": True, "Sound": "Notification"}
d["EnableFateChatReports"] = True
d["EnableGameChatReports"] = True
d["DisableChatInDuty"] = False                   # 副本里也播（平时在打本最容易错过）

json.dump(d, open(p, "w", encoding="utf-8"), ensure_ascii=False, indent=2)
print(f"ok: {len(BIG)} 个 FATE，范围=全部，带声音")
