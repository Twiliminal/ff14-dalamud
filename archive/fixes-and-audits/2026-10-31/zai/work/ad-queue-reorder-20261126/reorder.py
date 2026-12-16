import json
import shutil
import sys
import time
from pathlib import Path

work = Path(__file__).resolve().parent
sys.path.insert(0, str(work.parent / 'ad-queue-20261125'))
import live_queue as client

client.WORK = work
client.BRIDGE = client.BRIDGE.with_name('.ad-queue-reorder-20261126')
queue_name = '七职业练到100'
expected = [43, 23, 29, 45, 22, 44]
starting_order = [37, 43, 29, 22, 44, 45, 23]


def selected_queue(config):
    assert config['SelectedPlaylistName'] == queue_name
    queues = [q for q in config['Playlists'] if q['Name'] == queue_name]
    assert len(queues) == 1
    return queues[0]


original = client.KEYBOUND.read_bytes()
known_original = work.parent / 'ad-job-leveling-20261111/nov19-physical-queue/KeyboundAuto.before-followup.dll'
assert original == known_original.read_bytes(), 'Unexpected KeyboundAuto build'
saved_before = client.CONFIG.read_bytes()
before = json.loads(saved_before)
rows_before = selected_queue(before)['Entries']
assert [e['gearset'] for e in rows_before] == starting_order
(work / 'AutoDutyConfigV2.before.json').write_bytes(saved_before)
(work / 'KeyboundAuto.before.dll').write_bytes(original)
client.BRIDGE.mkdir(mode=0o700, exist_ok=False)
try:
    client.reload_plugin(client.KEYBOUND, (work / 'keybound-candidate/KeyboundAuto.dll').read_bytes(), 'KeyboundAuto')
    result = client.request({}, 'reorder-result.json', timeout=18)
    print(json.dumps(result, ensure_ascii=False), flush=True)
    assert result['oldGearsets'] == starting_order and result['newGearsets'] == expected
    assert result['selected'] == queue_name and result['dancerLevel'] >= 100
    if result['stage'] != 'Stopped':
        assert result['activeGearset'] == starting_order[result['oldIndex']]
    deadline = time.monotonic() + 5
    while True:
        after = json.loads(client.CONFIG.read_bytes())
        rows_after = selected_queue(after)['Entries']
        if [e['gearset'] for e in rows_after] == expected:
            break
        if time.monotonic() >= deadline:
            raise RuntimeError('The expected playlist was not persisted to disk.')
        time.sleep(0.2)

    by_gearset = {e['gearset']: e for e in rows_before}
    for row in rows_after:
        original_row = by_gearset[row['gearset']]
        assert row == original_row, (row['gearset'], row['curCount'], original_row['curCount'])
    selected_queue(before)['Entries'] = [by_gearset[gearset] for gearset in expected]
    assert after['Playlists'] == before['Playlists'], 'Unexpected difference in playlists'
    print('Saved order and existing entry settings verified.', flush=True)
finally:
    try:
        client.reload_plugin(client.KEYBOUND, original, 'KeyboundAuto')
        assert client.KEYBOUND.read_bytes() == original
    finally:
        shutil.rmtree(client.BRIDGE)
