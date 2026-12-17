#!/bin/sh
# IINACT 2.10.4.3, XIVLauncherCN on macOS. Only update the two changed files.
set -eu
umask 077
cd "$(dirname "$0")"
target="$HOME/.xlcore_cn/installedPlugins/IINACT/2.10.4.3"
dir="$HOME/.xlcore_cn/backups/iinact-2.10.4.3-overlayfix1"
main=IINACT.dll
core=OverlayPlugin.Core.dll
main_new=4d31de99949171daa8c7e51e3df85b8baf6d67b711de621c91a5ae65aa553801
core_new=a22d40600acf41e899c0aa53d7ab078e6ea3ea1015de5727a5ffbc16d2925ea5
fail() { printf '未完成。%s\n' "$1" >&2; exit 1; }
file_sha256() { shasum -a 256 < "$1" | awk '{print $1}'; }
mode=${1:-install}
case $mode in install|restore) ;; *) fail '用法为 sh install.command 或 sh install.command restore' ;; esac
[ -d "$target" ] && [ -f "$target/IINACT.json" ] &&
    grep -Eq '"AssemblyVersion"[[:space:]]*:[[:space:]]*"2\.10\.4\.3"' "$target/IINACT.json" &&
    grep -Eq '"InternalName"[[:space:]]*:[[:space:]]*"IINACT"' "$target/IINACT.json" ||
    fail '未找到国服 IINACT 2.10.4.3。请先看安装说明。'
for file in "$main" "$core"; do
    [ -f "$target/$file" ] && [ ! -L "$target/$file" ] || fail "缺少常规文件 $file"
done
[ ! -L "$dir" ] || fail '备份目录是链接，请手动检查。'
mkdir -p "$dir"
mkdir "$dir/lock" 2>/dev/null || fail '另一个安装任务正在运行，或上次安装被中断。请检查备份目录。'
tmp=
swap=0
cleanup() {
    if [ "$swap" = 1 ]; then
        for file in "$main" "$core"; do
            mv -f "$tmp/before-$file" "$target/$file" || echo "请从 $tmp 手动恢复 $file" >&2
        done
    fi
    if [ -n "$tmp" ] && [ -d "$tmp" ]; then
        if [ "$swap" = 0 ]; then rm -f "$tmp/before-$main" "$tmp/before-$core"; fi
        rm -f "$tmp/$main" "$tmp/$core"
        rmdir "$tmp" 2>/dev/null || true
    fi
    rmdir "$dir/lock"
}
trap cleanup EXIT
trap 'exit 1' INT TERM HUP
a=$(file_sha256 "$target/$main")
b=$(file_sha256 "$target/$core")
case "$a" in 70fc0705857c77d257f3755f4ea7de0c913b3a115ce58221c24133caab53447c|"$main_new") ;; *) fail '主插件不是已知版本，保留现有文件。' ;; esac
case "$b" in bd1ca8609f924b1a616789e0fce798ee2396b5d6fae8640d015be569b816bb62|"$core_new"|586ff9b217b3ed82288fd567a9f31f9c4af1c37235b69b884328882532ea67fa) ;; *) fail '统计组件不是已知版本，保留现有文件。' ;; esac
if [ "$mode" = install ]; then
    src=$PWD
    [ "$(file_sha256 "$src/$main")" = "$main_new" ] && [ "$(file_sha256 "$src/$core")" = "$core_new" ] || fail '安装文件校验失败，请重新下载。'
    if [ "$a" = "$main_new" ] && [ "$b" = "$core_new" ]; then echo '已是此版本，无需重复安装。'; exit 0; fi
    save=$(mktemp -d "$dir/backup.XXXXXXXX")
    cp -p "$target/$main" "$target/$core" "$save/"
    [ "$(file_sha256 "$save/$main")" = "$a" ] && [ "$(file_sha256 "$save/$core")" = "$b" ] || fail '备份校验失败。'
    (cd "$save" && shasum -a 256 "$main" "$core" > SHA256SUMS)
    printf '%s\n' "${save##*/}" > "$dir/lock/latest"
    mv -f "$dir/lock/latest" "$dir/latest"
    echo "备份已保存到 $save"
else
    [ "$a" = "$main_new" ] && [ "$b" = "$core_new" ] || fail '现有文件与本次安装不符，未回滚。'
    [ -f "$dir/latest" ] && grep -Eq '^backup\.[A-Za-z0-9]{8}$' "$dir/latest" || fail '未找到上一次安装备份。'
    src="$dir/$(cat "$dir/latest")"
    (cd "$src" && shasum -a 256 -c SHA256SUMS) || fail '备份校验失败。'
fi
tmp=$(mktemp -d "$target/.update.XXXXXXXX")
for file in "$main" "$core"; do
    cp -p "$target/$file" "$tmp/before-$file"
    cp "$src/$file" "$tmp/$file"
    cmp -s "$tmp/$file" "$src/$file" || fail '暂存校验失败。'
done
[ "$(file_sha256 "$target/$main")" = "$a" ] && [ "$(file_sha256 "$target/$core")" = "$b" ] || fail '安装期间插件发生变化。'
swap=1
for file in "$main" "$core"; do
    mv -f "$tmp/$file" "$target/$file"
    cmp -s "$target/$file" "$src/$file" || fail '写入校验失败，正在恢复。'
done
swap=0
echo '已完成。请在卫月插件列表重新启用 IINACT。'
