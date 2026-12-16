from copy import deepcopy
from datetime import datetime
from pathlib import Path
import json
import os
import re
import stat
import sys
import tempfile


AD_ROOT = Path.home() / '.xlcore_cn'
CONFIG = AD_ROOT / 'pluginConfigs/AutoDuty/AutoDutyConfigV2.json'
LOG = AD_ROOT / 'logs/dalamud.log'
WORK = Path(__file__).resolve().parent
QUEUE_NAME = '六职业练到100'
STAGES = [
    (2, 1194, 'The Skydeep Cenote', 97),
    (2, 1198, 'Vanguard', 99),
    (2, 1208, 'Origenics', 100),
    (11, 1198, 'Vanguard', 99),
    (11, 1208, 'Origenics', 100),
    (14, 1167, 'Ihuykatumu', 100),
    (9, 978, 'The Aitiascope', 100),
    (25, 978, 'The Aitiascope', 100),
    (10, 822, 'Mt. Gulg', 100),
]


def require_unloaded():
    pattern = r'\[LocalPlugin\] (Finished unloading AutoDuty|Loading AutoDuty\.dll|Finished loading AutoDuty)\b'
    events = re.findall(pattern, LOG.read_text(encoding='utf-8-sig', errors='replace'))
    if not events or events[-1] != 'Finished unloading AutoDuty':
        raise RuntimeError('AutoDuty is still loaded. Wait for its unload to finish.')


def action(group, name):
    matches = [a for a in group['Actions'] if a['$type'].split(',')[0].rsplit('.', 1)[-1] == name]
    if len(matches) != 1:
        raise RuntimeError(f'Expected one {name} action')
    return matches[0]


def prepare(original):
    before = json.loads(original.decode('utf-8-sig'))
    after = deepcopy(before)
    profile = next(p for p in after['profileData'] if p['Name'] == after['DefaultConfigName'])
    if profile['Name'] != 'Profile1':
        raise RuntimeError('Default profile changed')
    settings = profile['Config']
    pre = settings['Loop']['Pre']
    between = settings['Loop']['Between']
    first_equip = action(pre, 'AutoEquipLoopActionConfig')
    next_equip = action(between, 'AutoEquipLoopActionConfig')
    if not (pre['Enabled'] and between['Enabled'] and next_equip['Enabled']):
        raise RuntimeError('Loop action settings changed')
    if pre['Actions'].index(action(pre, 'PlaylistPreLoopActionConfig')) >= pre['Actions'].index(first_equip):
        raise RuntimeError('First outfit must be equipped before applying recommendations')
    if between['Actions'].index(action(between, 'PlaylistSwitchLoopActionConfig')) >= between['Actions'].index(next_equip):
        raise RuntimeError('Next outfit must be equipped before applying recommendations')
    if settings['Loop']['Termination']['StopLevel']:
        raise RuntimeError('Global level stop would interrupt the queue')
    if not after['Playlists'] or after['Playlists'][0]['Name'] != 'Ephemeral':
        raise RuntimeError('Missing temporary playlist slot')
    entries = []
    for slot, duty, route, level in STAGES:
        filename = f'({duty}) {route}.json'
        if not (CONFIG.parent / 'paths' / filename).is_file():
            raise RuntimeError(f'Missing route {filename}')
        entries.append({
            'DutyMode': 'Support',
            'Id': duty,
            'Path': filename,
            'TerminationConfig': {'Enabled': True, 'StopLevel': True, 'StopLevelInt': level},
            'count': 999,
            'curCount': 0,
            'gearset': slot,
            'unsynced': False,
            'variantPathIndex': 0,
        })
    if any(queue['Name'] == QUEUE_NAME for queue in after['Playlists']):
        raise RuntimeError('A queue with this name already exists')
    after['Playlists'].append({'Name': QUEUE_NAME, 'Entries': entries})
    first_equip['Enabled'] = True
    settings['Meta']['AutoDutyModeEnum'] = 'Playlist'
    text = json.dumps(after, indent=2, ensure_ascii=False)
    if original.endswith(b'\n'):
        text += '\n'
    if b'\r\n' in original:
        text = text.replace('\n', '\r\n')
    return after, text.encode('utf-8-sig' if original.startswith(b'\xef\xbb\xbf') else 'utf-8')


def apply(original, expected, payload):
    require_unloaded()
    backup = WORK / f'AutoDutyConfigV2.before-unloaded-{datetime.now():%H%M%S}.json'
    with backup.open('xb') as handle:
        handle.write(original)
    backup.chmod(0o600)
    fd, tempname = tempfile.mkstemp(prefix='.AutoDutyConfigV2.', dir=CONFIG.parent)
    try:
        with os.fdopen(fd, 'wb') as handle:
            handle.write(payload)
        os.chmod(tempname, stat.S_IMODE(CONFIG.stat().st_mode))
        require_unloaded()
        if CONFIG.read_bytes() != original:
            raise RuntimeError('Configuration changed while preparing the update')
        os.replace(tempname, CONFIG)
    finally:
        if os.path.exists(tempname):
            os.unlink(tempname)
    assert json.loads(CONFIG.read_text(encoding='utf-8-sig')) == expected
    print(f'Saved {QUEUE_NAME} with {len(STAGES)} entries and first-run auto equip')


original = CONFIG.read_bytes()
expected, payload = prepare(original)
if sys.argv[1:] == ['--apply']:
    apply(original, expected, payload)
elif not sys.argv[1:]:
    print(f'Ready to save {QUEUE_NAME} with {len(STAGES)} entries')
else:
    raise SystemExit('Usage: apply_queue.py [--apply]')
