import json,re,sys,os,glob
m=json.load(open(sys.argv[1],encoding="utf-8"))
for k in ["Sidebar","This","Next"]: m.pop(k,None)
keys=sorted(m,key=len,reverse=True)
UI=re.compile(r'ImGui\.|ImRaii\.|UICombo\.|HelpMarker|DrawSection|TextV\(|\[Description\(|: base\(|MenuItem|SetTooltip|ChatGui\.Print|TableSetupColumn')
SKIP=re.compile(r'Service\.Log|throw |j\["|\{ "|o\["|StartsWith')
root=sys.argv[2]; total=0
for f in glob.glob(os.path.join(root,"**","*.cs"),recursive=True):
    if "/IPC/" in f or "/obj/" in f or "/bin/" in f: continue
    lines=open(f,encoding="utf-8-sig").read().split("\n"); ch=0
    for i,l in enumerate(lines):
        if not UI.search(l) or SKIP.search(l): continue
        n=l
        for k in keys:
            pat=r'(\$?")'+re.escape(k)+r'(?=["#{\\])'
            n=re.sub(pat,lambda mm:mm.group(1)+m[k],n)
        if n!=l: lines[i]=n; ch+=1
    if ch:
        open(f,"w",encoding="utf-8").write("\n".join(lines)); total+=ch; print(ch,f)
print("lines changed",total)
