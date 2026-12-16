from pathlib import Path
import hashlib,json,struct,zlib,shutil,subprocess
root=Path(__file__).resolve().parent
app=Path('/Applications/XIVLauncherCN.Core.app')
exe=app/'Contents/Resources/XIVLauncher.Core'
raw=exe.read_bytes()
assert hashlib.sha256(raw).hexdigest()=='0afbc2b05ba256e81fbcd3dda9e1d733f29185a3c32bbac4c20d920227c02b7e'
backup=root/'launcher-before-guard.app'
if not backup.exists():subprocess.run(['/usr/bin/ditto',str(app),str(backup)],check=True)
signature=bytes.fromhex('8b1202b96a612038727b930214d7a03213f5b9e6efae3318ee3b2dce24b36aae')
marker=raw.index(signature);offset=struct.unpack_from('<q',raw,marker-8)[0];pos=offset
def number(fmt):
 global pos
 result=struct.unpack_from(fmt,raw,pos);pos+=struct.calcsize(fmt);return result if len(result)>1 else result[0]
def string():
 global pos
 size=shift=0
 while True:
  v=raw[pos];pos+=1;size|=(v&127)<<shift;shift+=7
  if v<128:break
 result=raw[pos:pos+size].decode();pos+=size;return result
major,minor,count=number('<III');bundle_id=string();extra=raw[pos:pos+40];pos+=40;entries=[]
for _ in range(count):
 start,size,compressed=number('<qqq');kind=number('<B');name=string()
 data=raw[start:start+(compressed or size)]
 if compressed:data=zlib.decompress(data,-15)
 entries.append(dict(name=name,offset=start,size=size,compressed=compressed,type=kind,sha256=hashlib.sha256(data).hexdigest()))
 if name=='XIVLauncher.Common.dll':(root/'XIVLauncher.Common.before.dll').write_bytes(data)
(root/'bundle-before.json').write_text(json.dumps(dict(major=major,minor=minor,bundle_id=bundle_id,marker=marker,offset=offset,extra=extra.hex(),entries=entries),indent=2)+'\n')
print('Backed up current signed app and extracted current version-guard module.')
