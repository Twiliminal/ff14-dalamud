import json
import os
import re
import shutil
import tempfile
import time
from pathlib import Path


WORK = Path(__file__).resolve().parent
ROOT = Path.home() / '.xlcore_cn'
LOG = ROOT / 'logs/dalamud.log'
PLUGINS = ROOT / 'devPlugins'
KEYBOUND = PLUGINS / 'KeyboundAuto/KeyboundAuto.dll'
AUTODUTY = PLUGINS / 'AutoDuty/0.0.0.399/AutoDuty.dll'
CONFIG = ROOT / 'pluginConfigs/AutoDuty/AutoDutyConfigV2.json'
GEARSETS = Path.home() / 'ff14/game/My Games/FINAL FANTASY XIV - A Realm Reborn/FFXIV_CHR00438D8134789CC0/GEARSET.DAT'
BRIDGE = ROOT / 'pluginConfigs/KeyboundAuto/.ad-queue-audit-20261125'
REPAIR = ROOT / 'pluginConfigs/KeyboundAuto/.ad-gearset-repair-20261125'
JOBS = (38, 39, 34, 30, 41, 20, 22)


def replace(path, contents):
    fd, name = tempfile.mkstemp(prefix=f'.{path.name}.', dir=path.parent)
    temp = Path(name)
    try:
        with os.fdopen(fd, 'wb') as stream:
            stream.write(contents)
        os.chmod(temp, path.stat().st_mode & 0o777)
        os.replace(temp, path)
    finally:
        temp.unlink(missing_ok=True)


def reload_plugin(path, contents, name, timeout=20):
    assert contents.startswith(b'MZ')
    with LOG.open('rb') as log:
        log.seek(0, os.SEEK_END)
        replace(path, contents)
        # Emit a last-write notification after the atomic replacement for the Wine watcher.
        with path.open('r+b') as stream:
            stream.write(b'MZ')
            stream.flush()
            os.fsync(stream.fileno())
        deadline = time.monotonic() + timeout
        pattern = re.compile(rb'Finished loading ' + name.encode('ascii') + rb'(?:\s|$)')
        observed = b''
        while time.monotonic() < deadline:
            observed += log.read()
            if pattern.search(observed):
                print(f'{name} loaded', flush=True)
                return
            time.sleep(.16)
    raise RuntimeError(f'{name} did not report a successful reload.')


def request(payload, output, timeout=10):
    error = BRIDGE / 'error.txt'
    result = BRIDGE / 'result.json'
    pending = BRIDGE / 'request.json'
    assert not pending.exists()
    error.unlink(missing_ok=True)
    result.unlink(missing_ok=True)
    staged = BRIDGE / 'request.stage'
    staged.write_text(json.dumps(payload), encoding='utf-8')
    os.replace(staged, pending)
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if error.exists():
            raise RuntimeError(error.read_text(encoding='utf-8-sig'))
        if result.exists():
            raw = result.read_bytes()
            data = json.loads(raw)
            (WORK / output).write_bytes(raw)
            return data
        time.sleep(.2)
    raise RuntimeError(f'No response for {output}.')


def check_idle(audit):
    if audit['stage'] != 'Stopped' or audit['inDungeon'] or audit['inCombat']:
        raise RuntimeError('The player or AutoDuty is active. Please retry outside duty when stopped.')
    blocked = set(audit.get('activeConditions', ())) & {
        'Occupied', 'OccupiedInEvent', 'OccupiedInQuestEvent', 'OccupiedInCutSceneEvent', 'WatchingCutscene',
    }
    if blocked:
        raise RuntimeError(f'The game is still in a task event: {sorted(blocked)}.')


def save_gearsets(gearset_request, backup):
    staged = REPAIR / 'request.stage'
    staged.write_text(json.dumps(gearset_request), encoding='utf-8')
    os.replace(staged, REPAIR / 'request.json')
    until = time.monotonic() + 210
    status = None
    while time.monotonic() < until:
        result = REPAIR / 'result.json'
        if result.exists():
            result_data = json.loads(result.read_bytes())
            state = result_data['stage'], result_data['planIndex']
            if state != status:
                status = state
                print('Gearset state:', *state, flush=True)
            if state[0] in ('done', 'failed'):
                shutil.copy2(result, backup / 'gearset-operation.json')
                plan = REPAIR / 'preflight.json'
                if plan.exists():
                    shutil.copy2(plan, backup / 'gearset-preflight.json')
                if not result_data['success'] or not result_data['restored']:
                    raise RuntimeError(f'Gearset operation did not complete: {result_data["failure"]}')
                return
        time.sleep(.4)
    raise RuntimeError('Gearset operation did not report a result.')


def main(gearset_request):
    original_keybound = KEYBOUND.read_bytes()
    original_duty = AUTODUTY.read_bytes()
    assert original_keybound == (WORK.parent / 'ad-job-leveling-20261111/nov19-physical-queue/KeyboundAuto.before-followup.dll').read_bytes()
    assert original_duty == (WORK.parent / 'ad-job-leveling-20261111/upgrade-399/candidate/AutoDuty.dll').read_bytes()
    starting = json.loads(CONFIG.read_bytes())
    backup = Path(tempfile.mkdtemp(prefix='before-install-', dir=WORK))
    shutil.copy2(KEYBOUND, backup / KEYBOUND.name)
    shutil.copy2(AUTODUTY, backup / AUTODUTY.name)
    shutil.copy2(CONFIG, backup / CONFIG.name)
    shutil.copy2(GEARSETS, backup / GEARSETS.name)
    assert not REPAIR.exists()
    BRIDGE.mkdir(exist_ok=False, mode=0o700)
    REPAIR.mkdir(exist_ok=False, mode=0o700)
    duty_changed = False
    queue_saved = False
    try:
        reload_plugin(KEYBOUND, (WORK / 'keybound-candidate/KeyboundAuto.dll').read_bytes(), 'KeyboundAuto')
        before = request({}, 'before-gearsets.json')
        check_idle(before)
        print('Initial gearset capacity:', before.get('gearsetModule'), flush=True)
        save_gearsets(gearset_request, backup)
        after = request({}, 'after-gearsets.json')
        check_idle(after)
        assert before['currentJob'] == after['currentJob'], 'Original job was not restored.'
        assert before['gearsetModule']['current'] == after['gearsetModule']['current'], 'Original gearset was not restored.'
        verified_ids = []
        for job in JOBS:
            owned = [gear for gear in after['sets'] if gear['Job'] == job and not gear['Missing'] and
                     gear['Weapon'] and gear['Soul'] == gear['ExpectedSoul']]
            best = max(owned, key=lambda gear: (gear['ItemLevel'], gear['Index'] == 37))
            verified_ids.append(best['Index'])
            print(best['Abbreviation'], best['Level'], best['Index'], best['ItemLevel'], flush=True)
        duty_changed = True
        reload_plugin(AUTODUTY, (WORK / 'autoduty-candidate/AutoDuty.dll').read_bytes(), 'AutoDuty')
        applied = request({'apply': True, 'gearsets': verified_ids}, 'queue-applied.json', timeout=18)
        if not applied.get('applied') or applied.get('selected') != '七职业练到100':
            raise RuntimeError('The new playlist was not selected.')
        saved = json.loads(CONFIG.read_bytes())
        queue = next(p for p in saved['Playlists'] if p['Name'] == '七职业练到100')
        queue_saved = True
        assert queue['DynamicTrustLeveling'] and queue['SupportBelowTrustLevel']
        assert saved['SelectedPlaylistName'] == '七职业练到100'
        assert [e['gearset'] for e in queue['Entries']] == verified_ids
        assert all(e['DutyMode'] == 'Trust' and e['TerminationConfig']['StopLevelInt'] == 100 for e in queue['Entries'])
        old = next(p for p in starting['Playlists'] if p['Name'] == starting['SelectedPlaylistName'])
        assert next(p for p in saved['Playlists'] if p['Name'] == old['Name']) == old
        print('Verified seven jobs and unchanged prior playlist.', flush=True)
    finally:
        try:
            if duty_changed and not queue_saved:
                reload_plugin(AUTODUTY, original_duty, 'AutoDuty')
        finally:
            try:
                reload_plugin(KEYBOUND, original_keybound, 'KeyboundAuto')
                assert KEYBOUND.read_bytes() == original_keybound
            finally:
                shutil.rmtree(BRIDGE)
                shutil.rmtree(REPAIR)


if __name__ == '__main__':
    import sys

    main(json.loads(sys.argv[1]))
