import re,json,base64,gzip,sys,glob
def blocks(md):
    for m in re.finditer(r"```[a-zA-Z]*\n(.*?)```", md, re.S):
        yield m.group(1).strip()
    for m in re.finditer(r"(H4sI[A-Za-z0-9+/=]{40,})", md):
        yield m.group(1)
def decode(b):
    b=b.strip()
    if b.startswith("H4sI"):
        try: return json.loads(gzip.decompress(base64.b64decode(b)).decode("utf-8"))
        except Exception: return None
    if b.startswith("{"):
        try: return json.loads(b)
        except Exception: return None
    return None
out={}; src={}
for path,tag in [(sys.argv[1],"zh"),(sys.argv[2],"en")]:
    md=open(path,encoding="utf-8").read()
    # track section header for each block
    for b in blocks(md):
        r=decode(b)
        if not isinstance(r,dict) or "Waypoints" not in r: continue
        wps=r["Waypoints"]
        zones={w.get("ZoneID",0) for w in wps}
        key=r.get("Name","?")
        if key in out and tag=="en": key=key+" (EN)"
        if key in out: continue
        out[key]=r; src[key]=(tag,len(wps),sorted(zones))
for k,(t,n,z) in src.items(): print(t,n,z,k)
json.dump(list(out.values()),open(sys.argv[3],"w",encoding="utf-8"),ensure_ascii=False)
print(len(out))
