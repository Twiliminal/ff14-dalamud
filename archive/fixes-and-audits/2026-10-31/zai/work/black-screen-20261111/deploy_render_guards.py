#!/usr/bin/env python3
"""Replace reviewed render guards atomically; preserve the active safe-mode game."""
from pathlib import Path
import datetime
import hashlib
import json
import os
import shutil
import stat
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent
APP = Path('/Applications/XIVLauncherCN.Core.app')
EXE = Path('Contents/Resources/XIVLauncher.Core')
CANDIDATE_APP = ROOT / 'hidden-render-guard/XIVLauncherCN.Core.hidden-render.candidate.app'
APP_RECEIPT = json.loads((ROOT / 'hidden-render-guard/app-candidate-receipt.json').read_text())
BOSS = Path('/Users/twiliminal/.xlcore_cn/devPlugins/BossMod/7.5.7.5/BossMod.dll')
CANDIDATE_BOSS = ROOT.parent / 'black-screen-audit-20261111/bossmod-empty-pass/patched/BossMod.dll'
CFG = Path('/Users/twiliminal/.xlcore_cn/dalamudConfig.json')
OLD_APP = '0afbc2b05ba256e81fbcd3dda9e1d733f29185a3c32bbac4c20d920227c02b7e'
NEW_APP = 'e8647ef303dc0ce5065d5da549d9a2fa37f9fb7081c7ea69409e955b3453bcc5'
OLD_BOSS = '00953c7bf639ef4c49b0ef05ccc686ba18c6526d43de3d24cf6e311dc6399c41'
NEW_BOSS = 'd264a86b643c0115186654b6733598a277260c152405afbff304dd218c7bb020'

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def app_inventory(path):
    result = {}
    for p in path.rglob('*'):
        if p.is_symlink():
            raise RuntimeError('Unexpected app symlink')
        if p.is_file():
            result[str(p.relative_to(path))] = {
                'sha256': sha(p), 'mode': oct(stat.S_IMODE(p.stat().st_mode)), 'size': p.stat().st_size,
            }
    return result

def verify_signature(path):
    subprocess.run(['/usr/bin/codesign', '--verify', '--deep', '--strict', str(path)], check=True)

def boss_is_not_loaded():
    lines = Path('/Users/twiliminal/.xlcore_cn/logs/dalamud.log').read_text(errors='replace').splitlines()
    start = max(i for i, line in enumerate(lines) if 'This is Dalamud - Core:' in line)
    current = lines[start:]
    if any('Finished loading' in line for line in current):
        raise RuntimeError('Plugins have been loaded in the active game; refusing this offline replacement')
    if not any('load policy forbids' in line and 'Boss Mod' in line for line in current):
        raise RuntimeError('Expected active no-plugin diagnostic session is not confirmed')

def atomic_file(path, data, mode):
    fd, temporary = tempfile.mkstemp(prefix='.codex-render-guard-', dir=path.parent)
    try:
        os.fchmod(fd, mode)
        with os.fdopen(fd, 'wb') as f:
            f.write(data)
            f.flush()
            os.fsync(f.fileno())
        os.replace(temporary, path)
        d = os.open(path.parent, os.O_RDONLY)
        try:
            os.fsync(d)
        finally:
            os.close(d)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)

assert sha(APP / EXE) == OLD_APP, 'Installed launcher changed'
assert sha(CANDIDATE_APP / EXE) == NEW_APP, 'Candidate launcher changed'
assert sha(BOSS) == OLD_BOSS and sha(CANDIDATE_BOSS) == NEW_BOSS, 'BossMod input/candidate changed'
assert Path('/Users/twiliminal/ff14/game/ffxivgame.ver').read_text().strip() == '2026.11.03.0000.0000'
boss_is_not_loaded()
cfg_before = CFG.read_bytes()
cfg_object = json.loads(cfg_before)
assert cfg_object.get('PluginSafeMode') is False, 'One-shot diagnostic mode must already have reset'
protected = {k: v for k, v in cfg_object.items()
             if any(s in k.lower() for s in ('profile', 'collection', 'devplugin', 'workingplugin'))}
expected_files = APP_RECEIPT['files']
assert app_inventory(CANDIDATE_APP) == expected_files
verify_signature(CANDIDATE_APP)

private = ROOT / 'private'
private.mkdir(exist_ok=True, mode=0o700)
os.chmod(private, 0o700)
tx = private / ('render-guards-' + datetime.datetime.now().strftime('%Y%m%d-%H%M%S'))
tx.mkdir(mode=0o700)
backup_app = tx / 'launcher-before.app'
rejected_app = tx / 'launcher-rejected.app'
backup_boss = tx / 'BossMod.before.dll'
shutil.copy2(BOSS, backup_boss)
assert sha(backup_boss) == OLD_BOSS
staged = Path('/Applications/.XIVLauncherCN.Core.render-guards-20261111.app')
assert not staged.exists(), 'Staging directory already exists'
assert APP.stat().st_dev == tx.stat().st_dev, 'Atomic app rename requires one volume'
subprocess.run(['/usr/bin/ditto', str(CANDIDATE_APP), str(staged)], check=True)
assert app_inventory(staged) == expected_files
verify_signature(staged)
boss_is_not_loaded()
assert sha(APP / EXE) == OLD_APP and sha(BOSS) == OLD_BOSS, 'Live source changed during staging'
receipt_path = tx / 'receipt.json'
def receipt(state, **kw):
    receipt_path.write_text(json.dumps(dict(state=state, **kw), indent=2) + '\n')
receipt('prepared')
app_moved = False
try:
    # Rename retains the old executable inode for the currently running launcher.
    # Every shared runtime/resource is byte-identical; no running process is stopped.
    os.rename(APP, backup_app)
    app_moved = True
    os.rename(staged, APP)
    verify_signature(APP)
    assert app_inventory(APP) == expected_files
    atomic_file(BOSS, CANDIDATE_BOSS.read_bytes(), stat.S_IMODE(BOSS.stat().st_mode))
    assert sha(BOSS) == NEW_BOSS
    after = json.loads(CFG.read_bytes())
    assert {k: after.get(k) for k in protected} == protected, 'Protected plugin registrations changed'
    assert after.get('PluginSafeMode') is False
    result = {
        'state': 'installed_for_next_normal_start',
        'installed_at_utc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
        'launcher_executable_sha256': NEW_APP,
        'bossmod_sha256': NEW_BOSS,
        'launcher_signature_verified': True,
        'active_game_or_launcher_stopped': False,
        'profiles_registrations_and_enabled_states_preserved': True,
        'one_shot_safe_mode_reset': True,
        'graphics_wine_network_settings_changed': False,
        'full_plugin_restart_after_fix_verified': False,
        'backup_directory': str(tx),
    }
    receipt('installed', **{k: v for k, v in result.items() if k != 'state'})
    (ROOT / 'deployment-result.json').write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps({k: v for k, v in result.items() if k != 'backup_directory'}, indent=2))
except BaseException:
    if sha(BOSS) == NEW_BOSS:
        atomic_file(BOSS, backup_boss.read_bytes(), stat.S_IMODE(BOSS.stat().st_mode))
    if app_moved:
        if APP.exists():
            os.rename(APP, rejected_app)
        os.rename(backup_app, APP)
    receipt('previous_files_restored')
    raise
