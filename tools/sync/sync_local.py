#!/usr/bin/env python3
"""把仓库里的插件源码版本与本地卫月已装版本对齐。

用法：
    python3 tools/sync/sync_local.py            # 只检查，打印对比表；有过期返回 1
    python3 tools/sync/sync_local.py --pull     # 先 git pull --ff-only 再检查
    python3 tools/sync/sync_local.py --apply    # 过期就编译并部署到 ~/.xlcore_cn/devPlugins
    python3 tools/sync/sync_local.py --pull --apply

说明：
- 仓库源码是唯一版本来源（csproj 的 <Version>）。
- 已安装版本从 ~/.xlcore_cn/devPlugins/<Name>/<dir>/<asm>.json 的 AssemblyVersion 读取。
- --apply 会把新编译的 dll/json/deps.json 覆盖到已登记的那个目录（目录名不一定是版本号），
  游戏运行时卫月会自动重载，不需要退出游戏。
- 如果本地还没装过该插件，--apply 会放到 devPlugins/<Name>/<版本>/ 并提示去 /xlsettings 登记。
"""
import argparse
import glob
import json
import os
import re
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))
HOME = os.path.expanduser("~")
DOTNET = os.path.join(HOME, ".dotnet", "dotnet")
DEV = os.path.join(HOME, ".xlcore_cn", "devPlugins")
DALAMUD_LOCAL = os.path.join(HOME, ".xlcore_cn", "dalamud-local")

PLUGINS = [
    dict(name="visland", dir="visland", asm="visland",
         csproj="plugins/visland-island/ffxiv_visland/visland.csproj"),
    dict(name="AutoCollect", dir="AutoCollect", asm="AutoCollect",
         csproj="plugins/auto-collect/AutoCollect.csproj"),
]


def ver_tuple(v):
    nums = re.findall(r"\d+", v or "0")
    return tuple(int(x) for x in (nums + ["0", "0", "0", "0"])[:4])


def repo_version(csproj):
    p = os.path.join(REPO, csproj)
    with open(p, encoding="utf-8-sig") as f:
        m = re.search(r"<Version>([^<]+)</Version>", f.read())
    return m.group(1).strip() if m else "0.0.0.0"


def installed(plug):
    """返回 [(version, json_path, dir)]，按版本升序。"""
    out = []
    for jp in glob.glob(os.path.join(DEV, plug["dir"], "*", plug["asm"] + ".json")):
        try:
            with open(jp, encoding="utf-8-sig") as f:
                v = json.load(f).get("AssemblyVersion", "0")
        except Exception:
            continue
        out.append((v, jp, os.path.dirname(jp)))
    out.sort(key=lambda x: ver_tuple(x[0]))
    return out


def dalamud_lib():
    cands = [d for d in glob.glob(os.path.join(DALAMUD_LOCAL, "*")) if os.path.isfile(os.path.join(d, "Dalamud.dll"))]
    if not cands:
        return None
    cands.sort(key=lambda d: os.path.getmtime(d))
    return cands[-1]


def deploy(plug, version):
    lib = dalamud_lib()
    if not lib:
        print("! 找不到卫月库目录（~/.xlcore_cn/dalamud-local/*/Dalamud.dll），无法编译")
        return False
    csproj = os.path.join(REPO, plug["csproj"])
    proj_dir = os.path.dirname(csproj)
    cmd = [DOTNET, "build", csproj, "-c", "Release", f"-p:DalamudLibPath={lib}/"]
    print("  构建:", " ".join(cmd))
    r = subprocess.run(cmd, cwd=proj_dir, capture_output=True, text=True)
    if r.returncode != 0:
        print("  编译失败：")
        print("\n".join((r.stdout + r.stderr).splitlines()[-12:]))
        return False
    out_dir = os.path.join(proj_dir, "bin", "Release")
    inst = installed(plug)
    target_dir = inst[-1][2] if inst else os.path.join(DEV, plug["dir"], version)
    os.makedirs(target_dir, exist_ok=True)
    for ext in (".dll", ".json", ".deps.json"):
        src = os.path.join(out_dir, plug["asm"] + ext)
        if os.path.exists(src):
            shutil.copy2(src, os.path.join(target_dir, plug["asm"] + ext))
    print(f"  已部署到 {target_dir}")
    if not inst:
        print(f"  注意：该插件还没在卫月登记，请在游戏内 /xlsettings 添加 {target_dir}/{plug['asm']}.dll")
    return True


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--pull", action="store_true", help="先 git pull --ff-only")
    ap.add_argument("--apply", action="store_true", help="过期就编译并部署")
    a = ap.parse_args()

    if a.pull:
        r = subprocess.run(["git", "-C", REPO, "pull", "--ff-only"], capture_output=True, text=True)
        print((r.stdout + r.stderr).strip())

    outdated = []
    print(f"{'插件':12} {'仓库版本':12} {'本地已装':12} 状态")
    for plug in PLUGINS:
        rv = repo_version(plug["csproj"])
        inst = installed(plug)
        iv = inst[-1][0] if inst else "-"
        if not inst:
            state = "未安装"
            outdated.append(plug)
        elif ver_tuple(rv) > ver_tuple(iv):
            state = "有更新，需要同步"
            outdated.append(plug)
        elif ver_tuple(rv) == ver_tuple(iv):
            state = "已是最新"
        else:
            state = "本地比仓库新（有人直接改了本地？先别覆盖）"
        print(f"{plug['name']:12} {rv:12} {iv:12} {state}")

    if not outdated:
        return 0
    if a.apply:
        ok = True
        for plug in outdated:
            print(f"\n== 更新 {plug['name']} → {repo_version(plug['csproj'])}")
            ok &= deploy(plug, repo_version(plug["csproj"]))
        return 0 if ok else 1

    print("\n有插件需要更新。运行： python3 tools/sync/sync_local.py --apply")
    return 1


if __name__ == "__main__":
    sys.exit(main())
