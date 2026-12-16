#!/usr/bin/env python3
"""Small isolated fixtures. Never imports a live path as a writable fixture root."""
from pathlib import Path
from contextlib import redirect_stdout
from unittest.mock import patch
import copy, hashlib, importlib.util, io, json, tempfile, zipfile

SCRIPT = Path(__file__).with_name('deploy_plugins.py')

def loaded():
    spec = importlib.util.spec_from_file_location('local_plugin_deploy_fixture', SCRIPT)
    m = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(m)
    return m

def fixture(root):
    m = loaded()
    m.ROOT = root
    m.BASE = root/'private-client'
    m.WORK = root/'work'
    m.GAME = root/'game'
    m.CONFIG = m.BASE/'dalamudConfig.json'
    m.BASE.mkdir()
    m.WORK.mkdir()
    m.GAME.mkdir()
    (m.GAME/'ffxivgame.ver').write_text(m.GAME_VERSION)
    (m.GAME/'ffxiv_dx11.exe').write_bytes(b'fixture exe only')
    m.EXE_SHA = m.sha(m.GAME/'ffxiv_dx11.exe')
    assert m.BASE.is_relative_to(root) and m.WORK.is_relative_to(root)
    specs = copy.deepcopy(m.SPECS)
    config = {'DevPluginLoadLocations': {'$values': []}, 'DevPluginSettings': {},
              'DefaultProfile': {'guid': 'default', 'states': {'IINACT-GUID': True}},
              'SavedProfiles': [{'$id': '42', 'guid': 'saved', 'unchanged': False}],
              'Unrelated': {'Nested': [1, 'preserve']}}
    for index, s in enumerate(specs):
        name = s['name']
        old = m.BASE/s['kind']/name/s['old']
        old.mkdir(parents=True)
        old_manifest = {'InternalName': name, 'AssemblyVersion': s['old'],
                        'WorkingPluginId': name+'-GUID', 'InstalledFromUrl': 'fixture://source',
                        'Disabled': bool(index % 2), 'Testing': False,
                        'ScheduledForDeletion': False, 'IsThirdParty': True, '_Dip17Channel': 'fixture'}
        (old/(name+'.json')).write_text(json.dumps(old_manifest))
        (old/(name+'.dll')).write_bytes(('old '+name).encode())
        (old/'preserve-original-dependency.dll').write_bytes(b'old dependency')
        s['old_main_sha'] = m.sha(old/(name+'.dll'))
        payload = m.WORK/'plugins/candidates'/name/'payload'
        payload.mkdir(parents=True)
        manifest = {'InternalName': name, 'AssemblyVersion': s['new'], 'DalamudApiLevel': 15}
        (payload/(name+'.json')).write_text(json.dumps(manifest))
        (payload/(name+'.dll')).write_bytes(('new '+name).encode())
        (payload/'complete-dependency.dll').write_bytes(b'complete author payload')
        archive = payload.parent/'release.zip'
        with zipfile.ZipFile(archive, 'w') as z:
            for p in sorted(payload.iterdir()): z.write(p, p.name)
        s['archive_sha'] = m.sha(archive)
        override = m.WORK/(name+'-verified-patch.dll')
        override.write_bytes(('patched '+name).encode())
        s['overrides'] = {'verified-patch.dll': (override, m.sha(override))}
        if s['kind'] == 'devPlugins':
            path = str(old/(name+'.dll'))
            config['DevPluginLoadLocations']['$values'].append({'Path': path, 'IsEnabled': False if index else True})
            config['DevPluginSettings'][path] = {'$id': str(index), 'StartOnBoot': bool(index), 'GUID': name+'-GUID'}
    m.SPECS = specs
    m.CONFIG.write_bytes(b'\xef\xbb\xbf'+json.dumps(config).encode())
    data = m.BASE/'pluginConfigs/AutoDuty/paths'
    data.mkdir(parents=True)
    (data/'route.json').write_bytes(b'{"route": "private fixture"}')
    (data.parent.parent/'unrelated.json').write_bytes(b'{"keep":true}')
    m.process_guard = lambda: None
    return m

def snapshot(m):
    return {'config': m.CONFIG.read_bytes(), 'protected': m.protected_data(),
            'old': {s['name']: m.ensure_tree(m.BASE/s['kind']/s['name']/s['old']) for s in m.SPECS}}

def assert_originals(m, before):
    assert m.protected_data() == before['protected']
    for s in m.SPECS:
        assert m.ensure_tree(m.BASE/s['kind']/s['name']/s['old']) == before['old'][s['name']]

def no_new(m):
    return all(not (m.BASE/s['kind']/s['name']/s['new']).exists() for s in m.SPECS)

def run(m):
    with redirect_stdout(io.StringIO()):
        m.execute(hashlib.sha256(m.CONFIG.read_bytes()).hexdigest())

def expect_failure(fn):
    try: fn()
    except (OSError, RuntimeError): return
    raise AssertionError('Expected failure was not raised')

results = []
for case in ['complete-install', 'second-directory-rename-failure', 'config-replace-failure',
             'receipt-failure-after-config', 'unknown-concurrent-config',
             'game-running', 'wrong-game-version', 'preexisting-target', 'candidate-tamper']:
    with tempfile.TemporaryDirectory(prefix='plugin-deploy-fixture-') as tmp:
        m = fixture(Path(tmp)); before = snapshot(m)
        real_rename, real_replace, real_write = m.os.rename, m.os.replace, m.write_json
        if case == 'complete-install':
            run(m)
            changed, _ = m.transform_config(json.loads(before['config'].decode('utf-8-sig')))
            assert m.read(m.CONFIG) == changed
            for s in m.SPECS:
                new = m.BASE/s['kind']/s['name']/s['new']
                assert (new/'complete-dependency.dll').read_bytes() == b'complete author payload'
                assert m.sha(new/'verified-patch.dll') == s['overrides']['verified-patch.dll'][1]
                old_manifest = m.read(m.BASE/s['kind']/s['name']/s['old']/(s['name']+'.json'))
                new_manifest = m.read(new/(s['name']+'.json'))
                assert all(new_manifest[k] == old_manifest[k] for k in m.LOCAL_FIELDS)
        elif case == 'second-directory-rename-failure':
            target = m.BASE/'devPlugins/Questionable'/m.SPECS[1]['new']
            def rename(src, dst):
                if Path(dst) == target: raise OSError('fixture second rename failure')
                return real_rename(src, dst)
            with patch.object(m.os, 'rename', side_effect=rename): expect_failure(lambda: run(m))
            assert no_new(m) and m.CONFIG.read_bytes() == before['config']
        elif case == 'config-replace-failure':
            state = {'once': False}
            def replace(src, dst):
                if Path(dst) == m.CONFIG and not state['once']:
                    state['once'] = True; raise OSError('fixture config replace failure')
                return real_replace(src, dst)
            with patch.object(m.os, 'replace', side_effect=replace): expect_failure(lambda: run(m))
            assert no_new(m) and m.CONFIG.read_bytes() == before['config']
        elif case == 'receipt-failure-after-config':
            state = {'once': False}
            def write(path, data):
                if data.get('config_written') and not state['once']:
                    state['once'] = True; raise OSError('fixture after config write')
                return real_write(path, data)
            with patch.object(m, 'write_json', side_effect=write): expect_failure(lambda: run(m))
            assert no_new(m) and m.CONFIG.read_bytes() == before['config']
        elif case == 'unknown-concurrent-config':
            state = {'calls': 0}; unknown = b'{"other-writer":true}'
            def guard():
                state['calls'] += 1
                if state['calls'] == 5: m.CONFIG.write_bytes(unknown)
            m.process_guard = guard
            expect_failure(lambda: run(m))
            assert m.CONFIG.read_bytes() == unknown
            assert not no_new(m)
            receipts = list((m.WORK/'private-plugin-backups').glob('*/receipt.private.json'))
            assert len(receipts) == 1 and m.read(receipts[0])['status'] == 'recovery_blocked_unknown_config'
        elif case == 'game-running':
            def guard(): raise RuntimeError('fixture game running')
            m.process_guard = guard
            expect_failure(lambda: run(m)); assert no_new(m) and m.CONFIG.read_bytes() == before['config']
            assert not (m.WORK/'private-plugin-backups').exists()
        elif case == 'wrong-game-version':
            (m.GAME/'ffxivgame.ver').write_text('old version')
            expect_failure(lambda: run(m)); assert no_new(m) and m.CONFIG.read_bytes() == before['config']
            assert not (m.WORK/'private-plugin-backups').exists()
        elif case == 'preexisting-target':
            s = m.SPECS[0]; target = m.BASE/s['kind']/s['name']/s['new']
            target.mkdir(); (target/'keep.txt').write_bytes(b'unrelated existing content')
            expect_failure(lambda: run(m)); assert (target/'keep.txt').read_bytes() == b'unrelated existing content'
            assert m.CONFIG.read_bytes() == before['config'] and not (m.WORK/'private-plugin-backups').exists()
        elif case == 'candidate-tamper':
            (m.WORK/'plugins/candidates/AutoDuty/payload/complete-dependency.dll').write_bytes(b'tampered')
            expect_failure(lambda: run(m)); assert no_new(m) and m.CONFIG.read_bytes() == before['config']
            assert not (m.WORK/'private-plugin-backups').exists()
        assert_originals(m, before)
        results.append({'case': case, 'passed': True})
print(json.dumps({'script_sha256': hashlib.sha256(SCRIPT.read_bytes()).hexdigest(),
                  'fixtures': results, 'passed': len(results), 'total': len(results),
                  'all_write_roots_are_temporary': True, 'live_written': False}, indent=2))
