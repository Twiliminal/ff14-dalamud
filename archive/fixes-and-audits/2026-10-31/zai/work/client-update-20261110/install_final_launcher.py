#!/usr/bin/python3
"""Install a verified launcher candidate while preserving the previous app."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

candidate = Path(sys.argv[1]).resolve()
expected_hash = sys.argv[2]
root = Path(__file__).resolve().parent
installed = Path('/Applications/XIVLauncherCN.Core.app')
staged = Path('/Applications/.XIVLauncherCN.Core.20261110-final.app')
backup = root / 'launcher-bridge/installed-before-dalamud-thread-fix.app'
rejected = root / 'launcher-bridge/rejected-final.app'
receipt = root / 'launcher-bridge/final-installation-result.json'
exe = Path('Contents/Resources/XIVLauncher.Core')

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def inventory(app):
    result = {}
    for path in app.rglob('*'):
        if path.is_symlink():
            raise RuntimeError('Unexpected app symlink: ' + str(path))
        if path.is_file():
            result[str(path.relative_to(app))] = (sha(path), path.stat().st_mode & 0o7777)
    return result

def verify(app):
    subprocess.run(['/usr/bin/codesign', '--verify', '--deep', '--strict', str(app)], check=True)

def save(state, **fields):
    receipt.write_text(json.dumps(dict(state=state, installed=str(installed),
        previous_app_backup=str(backup), **fields), indent=2) + '\n')

if sha(installed / exe) != 'ca35a2361a4a7a9c0ea71c584f346a38062c222b4b63fe0a1b8e128cddf08e78':
    raise RuntimeError('Live app differs from the audited pre-fix version')
if sha(candidate / exe) != expected_hash:
    raise RuntimeError('Candidate executable does not match frozen hash')
for path in (staged, backup, rejected):
    if path.exists():
        raise RuntimeError('Refusing to overwrite: ' + str(path))
processes = subprocess.check_output(['/bin/ps', '-axo', 'comm='], text=True).splitlines()
if any(str(installed) + '/Contents/' in p for p in processes):
    raise RuntimeError('Close the launcher window before replacing its app')
if installed.stat().st_dev != backup.parent.stat().st_dev:
    raise RuntimeError('App replacement requires same-volume atomic renames')
verify(candidate)
expected_files = inventory(candidate)
subprocess.run(['/usr/bin/ditto', str(candidate), str(staged)], check=True)
if inventory(staged) != expected_files:
    raise RuntimeError('Staged files or modes differ from the signed candidate')
verify(staged)
save('staged', candidate_sha256=expected_hash, verified_files=len(expected_files))
processes = subprocess.check_output(['/bin/ps', '-axo', 'comm='], text=True).splitlines()
if any(str(installed) + '/Contents/' in p for p in processes):
    raise RuntimeError('Launcher was opened during staging; live app remains unchanged')
os.rename(installed, backup)
try:
    save('previous_app_retained', candidate_sha256=expected_hash)
    os.rename(staged, installed)
    if inventory(installed) != expected_files:
        raise RuntimeError('Installed files or modes differ from the signed candidate')
    verify(installed)
    save('installed', executable_sha256=sha(installed / exe), verified_files=len(expected_files),
         deep_strict_codesign_verified=True, game_process_stopped=False,
         wine_dxmt_network_configuration_changed=False, plugin_configuration_changed=False,
         game_login_verified=False)
except BaseException:
    if installed.exists():
        os.rename(installed, rejected)
    os.rename(backup, installed)
    save('previous_app_restored')
    raise
print(receipt.read_text())
