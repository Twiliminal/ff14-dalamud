#!/bin/bash
set -eu

app_path="/Applications/Tartarus 方向键.app"
source_path="$1"
backup_root="$2"
bundle_id="local.tartarus.v2pro.arrows"
version_key="CFBundleShortVersionString"

[[ -d "$app_path" && -d "$source_path" && ! -e "$backup_root" ]]
for bundle in "$app_path" "$source_path"; do
    [[ "$(/usr/bin/plutil -extract CFBundleIdentifier raw "$bundle/Contents/Info.plist")" == "$bundle_id" ]]
    /usr/bin/codesign --verify --strict "$bundle"
done
[[ "$(/usr/bin/plutil -extract "$version_key" raw "$source_path/Contents/Info.plist")" == "${3:-1.1.0}" ]]
old_executable="$app_path/Contents/MacOS/TartarusApp"
old_process="$(/bin/ps -ax -o pid=,comm= | awk -v executable="$old_executable" '{
    pid=$1
    sub(/^[[:space:]]*[0-9]+[[:space:]]+/, "")
    if ($0 == executable) {print pid}
}')"
if [[ -n "$old_process" ]]; then
    [[ "$old_process" =~ ^[0-9]+$ ]]
    kill -TERM "$old_process"
    for attempt in 1 2 3 4 5 6 7 8 9 10; do
        if ! kill -0 "$old_process" 2>/dev/null; then break; fi
        sleep 0.15
    done
    ! kill -0 "$old_process" 2>/dev/null
fi

mkdir "$backup_root"
backup="$backup_root/Tartarus 方向键.app"
mv -h -- "$app_path" "$backup"
if ! mv -h -- "$source_path" "$app_path"; then
    mv -h -- "$backup" "$app_path"
    /usr/bin/open -g -a "$app_path" --args --background
    exit 1
fi
if ! /usr/bin/codesign --verify --strict "$app_path" ||
   ! /usr/bin/open -g -a "$app_path" --args --register-login --background; then
    mv -h -- "$app_path" "$source_path"
    mv -h -- "$backup" "$app_path"
    /usr/bin/open -g -a "$app_path" --args --background
    exit 1
fi
/usr/bin/plutil -extract "$version_key" raw "$app_path/Contents/Info.plist"
