from pathlib import Path
import hashlib,json,struct,zlib,subprocess,shutil,plistlib,os,tempfile

ROOT=Path(__file__).resolve().parent
SOURCE=ROOT/'launcher-before-guard.app'
CANDIDATE=ROOT/'XIVLauncherCN.Core.hidden-render.candidate.app'
RES=Path('Contents/Resources')
CORE=ROOT/'XIVLauncher.Core.hidden-render-guard.dll'
UPDATER=ROOT.parent.parent/'client-update-20261110/launcher/portable-v3'
HASH=lambda data:hashlib.sha256(data).hexdigest()
assert HASH(CORE.read_bytes())=='972a1b31e340bad237eee1acdf22f455922efecb4ac9f3030e508fc1099bdf6c'
assert HASH((SOURCE/RES/'XIVLauncher.Core').read_bytes())=='0afbc2b05ba256e81fbcd3dda9e1d733f29185a3c32bbac4c20d920227c02b7e'
if CANDIDATE.exists():raise RuntimeError('Candidate directory already exists; do not overwrite an audited candidate')
subprocess.run(['/usr/bin/ditto',str(SOURCE),str(CANDIDATE)],check=True)
exe=CANDIDATE/RES/'XIVLauncher.Core'
ent=ROOT/'candidate-entitlements.plist'
p=subprocess.run(['/usr/bin/codesign','-d','--entitlements',':-',str(SOURCE/RES/'XIVLauncher.Core')],capture_output=True,check=True)
ent.write_bytes(p.stdout);plistlib.loads(ent.read_bytes())
subprocess.run(['/usr/bin/codesign','--remove-signature',str(exe)],check=True)
b=bytearray(exe.read_bytes());manifest=json.loads((ROOT/'bundle-before.json').read_text())
while len(b)%16:b.append(0)
for entry in manifest['entries']:
    if entry['name']=='XIVLauncher.Core.dll':entry.update(offset=len(b),size=CORE.stat().st_size,compressed=0)
b.extend(CORE.read_bytes())
def string(value):
    data=value.encode();n=len(data);out=bytearray()
    while n>=128:out.append((n&127)|128);n>>=7
    out.append(n);return out+data
header_position=len(b)
header=bytearray(struct.pack('<III',manifest['major'],manifest['minor'],len(manifest['entries'])))+string(manifest['bundle_id']+'-hiddenrender1')+bytes.fromhex(manifest['extra'])
for e in manifest['entries']:header+=struct.pack('<qqqB',e['offset'],e['size'],e['compressed'],e['type'])+string(e['name'])
b.extend(header);struct.pack_into('<q',b,manifest['marker']-8,header_position)
position=32
for _ in range(struct.unpack_from('<I',b,16)[0]):
    command,size=struct.unpack_from('<II',b,position)
    if command==0x19 and b[position+8:position+24].rstrip(b'\0')==b'__LINKEDIT':
        fileoff=struct.unpack_from('<Q',b,position+40)[0];filesize=len(b)-fileoff
        struct.pack_into('<Q',b,position+48,filesize);struct.pack_into('<Q',b,position+32,(filesize+4095)&~4095)
    position+=size
exe.write_bytes(b)
destination=CANDIDATE/RES/'MacV3Updater';destination.mkdir(exist_ok=True)
for name in ['v3_update.py','mac-vcdiff-cow','LICENSE.updater.txt','LICENSE.xdelta3.txt']:
    shutil.copy2(UPDATER/name,destination/name)
os.chmod(destination/'mac-vcdiff-cow',0o755)
subprocess.run(['/usr/bin/codesign','--verify','--strict',str(destination/'mac-vcdiff-cow')],check=True)
subprocess.run(['/usr/bin/codesign','--force','--sign','-','--entitlements',str(ent),str(exe)],check=True)
subprocess.run(['/usr/bin/codesign','--force','--sign','-',str(CANDIDATE)],check=True)
subprocess.run(['/usr/bin/codesign','--verify','--deep','--strict','--verbose=2',str(CANDIDATE)],check=True)

# Parse the actual signed candidate again; never trust only the builder's metadata.
raw=exe.read_bytes();marker=raw.index(bytes.fromhex('8b1202b96a612038727b930214d7a03213f5b9e6efae3318ee3b2dce24b36aae'));pos=struct.unpack_from('<q',raw,marker-8)[0]
def number(fmt):
    global pos
    value=struct.unpack_from(fmt,raw,pos);pos+=struct.calcsize(fmt);return value if len(value)>1 else value[0]
def read_string():
    global pos
    n=shift=0
    while True:
        v=raw[pos];pos+=1;n|=(v&127)<<shift;shift+=7
        if v<128:break
    text=raw[pos:pos+n].decode();pos+=n;return text
major,minor,count=number('<III');bundle_id=read_string();extra=raw[pos:pos+40];pos+=40;entries=[]
for _ in range(count):
    start,size,compressed=number('<qqq');kind=number('<B');name=read_string();data=raw[start:start+(compressed or size)]
    if compressed:data=zlib.decompress(data,-15)
    entries.append(dict(name=name,size=size,compressed=compressed,type=kind,sha256=HASH(data)))
before={e['name']:e for e in json.loads((ROOT/'bundle-before.json').read_text())['entries']};after={e['name']:e for e in entries}
assert before.keys()==after.keys()
changed=[name for name in before if before[name]['sha256']!=after[name]['sha256']]
assert changed==['XIVLauncher.Core.dll'];assert after[changed[0]]['sha256']==HASH(CORE.read_bytes())
launch_entry='Contents/MacOS/XIVLauncherCN.Core'
excluded={str(RES/'XIVLauncher.Core'),'Contents/_CodeSignature/CodeResources',launch_entry}
unchanged=[]
for path in SOURCE.rglob('*'):
    if not path.is_file():continue
    relative=str(path.relative_to(SOURCE))
    if relative in excluded:continue
    assert HASH(path.read_bytes())==HASH((CANDIDATE/relative).read_bytes()),relative
    unchanged.append(relative)
with tempfile.TemporaryDirectory(prefix='v3-signature-check-') as temporary:
    normalized=[]
    for index,app in enumerate([SOURCE,CANDIDATE]):
        path=Path(temporary)/str(index);shutil.copy2(app/launch_entry,path)
        subprocess.run(['/usr/bin/codesign','--remove-signature',str(path)],check=True,capture_output=True)
        normalized.append(HASH(path.read_bytes()))
    assert normalized[0]==normalized[1], 'The launcher entry changed beyond its code signature'
after_ent=subprocess.run(['/usr/bin/codesign','-d','--entitlements',':-',str(exe)],capture_output=True,check=True).stdout
assert plistlib.loads(after_ent)==plistlib.loads(ent.read_bytes())
report={'candidate':str(CANDIDATE),'exe_sha256':HASH(exe.read_bytes()),'core_sha256':HASH(CORE.read_bytes()),'bundle_entry_count':count,'changed_bundle_entries':changed,'unchanged_other_bundle_entries':count-1,'unchanged_original_external_files':unchanged,'outer_launcher_signature_only_change':{'path':launch_entry,'unsigned_sha256':normalized[0]},'updater_resources_sha256':{p.name:HASH(p.read_bytes())for p in destination.iterdir()},'entitlements_preserved':True,'codesign_deep_strict_passed':True,'live_application_installed':False,'game_login_attempted':False}
(ROOT/'signed-candidate-report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(report,ensure_ascii=False,indent=2))
