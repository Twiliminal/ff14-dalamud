#!/bin/bash
set -euo pipefail

app="/Applications/RAZER驱动.app"
stage="$1"
backup="$2/RAZER驱动.app"
[[ -d "$app/Contents" && -d "$stage/Contents" && ! -e "$2" ]]
for bundle in "$app" "$stage"; do
    [[ "$(/usr/bin/plutil -extract CFBundleIdentifier raw "$bundle/Contents/Info.plist")" == "local.tartarus.v2pro.arrows" ]]
    /usr/bin/codesign --verify --strict "$bundle"
done
[[ "$(/usr/bin/plutil -extract CFBundleVersion raw "$stage/Contents/Info.plist")" == "7" ]]

pid="$(/bin/ps -ax -o pid=,comm= | awk -v bin="$app/Contents/MacOS/TartarusApp" '
        {p=$1; sub(/^[[:space:]]*[0-9]+[[:space:]]+/, ""); if ($0==bin) print p}
')"
if [[ -n "$pid" ]]; then
    [[ "$pid" =~ ^[0-9]+$ ]]
    /bin/kill -TERM "$pid"
    for i in {1..20}; do
        if ! /bin/kill -0 "$pid" 2>/dev/null; then break; fi
        sleep 0.1
    done
    ! /bin/kill -0 "$pid" 2>/dev/null
fi
mkdir -p "$backup"
mv -h -- "$app/Contents" "$backup/Contents"
if ! mv -h -- "$stage/Contents" "$app/Contents" ||
   ! /usr/bin/codesign --verify --strict "$app" ||
   ! /usr/bin/open -a "$app" --args --register-login --show; then
    if [[ -d "$app/Contents" ]]; then mv -h -- "$app/Contents" "$stage/Contents"; fi
    mv -h -- "$backup/Contents" "$app/Contents"
    /usr/bin/open -g -a "$app" --args --background
    exit 1
fi
