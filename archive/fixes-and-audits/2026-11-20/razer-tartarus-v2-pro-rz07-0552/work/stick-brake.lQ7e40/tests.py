from replay import *
from statistics import median
plain='original.plist'
quick='candidate.plist'
def test(series):
    data=[]
    for index,rows in enumerate(series):
        if index:data.append(None)
        data+=rows
    a=run(data,plain)
    b=run(data,quick)
    assert len(a)==len(b)==sum(map(len,series))
    out=[]
    for rows in series:
        out.append((a[:len(rows)],b[:len(rows)]))
        a,b=a[len(rows):],b[len(rows):]
    return out
def trace(deg,values,dt=4):
    return [(i*dt,math.cos(math.radians(deg))*v,math.sin(math.radians(deg))*v) for i,v in enumerate(values)]
cases=[]
for deg in range(0,360,15):
    cases+= [trace(deg,[n*.01 for n in range(101)]+[1.]*10+[0]),trace(deg,[0,.04,.08,.1,.11,.18,.31,.36,.39,.24,.13,0,.11,.13,.31,0]),trace(deg,[0,.4,.5,.76,1,.91,.83,.7,.57,.48,.4,.32,.15,0],90)]
for a,b in test(cases):
    assert a==b, next((i,o,n) for i,(o,n) in enumerate(zip(a,b)) if o!=n)
print('normal walking, full push, gradual reduction match baseline',sum(map(len,cases)),'samples')
cases=[]
for deg in range(0,360,15):
    cases.append(trace(deg,[0,1,.9,.65,.52,.40,.25,.16,0,-.2,-.51,-1,-.85,-.64,-.47,-.36,-.2,0,.22,.53,1,0]))
for a,b in test(cases):
    for i,(o,n) in enumerate(zip(a,b)):
        if i in (5,6,7,15,16):assert n==(0,0,1),(i,n)
        else:assert o==n,(i,o,n)
print('quick return, diagonals, reverse, push again after center OK',len(cases),'directions')
cases=[trace(0,[0,1,.9,.65,.51,.39,.3])+[(201,), (205,.301,0), (206,0,0)],trace(0,[0,1,.87,.59,.4,0,.2,0]),trace(0,[0,1,.86,.57,.34,.52,.62,.8,1,0])]
a,b=test(cases)[0]
assert b[-3][2]==0 and b[-2:]==a[-2:]
print('held after abrupt slowdown: layer expires, next sample restores analog')
for a,b in test(cases)[1:]:
    print('re-push without waiting',[(i,round(-j[1],2),int(j[2])) for i,j in enumerate(b)])
    assert b[-2:]==a[-2:]
data=getdata()
a=run(data,plain);b=run(data,quick)
assert len(data)==716
saved=[]
for start,end in runs(data,a):
    stop=next(i for i in range(start,end+1) if b[i][:2]==(0,0))
    assert stop<end
    assert all(b[i][:2]==(0,0) for i in range(stop,end+1))
    saved.append(data[end][0]-data[stop][0])
assert all((n==o or n==(0,0,1)) for n,o in zip(b,a))
assert len(saved)==5
report(data,a,b)
print('median saved',round(median(saved),2),'ms')
