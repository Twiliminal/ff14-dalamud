from pathlib import Path
import struct,json
p=Path('/Users/twiliminal/.xlcore_cn/logs/dalamud_appcrash_20261102_221000_877_448.dmp');d=p.read_bytes()
sig,ver,n,off,check,ts,flags=struct.unpack_from('<IIIIIIQ',d)
print('header',hex(sig),'streams',n,'directory',hex(off),'flags',hex(flags))
ranges=[]
for i in range(n):
 typ,size,rva=struct.unpack_from('<III',d,off+i*12)
 print('stream',typ,'size',size,'rva',hex(rva))
 if typ==5:
  count=struct.unpack_from('<I',d,rva)[0];print('memory ranges',count)
  for j in range(count):
   start,length,pos=struct.unpack_from('<QII',d,rva+4+j*16);ranges.append((start,length,pos))
 if typ==9:
  count,pos=struct.unpack_from('<QQ',d,rva)
  print('memory64 ranges',count)
  for j in range(count):
   start,length=struct.unpack_from('<QQ',d,rva+16+j*16);ranges.append((start,length,pos));pos+=length
 if typ==3:
  count=struct.unpack_from('<I',d,rva)[0];print('threads',count)
  for j in range(count):
   t=rva+4+j*48
   tid,suspend,priorityclass,priority,teb,stackstart,stacksize,stackrva,ctxsize,ctxrva=struct.unpack_from('<IIIIQQIIII',d,t)
   if tid==0x1c4: print('crashthread',hex(tid),'stack',hex(stackstart),hex(stacksize),'ctxrva',hex(ctxrva),'ctxsize',ctxsize)
   ranges.append((stackstart,stacksize,stackrva))
def read(addr,length):
 for start,size,rva in ranges:
  if start<=addr and addr+length<=start+size:return d[rva+addr-start:rva+addr-start+length]
 return None
for addr in [0xe2d7b640,0xe2d7c480,0x141137e00,0x11e950]:
 out=read(addr,256)
 print('READ',hex(addr),None if out is None else out.hex())
 if out and addr==0xe2d7b640:print('ADDON NAME',repr(out[8:40]))
for term in [b'CreditScroll',b'CreditPlayer',b'Credit\0',b'Talk\0']:
 positions=[];pos=0
 while True:
  pos=d.find(term,pos)
  if pos<0:break
  positions.append(pos);pos+=1
 print('TERM',repr(term),'matches',positions[:20])
