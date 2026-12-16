from datetime import datetime
from hashlib import sha256
from pathlib import Path
import json
import os
import re
import shutil
import stat
import tempfile


WORK = Path(__file__).resolve().parent
ROOT = Path.home() / ".xlcore_cn"
CONFIG = ROOT / "pluginConfigs/AutoDuty/AutoDutyConfigV2.json"
DLL = ROOT / "devPlugins/AutoDuty/0.0.0.395/AutoDuty.dll"
CANDIDATE = WORK / "local-build/queue-selection-candidate/AutoDuty.dll"
ORIGINAL_DLL_HASH = "edd86b901ef432fbb107fa71e55ad3bbf38397e18c0b0014587219f4b3bc3876"
QUEUE_NAME = "六职业练到100"


def require_unloaded():
    pattern = r"\[LocalPlugin\] (Finished unloading AutoDuty|Unloading AutoDuty|Loading AutoDuty\.dll|Finished loading AutoDuty)\b"
    log = (ROOT / "logs/dalamud.log").read_text(errors="replace")
    events = re.findall(pattern, log)
    if not events or events[-1] != "Finished unloading AutoDuty":
        raise RuntimeError("AutoDuty is not confirmed unloaded.")


def replace(path, data):
    fd, temporary = tempfile.mkstemp(dir=path.parent, prefix=f".{path.name}.")
    try:
        with os.fdopen(fd, "wb") as handle:
            handle.write(data)
        os.chmod(temporary, stat.S_IMODE(path.stat().st_mode))
        os.replace(temporary, path)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)


def prepare_config(original):
    settings = json.loads(original.decode("utf-8-sig"))
    playlist = next(p for p in settings["Playlists"] if p["Name"] == QUEUE_NAME)
    if not playlist.get("DynamicTrustLeveling") or not playlist["Entries"]:
        raise RuntimeError("The saved dynamic Trust playlist is missing.")
    if not all(e["DutyMode"] == "Trust" for e in playlist["Entries"]):
        raise RuntimeError("The saved playlist now contains a non-Trust entry.")
    profile = next(p for p in settings["profileData"] if p["Name"] == settings["DefaultConfigName"])["Config"]
    settings["SelectedPlaylistName"] = QUEUE_NAME
    profile["Meta"]["AutoDutyModeEnum"] = "Playlist"
    encoded = json.dumps(settings, ensure_ascii=False, indent=2)
    if original.endswith(b"\n"):
        encoded += "\n"
    if b"\r\n" in original:
        encoded = encoded.replace("\n", "\r\n")
    encoding = "utf-8-sig" if original.startswith(b"\xef\xbb\xbf") else "utf-8"
    return settings, playlist, encoded.encode(encoding)


def install():
    require_unloaded()
    original_dll = DLL.read_bytes()
    original_config = CONFIG.read_bytes()
    if sha256(original_dll).hexdigest() != ORIGINAL_DLL_HASH:
        raise RuntimeError("The installed AutoDuty DLL has changed.")
    settings, playlist, new_config = prepare_config(original_config)
    new_dll = CANDIDATE.read_bytes()
    if not new_dll.startswith(b"MZ") or b"SelectedPlaylistName" not in new_dll:
        raise RuntimeError("The candidate does not contain the playlist selection fix.")
    backup = WORK / f"before-queue-selection-{datetime.now():%Y%m%d-%H%M%S}"
    backup.mkdir(mode=0o700)
    shutil.copy2(DLL, backup / DLL.name)
    shutil.copy2(CONFIG, backup / CONFIG.name)
    require_unloaded()
    if DLL.read_bytes() != original_dll or CONFIG.read_bytes() != original_config:
        raise RuntimeError("AutoDuty changed while preparing the update.")
    changed = []
    try:
        replace(DLL, new_dll)
        changed.append((DLL, original_dll))
        require_unloaded()
        replace(CONFIG, new_config)
        changed.append((CONFIG, original_config))
        if DLL.read_bytes() != new_dll or json.loads(CONFIG.read_text(encoding="utf-8-sig")) != settings:
            raise RuntimeError("Installed files differ from the verified candidate.")
    except Exception:
        for path, original in reversed(changed):
            replace(path, original)
        raise
    print("Installed:", sha256(new_dll).hexdigest())
    print("Selected Trust queue:", playlist["Name"], "gearsets:", [e["gearset"] for e in playlist["Entries"]])
    print("Backup:", backup)


if __name__ == "__main__":
    install()
