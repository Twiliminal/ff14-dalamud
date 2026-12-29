"""Order the three island startup tasks in a serial CharacterEntry installation."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
from uuid import UUID

ORDER = {"MappingTheRealm": ("2.0.0.2", -100), "BOCCHI": ("5.1.0.2", -110)}
SONAR = ("SonarPlugin", "15.758.0.0")


def load(root, name, version):
    directory = root / "installedPlugins" / name
    if any(p.is_symlink() for p in (directory.parent, directory, directory / version)):
        raise ValueError(f"请先核实 {name} 的安装路径")
    path = directory / version / f"{name}.json"
    if path.is_symlink() or sorted(directory.glob(f"*/{name}.json")) != [path]:
        raise ValueError(f"需要唯一的 {name} {version} 清单")
    raw = path.read_bytes()
    m = json.loads(raw.decode("utf-8-sig"))
    if (m["InternalName"], m["AssemblyVersion"]) != (name, version):
        raise ValueError(f"{name} 版本不符")
    if m.get("LoadSync", False) or m.get("LoadRequiredState", 0) not in (None, 0):
        raise ValueError(f"{name} 不在相同的卫月启动阶段")
    return path, raw, m


def replace(path, old, new):
    writer = tempfile.NamedTemporaryFile(dir=path.parent, delete=False)
    tmp = Path(writer.name)
    try:
        with writer:
            writer.write(new)
        tmp.chmod(path.stat().st_mode & 0o777)
        if path.is_symlink() or path.read_bytes() != old:
            raise ValueError(f"{path.name} 在操作期间变化")
        os.replace(tmp, path)
    finally:
        tmp.unlink(missing_ok=True)


def update_preferences(root, ids, protect):
    """Patch only the JSON.NET preference object. Other plugins and global settings stay intact."""
    path = root / "dalamudConfig.json"
    if path.is_symlink():
        raise ValueError("请先核实卫月配置路径")
    raw = path.read_bytes()
    text = raw.decode("utf-8")
    config = json.loads(text)
    key = "PluginAutoUpdatePreferences"
    block = config[key]
    matches = list(re.finditer(r'"PluginAutoUpdatePreferences"\s*:\s*', text))
    if len(matches) != 1 or not isinstance(block, dict) or not isinstance(block.get("$values"), list):
        raise ValueError("不支持此卫月自动更新配置格式")
    at = matches[0].end()
    original, end = json.JSONDecoder().raw_decode(text, at)
    if original != block:
        raise ValueError("自动更新配置位置异常")
    prefs = block["$values"]
    for ident in ids:
        existing = [p for p in prefs if UUID(p["WorkingPluginId"]) == ident]
        if len(existing) > 1 or (existing and existing[0].get("Kind") != 0):
            raise ValueError("已设置单独的自动更新规则，保留原设置")
        if protect and not existing:
            prefs.append({"$type": "Dalamud.Configuration.Internal.AutoUpdatePreference, Dalamud",
                          "WorkingPluginId": str(ident), "Kind": 0})
        if not protect and existing:
            prefs.remove(existing[0])
    if original == block:
        return None
    newline = "\r\n" if "\r\n" in text else "\n"
    value = json.dumps(block, indent=2, ensure_ascii=False).replace("\n", newline + "  ")
    out = (text[:at] + value + text[end:]).encode("utf-8")
    if json.loads(out) != config:
        raise ValueError("卫月更新设置回读不一致")
    return path, raw, out


def configure(root, action, updates=False):
    _, _, sonar = load(root, *SONAR)
    if sonar.get("LoadPriority", 0) != 0:
        raise ValueError("Sonar 使用了自定义优先级，请保留原设置")
    changes, result = [], {SONAR[0]: 0}
    ids = []
    for name, (version, target) in ORDER.items():
        if name == "MappingTheRealm" and (root / "installedPlugins" / name / "2.0.0.6" / (name + ".json")).is_file():
            version = "2.0.0.6"
        path, raw, m = load(root, name, version)
        if updates:
            ids.append(UUID(m["WorkingPluginId"]))
        priority = m.get("LoadPriority", 0)
        if priority not in (0, target):
            raise ValueError(f"{name} 使用了自定义优先级，请保留原设置")
        desired = {"show": priority, "apply": target, "restore": 0}[action]
        result[name] = desired
        if priority != desired:
            m["LoadPriority"] = desired
            out = (json.dumps(m, ensure_ascii=False, indent=2, allow_nan=False) + "\n").encode()
            changes.append((path, raw, out))
    if updates:
        if action == "show" or len(set(ids)) != len(ORDER) or any(i.int == 0 for i in ids):
            raise ValueError("需要有效且唯一的插件 ID 和明确的更改操作")
        change = update_preferences(root, ids, action == "apply")
        if change:
            changes.append(change)
    done = []
    try:
        for change in changes:
            replace(*change)
            done.append(change)
    except BaseException:
        for path, old, new in reversed(done):
            replace(path, new, old)
        raise
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("show", "apply", "restore"), nargs="?", default="show")
    parser.add_argument("--root", type=Path, default=Path.home() / ".xlcore_cn")
    parser.add_argument("--include-updates", action="store_true",
                        help="同时设置这两个插件不自动更新，搭配 restore 时明确清除这两项例外并继承全局设置")
    args = parser.parse_args()
    try:
        if args.action != "show":
            processes = subprocess.check_output(["ps", "-axo", "comm"], text=True)
            if any(p.strip().lower().endswith("ffxiv_dx11.exe") for p in processes.splitlines()):
                raise ValueError("游戏运行中，保留现有文件")
        print(configure(args.root, args.action, args.include_updates))
    except (KeyError, OSError, ValueError, subprocess.CalledProcessError) as exc:
        parser.exit(1, f"{exc}\n")
