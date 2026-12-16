#!/usr/bin/env python3
"""把本地工作目录里的 FF14 补丁、审计记录与教程导入仓库 archive/fixes-and-audits/。

范围：从「魔光键影」(KeyKing / KeyboundAuto，2026-10-28) 开始，到 2026-12 的所有
**我们自己写的**东西：补丁程序源码、审计报告、教程、配置模板、路线与脚本。

刻意不收：
- 第三方插件的整份源码拷贝（BossMod / Questionable / RSR 等上游 checkout）
- 反编译产物（keyking-decompiled、packager-decompiled）
- 二进制与打包产物（dll / zip / exe / dmg / 图片 / 日志 / 构建目录）
- 游戏本体与 Wine 前缀

用法：
    python3 import_archive.py --dry-run
    python3 import_archive.py
"""
import os, sys, shutil, fnmatch

SRC = os.path.expanduser("~/Documents/Codex")
HERE = os.path.dirname(os.path.abspath(__file__))
DST = os.path.normpath(os.path.join(HERE, "..", "..", "archive", "fixes-and-audits"))

# 白名单：相对 ~/Documents/Codex 的目录（只收这些目录里的文件）
ALLOW = [
    # 2026-10-28 KeyKing / KeyboundAuto
    "2026-10-28/files-pasted-by-the-user-codex/outputs/KeyboundAuto",
    "2026-10-28/files-pasted-by-the-user-codex/work",          # 根目录下的 .md/.py/.cs，子目录靠 DENY 挡
    "2026-10-28/zhe/work",
    # 2026-10-31 起的卫月插件工作
    "2026-10-31/zai/work/NpcTalkAuto",
    "2026-10-31/zai/work/QuestionableCreditsGuard",
    "2026-10-31/zai/work/QuestionableCreditsPatcher",
    "2026-10-31/zai/work/QuestionableCreditsHostPatcher",
    "2026-10-31/zai/work/BossModMovementPatcher",
    "2026-10-31/zai/work/RsrLocalizationPatcher",
    "2026-10-31/zai/work/RsrLocalizationTests",
    "2026-10-31/zai/work/TextAdvanceExtensionPatcher",
    "2026-10-31/zai/work/IINACTActorCastFix",
    "2026-10-31/zai/work/TartarusAnalog",
    "2026-10-31/zai/work/TartarusWineProbe",
    "2026-10-31/zai/work/handoff-draft",
    "2026-10-31/zai/work/portable-configs",
    "2026-10-31/zai/work/autoduty-tutorial",
    "2026-10-31/zai/work/rsr-tutorial",
    "2026-10-31/zai/work/questionable-tutorial",
    "2026-10-31/zai/work/bossmod-movement-audit",
    "2026-10-31/zai/work/bossmod-movement-deploy",
    "2026-10-31/zai/work/duty-combat-audit",
    "2026-10-31/zai/work/duty-handoff-audit",
    "2026-10-31/zai/work/confirm-prompt-audit",
    "2026-10-31/zai/work/confirm-quest-audit",
    "2026-10-31/zai/work/cutscene-autoplay-audit",
    "2026-10-31/zai/work/background-click-audit",
    "2026-10-31/zai/work/background-journal-audit",
    "2026-10-31/zai/work/background-retry-audit",
    "2026-10-31/zai/work/background-runtime-audit",
    "2026-10-31/zai/work/background-settings-audit",
    "2026-10-31/zai/work/trial-module-audit-20261110",
    "2026-10-31/zai/work/yesno-audit",
    "2026-10-31/zai/work/native-crash-audit",
    "2026-10-31/zai/work/black-screen-20261111",
    "2026-10-31/zai/work/black-screen-20261112",
    "2026-10-31/zai/work/black-screen-audit-20261111",
    "2026-10-31/zai/work/audio-source-match",
    "2026-10-31/zai/work/act-normal-trials-20261122",
    "2026-10-31/zai/work/ad-queue-20261125",
    "2026-10-31/zai/work/ad-queue-reorder-20261126",
    "2026-10-31/zai/work/ad-job-leveling-20261111",
    "2026-10-31/zai/work/qst-blue-quest-queue",
    "2026-10-31/zai/work/qst-duty-priority-20261119",
    "2026-10-31/zai/work/qst-update-20261122",
    "2026-10-31/zai/work/pictomancy-compat-20261110",
    "2026-10-31/zai/work/skip-config-repair",
    "2026-10-31/zai/work/skip-restore",
    "2026-10-31/zai/work/credits-crash-deploy",
    "2026-10-31/zai/work/credits-native-owner",
    "2026-10-31/zai/work/credits-package-sync",
    "2026-10-31/zai/work/bossmod-package-sync",
    "2026-10-31/zai/work/rsr-localization",
    "2026-10-31/zai/work/client-update-20261110",
    "2026-10-31/zai/outputs",
    # 2026-11-20 Razer Tartarus（手柄映射，FF14 用）
    "2026-11-20/razer-tartarus-v2-pro-rz07-0552/work",
]

# 目录名命中即整段跳过（第三方源码、构建产物、打包、备份）
DENY_DIRS = {
    "upstream", "upstream-source", "upstream-source-6e410ef8", "upstream-pinned",
    "upstream-source.zip", "keyking-decompiled", "packager-decompiled",
    "local-build", "obj", "bin", "node_modules", ".git", "stage", "payload",
    "dist", "publish", "artifacts", "Release", "Debug", "build", "temp", "tmp",
    "cache", ".cache", "bundle-before-context014", "bundle-before-interval016",
    "bundle-before-panel013", "bundle-before-quest015", "bundle-before-retry018",
    "karabiner-upstream.lLHNt2", "naga-upstream.nbJIpZ",
    # 第三方源码拷贝 / 打包备份 / 账号数据
    "upstream", "upgrade-399", "local-build", "autoduty-source", "autoduty-candidate",
    "autoduty-build", "host", "gearsets", "launcher", "launcher-bridge",
    "launcher-public-canary", "dalamud", "backups", "plugins",
    "private-plugin-backups", "window-thread-audit", "rsr-dependencies",
}


def deny_dir(name):
    low = name.lower()
    if low in DENY_DIRS:
        return True
    if low.endswith((".app", ".bundle", ".framework", ".dylib")):
        return True
    if low.startswith(("before-", "bundle-", "upstream", "backup", "private",
                       "karabiner-upstream", "naga-upstream", "razer驱动", "launcher-before",
                       "launcher-bridge", "release-final", "combined-")):
        return True
    return low.endswith(("-build", "-backup"))

INCLUDE_EXT = {
    ".cs", ".csproj", ".sln", ".props", ".targets", ".json", ".md", ".txt",
    ".ps1", ".sh", ".py", ".patch", ".diff", ".ini", ".yml", ".yaml",
    ".xml", ".csx", ".lua", ".bat", ".cmd", ".docx", ".swift",
}
SKIP_SUFFIX = (
    ".dll", ".exe", ".pdb", ".zip", ".7z", ".rar", ".tar", ".gz", ".xz",
    ".png", ".jpg", ".jpeg", ".gif", ".webp", ".ico", ".svg", ".mp4", ".mov",
    ".wav", ".mp3", ".ogg", ".dmp", ".etl", ".hprof", ".log", ".lock",
    ".asset", ".bundle", ".pack", ".dat", ".index", ".bk2", ".app",
)
MAX_BYTES = 300 * 1024
MAX_BYTES_DATA = 100 * 1024
MAX_BYTES_DOCX = 2 * 1024 * 1024
DATA_EXT = {".json", ".txt", ".ini", ".xml", ".yml", ".yaml"}


def wanted(p, name):
    ext = os.path.splitext(name)[1].lower()
    if ext in SKIP_SUFFIX or ext not in INCLUDE_EXT:
        return False
    if any(fnmatch.fnmatch(name, pat) for pat in ("*.min.js", "*.map", "*.Designer.cs")):
        return False
    try:
        size = os.path.getsize(p)
    except OSError:
        return False
    if ext == ".docx":
        return size <= MAX_BYTES_DOCX
    return size <= (MAX_BYTES_DATA if ext in DATA_EXT else MAX_BYTES)


def run(dry):
    n_all = b_all = 0
    per_root = []
    for rel_dir in ALLOW:
        src_dir = os.path.join(SRC, rel_dir)
        if not os.path.isdir(src_dir):
            print(f"缺失（跳过）：{rel_dir}")
            continue
        n = b = 0
        for root, dirs, files in os.walk(src_dir):
            dirs[:] = sorted(d for d in dirs if not deny_dir(d) and not d.startswith("."))
            for f in files:
                p = os.path.join(root, f)
                if not wanted(p, f):
                    continue
                rel = os.path.relpath(p, SRC)
                n += 1
                b += os.path.getsize(p)
                if not dry:
                    out = os.path.join(DST, rel)
                    os.makedirs(os.path.dirname(out), exist_ok=True)
                    if not os.path.exists(out):
                        shutil.copy2(p, out)
        per_root.append((rel_dir, n, b))
        n_all += n
        b_all += b
    for rel_dir, n, b in per_root:
        if n:
            print(f"{b/1048576:6.1f} MB {n:4d}  {rel_dir}")
    print(f"合计 {n_all} 文件 {b_all/1048576:.1f} MB{'（试运行）' if dry else ''}")


if __name__ == "__main__":
    run("--dry-run" in sys.argv)
