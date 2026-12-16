#!/bin/sh
# IINACT MobDataRefresh 卡死修复 —— 安装脚本（macOS / Linux）
# 用法： sh install.sh
set -eu

PLUGIN_VERSION="2.10.4.3"
EXPECTED_SHA256="4d31de99949171da8c7e51e3df85b8baf6d67b711de621c91a5ae65aa553801"

HERE=$(cd "$(dirname "$0")" && pwd)
NEW="$HERE/IINACT.dll"

die() { printf '\n[失败] %s\n' "$1" >&2; exit 1; }

[ -f "$NEW" ] || die "当前目录里找不到 IINACT.dll，请把整个压缩包解压后再运行。"

echo "== 1/5 校验补丁文件 =="
if command -v shasum >/dev/null 2>&1; then
    ACTUAL=$(shasum -a 256 "$NEW" | awk '{print $1}')
elif command -v sha256sum >/dev/null 2>&1; then
    ACTUAL=$(sha256sum "$NEW" | awk '{print $1}')
else
    ACTUAL=""
fi
if [ -n "$ACTUAL" ]; then
    [ "$ACTUAL" = "$EXPECTED_SHA256" ] || die "IINACT.dll 校验和不匹配，压缩包可能损坏或被改动。"
    echo "   sha256 OK"
else
    echo "   没有 shasum/sha256sum，跳过校验"
fi

echo "== 2/5 定位 IINACT 安装目录 =="
ROOT=""
for d in "$HOME/.xlcore_cn/installedPlugins/IINACT" \
         "$HOME/.xlcore/installedPlugins/IINACT"; do
    if [ -d "$d" ]; then ROOT="$d"; break; fi
done
[ -n "$ROOT" ] || die "找不到 IINACT 安装目录（~/.xlcore_cn 或 ~/.xlcore 下都没有 installedPlugins/IINACT）。请先确认 IINACT 已经装过。"

echo "   $ROOT"
TARGET_DIR="$ROOT/$PLUGIN_VERSION"
TARGET="$TARGET_DIR/IINACT.dll"

if [ ! -d "$TARGET_DIR" ]; then
    printf '\n[失败] 没有找到 %s 这个版本目录。\n当前已安装的版本有：\n' "$PLUGIN_VERSION" >&2
    ls -1 "$ROOT" 2>/dev/null | sed 's/^/   /' >&2
    printf '本补丁只对应 %s（国服分支 MeowZWR/IINACT）。版本不符请不要硬装。\n' "$PLUGIN_VERSION" >&2
    exit 1
fi
[ -f "$TARGET" ] || die "$TARGET 不存在，IINACT 可能没装完整。"

echo "== 3/5 备份原文件 =="
BACKUP="$TARGET.bak-$(date +%Y%m%d-%H%M%S)"
cp -p "$TARGET" "$BACKUP"
echo "   $BACKUP"

echo "== 4/5 替换 =="
cp "$NEW" "$TARGET_DIR/.IINACT.dll.new"
mv "$TARGET_DIR/.IINACT.dll.new" "$TARGET"
echo "   完成"

echo "== 5/5 结果 =="
ls -l "$TARGET"
if command -v shasum >/dev/null 2>&1; then
    shasum -a 256 "$TARGET"
fi

cat <<'EOF'

下一步：
  1. 回到游戏，在 Dalamud 插件列表里找到 IINACT，点「重新加载」。
     不用重启游戏，但如果正在跑自动任务，最好等这一轮结束再重载。
  2. 生效后 ~/.xlcore_cn/logs/dalamud.log 里不应该再出现
     [HITCH] Long IINACT.FfxivActPluginWrapper::MobDataRefresh detected, ...ms

要回滚就运行： sh restore.sh
EOF
