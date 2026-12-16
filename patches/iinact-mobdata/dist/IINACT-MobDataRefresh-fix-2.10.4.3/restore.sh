#!/bin/sh
# 回滚 IINACT —— 恢复安装补丁前的备份
set -eu

PLUGIN_VERSION="2.10.4.3"

ROOT=""
for d in "$HOME/.xlcore_cn/installedPlugins/IINACT" \
         "$HOME/.xlcore/installedPlugins/IINACT"; do
    if [ -d "$d" ]; then ROOT="$d"; break; fi
done
[ -n "$ROOT" ] || { echo "[失败] 找不到 IINACT 安装目录。" >&2; exit 1; }

TARGET="$ROOT/$PLUGIN_VERSION/IINACT.dll"

# 取最新的一个 .bak 备份
LATEST=""
for f in "$TARGET".bak-*; do
    [ -f "$f" ] || continue
    if [ -z "$LATEST" ] || [ "$f" -nt "$LATEST" ]; then LATEST="$f"; fi
done

[ -n "$LATEST" ] || { echo "[失败] 没有找到任何 IINACT.dll.bak-* 备份。" >&2; exit 1; }

echo "将用备份还原："
echo "   $LATEST"
printf '确认吗？(y/N) '
read -r ans
case "$ans" in
    y|Y) ;;
    *) echo "已取消"; exit 0 ;;
esac

cp "$LATEST" "$ROOT/$PLUGIN_VERSION/.IINACT.dll.restore"
mv "$ROOT/$PLUGIN_VERSION/.IINACT.dll.restore" "$TARGET"

echo "已还原："
ls -l "$TARGET"
echo
echo "回到游戏，在 Dalamud 插件列表里重新加载 IINACT 即可。"
