from pathlib import Path
import json
import os
import signal
import subprocess
import tempfile
import time

root = Path.cwd()
conf = Path.home() / ".config" / "karabiner" / "karabiner.json"
original = conf.read_bytes()
mode = conf.stat().st_mode & 0o777
backup = root / "work" / "karabiner-before.json"
backup.write_bytes(original)
backup.chmod(0o600)
ignore = {"identifiers": {"is_keyboard": True, "product_id": 747, "vendor_id": 5426}, "ignore": True}
saved = json.loads(original)
profiles = [p for p in saved["profiles"] if p.get("selected")]
if len(profiles) != 1:
    raise SystemExit("Expected exactly one selected Karabiner profile.")
devices = profiles[0].setdefault("devices", [])
if any(dev.get("identifiers") == ignore["identifiers"] for dev in devices):
    raise SystemExit("An exact matching entry appeared since readback. Aborting temporary change.")
devices.append(ignore)
temporary = (json.dumps(saved, ensure_ascii=False, indent=2) + "\n").encode()

def atomic_write(data):
    fd, name = tempfile.mkstemp(prefix=".tartarus-", dir=conf.parent)
    try:
        with os.fdopen(fd, "wb") as fh:
            os.fchmod(fh.fileno(), mode)
            fh.write(data)
        os.replace(name, conf)
    finally:
        if os.path.exists(name):
            os.unlink(name)

def interrupted(*_):
    raise KeyboardInterrupt

signal.signal(signal.SIGTERM, interrupted)
signal.signal(signal.SIGINT, interrupted)
child = None
try:
    atomic_write(temporary)
    print("Temporarily released only Karabiner's Tartarus boot keyboard.", flush=True)
    time.sleep(1.25)
    for _ in range(4):
        child = subprocess.Popen(
            [root / "work" / "swift-build" / "release" / "tartarus",
             "capture", "--raw", "--seconds", "150"],
        )
        try:
            status = child.wait(timeout=1.5)
        except subprocess.TimeoutExpired:
            child.wait()
            break
        if status == 0:
            break
        time.sleep(1.25)
except KeyboardInterrupt:
    pass
finally:
    if child is not None and child.poll() is None:
        child.terminate()
        child.wait(timeout=3)
    current = conf.read_bytes()
    if current == temporary:
        atomic_write(original)
        backup.unlink()
        print("Karabiner file restored byte for byte.", flush=True)
    elif current != original:
        updated = json.loads(current)
        removed = 0
        for profile in updated["profiles"]:
            if profile.get("name") == profiles[0].get("name"):
                current_devices = profile.get("devices", [])
                if ignore in current_devices:
                    current_devices.remove(ignore)
                    removed += 1
        if removed == 1:
            atomic_write((json.dumps(updated, ensure_ascii=False, indent=2) + "\n").encode())
            backup.unlink()
            print("Removed the temporary device entry and retained concurrent edits.", flush=True)
        else:
            print("Karabiner settings changed concurrently, backup retained.", flush=True)
