from pathlib import Path
import json
import os
import signal
import tempfile
import time

configuration = Path.home() / ".config" / "karabiner" / "karabiner.json"
original = configuration.read_bytes()
mode = configuration.stat().st_mode & 0o777
asset = json.loads(Path("work/keyboard-test-karabiner-2.json").read_bytes())
rule, = asset["rules"]
saved = json.loads(original)
profile, = [p for p in saved["profiles"] if p.get("selected")]
modifications = profile.setdefault("complex_modifications", {})
rules = modifications.setdefault("rules", [])
assert all(r.get("description") != rule["description"] for r in rules)
rules.insert(0, rule)
temporary = (json.dumps(saved, ensure_ascii=False, indent=2) + "\n").encode()

def atomic_write(data):
    descriptor, name = tempfile.mkstemp(prefix=".tartarus-", dir=configuration.parent)
    try:
        with os.fdopen(descriptor, "wb") as output:
            os.fchmod(output.fileno(), mode)
            output.write(data)
        os.replace(name, configuration)
    finally:
        if os.path.exists(name):
            os.unlink(name)

def interrupted(*_):
    raise KeyboardInterrupt

signal.signal(signal.SIGTERM, interrupted)
signal.signal(signal.SIGINT, interrupted)
backup = Path("work/karabiner-rules-before.json")
backup.write_bytes(original)
backup.chmod(0o600)
try:
    atomic_write(temporary)
    print("Temporary V2 Pro rule activated.", flush=True)
    time.sleep(145)
except KeyboardInterrupt:
    pass
finally:
    current = configuration.read_bytes()
    if current == temporary:
        atomic_write(original)
        print("Original Karabiner configuration restored byte for byte.", flush=True)
        backup.unlink()
    elif current != original:
        updated = json.loads(current)
        removed = 0
        for entry in updated["profiles"]:
            if entry.get("name") == profile.get("name"):
                entries = entry.get("complex_modifications", {}).get("rules", [])
                if rule in entries:
                    entries.remove(rule)
                    removed += 1
        if removed == 1:
            atomic_write((json.dumps(updated, ensure_ascii=False, indent=2) + "\n").encode())
            print("Removed just the temporary rule and retained concurrent edits.", flush=True)
            backup.unlink()
        else:
            print("Karabiner settings changed concurrently, backup retained.", flush=True)
