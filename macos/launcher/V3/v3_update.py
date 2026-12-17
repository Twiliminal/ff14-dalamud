#!/usr/bin/env python3
"""Narrow macOS V3 updater: public official metadata, checked APFS staging, explicit commit.

Protocol/plan/signing/target-file fallback are adapted from the pinned Soil GamePatchV3
implementation. Native VCDIFF uses its vendored xdelta3, with APFS clone/changed-block output.
No account, launcher, Dalamud, Wine, or network settings are read or changed.
"""
import argparse, collections, ctypes, fcntl, hashlib, json, os, re, shutil, stat
from contextlib import contextmanager
import subprocess, sys, time, urllib.parse, zipfile
from pathlib import Path, PurePosixPath
import xml.etree.ElementTree as ET

OFFICIAL = 'https://v3launcher.jijiagames.com/v3launcher/build/'
VER_URL = OFFICIAL+'ver2data/100001900/8847/-1/ver2.dat'
ALL_URL = OFFICIAL+'100001900/8847/client-all-files-list/client_all_files_list.dat'
CDN_KEY = os.environ.get("FF14_V3_CDN_KEY")
SOURCE_COMMIT = '7cc06565d3bdc7f693b82223ccef7e9d0976626b'
RESERVE = 512*1024*1024

def md5(path):
    h=hashlib.md5()
    with Path(path).open('rb') as f:
        for b in iter(lambda:f.read(4*1024*1024),b''):h.update(b)
    return h.hexdigest()

def sha256(path):
    h=hashlib.sha256()
    with Path(path).open('rb') as f:
        for b in iter(lambda:f.read(4*1024*1024),b''):h.update(b)
    return h.hexdigest()

def fsync_dir(path):
    fd=os.open(str(path),os.O_RDONLY|os.O_DIRECTORY)
    try:os.fsync(fd)
    finally:os.close(fd)

def write_json(path,value):
    path=Path(path);path.parent.mkdir(parents=True,exist_ok=True)
    temp=path.with_name(path.name+'.writing')
    with temp.open('w') as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n');f.flush();os.fsync(f.fileno())
    os.replace(temp,path)
    fsync_dir(path.parent)

def relative(path):
    text=path.replace('\\','/').lstrip('/')
    p=PurePosixPath(text)
    if not text or text.endswith('/') or any(x in ('..','.') for x in text.split('/')) or ':' in text or '\x00' in text:
        raise ValueError('Unsafe patch path: '+path)
    if len(p.parts)<2 or p.parts[0]!='game':raise ValueError('Patch path is outside game/: '+path)
    return p.as_posix()

def checked_source(root,rel):
    rel=relative(rel);p=root
    for part in PurePosixPath(rel).parts:
        p=p/part
        if p.is_symlink():raise ValueError('Symbolic link in target path: '+str(p))
    if not stat.S_ISREG(p.stat().st_mode):raise ValueError('Source is not a regular file: '+str(p))
    if not p.resolve().is_relative_to(root):raise ValueError('Source escapes game root')
    return p

def official_url(url):
    u=urllib.parse.urlsplit(url)
    if u.scheme!='https' or u.hostname not in ('ff14.jijiagames.com','v3launcher.jijiagames.com') or u.username or u.password:
        raise ValueError('Unexpected patch host/protocol')
    return u

def sign(url):
    u=official_url(url);ts=format(int(time.time()),'x')
    if not CDN_KEY:
        raise RuntimeError("缺少 FF14_V3_CDN_KEY，无法请求签名下载。")
    key=hashlib.md5((CDN_KEY+u.path+ts).encode()).hexdigest()
    return urllib.parse.urlunsplit((u.scheme,u.netloc,'/'+key+'/'+ts+u.path,'',''))

def download(url,path,expected_md5=None,expected_size=None,signed=False):
    path=Path(path);path.parent.mkdir(parents=True,exist_ok=True)
    official_url(url)
    if expected_md5 and path.exists() and (expected_size is None or path.stat().st_size==expected_size) and md5(path)==expected_md5.lower():return
    temp=path.with_name(path.name+'.download')
    try:
        subprocess.run(['/usr/bin/curl','--fail','--location','--proto','=https','--proto-redir','=https','--retry','2','--max-time','600','--silent','--show-error','--user-agent','FF14v3autopatch',sign(url) if signed else url,'--output',str(temp)],check=True)
        if expected_size is not None and temp.stat().st_size!=expected_size:raise ValueError('Download size mismatch')
        if expected_md5 and md5(temp)!=expected_md5.lower():raise ValueError('Download MD5 mismatch')
        os.replace(temp,path)
    finally:
        temp.unlink(missing_ok=True)

def combine(base,rel):
    return base.rstrip('/')+'/'+rel.lstrip('/')

def build_plan(remote,current):
    area=next(a for a in remote['areas'] if str(a['id'])=='0')
    current=current.strip().lstrip('\ufeff')
    sources=[p['to'] for p in remote['packages'] if p.get('versionView','').split('_')[0]==current]
    if not sources or len(set(sources))!=1:raise ValueError('Unsupported or ambiguous current game version')
    source=sources[0];target=area['must']
    minimum=area.get('min','0.0.0.7')
    version_tuple=lambda s:tuple(int(v) for v in s.split('.'))
    if version_tuple(source)<version_tuple(minimum):raise ValueError('Current data version is below official supported minimum')
    if source==target:return None
    queue=collections.deque([(source,[])]);seen={source}
    while queue:
        v,path=queue.popleft()
        if v==target:
            versions={p.get('versionView','').split('_')[0] for p in remote['packages'] if p.get('to')==target and p.get('versionView')}
            if len(versions)!=1:raise ValueError('Ambiguous target game version')
            return {'current_game_version':current,'target_game_version':versions.pop(),'current_data_version':source,'target_data_version':target,'packages':path,'base_url':remote['baseUrl'],'source_commit':SOURCE_COMMIT}
        for p in remote['packages']:
            if p.get('from')==v and p.get('to') not in seen:
                seen.add(p['to']);queue.append((p['to'],path+[p]))
    raise ValueError('No supported official V3 update path')

def metadata(cache,root,refresh=False):
    cache.mkdir(parents=True,exist_ok=True)
    v=cache/'ver2.current.dat';all_file=cache/'client_all_files_list.dat'
    if refresh or not v.exists():download(VER_URL,v)
    if refresh or not all_file.exists():download(ALL_URL,all_file)
    remote=json.loads(v.read_text());current=(root/'game/ffxivgame.ver').read_text().strip();plan=build_plan(remote,current)
    if plan is None:return None,{},''
    lines=all_file.read_text().splitlines();header=lines[0].split('|')
    if len(header)<3 or header[2]!=plan['target_data_version']:raise ValueError('Full manifest and update target do not agree')
    official_url(header[0]);files={}
    for line in lines[1:]:
        a=line.split('|')
        if len(a)<3:continue
        path=relative(a[0]);size=int(a[1]);digest=a[2].lower()
        if size<0 or not re.fullmatch('[a-f0-9]{32}',digest):raise ValueError('Invalid integrity record')
        files[path]={'size':size,'md5':digest}
    plan['metadata_sha256']=sha256(v);plan['integrity_sha256']=sha256(all_file)
    return plan,files,header[0]

def clone(src,dst):
    dst.parent.mkdir(parents=True,exist_ok=True)
    if dst.exists() or dst.is_symlink():raise FileExistsError(str(dst))
    libc=ctypes.CDLL('/usr/lib/libSystem.B.dylib',use_errno=True)
    fn=libc.clonefile;fn.argtypes=[ctypes.c_char_p,ctypes.c_char_p,ctypes.c_int];fn.restype=ctypes.c_int
    if fn(os.fsencode(src),os.fsencode(dst),1):raise OSError(ctypes.get_errno(),'APFS clonefile failed; no full-copy fallback')
    fsync_dir(dst.parent)

@contextmanager
def game_lock(root):
    # Every command and cache shares one canonical game-root lock. Never follow a symlink.
    root=Path(root).resolve(strict=True);lock=root/'.xiv-v3-update.lock'
    fd=os.open(str(lock),os.O_CREAT|os.O_RDWR|os.O_NOFOLLOW,0o600)
    try:
        info=os.fstat(fd)
        if not stat.S_ISREG(info.st_mode) or info.st_uid!=os.getuid() or info.st_nlink!=1:
            raise RuntimeError('Game update lock is not an owned regular file')
        fcntl.flock(fd,fcntl.LOCK_EX|fcntl.LOCK_NB);fsync_dir(root)
        yield
    finally:os.close(fd)

def process_guard():
    own=os.getpid();blocked=[]
    text=subprocess.check_output(['/bin/ps','-A','-o','pid=,comm=,args='],text=True)
    names={'ffxiv_dx11.exe','ffxiv.exe','ffxivboot.exe','ffxivrepair.exe','launcherupdater.exe'}
    for line in text.splitlines():
        a=line.strip().split(None,2)
        if len(a)<2 or int(a[0])==own:continue
        comm=Path(a[1]).name.lower()
        if comm in names:blocked.append(int(a[0]))
        elif comm.startswith(('wine','wineserver')) and len(a)>2:
            words=a[2].split()
            if any(Path(w.strip('\"').replace('\\','/')).name.lower() in names for w in words):blocked.append(int(a[0]))
    if blocked:raise RuntimeError('FF14 or official updater is running; close it before commit: '+str(blocked))

def prepare(args):
    root=Path(args.game_root).resolve();cache=Path(args.cache).resolve();stage=Path(args.stage).resolve()
    if stage.exists():raise FileExistsError('Use a new stage directory')
    stage.mkdir(parents=True)
    if root.stat().st_dev!=stage.stat().st_dev:raise RuntimeError('APFS staging/rollback must be on the same filesystem as the game')
    plan,full,full_base=metadata(cache,root,args.refresh)
    if plan is None:write_json(stage/'already-current.json',{'already_current':True});print('Already current');return
    # This audited rollout is one hop. Multi-hop needs an independently reviewed transaction.
    if len(plan['packages'])!=1:raise RuntimeError('This macOS candidate intentionally refuses unreviewed multi-hop transactions')
    package=plan['packages'][0];lst=cache/'selected-package-file-list.json'
    download(combine(plan['base_url'],package['fileListUrl']),lst,package['md5'],signed=True)
    package_list=json.loads(lst.read_text());archives=[]
    for i,entry in enumerate(package_list['fileList']):
        archive=cache/('patch-'+package['from']+'-'+package['to']+('' if i==0 else '-'+str(i))+'.zip')
        download(combine(package_list['baseUrl'],entry['url']),archive,entry['md5'],int(entry['size']),True)
        archives.append(zipfile.ZipFile(archive))
    try:
        maps=[];entries={}
        for archive in archives:
            for info in archive.infolist():
                key=info.filename.replace('\\','/')
                if key=='patch_delta_direct.dat':
                    maps.extend((relative(e.attrib['Key']),e.attrib['Value'].replace('\\','/')) for e in ET.fromstring(archive.read(info)).iter('DeltaPathSubItem'))
                elif key.endswith('.delta'):
                    if key in entries:raise ValueError('Duplicate delta path')
                    if info.file_size>2**31-1:raise ValueError('Delta exceeds audited limit')
                    entries[key]=(archive,info)
        if not maps or len({x[0].casefold() for x in maps})!=len(maps):raise ValueError('Missing/duplicate target mapping')
        records=[]
        for rel,delta_entry in maps:
            src=checked_source(root,rel);target=full.get(rel)
            if target is None and rel=='game/ffxivgame.ver':
                b=plan['target_game_version'].encode('ascii');target={'size':len(b),'md5':hashlib.md5(b).hexdigest()}
            if not target:raise ValueError('No official target size/hash: '+rel)
            if delta_entry not in entries:raise ValueError('Missing mapped delta')
            records.append({'path':rel,'source_size':src.stat().st_size,'source_mtime_ns':src.stat().st_mtime_ns,'expected_size':target['size'],'expected_md5':target['md5'],'delta_entry':delta_entry})
        manifest={'game_root':str(root),'plan':plan,'status':'preparing','files':records,'helper_sha256':sha256(Path(__file__).with_name('mac-vcdiff-cow')),'full_file_fallbacks':[]}
        write_json(stage/'manifest.json',manifest)
        # Rollback clones exist for every target before preparing any output.
        for a in records:clone(checked_source(root,a['path']),stage/'rollback'/a['path'])
        for i,a in enumerate(records):
            print(f"Preparing {i+1}/{len(records)} {a['path']}",flush=True)
            if shutil.disk_usage(stage).free<RESERVE:raise RuntimeError('Low disk space before staging')
            src=checked_source(root,a['path']);backup=stage/'rollback'/a['path'];a['source_md5']=md5(backup)
            out=stage/'prepared'/a['path'];out.parent.mkdir(parents=True,exist_ok=True)
            delta=stage/'current.delta';archive,info=entries[a['delta_entry']]
            with archive.open(info) as f,delta.open('wb') as sink:shutil.copyfileobj(f,sink,1024*1024)
            command=[str(Path(__file__).with_name('mac-vcdiff-cow')),str(backup),str(delta),str(out),str(a['expected_size'])]
            decoded=subprocess.run(command,text=True,capture_output=True)
            candidate_valid=(decoded.returncode==0 and out.is_file() and out.stat().st_size==a['expected_size'] and md5(out)==a['expected_md5'])
            if not candidate_valid:
                out.unlink(missing_ok=True)  # Only this transaction's new candidate, never the game/source.
                if not args.allow_full_fallback:raise RuntimeError('VCDIFF failed or official target checksum mismatched: '+decoded.stderr.strip())
                if shutil.disk_usage(stage).free<a['expected_size']+RESERVE:raise RuntimeError('Insufficient disk for verified full-file fallback')
                key_path=a['path'].replace('/','\\');key=hashlib.md5(('100001900_'+plan['target_data_version']+'_'+key_path).encode('utf-16le')).hexdigest().upper()
                parent=a['path'].rsplit('/',1)[0];url=combine(full_base,parent+'/'+key)
                download(url,out,a['expected_md5'],a['expected_size'],True);manifest['full_file_fallbacks'].append(a['path'])
                if out.stat().st_size!=a['expected_size'] or md5(out)!=a['expected_md5']:raise ValueError('Full-file fallback verification failed')
            else:a['decode_statistics']=json.loads(decoded.stdout)
            delta.unlink(missing_ok=True)
            if src.stat().st_size!=a['source_size'] or src.stat().st_mtime_ns!=a['source_mtime_ns']:raise ValueError('Source changed during prepare')
            a['verified']=True;write_json(stage/'manifest.json',manifest)
        manifest['status']='prepared';manifest['prepared_at']=time.time();manifest['all_targets_verified']=True
        manifest['source_files_not_written']=True;write_json(stage/'manifest.json',manifest)
        print('PREPARED: '+str(stage/'manifest.json'),flush=True)
    finally:
        for archive in archives:archive.close()

def restore_files(root,stage,records,manifest):
    pending=[]
    # Classify ALL targets before touching any live file. The applied journal is diagnostic only.
    for a in records:
        live=checked_source(root,a['path']);backup=checked_source(stage/'rollback',a['path'])
        if md5(backup)!=a['source_md5']:
            raise RuntimeError('Rollback clone integrity failure: '+a['path'])
        current=md5(live)
        if current==a['source_md5']:continue
        if current!=a['expected_md5']:raise RuntimeError('Unknown live content; refusing rollback mutation: '+a['path'])
        temp=live.with_name(live.name+'.v3-rollback')
        if temp.exists() or temp.is_symlink():
            if temp.is_symlink() or not stat.S_ISREG(temp.stat().st_mode) or md5(temp)!=a['source_md5']:
                raise RuntimeError('Unknown rollback temporary file: '+str(temp))
        pending.append(a)
    manifest['status']='rollback_interrupted';manifest['rollback_pending']=[a['path']for a in pending]
    write_json(stage/'manifest.json',manifest)
    # Restore the old game version first, preventing a fresh launcher from accepting mixed assets.
    pending.sort(key=lambda a:(a['path']!='game/ffxivgame.ver',not a['path'].lower().endswith(('.ver','localversion3.xml'))))
    for a in pending:
        process_guard();live=checked_source(root,a['path']);backup=checked_source(stage/'rollback',a['path']);temp=live.with_name(live.name+'.v3-rollback')
        manifest['inflight']={'operation':'rollback','path':a['path']};write_json(stage/'manifest.json',manifest)
        if not temp.exists():clone(backup,temp)
        if temp.is_symlink() or not stat.S_ISREG(temp.stat().st_mode) or md5(temp)!=a['source_md5']:
            raise RuntimeError('Rollback temporary integrity failure')
        fd=os.open(str(temp),os.O_RDONLY|os.O_NOFOLLOW)
        try:os.fsync(fd)
        finally:os.close(fd)
        os.replace(temp,live);fsync_dir(live.parent)
        if md5(live)!=a['source_md5']:raise RuntimeError('Rollback hash mismatch')
        manifest['rollback_pending'].remove(a['path']);manifest.pop('inflight',None);write_json(stage/'manifest.json',manifest)
    manifest['status']='rolled_back';manifest['rollback_at']=time.time();manifest.pop('inflight',None);write_json(stage/'manifest.json',manifest)

def commit(args):
    if not args.execute:raise RuntimeError('commit requires explicit --execute')
    stage=Path(args.stage).resolve();m=json.loads((stage/'manifest.json').read_text());root=Path(m['game_root']).resolve()
    if m['status']!='prepared' or not m.get('all_targets_verified'):raise RuntimeError('Stage is not fully verified')
    process_guard()
    current=(root/'game/ffxivgame.ver').read_text().strip()
    if current!=m['plan']['current_game_version']:raise RuntimeError('Current game version changed')
    for a in m['files']:
        live=checked_source(root,a['path']);out=checked_source(stage/'prepared',a['path'])
        if md5(live)!=a['source_md5']:raise RuntimeError('Source changed after prepare: '+a['path'])
        if out.stat().st_size!=a['expected_size'] or md5(out)!=a['expected_md5']:raise RuntimeError('Staged output changed')
        if md5(checked_source(stage/'rollback',a['path']))!=a['source_md5']:raise RuntimeError('Rollback clone changed')
    order=sorted(m['files'],key=lambda a:(a['path'].lower().endswith(('.ver','localversion3.xml')),a['path']=='game/ffxivgame.ver'))
    applied=[];m['status']='committing';m['applied']=[];write_json(stage/'manifest.json',m)
    try:
        for a in order:
            process_guard();live=checked_source(root,a['path'])
            m['inflight']={'operation':'commit','path':a['path']};write_json(stage/'manifest.json',m)
            os.replace(stage/'prepared'/a['path'],live);fsync_dir(live.parent)
            applied.append(a);m['applied'].append(a['path']);m.pop('inflight',None);write_json(stage/'manifest.json',m)
        for a in m['files']:
            live=checked_source(root,a['path'])
            if live.stat().st_size!=a['expected_size'] or md5(live)!=a['expected_md5']:raise RuntimeError('Post-commit hash verification failed')
        if (root/'game/ffxivgame.ver').read_text().strip()!=m['plan']['target_game_version']:raise RuntimeError('Final version marker mismatch')
    except BaseException:
        restore_files(root,stage,m['files'],m);raise
    m['status']='committed';m['committed_at']=time.time();write_json(stage/'manifest.json',m);print('COMMITTED and all '+str(len(m['files']))+' official target hashes verified',flush=True)

def rollback(args):
    if not args.execute:raise RuntimeError('rollback requires explicit --execute')
    stage=Path(args.stage).resolve();m=json.loads((stage/'manifest.json').read_text());root=Path(m['game_root']).resolve()
    if m['status'] not in ('committed','committing','rollback_interrupted','rolled_back'):raise RuntimeError('Transaction cannot be rolled back from this state')
    process_guard()
    if m['status']=='rolled_back':
        for a in m['files']:
            if md5(checked_source(stage/'rollback',a['path']))!=a['source_md5'] or md5(checked_source(root,a['path']))!=a['source_md5']:
                raise RuntimeError('Already-rolled-back transaction does not match original hashes')
    else:restore_files(root,stage,m['files'],m)
    print('ROLLED BACK and original file hashes verified',flush=True)

def show_plan(args):
    root=Path(args.game_root).resolve();work=Path(args.work_root).resolve();cache=work/'cache'
    plan,files,_=metadata(cache,root,True)
    if plan is None:print(json.dumps({'already_current':True}));return
    packages=[]
    for i,package in enumerate(plan['packages']):
        path=cache/('file-list-'+str(i)+'.json')
        download(combine(plan['base_url'],package['fileListUrl']),path,package['md5'],signed=True)
        data=json.loads(path.read_text());packages.append({'name':package['name'],'download_bytes':sum(int(x['size'])for x in data['fileList'])})
    plan['package_downloads']=packages;plan['download_bytes']=sum(x['download_bytes']for x in packages)
    write_json(work/'latest-plan.json',plan);print(json.dumps(plan,ensure_ascii=False,indent=2))

def update(args):
    # Stable launcher bridge entry point. The parent explicitly invokes this update command.
    process_guard();root=Path(args.game_root).resolve();work=Path(args.work_root).resolve();work.mkdir(parents=True,exist_ok=True)
    plan,_,_=metadata(work/'cache',root,True)
    if plan is None:
        write_json(work/'latest-update.json',{'status':'already_current','game_version':(root/'game/ffxivgame.ver').read_text().strip()});print('Already current',flush=True);return
    token=time.strftime('%Y%m%d_%H%M%S')+'_'+str(os.getpid())
    stage=work/'transactions'/token
    invocation=argparse.Namespace(game_root=str(root),cache=str(work/'cache'),stage=str(stage),refresh=True,allow_full_fallback=True,execute=True)
    write_json(work/'latest-update.json',{'status':'preparing','transaction':str(stage),'plan':plan})
    try:
        prepare(invocation);process_guard();commit(invocation)
    except BaseException as e:
        write_json(work/'latest-update.json',{'status':'failed','transaction':str(stage),'error_type':type(e).__name__,'error':str(e)[:1000]});raise
    write_json(work/'latest-update.json',{'status':'committed','transaction':str(stage),'game_version':plan['target_game_version']})

def main():
    p=argparse.ArgumentParser();sub=p.add_subparsers(dest='command',required=True)
    q=sub.add_parser('prepare');q.add_argument('--game-root',required=True);q.add_argument('--cache',required=True);q.add_argument('--stage',required=True);q.add_argument('--refresh',action='store_true');q.add_argument('--allow-full-fallback',action='store_true')
    c=sub.add_parser('commit');c.add_argument('--stage',required=True);c.add_argument('--execute',action='store_true')
    b=sub.add_parser('rollback');b.add_argument('--stage',required=True);b.add_argument('--execute',action='store_true')
    for command in ('plan','update'):
        x=sub.add_parser(command);x.add_argument('--game-root',required=True);x.add_argument('--work-root',required=True)
    a=p.parse_args()
    root=Path(a.game_root).resolve() if hasattr(a,'game_root') else Path(json.loads((Path(a.stage)/'manifest.json').read_text())['game_root']).resolve()
    with game_lock(root):
        {'prepare':prepare,'commit':commit,'rollback':rollback,'plan':show_plan,'update':update}[a.command](a)

if __name__=='__main__':main()
