#!/bin/bash
# Build and test off-line. Do not edit the running installation.
set -euo pipefail
umask 077
if [ "$#" -ne 1 ]; then echo "Usage: $0 <new-output-dir>" >&2; exit 2; fi
: "${DOTNET_X64:?Set DOTNET_X64 to x64 dotnet 10}"
: "${DALAMUD_HOME:?Set DALAMUD_HOME to the 15.0.4.0 CharacterEntry directory}"
root=$(cd "$(dirname "$0")" && pwd -P)
export DALAMUD_HOME
mkdir "$1"
out=$(cd "$1" && pwd -P)
build_project() {
    dotnet build "$root/$1" -c Release --artifacts-path "$out/$2/obj" -o "$out/$2/bin" -v:q
}
build_project Patch Patch
build_project Tests LogTests
build_project ../CharacterEntry/Tests EntryTests
mkdir "$out/staging"
candidate="$out/staging/Dalamud.dll"
dotnet "$out/Patch/bin/Patch.dll" "$DALAMUD_HOME/Dalamud.dll" "$candidate"
"$DOTNET_X64" "$out/LogTests/bin/Tests.dll" "$candidate" "$DALAMUD_HOME"
"$DOTNET_X64" "$out/EntryTests/bin/Tests.dll" "$candidate" "$DALAMUD_HOME"
mv "$out/staging" "$out/ready"
printf 'Verified %s/ready/Dalamud.dll\n' "$out"
