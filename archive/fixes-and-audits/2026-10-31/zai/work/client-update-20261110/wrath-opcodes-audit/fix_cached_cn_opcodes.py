#!/usr/bin/env python3
"""Use pinned author CN opcode data. Default is read-only; no DLL is replaced."""
from pathlib import Path
import argparse, copy, fcntl, hashlib, json, os, re, stat, subprocess, tempfile, time

WORK = Path('/Users/twiliminal/Documents/Codex/2026-10-31/zai/work/client-update-20261110')
BASE = Path('/Users/twiliminal/.xlcore_cn')
GAME = Path('/Users/twiliminal/ff14/game')
CONFIG = BASE/'pluginConfigs/WrathCombo.json'
DLL = BASE/'installedPlugins/WrathCombo/1.0.4.27/WrathCombo.dll'
PUBLIC = Path(__file__).resolve().parent/'public'
GAME_VERSION = '2026.11.03.0000.0000'
EXE_SHA = '52042b60631cf2c48851b3aaee36e9ec4fedd6d7f2c68f0e9a8c3befb0af9f98'
DLL_SHA = '2ddda11b3f4e73db22fbd065fc26663b50d48d58106645b5b9944a904e923b0f'
OPCODES_SHA = '4a74c942b36670ca0bcc9e5c8cceead6384a1e6f4a713e9e5081f9fd8f76b271'
VERSIONS_SHA = 'bfd1d7193782a85c3239ae46d9b901b1fb6adb306c10d6b3d1d54b10189d7e90'
RETAIL = '7.58'
ALLOWED = {'OpCodes', 'OpCodesBackup'}

def digest(data): return hashlib.sha256(data).hexdigest()
def sha(path): return digest(Path(path).read_bytes())
def read(path): return json.loads(Path(path).read_text(encoding='utf-8-sig'))
def regular(path):
    p = Path(path)
    if p.is_symlink() or not p.is_file() or not stat.S_ISREG(p.stat().st_mode): raise RuntimeError('Expected regular non-symlink file')
    return p
def fsync_dir(path):
    fd = os.open(path, os.O_RDONLY)
    try: os.fsync(fd)
    finally: os.close(fd)
def atomic(path, data, mode=0o600):
    path = Path(path); fd, name = tempfile.mkstemp(prefix=path.name+'.writing-', dir=path.parent)
    try:
        os.fchmod(fd, mode)
        with os.fdopen(fd, 'wb') as f: f.write(data); f.flush(); os.fsync(f.fileno())
        os.replace(name, path); fsync_dir(path.parent)
    finally: Path(name).unlink(missing_ok=True)
def write_json(path, value): atomic(path, (json.dumps(value, ensure_ascii=False, indent=2)+'\n').encode())
def private_file(path, data):
    fd = os.open(path, os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as f: f.write(data); f.flush(); os.fsync(f.fileno())
def process_guard():
    names = {'ffxiv_dx11.exe', 'ffxiv.exe', 'ffxivboot.exe', 'ffxivrepair.exe'}
    for line in subprocess.check_output(['/bin/ps', '-A', '-o', 'pid=,comm=,args='], text=True).splitlines():
        a = line.strip().split(None, 2)
        if len(a) < 2 or int(a[0]) == os.getpid(): continue
        comm = Path(a[1].replace('\\','/')).name.lower()
        wine_match = comm.startswith(('wine', 'wineserver')) and len(a) > 2 and any(Path(w.strip('"').replace('\\','/')).name.lower() in names for w in a[2].split())
        if comm in names or wine_match: raise RuntimeError('Game/official updater is running; config must not be written')
def game_ready():
    if (GAME/'ffxivgame.ver').read_text().strip() != GAME_VERSION or sha(regular(GAME/'ffxiv_dx11.exe')) != EXE_SHA:
        raise RuntimeError('Only the verified exact 2026.11.03 client is supported')

def author_cn():
    if sha(regular(PUBLIC/'pinned-opcodes.json')) != OPCODES_SHA or sha(regular(PUBLIC/'pinned-versions.json')) != VERSIONS_SHA:
        raise RuntimeError('Pinned author data fingerprint mismatch')
    versions = read(PUBLIC/'pinned-versions.json')
    mappings = [x for x in versions if x.get('version_string') == GAME_VERSION]
    if len(mappings) != 1 or mappings[0].get('retail_version') != RETAIL: raise RuntimeError('Exact game/retail mapping missing')
    matches = [x for x in read(PUBLIC/'pinned-opcodes.json') if x.get('region') == 'CN' and x.get('version') == RETAIL]
    if len(matches) != 1: raise RuntimeError('Expected exactly one CN retail opcode table')
    cn = matches[0]
    expected_lists = {'ServerZoneIpcType':170, 'ClientZoneIpcType':12, 'ServerLobbyIpcType':0, 'ClientLobbyIpcType':0, 'ServerChatIpcType':0, 'ClientChatIpcType':0}
    if set(cn) != {'version','region','lists'} or set(cn['lists']) != set(expected_lists): raise RuntimeError('Unexpected opcode schema')
    for key, count in expected_lists.items():
        rows = cn['lists'][key]
        if not isinstance(rows, list) or len(rows) != count: raise RuntimeError('Unexpected opcode row count')
        if any(set(r) != {'name','opcode'} or not isinstance(r['name'],str) or not r['name'] or type(r['opcode']) != int or not 0 < r['opcode'] <= 65535 for r in rows): raise RuntimeError('Invalid opcode row')
        if len({r['name'] for r in rows}) != count or len({r['opcode'] for r in rows}) != count: raise RuntimeError('Duplicate packet name/opcode')
    names = {r['name'] for r in cn['lists']['ServerZoneIpcType']}
    if not {'UpdateHpMpTp','EffectResult','EffectResultBasic','Effect'} <= names: raise RuntimeError('Wrath consumed packet names missing')
    return cn

def typed(source, template):
    if isinstance(source, dict):
        if not isinstance(template, dict): raise RuntimeError('Original Wrath type template is missing')
        value = {'$type':template['$type']} if '$type' in template else {}
        for k,v in source.items(): value[k] = typed(v, template.get(k))
        return value
    if isinstance(source, list):
        if not isinstance(template, list): raise RuntimeError('Original Wrath list template is missing')
        if source and not template: raise RuntimeError('Original Wrath row type template is missing')
        return [typed(v, template[0]) for v in source]
    return source

def spans(text):
    decoder = json.JSONDecoder(); pos = 0; result = {}
    def whitespace(p):
        while p < len(text) and text[p].isspace(): p += 1
        return p
    pos = whitespace(pos)
    if text[pos] != '{': raise RuntimeError('Expected top-level JSON object')
    pos += 1
    while True:
        pos = whitespace(pos)
        if text[pos] == '}': break
        key,pos = decoder.raw_decode(text,pos)
        if not isinstance(key,str) or key in result: raise RuntimeError('Duplicate/invalid top-level key')
        pos = whitespace(pos)
        if text[pos] != ':': raise RuntimeError('Expected JSON colon')
        start = whitespace(pos+1); _,end = decoder.raw_decode(text,start); result[key] = (start,end)
        pos = whitespace(end)
        if text[pos] == '}': break
        if text[pos] != ',': raise RuntimeError('Expected JSON comma')
        pos += 1
    return result

def preview():
    if sha(regular(DLL)) != DLL_SHA: raise RuntimeError('Audited installed Wrath DLL changed')
    raw = regular(CONFIG).read_bytes(); bom = raw.startswith(b'\xef\xbb\xbf'); text = raw.decode('utf-8-sig'); original = json.loads(text)
    cn = author_cn(); updated = copy.deepcopy(original)
    if not isinstance(original.get('OpCodes'),dict) or not isinstance(original.get('OpCodesBackup'),list): raise RuntimeError('Unexpected current Wrath cache schema')
    template = [x for x in original['OpCodesBackup'] if x.get('region') == 'CN']
    if len(template) != 1: raise RuntimeError('Expected one original CN typed cache template')
    updated['OpCodes']['GameVersion'] = GAME_VERSION; updated['OpCodes']['RetailVersion'] = RETAIL
    # Wrath's consumer only selects First(version), so retaining only CN also
    # prevents it from choosing the Global entry when regions share 7.58.
    updated['OpCodesBackup'] = [typed(cn, template[0])]
    for k in original:
        if k not in ALLOWED and updated[k] != original[k]: raise RuntimeError('Unrelated setting changed')
    fields = spans(text)
    if not ALLOWED <= fields.keys(): raise RuntimeError('Required JSON cache value missing')
    pieces = []; end = 0
    for key,(start,stop) in sorted(((k,fields[k]) for k in ALLOWED), key=lambda x:x[1][0]):
        pieces.extend([text[end:start],json.dumps(updated[key],ensure_ascii=False,indent=2).replace('\n','\n  ')])
        end = stop
    pieces.append(text[end:]); newtext = ''.join(pieces); proposed = (b'\xef\xbb\xbf' if bom else b'')+newtext.encode()
    if json.loads(newtext) != updated: raise RuntimeError('Proposed serialized object mismatch')
    newfields = spans(newtext)
    def outside(value, ranges):
        out = []; end = 0
        for start,stop in sorted(ranges[k] for k in ALLOWED): out.extend([value[end:start],'<ONLY_CACHE_VALUE>']); end=stop
        return ''.join(out)+value[end:]
    if outside(text,fields) != outside(newtext,newfields): raise RuntimeError('Non-cache text changed')
    summary = {'mode':'read-only plan','current_config_sha256':digest(raw),'proposed_config_sha256':digest(proposed),
        'only_changed_top_level_values':sorted(ALLOWED),'other_config_text_and_all_job_settings_byte_identical':True,
        'game_version':GAME_VERSION,'retail_version':RETAIL,'opcode_cache_regions':['CN'],
        'server_opcodes':170,'client_opcodes':12,'all_packet_names_and_opcode_values_unique_per_table':True,
        'new_game_exact_exe_sha256_required':EXE_SHA,'installed_wrath_sha256_required':DLL_SHA,
        'pinned_opcodes_sha256':OPCODES_SHA,'pinned_versions_sha256':VERSIONS_SHA,
        'current_game_version':original['OpCodes'].get('GameVersion'),'current_retail_version':original['OpCodes'].get('RetailVersion'),
        'dlls_replaced':False,'private_backup_parent':str(WORK/'private-plugin-backups'),'live_written':False}
    return raw,proposed,summary

def execute(expected):
    game_ready(); process_guard(); raw,proposed,summary = preview()
    if not expected or not re.fullmatch('[0-9a-f]{64}',expected) or digest(raw) != expected: raise RuntimeError('Fresh reviewed config SHA is required')
    parent = WORK/'private-plugin-backups'; parent.mkdir(exist_ok=True); os.chmod(parent,0o700)
    tx = parent/('wrath-opcodes-'+time.strftime('%Y%m%d_%H%M%S')+'_'+str(os.getpid())); tx.mkdir(mode=0o700)
    private_file(tx/'WrathCombo.original.private.json',raw); private_file(tx/'WrathCombo.proposed.private.json',proposed)
    receipt = dict(summary,status='prepared',transaction=str(tx)); write_json(tx/'receipt.private.json',receipt); fsync_dir(tx)
    if sha(tx/'WrathCombo.original.private.json') != digest(raw): raise RuntimeError('Private backup verification failed')
    game_ready(); process_guard()
    if regular(CONFIG).read_bytes() != raw: raise RuntimeError('Wrath config changed since backup; no live write')
    mode = stat.S_IMODE(CONFIG.stat().st_mode)
    try:
        receipt['status']='committing'; write_json(tx/'receipt.private.json',receipt)
        atomic(CONFIG,proposed,mode)
        if regular(CONFIG).read_bytes() != proposed: raise RuntimeError('Saved cache verification failed')
        receipt['status']='committed'; receipt['live_written']=True; write_json(tx/'receipt.private.json',receipt)
    except BaseException:
        process_guard()
        current = regular(CONFIG).read_bytes()
        if current == proposed: atomic(CONFIG,raw,mode)
        elif current != raw: raise RuntimeError('Unknown concurrent config prevents safe rollback; original is privately backed up')
        receipt['status']='rolled_back'; write_json(tx/'receipt.private.json',receipt); raise
    print(json.dumps({'status':'committed','config_sha256':digest(proposed),'only_changed_top_level_values':sorted(ALLOWED),
        'other_config_text_and_all_job_settings_byte_identical':True,'private_receipt':str(tx/'receipt.private.json'),
        'dlls_replaced':False,'gameplay_acceptance_verified':False},indent=2))

def main():
    p=argparse.ArgumentParser(); p.add_argument('--execute',action='store_true'); p.add_argument('--expect-config-sha'); a=p.parse_args()
    if not a.execute: print(json.dumps(preview()[2],indent=2)); return
    lock=BASE/'.codex-wrath-opcodes.lock'; fd=os.open(lock,os.O_CREAT|os.O_RDWR|os.O_NOFOLLOW,0o600)
    try:
        if not stat.S_ISREG(os.fstat(fd).st_mode) or os.fstat(fd).st_uid != os.getuid(): raise RuntimeError('Unsafe update lock')
        fcntl.flock(fd,fcntl.LOCK_EX|fcntl.LOCK_NB); execute(a.expect_config_sha)
    finally: os.close(fd)
if __name__=='__main__': main()
