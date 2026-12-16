from copy import deepcopy
from datetime import datetime
from hashlib import sha256
from itertools import groupby
from pathlib import Path
import json
import os
import re
import shutil
import stat
import sys
import tempfile


WORK = Path(__file__).resolve().parent
DATA_ROOT = Path.home() / '.xlcore_cn'
DLL = DATA_ROOT / 'devPlugins/AutoDuty/0.0.0.395/AutoDuty.dll'
CONFIG = DATA_ROOT / 'pluginConfigs/AutoDuty/AutoDutyConfigV2.json'
LOG = DATA_ROOT / 'logs/dalamud.log'
CANDIDATE = WORK / 'local-build/candidate/AutoDuty.dll'
ORIGINAL_HASH = '5c626b8bfbe9fa4cb12aab619b6c3953b8e8055dbbb0f929d3c0742ab404338d'
QUEUE_NAME = '六职业练到100'
SLOTS = [2, 11, 14, 9, 25, 10]


def require_unloaded():
    pattern = r'\[LocalPlugin\] (Finished unloading AutoDuty|Loading AutoDuty\.dll|Finished loading AutoDuty)\b'
    events = re.findall(pattern, LOG.read_text(encoding='utf-8-sig', errors='replace'))
    if not events or events[-1] != 'Finished unloading AutoDuty':
        raise RuntimeError('AutoDuty is still loaded')


def equip_action(group):
    return next(action for action in group['Actions']
                if 'AutoEquipLoopActionConfig,' in action['$type'])


def prepare_config(original):
    before = json.loads(original.decode('utf-8-sig'))
    after = deepcopy(before)
    queue = next(queue for queue in after['Playlists'] if queue['Name'] == QUEUE_NAME)
    entries = [next(group) for _, group in groupby(queue['Entries'], key=lambda entry: entry['gearset'])]
    if [entry['gearset'] for entry in entries] != SLOTS:
        raise RuntimeError('Saved profession order differs from the requested order')
    queue['DynamicTrustLeveling'] = True
    queue['Entries'] = entries
    for entry in entries:
        entry['DutyMode'] = 'Trust'
        entry['count'] = 999
        entry['curCount'] = 0
        entry['TerminationConfig'].update(Enabled=True, StopLevel=True, StopLevelInt=100)
        if not (CONFIG.parent / 'paths' / entry['Path']).is_file():
            raise RuntimeError(f'Missing starting route {entry["Path"]}')

    profile = next(profile['Config'] for profile in after['profileData']
                   if profile['Name'] == after['DefaultConfigName'])
    pre = profile['Loop']['Pre']
    between = profile['Loop']['Between']
    if not all(group['Enabled'] and equip_action(group)['Enabled'] for group in (pre, between)):
        raise RuntimeError('Pre and between-loop equipment actions must be enabled')
    if profile['Loop']['Termination']['StopLevel']:
        raise RuntimeError('The global level limit would stop the entire queue')

    text = json.dumps(after, ensure_ascii=False, indent=2)
    if original.endswith(b'\n'):
        text += '\n'
    if b'\r\n' in original:
        text = text.replace('\n', '\r\n')
    encoding = 'utf-8-sig' if original.startswith(b'\xef\xbb\xbf') else 'utf-8'
    return after, text.encode(encoding)


def replace_file(path, content):
    fd, temporary = tempfile.mkstemp(prefix=f'.{path.name}.', dir=path.parent)
    try:
        with os.fdopen(fd, 'wb') as handle:
            handle.write(content)
        os.chmod(temporary, stat.S_IMODE(path.stat().st_mode))
        os.replace(temporary, path)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)


def install():
    require_unloaded()
    original_dll = DLL.read_bytes()
    original_config = CONFIG.read_bytes()
    if sha256(original_dll).hexdigest() != ORIGINAL_HASH:
        raise RuntimeError('The installed AutoDuty DLL has changed')
    expected, payload = prepare_config(original_config)
    new_dll = CANDIDATE.read_bytes()
    if not new_dll.startswith(b'MZ') or 'DynamicTrustLeveling'.encode() not in new_dll:
        raise RuntimeError('Candidate DLL is missing dynamic Trust support')

    backup = WORK / f'before-dynamic-trust-{datetime.now():%H%M%S}'
    backup.mkdir(mode=0o700)
    shutil.copy2(DLL, backup / DLL.name)
    shutil.copy2(CONFIG, backup / CONFIG.name)
    require_unloaded()
    if DLL.read_bytes() != original_dll or CONFIG.read_bytes() != original_config:
        raise RuntimeError('AutoDuty changed during installation preparation')

    changed = []
    try:
        replace_file(DLL, new_dll)
        changed.append((DLL, original_dll))
        replace_file(CONFIG, payload)
        changed.append((CONFIG, original_config))
        assert DLL.read_bytes() == new_dll
        assert json.loads(CONFIG.read_text(encoding='utf-8-sig')) == expected
    except Exception:
        for path, original in reversed(changed):
            replace_file(path, original)
        raise

    print(json.dumps({'queue': QUEUE_NAME, 'gearsets': SLOTS, 'dll_sha256': sha256(new_dll).hexdigest(),
                      'backup': str(backup)}, ensure_ascii=False))


if sys.argv[1:] == ['--apply']:
    install()
elif not sys.argv[1:]:
    prepare_config(CONFIG.read_bytes())
    print('Saved Trust playlist is ready for the six-job update.')
else:
    raise SystemExit('Usage: install_dynamic_queue.py [--apply]')
