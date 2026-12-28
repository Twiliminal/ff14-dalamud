#!/bin/bash
# Stage the CN update in isolation. Neither the installed plugins nor the game are written.
set -euo pipefail
umask 077
root=$(cd "$(dirname "$0")" && pwd -P)
if [ "$#" -ne 3 ]; then
    echo "Usage: $0 <new-output-directory> <CN-BossMod-7.5.8.7.zip> <MappingTheRealm-2.0.0.2-or-2.0.0.5.zip>" >&2
    exit 2
fi
: "${DALAMUD_HOME:?Set DALAMUD_HOME to the CN Dalamud API 15 directory}"
: "${DOTNET_X64:?Set DOTNET_X64 to the full path to x64 dotnet 10}"
: "${SQPACK:?Set SQPACK to the CN game/sqpack directory}"
[ -f "$DALAMUD_HOME/Mono.Cecil.dll" ] && [ -x "$DOTNET_X64" ] && [ -d "$SQPACK" ] || exit 1
export DALAMUD_HOME DOTNET_X64
verify_zip() {
    local digest
    digest=$(shasum -a 256 < "$1" | awk '{print $1}')
    local archive=$1 expected
    shift
    for expected in "$@"; do
        if [ "$digest" = "$expected" ]; then return 0; fi
    done
    echo "Wrong release archive: $archive" >&2
    exit 1
}
verify_zip "$2" 280ec9fe97bfadbaf6405ae5c286d1c98481cd48839fcaa4d750f93cb2654b41
verify_zip "$3" 1cd1f1a63fde45d3d6f495a5a20a1f88d0e00c81358d9f3c91b522deb354bca7 \
    e056379eccddc2c1f47b964c18198cc515bba73c27c22068ea03196659aaf9b9
mkdir "$1"
out=$(cd "$1" && pwd -P)
work="$out/build"
export BossDir="$work/BossMod"
mkdir "$work"
unzip -qq "$2" -d "$BossDir"
unzip -qq "$3" -d "$work/MappingTheRealm"

build_project() {
    dotnet build "$root/$1" -c Release --artifacts-path "$work/obj" -o "$work/$(basename "$1")" -v:q
}
build_project Check
dotnet "$work/Check/Check.dll" "$work/MappingTheRealm" "$DALAMUD_HOME"

# This release ships the same stock Pictomancy binary as BOCCHI. The first
# mac-compat slot only reads the renderer in the provided directory.
bash "$root/../mac-compat/build.sh" "$work/graphics" "$BossDir" - -
build_project Patch
mkdir "$work/patched"
dotnet "$work/Patch/Patch.dll" "$BossDir/BossMod.dll" "$work/patched/BossMod.dll"
cp "$work/patched/BossMod.dll" "$work/graphics/ready/BOCCHI/Pictomancy.dll" "$BossDir/"
dotnet "$work/Check/Check.dll" "$BossDir" "$DALAMUD_HOME"
for test in Camera Window Modules; do build_project "Tests/$test"; done
"$DOTNET_X64" "$work/Camera/Camera.dll" "$BossDir/BossMod.dll" "$BossDir" "$DALAMUD_HOME" > "$out/camera.json"
"$DOTNET_X64" "$work/Window/Window.dll" "$BossDir/BossMod.dll" "$DALAMUD_HOME" > "$out/window.json"
"$DOTNET_X64" "$work/Modules/Modules.dll" "$BossDir" "$DALAMUD_HOME" "$SQPACK" > "$out/modules.jsonl"

# Only stage the changed files for the existing 7.5.8.5 CN install.
mkdir -p "$work/delta/BossMod"
for file in BossMod{,.Autorotation,.Modules,.Ultimate}.dll BossMod{,.deps}.json DefaultRotationPresets.json Pictomancy.dll; do
    cp "$BossDir/$file" "$work/delta/BossMod/"
done
mv "$work/delta" "$out/ready"
printf 'Verified BossMod files: %s/ready/BossMod\n' "$out"
