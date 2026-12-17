import argparse,hashlib,importlib.util,json,os,shutil,subprocess,tempfile,zipfile,types
from pathlib import Path

BASE=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('v3',BASE/'v3_update.py');v3=importlib.util.module_from_spec(spec);spec.loader.exec_module(v3)
XDELTA=os.environ.get('XDELTA3_CLI', 'xdelta3')
original_download=v3.download;original_guard=v3.process_guard;original_replace=os.replace
groups=0;assertions=0
def check(x):
 global assertions
 assertions+=1
 if not x:raise AssertionError('Check failed')
def throws(fn,kind=Exception):
 global assertions
 assertions+=1
 try:fn()
 except kind:return
 raise AssertionError('Expected rejection')
def group(name,fn):
 global groups
 fn();groups+=1;print('PASS '+name,flush=True)

def fixture():
 d=Path(tempfile.mkdtemp(prefix='v3-fixture-',dir=BASE));root=d/'root';cache=d/'cache';stage=d/'stage'
 (root/'game').mkdir(parents=True);cache.mkdir();old=b'2026.10.06.0000.0000';new=b'2026.11.03.0000.0000'
 (root/'game/ffxivgame.ver').write_bytes(old)
 (root/'game/asset.bin').write_bytes(bytes(range(256))*2048)
 target=d/'target.bin';b=bytearray((root/'game/asset.bin').read_bytes());b[65536:65552]=b'changed-16-bytes!';target.write_bytes(b)
 entries=[]
 for rel,new_path in [('game/asset.bin',target),('game/ffxivgame.ver',d/'version.new')]:
  if rel.endswith('.ver'):new_path.write_bytes(new)
  delta=d/(new_path.name+'.delta')
  subprocess.run([str(XDELTA),'-e','-s',str(root/rel),str(new_path),str(delta)],check=True,capture_output=True)
  entries.append((rel,delta))
 archive=d/'input.zip';xml='<Root>'+''.join('<DeltaPathSubItem Key="'+rel.replace('/','\\')+'" Value="Pkg\\'+rel.replace('/','\\')+'.delta"/>'for rel,_ in entries)+'</Root>'
 with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED)as z:
  z.writestr('patch_delta_direct.dat',xml)
  for rel,delta in entries:z.write(delta,'Pkg\\'+rel.replace('/','\\')+'.delta')
 lst=d/'list.json';lst.write_text(json.dumps({'baseUrl':'https://ff14.jijiagames.com/test','fileList':[{'url':'input.zip','path':'input.zip','md5':v3.md5(archive),'size':str(archive.stat().st_size)}]}))
 remote={'areas':[{'id':'0','must':'0.0.0.31','min':'0.0.0.19'}],'baseUrl':'https://ff14.jijiagames.com/test','packages':[{'from':'0.0.0.0','to':'0.0.0.30','versionView':old.decode()},{'name':'test','from':'0.0.0.30','to':'0.0.0.31','versionView':new.decode(),'fileListUrl':'list.json','md5':v3.md5(lst)}]}
 (cache/'ver2.current.dat').write_text(json.dumps(remote));(cache/'client_all_files_list.dat').write_text('https://ff14.jijiagames.com/test|100001900|0.0.0.31\n'+'game\\asset.bin|'+str(target.stat().st_size)+'|'+v3.md5(target)+'\n')
 def local_download(url,out,expected_md5=None,expected_size=None,signed=False):
  src=lst if url.endswith('list.json') else target if expected_md5==v3.md5(target) else archive
  if expected_md5:check(v3.md5(src)==expected_md5.lower())
  shutil.copy2(src,out)
 v3.download=local_download;v3.process_guard=lambda:None
 args=argparse.Namespace(game_root=str(root),cache=str(cache),stage=str(stage),refresh=False,allow_full_fallback=False,execute=True)
 return d,root,stage,args

def roundtrip():
 d,root,stage,args=fixture()
 try:
  before={p.name:v3.md5(p)for p in(root/'game').iterdir()};v3.prepare(args)
  check(before=={p.name:v3.md5(p)for p in(root/'game').iterdir()});m=json.loads((stage/'manifest.json').read_text());check(m['status']=='prepared');check(all(a['verified']for a in m['files']));check(m['files'][0]['decode_statistics']['written_bytes']<m['files'][0]['expected_size'])
  order=[]
  def replace(src,dst):
   if '/prepared/' in str(src):order.append(Path(dst).name)
   return original_replace(src,dst)
  os.replace=replace
  try:v3.commit(args)
  finally:os.replace=original_replace
  check(order[-1]=='ffxivgame.ver');check((root/'game/ffxivgame.ver').read_text()=='2026.11.03.0000.0000');v3.rollback(args);check(before=={p.name:v3.md5(p)for p in(root/'game').iterdir()})
 finally:shutil.rmtree(d)

def rejects_changed(source):
 d,root,stage,args=fixture()
 try:
  v3.prepare(args);p=(root if source else stage/'prepared')/'game/asset.bin';p.write_bytes(b'changed');throws(lambda:v3.commit(args),RuntimeError);check((root/'game/ffxivgame.ver').read_text()=='2026.10.06.0000.0000')
 finally:shutil.rmtree(d)

def mid_commit_failure():
 d,root,stage,args=fixture()
 try:
  before={p.name:v3.md5(p)for p in(root/'game').iterdir()};v3.prepare(args)
  def replace(src,dst):
   if '/prepared/' in str(src) and Path(dst).name=='ffxivgame.ver':raise OSError('Injected commit failure')
   return original_replace(src,dst)
  os.replace=replace
  try:throws(lambda:v3.commit(args),OSError)
  finally:os.replace=original_replace
  check(before=={p.name:v3.md5(p)for p in(root/'game').iterdir()});check(json.loads((stage/'manifest.json').read_text())['status']=='rolled_back')
 finally:shutil.rmtree(d)

def safety():
 for path in ['game/../secret','../../secret','/etc/passwd','game/x:foo','game/./x','game/x\x00y']:throws(lambda:v3.relative(path),ValueError)
 d=Path(tempfile.mkdtemp(prefix='v3-symlink-',dir=BASE))
 try:
  (d/'game').mkdir();(d/'outside').write_bytes(b'x');(d/'game/link').symlink_to(d/'outside');throws(lambda:v3.checked_source(d,'game/link'),ValueError)
 finally:shutil.rmtree(d)
 args=argparse.Namespace(execute=False);throws(lambda:v3.commit(args),RuntimeError);throws(lambda:v3.rollback(args),RuntimeError)

def native_negative():
 d,root,stage,args=fixture()
 try:
  bad=d/'bad.delta';bad.write_bytes(b'corrupt');out=d/'bad-output';p=subprocess.run([str(BASE/'mac-vcdiff-cow'),str(root/'game/asset.bin'),str(bad),str(out),'99'],capture_output=True);check(p.returncode!=0);check(not out.exists())
  p=subprocess.run([str(BASE/'mac-vcdiff-cow'),str(root/'game/asset.bin'),str(bad),str(root/'game/asset.bin'),'99'],capture_output=True);check(p.returncode!=0);check((root/'game/asset.bin').stat().st_size==524288)
 finally:shutil.rmtree(d)

def process_negative():
 old=subprocess.check_output
 try:
  subprocess.check_output=lambda *a,**k:'555 ffxiv_dx11.exe ffxiv_dx11.exe\n'
  throws(original_guard,RuntimeError)
  subprocess.check_output=lambda *a,**k:'556 wine64 /wine/wine64 "Z:\\Game With Spaces\\ffxiv_dx11.exe"\n'
  throws(original_guard,RuntimeError)
 finally:subprocess.check_output=old

def fallback_on_wrong_output():
 d,root,stage,args=fixture();old_run=subprocess.run
 try:
  args.allow_full_fallback=True
  def run(command,*a,**k):
   if Path(command[0]).name=='mac-vcdiff-cow' and Path(command[1]).name=='asset.bin':
    v3.clone(Path(command[1]),Path(command[3]))
    return types.SimpleNamespace(returncode=0,stdout='{}',stderr='')
   return old_run(command,*a,**k)
  subprocess.run=run
  try:v3.prepare(args)
  finally:subprocess.run=old_run
  m=json.loads((stage/'manifest.json').read_text());check(m['status']=='prepared');check(m['full_file_fallbacks']==['game/asset.bin']);check(v3.md5(stage/'prepared/game/asset.bin')==v3.md5(d/'target.bin'));check((root/'game/ffxivgame.ver').read_text()=='2026.10.06.0000.0000')
 finally:shutil.rmtree(d)

group('APFS fixture prepare, verified commit, markers last, explicit rollback',roundtrip)
group('changed source refuses all commit mutation',lambda:rejects_changed(True))
group('tampered candidate refuses all commit mutation',lambda:rejects_changed(False))
group('mid-commit error restores every applied original',mid_commit_failure)
group('path traversal, symlink and explicit-action guards',safety)
group('native bad delta and source-output alias rejected safely',native_negative)
group('running game and Wine path with spaces blocked',process_negative)
group('successful native output with wrong target hash falls back before any game mutation',fallback_on_wrong_output)
print(json.dumps({'groups':groups,'assertions':assertions,'actual_fixture_apfs_transactions':True,'actual_game_files_modified':False},indent=2))
