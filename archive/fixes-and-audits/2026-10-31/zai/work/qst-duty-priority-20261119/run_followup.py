import hashlib
import json
import os
from pathlib import Path
import shutil
import sys
import time

WORK = Path(__file__).parent
BASE = Path.home()/'.xlcore_cn'
TARGET = BASE/'devPlugins/KeyboundAuto/KeyboundAuto.dll'
ORIGINAL = WORK/'KeyboundAuto.before-followup.dll'
CANDIDATE = WORK/'keybound-candidate/KeyboundAuto.dll'
BRIDGE = BASE/'pluginConfigs/KeyboundAuto/.qst-unlock-followup-20261119'


def install(binary, wake=False):
    staged = TARGET.with_name('.KeyboundAuto.dll.next')
    shutil.copy2(binary, staged)
    os.replace(staged, TARGET)
    if wake:
        with TARGET.open('r+b') as handle:
            handle.write(b'MZ')
            handle.flush()
            os.fsync(handle.fileno())


def request(payload, destination, reload):
    BRIDGE.mkdir(mode=0o700, exist_ok=True)
    pending = BRIDGE/'request.json'
    assert not pending.exists()
    check = (BRIDGE/'error.txt', BRIDGE/'result.json')
    for path in check:
        path.unlink(missing_ok=True)
    if reload:
        assert not json.loads((BASE/'pluginConfigs/KeyboundAuto.json').read_text())['Enabled']
        assert hashlib.sha256(ORIGINAL.read_bytes()).hexdigest() == hashlib.sha256(TARGET.read_bytes()).hexdigest()
    staged = BRIDGE/'request.stage'
    staged.write_text(json.dumps(payload))
    try:
        if reload:
            log = BASE/'logs/dalamud.log'
            start = log.stat().st_size
            install(CANDIDATE, True)
            for _ in range(75):
                with log.open('rb') as stream:
                    stream.seek(start)
                    if b'Finished loading KeyboundAuto' in stream.read():
                        break
                time.sleep(.2)
            else:
                raise RuntimeError('KeyboundAuto did not reload.')
        os.replace(staged, pending)
        for _ in range(90):
            if check[0].exists():
                raise RuntimeError(check[0].read_text()[:2000])
            if check[1].exists():
                try:
                    result = json.loads(check[1].read_text())
                except ValueError:
                    time.sleep(.2)
                    continue
                shutil.copy2(check[1], destination)
                print({k:result[k] for k in ('before','after','added','currentJob','level')}, 'quest checks',len(result['quests']))
                return
            time.sleep(.2)
        raise RuntimeError('Missing QST result.')
    finally:
        if reload:
            install(ORIGINAL)
        pending.unlink(missing_ok=True)
        staged.unlink(missing_ok=True)


if __name__ == '__main__':
    request_path, result_path = map(Path, sys.argv[1:3])
    request(json.loads(request_path.read_text()), result_path, '--reload' in sys.argv[3:])
