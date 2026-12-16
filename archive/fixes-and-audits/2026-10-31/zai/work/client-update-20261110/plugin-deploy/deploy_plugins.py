#!/usr/bin/env python3
"""Pinned, local three-plugin deployment. Default mode is a read-only plan.
Private backups and receipts stay in work/, outside all active plugin discovery paths.
"""
from pathlib import Path
import argparse,copy,fcntl,hashlib,json,os,shutil,stat,subprocess,tempfile,time,zipfile
ROOT=Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai')
WORK=ROOT/'work/client-update-20261110';BASE=Path('/Users/twiliminal/.xlcore_cn')
CONFIG=BASE/'dalamudConfig.json';GAME=Path('/Users/twiliminal/ff14/game')
GAME_VERSION='2026.11.03.0000.0000';EXE_SHA='52042b60631cf2c48851b3aaee36e9ec4fedd6d7f2c68f0e9a8c3befb0af9f98'
LOCAL_FIELDS=['WorkingPluginId','InstalledFromUrl','Disabled','Testing','ScheduledForDeletion','IsThirdParty','_Dip17Channel']
SPECS=[
 {'name':'AutoDuty','kind':'devPlugins','old':'0.0.0.352','new':'0.0.0.395','archive_sha':'255bf7299b033634fad9f3463f13de49fa3bb298680ea4ba6776dc9c8c6c1d80','old_main_sha':'e4b4ec65d8139f2a31f9b7559cd184743d2b4569c819c791c44a8c3e1d772e06',
  'overrides':{'Pictomancy.dll':(ROOT/'work/pictomancy-compat-20261110/patched/Pictomancy.dll','fffc1c9082d65911b35cbaff36c782b8da3ee6f2131a348acb3956ba40c96625')}},
 {'name':'Questionable','kind':'devPlugins','old':'15.756.3.2402','new':'15.756.3.6001','archive_sha':'3ede567245f33ac6f9b9176400c024b8ae56273cace330ce52c236e4d4d0b630','old_main_sha':'74ae8a9fa45a007944304f15e106c155b6efc6e5f19069c49c75512e0de94b7c',
  'overrides':{n:(WORK/'plugins/credits-update/patched'/n,h)for n,h in [('Questionable.dll','112d54b5fe0460cc4c41a85f21437c18d0dee0b2898169e42448ae1ed3604f0b'),('QuestionableCreditsGuard.dll','e62aad4adfcecaf38433d58183cedf5345af67129e3edeaea40d452f3fbca534'),('QuestionableCreditsGuard.deps.json','945aa4eac5af1fb23176da92ea39f9467f61365434a04e91c53cf76bc5d3c992')]}},
 {'name':'IINACT','kind':'installedPlugins','old':'2.10.3.11','new':'2.10.3.12','archive_sha':'ed2755399be83bc12a73cf71655115eeb3d785757647ccd62b3548ab6476e82f','old_main_sha':'feb574a9f59284c7a2c4aeaa798a77e29aa3037008c68c46c909d0bd1ce9fb0d',
  'overrides':{n:(WORK/'iinact-autoduty/IINACTActorCastFix12/patched'/n,h)for n,h in [('OverlayPlugin.Core.dll','740ff9bc027d15c4aef2de117898c5df9822aef7dcf2fa138b2c54cc07ba59ae'),('OverlayPlugin.Core.pdb','f26a5b26cbe82966a51e862bc7dd61774b91f052676f4c5981619594dc52a11a')]}}
]

def sha(path):
 h=hashlib.sha256()
 with Path(path).open('rb')as f:
  for b in iter(lambda:f.read(4*1024*1024),b''):h.update(b)
 return h.hexdigest()
def read(path):return json.loads(Path(path).read_text(encoding='utf-8-sig'))
def fsync_dir(path):
 fd=os.open(str(path),os.O_RDONLY)
 try:os.fsync(fd)
 finally:os.close(fd)
def write_json(path,data):
 path=Path(path);fd,name=tempfile.mkstemp(prefix=path.name+'.writing-',dir=path.parent);tmp=Path(name)
 try:
  with os.fdopen(fd,'w',encoding='utf-8')as f:json.dump(data,f,ensure_ascii=False,indent=2,allow_nan=False);f.write('\n');f.flush();os.fsync(f.fileno())
  os.replace(tmp,path);fsync_dir(path.parent)
 finally:tmp.unlink(missing_ok=True)
def ensure_tree(root):
 root=Path(root)
 if root.is_symlink()or not root.is_dir():raise RuntimeError('Expected non-symlink directory: '+str(root))
 result={}
 for p in sorted(root.rglob('*')):
  if p.is_symlink():raise RuntimeError('Symlink in plugin payload/backup: '+str(p))
  if p.is_file():
   if not stat.S_ISREG(p.stat().st_mode):raise RuntimeError('Non-regular payload entry')
   if '\\'in p.relative_to(root).as_posix():raise RuntimeError('Unnormalized Windows ZIP path')
   result[p.relative_to(root).as_posix()]=sha(p)
 return result
def author_payload_hashes(archive):
 expected={}
 with zipfile.ZipFile(archive)as z:
  if z.testzip()is not None:raise RuntimeError('Author archive CRC failure')
  for info in z.infolist():
   name=info.filename.replace('\\','/')
   rel=Path(name)
   if rel.is_absolute()or '..'in rel.parts or ':'in name:raise RuntimeError('Unsafe author archive path')
   if info.is_dir()or name.endswith('/'):continue
   if name.casefold()in {x.casefold()for x in expected}:raise RuntimeError('Duplicate author archive path')
   expected[rel.as_posix()]=hashlib.sha256(z.read(info)).hexdigest()
 return expected
def canonical(path):
 return path.replace('\\\\','/').replace('\\','/').removeprefix('Z:').rstrip('/').casefold()
def transform_config(original):
 changed=copy.deepcopy(original);replacements=[]
 locations=changed['DevPluginLoadLocations']['$values'];settings=changed['DevPluginSettings']
 for s in SPECS:
  if s['kind']!='devPlugins':continue
  old_main=BASE/s['kind']/s['name']/s['old']/(s['name']+'.dll')
  hits=[(i,x)for i,x in enumerate(locations)if canonical(x.get('Path',''))==canonical(str(old_main))]
  keys=[k for k in settings if not k.startswith('$')and canonical(k)==canonical(str(old_main))]
  if len(hits)!=1 or len(keys)!=1:raise RuntimeError('Expected exactly one old dev location/settings entry for '+s['name'])
  i,row=hits[0];old_path=row['Path'];new_path=old_path.replace(s['old'],s['new'])
  if old_path.count(s['old'])!=1 or canonical(new_path)!=canonical(str(old_main.parent.parent/s['new']/old_main.name)):raise RuntimeError('Ambiguous version-path replacement')
  old_key=keys[0];new_key=old_key.replace(s['old'],s['new'])
  if new_key in settings:raise RuntimeError('New dev settings key already exists')
  row['Path']=new_path
  changed['DevPluginSettings']={new_key if k==old_key else k:v for k,v in changed['DevPluginSettings'].items()}
  settings=changed['DevPluginSettings'];replacements.append({'plugin':s['name'],'index':i,'old_path':old_path,'new_path':new_path,'old_key':old_key,'new_key':new_key})
 # Reversing only the four allowed path edits must reproduce the entire original object.
 verify=copy.deepcopy(changed)
 for r in replacements:
  verify['DevPluginLoadLocations']['$values'][r['index']]['Path']=r['old_path']
  verify['DevPluginSettings']={r['old_key']if k==r['new_key']else k:v for k,v in verify['DevPluginSettings'].items()}
 if verify!=original:raise RuntimeError('Unexpected profile/GUID/settings change')
 return changed,replacements

def game_ready():
 version=(GAME/'ffxivgame.ver').read_text().strip()
 exe=sha(GAME/'ffxiv_dx11.exe')
 if version!=GAME_VERSION or exe!=EXE_SHA:raise RuntimeError('New credits guard requires the verified new game version and exact EXE SHA')
def process_guard():
 names={'ffxiv_dx11.exe','ffxiv.exe','ffxivboot.exe','ffxivrepair.exe','launcherupdater.exe'};blocked=[]
 for line in subprocess.check_output(['/bin/ps','-A','-o','pid=,comm=,args='],text=True).splitlines():
  a=line.strip().split(None,2)
  if len(a)<2 or int(a[0])==os.getpid():continue
  comm=Path(a[1]).name.lower()
  if comm in names or(comm.startswith(('wine','wineserver'))and len(a)>2 and any(Path(w.strip('\"').replace('\\','/')).name.lower()in names for w in a[2].split())):blocked.append(int(a[0]))
 if blocked:raise RuntimeError('Game/official updater is running; no plugin/config write allowed: '+str(blocked))
def protected_data():
 files={}
 for p in(BASE/'pluginConfigs').rglob('*'):
  if p.is_file()and(p.suffix.lower()=='.json'or '/AutoDuty/paths/'in str(p)or '/Questionable/PathData/'in str(p)):
   if p.is_symlink():continue
   files[str(p)]=sha(p)
 return files

def prepare_plan():
 raw=CONFIG.read_bytes();original=json.loads(raw.decode('utf-8-sig'));changed,replacements=transform_config(original)
 plans=[]
 for s in SPECS:
  old=BASE/s['kind']/s['name']/s['old'];new=BASE/s['kind']/s['name']/s['new'];source=WORK/'plugins/candidates'/s['name']/'payload'
  if sha(source.parent/'release.zip')!=s['archive_sha']:raise RuntimeError('Author archive fingerprint changed')
  payload=ensure_tree(source)
  if payload!=author_payload_hashes(source.parent/'release.zip'):raise RuntimeError('Extracted payload differs from pinned author archive')
  oldfiles=ensure_tree(old);manifest=read(source/(s['name']+'.json'));local=read(old/(s['name']+'.json'))
  if str(manifest.get('AssemblyVersion'))!=s['new']or int(manifest.get('DalamudApiLevel'))!=15 or manifest.get('InternalName')!=s['name']:raise RuntimeError('Candidate manifest mismatch')
  if s['old_main_sha']and oldfiles[s['name']+'.dll']!=s['old_main_sha']:raise RuntimeError('Audited old plugin changed')
  for rel,(src,expected)in s['overrides'].items():
   if src.is_symlink()or not src.is_file()or sha(src)!=expected:raise RuntimeError('Verified override changed: '+rel)
  for k in LOCAL_FIELDS:
   if k in local:manifest[k]=local[k]
  if manifest.get('WorkingPluginId')!=local.get('WorkingPluginId')or manifest.get('InstalledFromUrl')!=local.get('InstalledFromUrl'):raise RuntimeError('Local install identity lost')
  if s['name']=='Questionable'and 'Questionable.deps.json'in payload:raise RuntimeError('Unexpected host deps model')
  plans.append({'spec':s,'old':old,'new':new,'source':source,'payload_hashes':payload,'old_hashes':oldfiles,'manifest':manifest})
 return raw,changed,replacements,plans

def show_plan():
 raw,changed,replacements,plans=prepare_plan()
 return {'mode':'read-only plan','execute_requires_game_version':GAME_VERSION,'execute_requires_exe_sha256':EXE_SHA,'current_dalamud_config_sha256':hashlib.sha256(raw).hexdigest(),'changed_semantic_config_locations':['DevPluginLoadLocations.Path x2','DevPluginSettings path keys x2'],'all_other_configuration_and_profile_guids_unchanged':True,'installed_plugin_profiles_not_edited':True,'plugin_configs_routes_will_not_be_written':True,'private_backup_parent':str(WORK/'private-plugin-backups'),'plugins':[{'name':p['spec']['name'],'from':p['spec']['old'],'to':p['spec']['new'],'source':str(p['source']),'target':str(p['new']),'target_already_exists':p['new'].exists(),'author_payload_files':len(p['payload_hashes']),'old_backup_files':len(p['old_hashes']),'override_hashes':{rel:h for rel,(_,h)in p['spec']['overrides'].items()},'working_plugin_id_preserved':True,'installed_source_preserved':True}for p in plans]}

def execute(expected_config_sha=None):
 game_ready();process_guard();raw,changed,replacements,plans=prepare_plan()
 if expected_config_sha and hashlib.sha256(raw).hexdigest()!=expected_config_sha:raise RuntimeError('Config changed since reviewed plan')
 if any(p['new'].exists()or p['new'].is_symlink()for p in plans):raise RuntimeError('A new-version directory already exists; inspect transaction before retry')
 data_before=protected_data();newraw=(b'\xef\xbb\xbf'if raw.startswith(b'\xef\xbb\xbf')else b'')+(json.dumps(changed,ensure_ascii=False,indent=2,allow_nan=False)+'\n').encode()
 need=sum(p.stat().st_size for plan in plans for directory in [plan['old'],plan['source']]for p in directory.rglob('*')if p.is_file())+256*1024*1024
 if shutil.disk_usage(BASE).free<need:raise RuntimeError('Insufficient space for complete original backups, candidates and reserve')
 backup_parent=WORK/'private-plugin-backups';backup_parent.mkdir(exist_ok=True);os.chmod(backup_parent,0o700)
 tx=backup_parent/(time.strftime('%Y%m%d_%H%M%S')+'_'+str(os.getpid()));tx.mkdir(mode=0o700)
 if tx.is_relative_to(BASE):raise RuntimeError('Backup must remain outside active plugin discovery')
 shutil.copy2(CONFIG,tx/'dalamudConfig.original.json');(tx/'protected-config-route-hashes.private.json').write_text(json.dumps(data_before,ensure_ascii=False,indent=2)+'\n')
 receipt={'status':'preparing','transaction':str(tx),'game_version':GAME_VERSION,'exe_sha256':EXE_SHA,'config_original_sha256':hashlib.sha256(raw).hexdigest(),'config_proposed_sha256':hashlib.sha256(newraw).hexdigest(),'installed_dirs':[],'config_written':False,'plugin_configs_written':False,'plans':[]}
 for p in plans:
  n=p['spec']['name'];shutil.copytree(p['old'],tx/'originals'/n)
  if ensure_tree(tx/'originals'/n)!=p['old_hashes']:raise RuntimeError('Original folder backup failed')
  stage=tx/'staged'/n;shutil.copytree(p['source'],stage)
  for rel,(src,_)in p['spec']['overrides'].items():shutil.copy2(src,stage/rel)
  (stage/(n+'.json')).write_text(json.dumps(p['manifest'],ensure_ascii=False,indent=2)+'\n')
  expected=ensure_tree(stage);p['staged']=stage;p['expected']=expected
  if stage.stat().st_dev!=p['new'].parent.stat().st_dev:raise RuntimeError('Atomic directory install requires same filesystem')
  receipt['plans'].append({'name':n,'old_dir':str(p['old']),'new_dir':str(p['new']),'original_hashes':p['old_hashes'],'expected_hashes':expected})
 (tx/'dalamudConfig.proposed.json').write_bytes(newraw);receipt['status']='prepared';write_json(tx/'receipt.private.json',receipt)
 if CONFIG.read_bytes()!=raw or protected_data()!=data_before:raise RuntimeError('Configuration/routes changed during preparation; no active plugin file changed')
 for p in plans:
  if ensure_tree(p['old'])!=p['old_hashes']:raise RuntimeError('Old plugin changed during preparation')
 try:
  for p in plans:
   game_ready();process_guard()
   if p['new'].exists()or p['new'].is_symlink():raise RuntimeError('Target directory appeared during preparation')
   receipt['status']='installing';receipt['inflight']=str(p['new']);write_json(tx/'receipt.private.json',receipt)
   os.rename(p['staged'],p['new']);fsync_dir(p['new'].parent)
   receipt['installed_dirs'].append(str(p['new']));receipt.pop('inflight',None);write_json(tx/'receipt.private.json',receipt)
   if ensure_tree(p['new'])!=p['expected']:raise RuntimeError('Installed folder integrity mismatch')
  process_guard()
  if CONFIG.read_bytes()!=raw:raise RuntimeError('Dalamud config was changed concurrently')
  receipt['inflight']='dalamudConfig.json';write_json(tx/'receipt.private.json',receipt)
  temp=CONFIG.with_name(CONFIG.name+'.codex-plugins-'+str(os.getpid()))
  fd=os.open(str(temp),os.O_CREAT|os.O_EXCL|os.O_WRONLY|os.O_NOFOLLOW,stat.S_IMODE(CONFIG.stat().st_mode))
  try:
   with os.fdopen(fd,'wb')as f:f.write(newraw);f.flush();os.fsync(f.fileno())
   os.replace(temp,CONFIG);fsync_dir(CONFIG.parent)
  finally:temp.unlink(missing_ok=True)
  receipt['config_written']=True;receipt.pop('inflight',None);write_json(tx/'receipt.private.json',receipt)
  if CONFIG.read_bytes()!=newraw or protected_data()!=data_before:raise RuntimeError('Post-install config or route verification failed')
 except BaseException:
  # Never rewrite files beneath a running game. Leave a private recovery receipt instead.
  try:process_guard()
  except RuntimeError:
   receipt['status']='interrupted_game_started';write_json(tx/'receipt.private.json',receipt);raise
  current=CONFIG.read_bytes()
  if current not in(raw,newraw):
   receipt['status']='recovery_blocked_unknown_config';write_json(tx/'receipt.private.json',receipt);raise RuntimeError('Concurrent config change prevents safe rollback')
  for p in plans:
   if p['new'].exists()and(p['new'].is_symlink()or ensure_tree(p['new'])!=p['expected']):
    receipt['status']='recovery_blocked_unknown_new_directory';write_json(tx/'receipt.private.json',receipt);raise RuntimeError('Unknown new-version content prevents safe rollback')
  receipt['status']='rolling_back';write_json(tx/'receipt.private.json',receipt)
  if current==newraw:
   tmp=CONFIG.with_name(CONFIG.name+'.codex-plugins-restore-'+str(os.getpid()));shutil.copy2(tx/'dalamudConfig.original.json',tmp);os.replace(tmp,CONFIG);fsync_dir(CONFIG.parent)
  for p in reversed(plans):
   if p['new'].exists():
    if p['new'].is_symlink()or ensure_tree(p['new'])!=p['expected']:raise RuntimeError('Unknown new-version content prevents retirement rollback')
    retired=tx/'retired-candidates'/p['spec']['name'];retired.parent.mkdir(exist_ok=True);os.rename(p['new'],retired);fsync_dir(p['new'].parent)
  receipt['status']='rolled_back';write_json(tx/'receipt.private.json',receipt);raise
 receipt['status']='committed';receipt['existing_profiles_guids_preserved']=True;receipt['configuration_and_routes_unchanged']=True;write_json(tx/'receipt.private.json',receipt)
 print(json.dumps({'status':'committed','private_receipt':str(tx/'receipt.private.json'),'plugins':[p['spec']['name']+' '+p['spec']['new']for p in plans],'config_path_edits':4,'configuration_and_routes_unchanged':True,'plugin_enable_states_preserved':True,'post_login_loading_verified':False},ensure_ascii=False,indent=2))

def main():
 p=argparse.ArgumentParser();p.add_argument('--plan',action='store_true');p.add_argument('--execute',action='store_true');p.add_argument('--expect-config-sha');a=p.parse_args()
 if not a.execute:print(json.dumps(show_plan(),ensure_ascii=False,indent=2));return
 if a.plan:raise RuntimeError('Choose plan or execute')
 lock=BASE/'.codex-three-plugin-update.lock';fd=os.open(str(lock),os.O_CREAT|os.O_RDWR|os.O_NOFOLLOW,0o600)
 try:
  if not stat.S_ISREG(os.fstat(fd).st_mode)or os.fstat(fd).st_uid!=os.getuid():raise RuntimeError('Unsafe deployment lock')
  fcntl.flock(fd,fcntl.LOCK_EX|fcntl.LOCK_NB);execute(a.expect_config_sha)
 finally:os.close(fd)
if __name__=='__main__':main()
