import csv, math, subprocess, sys, pathlib, plistlib
from candidate import make
def run(seq,p):
    msg=''.join('reset\n' if not r else ','.join(map(str,r))+'\n' for r in seq)
    data=subprocess.run(['Engine/.build/debug/OpenJoystickDriverKit',p],input=msg,text=True,capture_output=True,check=True).stdout
    return [tuple(map(float,r.split(','))) for r in data.splitlines()]
def inv(v):return math.copysign(1-.9*math.sqrt(max(0,1-abs(v)/32767.)),v) if abs(v)>1 else 0
def getdata():
    data=[]
    f=next(pathlib.Path('..').glob('stick-release-*/wine-axes.csv'))
    for row in list(csv.reader(open(f)))[2:]:
        t,x,y=map(int,row)
        if not data:t0=t
        data.append(((t-t0)/10000,inv(y),inv(x)))
    return data
def runs(data,base):
    start=None
    for i,(x,y,_) in enumerate(base):
        if -y>.9: start=i
        if abs(y)<.0001 and abs(x)<.0001 and start is not None:
            yield start,i
            start=None
def report(data,base,cand,verbose=False):
    for a,b in runs(data,base):
        c=b
        while c>a and abs(cand[c-1][1])<.0001 and abs(cand[c-1][0])<.0001:c-=1
        print(f'{a} {b} {data[b][0]-data[a][0]:.1f}ms -> {data[c][0]-data[a][0]:.1f}ms; saved {data[b][0]-data[c][0]:.1f}ms',end=' | ')
        if verbose:print(' '.join(f'{math.hypot(*data[i][1:]):.2f}'+('*' if cand[i][2] else '') for i in range(max(a-1,0),b+1)))
    print('changed samples:',sum(o!=n for o,n in zip(base,cand)))
if __name__=='__main__':
    data=getdata()
    base=run(data,'original.plist')
    for cut in [.23,.3,.36,.4,.45,.5]:
        print('cut',cut)
        plistlib.dump(make(cut),open('model.plist','wb'))
        cand=run(data,'model.plist')
        report(data,base,cand,cut==.3)
