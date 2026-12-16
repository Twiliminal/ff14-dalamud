#!/bin/bash
set -euo pipefail

old_bundle="/Applications/Tartarus 方向键.app"
new_bundle="/Applications/RAZER驱动.app"
staged_bundle="$1"
backup_dir="$2"
bundle_id="local.tartarus.v2pro.arrows"
backup="$backup_dir/Tartarus 方向键.app"

[[ -d "$old_bundle" && ! -e "$new_bundle" && -d "$staged_bundle" && ! -e "$backup_dir" ]]
for bundle in "$old_bundle" "$staged_bundle"; do
    [[ "$(/usr/bin/plutil -extract CFBundleIdentifier raw "$bundle/Contents/Info.plist")" == "$bundle_id" ]]
    /usr/bin/codesign --verify --strict "$bundle"
done
[[ "$(/usr/bin/plutil -extract CFBundleShortVersionString raw "$staged_bundle/Contents/Info.plist")" == "2.0.0" ]]

app_pid() {
    /bin/ps -ax -o pid=,comm= | awk -v executable="$1/Contents/MacOS/TartarusApp" '
        {pid=$1; sub(/^[[:space:]]*[0-9]+[[:space:]]+/, ""); if ($0==executable) print pid}
    '
}

old_pid="$(app_pid "$old_bundle")"
if [[ -n "$old_pid" ]]; then
    [[ "$old_pid" =~ ^[0-9]+$ ]]
    /bin/kill -TERM "$old_pid"
    for n in {1..20}; do
        if ! /bin/kill -0 "$old_pid" 2>/dev/null; then break; fi
        sleep 0.1
    done
    ! /bin/kill -0 "$old_pid" 2>/dev/null
fi

mkdir "$backup_dir"
mv -h -- "$old_bundle" "$backup"
rollback() {
    if [[ -d "$new_bundle" ]]; then
        mv -h -- "$new_bundle" "$staged_bundle"
    fi
    mv -h -- "$backup" "$old_bundle"
    /usr/bin/open -g -a "$old_bundle" --args --register-login --background
}
if ! mv -h -- "$staged_bundle" "$new_bundle" ||
   ! /usr/bin/codesign --verify --strict "$new_bundle" ||
   ! /usr/bin/open -g -a "$new_bundle" --args --migrate-login --background; then
    rollback
    exit 1
fi
for n in {1..30}; do
    if [[ -n "$(app_pid "$new_bundle")" ]]; then
        printf 'RAZER驱动 %s installed\n' "$(/usr/bin/plutil -extract CFBundleShortVersionString raw "$new_bundle/Contents/Info.plist")"
        exit 0
    fi
    sleep 0.2
done
rollback
exit 1
