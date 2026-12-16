#!/usr/bin/env python3
"""Rebuild Gathering/Data/IslandRoutes.json and IslandNodes.json from the public Visland wiki.
Usage: git clone --depth 1 https://github.com/awgil/ffxiv_visland.wiki.git wiki
       python3 build_island_data.py wiki <path-to>/ffxiv_visland/Gathering/Data"""
import base64, glob, gzip, json, os, re, sys

wiki, outdir = sys.argv[1], sys.argv[2]
zh_md = glob.glob(os.path.join(wiki, "Island*Simplified-Chinese*.md"))[0]
en_md = os.path.join(wiki, "Island-Sanctuary-Routes.md")

def blocks(md):
    for m in re.finditer(r"```[a-zA-Z]*\n(.*?)```", md, re.S): yield m.group(1).strip()
    for m in re.finditer(r"(H4sI[A-Za-z0-9+/=]{40,})", md): yield m.group(1)

def decode(b):
    try:
        if b.startswith("H4sI"): return json.loads(gzip.decompress(base64.b64decode(b)).decode("utf-8"))
        if b.startswith("{"): return json.loads(b)
    except Exception: pass
    return None

raw, names = [], set()
for path, tag in [(zh_md, "zh"), (en_md, "en")]:
    for b in blocks(open(path, encoding="utf-8").read()):
        r = decode(b)
        if not isinstance(r, dict) or "Waypoints" not in r: continue
        key = r.get("Name", "?")
        if key in names and tag == "en": key += " (EN)"
        if key in names: continue
        names.add(key); raw.append(r)

T = {"Clay":"黏土","Sand":"砂砾","Quartz":"石英","Iron Ore":"铁矿","Iron":"铁矿","Cabbage Seed":"海岛甘蓝的种子","Pumpkin Seed":"海岛南瓜的种子",
     "Popoto":"海岛新薯的芽块","Parsnip Seed":"海岛高山萝卜的种子","Sugarcane":"甘蔗","Sugar":"甘蔗","Vine":"藤蔓","Tinsand":"锡砂","Linestome":"石灰岩",
     "Limestone":"石灰岩","Marble":"大理石","Stone":"石材","Apple":"苹果","Beehive":"蜂巢","Branch":"小树枝","Log":"原木","Resin":"天然树脂","Opal":"木化石",
     "Sap":"树液","Coconut":"椰子","Palm Log":"棕榈原木","Palm Leaf":"棕榈叶","Leucogranite":"花岗岩","Copper":"铜矿","Mythril":"灵银矿","Cotton":"棉花",
     "Hemp":"麻","Multicolored Isleblooms":"色彩缤纷的花","Clam":"双壳贝","Islefish":"海水鱼","Laver":"球藻","Squid":"乌贼","Jellyfish":"水母","Coral":"珊瑚",
     "Rocksalt":"岩盐","Coal":"石炭","Shale":"堆积岩","Glimshroom":"灯火茸","Effervescent Water":"发泡水","Crystal Cluster":"水晶层(簇)","Crystal":"水晶层",
     "Hawk Sand":"鹰眼砂","Gold":"金矿","Yellow Copper":"黄铜矿","Spectrine":"幻影石","Garden":"菜园"}

def tr(name):
    tag = ""
    m = re.search(r"\s*\[(.*?)\]", name)
    if m:
        tag = {"Ground XP Route": " [地面经验路线]", "Flying XP Route": " [飞行经验路线]"}.get(m.group(1), " [" + m.group(1) + "]")
        name = name[:m.start()]
    return "/".join(T.get(p.strip(), p.strip()) for p in name.split("/")) + tag

def sig(r):
    p = r["Waypoints"][0]["Position"]; return (round(p["X"], 1), round(p["Z"], 1), len(r["Waypoints"]))

out, seen = [], set()
for r in raw:
    if sig(r) in seen: continue          # same route published on both pages
    seen.add(sig(r))
    zh = bool(re.search(r"[一-鿿]", r["Name"])) or r["Name"] == "Garden"
    r = dict(r)
    if not zh: r["Name"] = tr(r["Name"]) + "（英文wiki）"
    elif r["Name"] == "Garden": r["Name"] = "菜园 Garden（浇水/收获）"
    r["Group"] = "无人岛·中文wiki路线" if zh else "无人岛·英文wiki路线"
    for w in r["Waypoints"]: w["IsPhantom"] = False
    out.append(r)
json.dump(out, open(os.path.join(outdir, "IslandRoutes.json"), "w", encoding="utf-8"), ensure_ascii=False)

# gathering-node database used by the island guide (only interactable island nodes, BaseId 2012985)
nodes = {}
for r in out:
    for w in r["Waypoints"]:
        if w.get("InteractWithOID") != 2012985 or not w.get("InteractWithName"): continue
        p = w.get("InteractWithPosition") or w["Position"]
        if not p or (p["X"] == 0 and p["Z"] == 0): p = w["Position"]
        nodes.setdefault((round(p["X"]), round(p["Y"]), round(p["Z"])), {"X": p["X"], "Y": p["Y"], "Z": p["Z"], "T": w["InteractWithName"]})
json.dump(list(nodes.values()), open(os.path.join(outdir, "IslandNodes.json"), "w"), ensure_ascii=False)
print(f"routes: {len(out)}, nodes: {len(nodes)}")
