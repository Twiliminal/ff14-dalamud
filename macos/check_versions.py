#!/usr/bin/env python3
"""Read local XIVLauncherCN and Dalamud version evidence without printing account data."""
import argparse
import json
import re
from pathlib import Path

NUMBER = r"\d+(?:\.\d+){3,4}"
LAUNCH = re.compile(r"Starting a session\(v(" + NUMBER + r")\b")
READY = re.compile(r"\[DUPDATE\] All set for (" + NUMBER + r") with (" + NUMBER + r")\b")
CORE = re.compile(r"This is Dalamud - Core: (" + NUMBER + r")\b")
DATE = re.compile(r"\d{4}-\d\d-\d\d \d\d:\d\d:\d\d")


def lines(path):
    if path.is_file():
        with path.open(encoding="utf-8-sig", errors="replace") as stream:
            yield from stream


def read_versions(root):
    allowed = {"GamePath", "DalamudManualInjectionEnabled", "DalamudManualInjectPath"}
    settings = {}
    for line in lines(root / "launcher.ini"):
        key, sep, value = line.partition("=")
        if sep and key.strip() in allowed:
            settings[key.strip()] = value.strip().strip('"')

    result = {}
    if settings.get("GamePath"):
        version = Path(settings["GamePath"]).expanduser() / "game/ffxivgame.ver"
        value = next(lines(version), "").strip()
        if re.fullmatch(NUMBER, value):
            result["客户端"] = value

    since = None
    for line in lines(root / "logs/launcher.log"):
        if match := LAUNCH.search(line):
            result["登录器"] = match[1]
            result.pop("登录器准备的卫月", None)
            since = line[:19] if DATE.match(line) else None
        elif match := READY.search(line):
            result["登录器准备的卫月"] = match[2]

    if settings.get("DalamudManualInjectionEnabled", "").lower() == "true":
        result["手动指定卫月"] = "已启用"
        if settings.get("DalamudManualInjectPath"):
            folder = Path(settings["DalamudManualInjectPath"]).expanduser()
            try:
                version = json.loads((folder / "version.json").read_bytes()).get("AssemblyVersion")
                if isinstance(version, str) and re.fullmatch(NUMBER, version):
                    result["手动指定卫月"] = version
            except (OSError, ValueError, AttributeError):
                result["手动指定卫月"] = "已启用，版本未知"

    for line in lines(root / "logs/dalamud.log"):
        if since and (not DATE.match(line) or line[:19] < since):
            continue
        if match := CORE.search(line):
            result["日志中的卫月"] = match[1]
            result.pop("进入角色后加载插件", None)
        elif "日志中的卫月" in result and "[PluginManager] Character ready; loading enabled plugins." in line:
            result["进入角色后加载插件"] = "是"
    return result


def main():
    parser = argparse.ArgumentParser(description="检查 Mac 国服登录器及卫月版本，只读本地文件")
    parser.add_argument("--root", type=Path, default=Path.home() / ".xlcore_cn")
    info = read_versions(parser.parse_args().root.expanduser())
    if not info:
        raise SystemExit("未找到国服登录器配置或日志。")
    for key, value in info.items():
        print(f"{key}  {value}")
    if "日志中的卫月" not in info:
        print("未找到最近一次启动的卫月加载记录。")
    elif info.get("登录器准备的卫月") not in (None, info["日志中的卫月"]):
        print("准备版本与加载版本不同，请检查登录器的手动路径。")


if __name__ == "__main__":
    main()
