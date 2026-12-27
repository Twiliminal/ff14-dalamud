#!/usr/bin/env python3
"""Install or restore the QR fix in the audited, locally signed Mac launcher."""
import argparse
import hashlib
import importlib.util
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("output_guard", HERE.parent / "OutputGuard/install.py")
guard = importlib.util.module_from_spec(spec)
spec.loader.exec_module(guard)
require = guard.require
FILES = (guard.CORE, *guard.FILES[1:])
BACKUP = Path.home() / ".xlcore_cn/backups/launcher-qr-idle/1.0.0"

# Fixed offsets are only used after matching this exact, signed executable.
ORIGINAL = "e8647ef303dc0ce5065d5da549d9a2fa37f9fb7081c7ea69409e955b3453bcc5"
PATCHED_DLL = "b18d2d4f084586cda50fb3c117e4e3715e51ac387d208c667af9c6d32343e53e"
IMAGE = slice(135155232, 135155232 + 18833920)
CACHE = slice(153989213, 153989226)
SUFFIX = b"hidden1-qr1.0"


def check(app):
    guard.check(app)
    exe = app / "Contents" / guard.CORE
    guard.verify(exe)
    data = exe.read_bytes()
    if hashlib.sha256(data).hexdigest() == ORIGINAL:
        return False
    require(data[CACHE] == SUFFIX and hashlib.sha256(data[IMAGE]).hexdigest() == PATCHED_DLL,
            "登录器核心版本不匹配，保持原样")
    return True


def build(target, tmp):
    project = HERE / ("Patcher" if target == "QrIdle" else "Tests")
    subprocess.run(["dotnet", "build", project, "-c", "Release", "--artifacts-path",
                    tmp/"out", "-v:q"], check=True)
    return tmp/"out/bin"/target/"release"/(target + ".dll")


def sign(path):
    subprocess.run(["/usr/bin/codesign", "-f", "-s", "-",
                    "--preserve-metadata=identifier,entitlements,flags,runtime", path], check=True)


def entitlements(path):
    return subprocess.check_output(["/usr/bin/codesign", "-d", "--entitlements", ":-", path],
                                   stderr=subprocess.PIPE)


def test(exe, tmp, hook, mode):
    # Both tests exit before Main. Each bundle gets a separate .NET cache.
    home = tmp/"home"
    home.mkdir(exist_ok=True)
    env = dict(PATH="/usr/bin:/bin", HOME=str(home), TMPDIR=str(tmp) + "/",
               DOTNET_BUNDLE_EXTRACT_BASE_DIR=str(tmp/"extract"),
               DOTNET_STARTUP_HOOKS=str(hook), QR_CHECK=mode)
    run = subprocess.run([exe], env=env, cwd=tmp, capture_output=True, timeout=90, text=True)
    expected = "QR_BASELINE_OK" if mode == "original" else "QR_CHECKS_OK"
    require(run.returncode == 0 and expected in run.stdout.splitlines(),
            "模拟扫码检查失败 " + run.stderr[:500])
    print(run.stdout.strip())


def make_candidate(stage, tmp):
    exe = stage/"Contents"/guard.CORE
    raw = bytearray(exe.read_bytes())
    require(hashlib.sha256(raw).hexdigest() == ORIGINAL and raw[CACHE] == b"hiddenrender1",
            "仅适用于已核对的 1.1.2.6 隐藏窗口修复版")
    hook = build("QrChecks", tmp)
    test(exe, tmp, hook, "original")
    inputs, = (tmp/"extract/XIVLauncher.Core").glob("*/XIVLauncher.Core.dll")
    require(inputs.read_bytes() == raw[IMAGE], "原始程序集不匹配")
    dll = tmp/"patched.dll"
    subprocess.run(["dotnet", build("QrIdle", tmp), inputs, dll], check=True)
    require(guard.digest(dll) == PATCHED_DLL and dll.stat().st_size == len(raw[IMAGE]),
            "补丁结果与已验证版本不一致")
    # A different bundle ID makes .NET extract a new cache on the next launch.
    rights = entitlements(exe)
    raw[IMAGE], raw[CACHE] = dll.read_bytes(), SUFFIX
    exe.write_bytes(raw)
    sign(exe)
    sign(stage)
    require(entitlements(exe) == rights and check(stage), "签名或权限检查失败")
    test(exe, tmp, hook, "patched")
    active, = (tmp/"extract/XIVLauncher.Core").glob("*hidden1-qr1.0/XIVLauncher.Core.dll")
    require(guard.digest(active) == PATCHED_DLL, "未加载补丁程序集")


def snapshot(contents):
    return {p: guard.digest(contents/p) for p in (*FILES, guard.SCRIPT)}


def save(contents, target):
    for p in (*FILES, guard.SCRIPT):
        (target/p).parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(contents/p, target/p)


def update(app, backup, mode):
    app, backup = app.resolve(), backup.resolve()
    live = app/"Contents"
    installed = check(app)
    if mode == "check" or installed == (mode == "install"):
        print("扫码节能补丁已安装" if installed else "尚未安装扫码节能补丁")
        return
    with tempfile.TemporaryDirectory() as directory:
        tmp = Path(directory).resolve()
        stage, saved = tmp/app.name, tmp/"previous"
        original = snapshot(live)
        save(live, saved)
        subprocess.run(["/usr/bin/ditto", app, stage], check=True)
        work = stage/"Contents"
        if mode == "install":
            make_candidate(stage, tmp)
            if not backup.exists():
                backup.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
                shutil.copytree(saved, backup)
            require(snapshot(backup) == original, "已有不同备份，未覆盖")
        else:
            require(guard.digest(backup/guard.CORE) == ORIGINAL and
                    guard.digest(backup/guard.SCRIPT) == original[guard.SCRIPT], "备份版本或启动脚本不匹配")
            for p in FILES:
                shutil.copy2(backup/p, work/p)
        require(check(stage) == (mode == "install"), "副本验证失败")
        require(snapshot(saved) == original == snapshot(live), "操作期间登录器已变更")
        try:
            # Use new inodes so an existing login session retains its mapped files.
            for p in FILES:
                guard.replace(work/p, live/p)
            require(check(app) == (mode == "install") and snapshot(live) == snapshot(work),
                    "安装后验证失败")
        except BaseException:
            for p in FILES:
                guard.replace(saved/p, live/p)
            require(check(app) == installed, "还原失败")
            raise
    print("扫码节能补丁已安装" if mode == "install" else "已还原扫码节能补丁")
    print("备份", backup)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["install", "check", "restore"])
    parser.add_argument("--app", type=Path, default=guard.APP)
    parser.add_argument("--backup", type=Path, default=BACKUP)
    args = parser.parse_args()
    update(args.app, args.backup, args.mode)
