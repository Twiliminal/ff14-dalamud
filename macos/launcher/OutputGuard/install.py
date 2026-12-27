#!/usr/bin/env python3
"""Install the console guard on the locally ad-hoc signed Platypus launcher."""
import argparse
import hashlib
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import tempfile

APP = Path("/Applications/XIVLauncherCN.Core.app")
SCRIPT = Path("Resources/script")
FILES = (SCRIPT, Path("_CodeSignature/CodeResources"), Path("MacOS/XIVLauncherCN.Core"))
CORE = Path("Resources/XIVLauncher.Core")
BUNDLE = "com.bluefissure.XIVLauncherCN-Core"
ORIGINAL = "9c7578f7d2489fba392d7f6c500e76e5542ed68d7a3324c6cedad4b0fda00c64"
PATCH = Path(__file__).with_name("script").read_bytes()


def digest(file):
    h = hashlib.sha256()
    with file.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def require(test, message):
    if not test:
        raise ValueError(message)


def verify(bundle):
    subprocess.run(["/usr/bin/codesign", "--verify", "--strict", bundle], check=True)


def check(bundle):
    c = bundle / "Contents"
    info = plistlib.loads((c / "Info.plist").read_bytes())
    settings = plistlib.loads((c / "Resources/AppSettings.plist").read_bytes())
    require(info.get("CFBundleIdentifier") == BUNDLE and
            info.get("CFBundleExecutable") == FILES[-1].name and
            settings.get("InterfaceType") == "Text Window" and
            settings.get("InterpreterPath") == "/bin/sh", "登录器外壳不匹配")
    for f in (*FILES, CORE):
        require((c/f).is_file() and (c/f).resolve() == c/f, "文件缺失或路径已重定向")
    verify(bundle)
    data = subprocess.check_output(["/usr/bin/codesign", "-dv", bundle], stderr=subprocess.STDOUT)
    require(b"Signature=adhoc" in data.splitlines(), "仅支持本地临时签名的外壳")
    if (c/SCRIPT).read_bytes() == PATCH:
        return True
    require(digest(c/SCRIPT) == ORIGINAL, "启动脚本已修改，保留原文件")
    return False


def replace(src, dst):
    fd, name = tempfile.mkstemp(prefix=".log-guard-", dir=dst.parent)
    os.close(fd)
    try:
        shutil.copy2(src, name)
        os.replace(name, dst)
    finally:
        Path(name).unlink(missing_ok=True)


def update(bundle, backups, mode):
    bundle = bundle.resolve()
    c = bundle / "Contents"
    installed = check(bundle)
    if mode == "check" or installed == (mode == "install"):
        print("日志隔离已安装" if installed else "原始启动脚本")
        return
    # Keep the live Core inode and all other resources in place, even during a game.
    version = digest(c/CORE)
    backup = backups.resolve() / version
    with tempfile.TemporaryDirectory() as tmp:
        stage = Path(tmp).resolve() / bundle.name
        subprocess.run(["/usr/bin/ditto", bundle, stage], check=True)
        work = stage / "Contents"
        saved = Path(tmp) / "previous"
        for f in FILES:
            (saved/f).parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(c/f, saved/f)
        if mode == "install":
            (work/SCRIPT).write_bytes(PATCH)
            subprocess.run(["/bin/sh", "-n", work/SCRIPT], check=True)
            subprocess.run(["/usr/bin/codesign", "--force", "--sign", "-",
                            "--preserve-metadata=identifier,entitlements,flags,runtime", stage], check=True)
        else:
            require(digest(backup/SCRIPT) == ORIGINAL, "备份与原脚本不匹配")
            for f in FILES:
                shutil.copy2(backup/f, work/f)
        require(check(stage) == (mode == "install"), "候选版本验证失败")
        require(digest(work/CORE) == version == digest(c/CORE) and
                all(digest(c/f) == digest(saved/f) for f in FILES), "登录器文件发生变化")
        if mode == "install":
            if not backup.exists():
                backup.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
                shutil.copytree(saved, backup)
            require(all(digest(backup/f) == digest(saved/f) for f in FILES), "已有不同备份，未覆盖")
        try:
            for f in FILES:
                replace(work/f, c/f)
            require(check(bundle) == (mode == "install"), "安装后检查失败")
        except BaseException:
            for f in FILES:
                replace(saved/f, c/f)
            verify(bundle)
            raise
        print("日志隔离已安装" if mode == "install" else "已还原原始外壳")
        print("备份", backup)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["install", "check", "restore"])
    parser.add_argument("--app", type=Path, default=APP)
    parser.add_argument("--backups", type=Path, default=Path.home()/".xlcore_cn/backups/launcher-output-guard")
    args = parser.parse_args()
    update(args.app, args.backups, args.mode)
