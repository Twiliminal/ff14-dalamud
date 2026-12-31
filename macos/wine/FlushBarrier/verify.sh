#!/bin/bash
# Test a locally built candidate in an isolated copy. Never replace the live Wine.
set -euo pipefail
if [ "$#" -ne 3 ]; then
    echo "usage: $0 WINE_DIR NTDLL_SO RUNTIME_DIR" >&2
    exit 2
fi
wine=$(cd "$1" && pwd -P)
file="$(cd "$(dirname "$2")" && pwd -P)/$(basename "$2")"
runtime=$(cd "$3" && pwd -P)
cd "$(dirname "$0")"
test -x "$wine/bin/wine64"
test -f "$runtime/dotnet.exe"
codesign --verify --strict "$file"
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT
export WINEPREFIX="$stage/prefix" WINEMSYNC=1 WINEESYNC=1 WINEDEBUG=-all
export WINEDLLOVERRIDES='winebrowser.exe,winemenubuilder.exe,winedbg.exe,mshtml='
mkdir -m 700 "$WINEPREFIX"
dotnet build Tests -c Release --artifacts-path "$stage/obj" -o "$stage/app" -v:q
cp -cR "$wine" "$stage/wine"
target="$stage/wine/lib/wine/x86_64-unix/ntdll.so"
test -f "$target"
cp "$file" "$stage/ntdll.so"
mv -f "$stage/ntdll.so" "$target"
cmp "$file" "$target"
unset DOTNET_ROOT DOTNET_ROOT_X64 DALAMUD_RUNTIME WINELOADER WINESERVER WINEDLLPATH
export DOTNET_EnableWriteXorExecute=0
cd "$stage/app"
app=$(printf 'Z:%s/FlushCheck.dll' "$(pwd -P)" | sed 's|/|\\|g')
"$stage/wine/bin/wine64" "$runtime/dotnet.exe" "$app"
"$stage/wine/bin/wineserver" -w
