from pathlib import Path
import plistlib, uuid, copy, sys
def uid(s):return str(uuid.uuid5(uuid.NAMESPACE_DNS,'tartarus.v2pro.'+s)).upper()
def zone(lo,hi,stick="Right"):return dict(type="StickRegion",stick=stick,innerRadius=float(lo),outerRadius=float(hi),hysteresis=0.)
def make(cut=.36,mid=.65,top=.96):
    p=plistlib.load(open("original.plist","rb"))
    a=zone(mid,top)
    m=zone(cut,mid)
    b=zone(.00001,cut)
    layer=uid('brake')
    off=dict(type="LayerSet",layer=layer,mode="Off")
    on=dict(off,mode="On")
    axes=copy.deepcopy(p["bindings"])
    for binding in axes:
        binding["id"]=uid(binding["source"]["axis"])
        binding["axisTuning"]["deadzone"]=round(.1+.9*cut,5)
    p["layers"]=[dict(id=layer,name="快速回中",activationMode="Hold",activator=zone(.99,1,"Left"),bindings=axes,chords=[],sequences=[])]
    p["sequences"]=[dict(id=uid("release"),windowMs=200.,sources=[a,m,b],destination=on)]
    p["bindings"].append(dict(id=uid("resume"),source=b,destination=off,longHold=dict(durationMs=170.,destination=off)))
    return p
if __name__=='__main__':plistlib.dump(make(*map(float,sys.argv[1:])),open('candidate.plist','wb'))
