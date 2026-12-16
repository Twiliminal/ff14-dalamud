#!/usr/bin/env python3
"""收集一份可以直接贴到 GitHub Issue 的排查报告。

用法：
    python3 tools/issue-report/collect.py --plugin visland --problem "角色撞墙不动"
    python3 tools/issue-report/collect.py --plugin AutoCollect --problem "..." --lines 400

会读取（只读，不改动）：
- 仓库当前提交 / 各插件仓库版本
- 本地已装插件版本（~/.xlcore_cn/devPlugins）
- 卫月日志里与插件相关的行（最近的报错、异常、插件自己的日志）
- 插件配置概览（只列文件名与大小，不读入内容）

输出：标准输出，一份 Markdown。把它粘贴到
https://github.com/Twiliminal/ff14-dalamud/issues/new 即可。
"""
import argparse
import glob
import json
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))
HOME = os.path.expanduser("~")
DEV = os.path.join(HOME, ".xlcore_cn", "devPlugins")
LOGS = os.path.join(HOME, ".xlcore_cn", "logs")
CONFIGS = os.path.join(HOME, ".xlcore_cn", "pluginConfigs")

PLUGIN_DIRS = {"visland": "visland", "AutoCollect": "AutoCollect"}


def run(cmd):
    try:
        return subprocess.run(cmd, capture_output=True, text=True, timeout=20).stdout.strip()
    except Exception:
        return ""


def plugin_versions(plugin):
    rows = []
    for jp in glob.glob(os.path.join(DEV, plugin, "*", "*.json")):
        try:
            j = json.load(open(jp, encoding="utf-8-sig"))
        except Exception:
            continue
        if "AssemblyVersion" in j:
            rows.append((j.get("Name", ""), j["AssemblyVersion"], jp))
    return rows


def tail_lines(path, n):
    try:
        with open(path, "rb") as f:
            f.seek(0, 2)
            size = f.tell()
            f.seek(max(0, size - 2_000_000))
            data = f.read().decode("utf-8", "ignore").splitlines()
        return data[-n:]
    except Exception:
        return []


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--plugin", default="", help="插件名，如 visland / AutoCollect；留空=全部")
    ap.add_argument("--problem", default="", help="一句话描述问题")
    ap.add_argument("--lines", type=int, default=300, help="日志取最后多少行")
    a = ap.parse_args()

    key = a.plugin.lower()
    pat = re.compile(key, re.I) if key else None

    print("# 问题报告（由 tools/issue-report/collect.py 生成）\n")
    if a.problem:
        print(f"**问题**：{a.problem}\n")

    print("## 环境\n")
    print(f"- 仓库提交：`{run(['git', '-C', REPO, 'rev-parse', '--short', 'HEAD'])}`（{run(['git', '-C', REPO, 'log', '-1', '--format=%ad', '--date=short'])}）")
    print(f"- 系统：{run(['sw_vers', '-productName']) or '?'} {run(['sw_vers', '-productVersion']) or '?'}")
    print(f"- 卫月日志目录：`{LOGS}`\n")

    print("## 已安装插件\n")
    print("| 目录 | 名称 | 版本 | 路径 |")
    print("|---|---|---|---|")
    for d in sorted(os.listdir(DEV)) if os.path.isdir(DEV) else []:
        if a.plugin and d.lower() != key:
            continue
        for name, ver, jp in plugin_versions(d):
            print(f"| {d} | {name} | {ver} | `{jp}` |")
    print()

    cfg = os.path.join(CONFIGS, a.plugin + ".json") if a.plugin else None
    if cfg and os.path.exists(cfg):
        print(f"## 配置\n\n- `{cfg}`（{os.path.getsize(cfg)} 字节，未附内容；需要时请自行脱敏后附上）\n")

    print(f"## 卫月日志（最近的日志中与 {a.plugin or '错误'} 相关的行）\n")
    print("```")
    log = os.path.join(LOGS, "dalamud.log")
    lines = tail_lines(log, a.lines if not pat else 50_000)
    if pat:
        sel = [l for l in lines if pat.search(l) or re.search(r"HITCH", l)]
        sel = sel[-min(a.lines, 150):]
    else:
        sel = [l for l in lines if re.search(r"\[(ERR|FTL)\]|Exception|HITCH", l)][-150:]
    # 去掉本机用户名路径之外不脱敏；简单截断超长行
    print("\n".join(l[:400] for l in sel) if sel else "（没有匹配的日志行）")
    print("```")


if __name__ == "__main__":
    main()
