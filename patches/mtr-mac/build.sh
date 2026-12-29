#!/usr/bin/env bash
# Offline build. Produce only the two changed assemblies in a fresh directory.
set -euo pipefail
if [[ $# -ne 2 || ! -d "$1" || -e "$2" || -L "$2" ]]; then
    echo "usage: DALAMUD_HOME=... DOTNET_X64=... bash build.sh original-2.0.0.6 new-output" >&2
    exit 2
fi
root=$(cd "$(dirname "$0")" && pwd -P)
original=$(cd "$1" && pwd -P)
parent=$(cd "$(dirname "$2")" && pwd -P)
result="$parent/$(basename "$2")"
[[ "$parent/" != "$original/"* && -f "$DALAMUD_HOME/Mono.Cecil.dll" && -x "$DOTNET_X64" ]]
work=$(mktemp -d "$parent/.mtr-build.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
export MTR_HOME="$work/patched"
compile() {
    dotnet build "$1" -c Release --artifacts-path "$work/obj-$2" -o "$work/$2" -v:q -p:NuGetAudit=false
}
compile "$root/Patch" patch
dotnet "$work/patch/Patch.dll" "$original" "$work/output"
mkdir "$MTR_HOME"
cp "$original"/*.dll "$MTR_HOME/"
cp "$work/output"/*.dll "$MTR_HOME/"
compile "$root/../mac-nav-boss/Check" ipc
dotnet "$work/ipc/Check.dll" "$MTR_HOME" "$DALAMUD_HOME"
compile "$root/Tests" tests
"$DOTNET_X64" "$work/tests/Check.dll" "$MTR_HOME" "$DALAMUD_HOME"
[[ ! -e "$result" && ! -L "$result" ]]
mv "$work/output" "$result"
printf 'OK  %s\n' "$result"
