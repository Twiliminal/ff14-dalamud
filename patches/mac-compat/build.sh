#!/bin/bash
# Prepare candidates only. Never write to the supplied plugin folders.
set -euo pipefail
umask 077
root=$(cd "$(dirname "$0")" && pwd -P)
: "${DALAMUD_HOME:?Set DALAMUD_HOME to the Dalamud API 15 directory}"
: "${DOTNET_X64:?Set DOTNET_X64 to the full path to x64 dotnet 10}"
if [ "$#" -ne 4 ]; then
    echo "Usage: $0 <new-output-dir> <BOCCHI-dir|-> <ICE-dir|-> <GlamourLog-dir|->" >&2
    exit 2
fi
[ -f "$DALAMUD_HOME/Mono.Cecil.dll" ] && [ -x "$DOTNET_X64" ] || { echo "Check Dalamud and x64 .NET" >&2; exit 1; }
absolute_dir() { (cd "$1" && pwd -P); }
DALAMUD_HOME=$(absolute_dir "$DALAMUD_HOME")
export DALAMUD_HOME
b=$2
i=$3
g=$4
[ "$b" = - ] || b=$(absolute_dir "$b")
[ "$i" = - ] || i=$(absolute_dir "$i")
[ "$g" = - ] || g=$(absolute_dir "$g")
if [ "$b$i$g" = --- ]; then echo "Select at least one plugin" >&2; exit 2; fi
mkdir "$1"
out=$(absolute_dir "$1")
work="$out/build"
build_project() {
    dotnet build "$root/$1" -c Release --artifacts-path "$work/obj" -o "$work/$1" -v:q "${@:2}"
}
build_project Patch
build_project Tests
compile_stroke() (
    local base="${XL_ROOT:-$HOME/.xlcore_cn}"
    local tools="$base/compatibilitytool" runtime="$base/runtime"
    local bin="$tools/beta/wine/bin" dxmt="$tools/dxmt/dxmt"
    local compiler="${D3D_COMPILER:-$runtime/shared/Microsoft.WindowsDesktop.App/10.0.1/D3DCompiler_47_cor3.dll}"
    for file in "$runtime/dotnet.exe" "$bin/wine64" "$bin/wineserver" "$dxmt/d3d11.dll" "$dxmt/dxgi.dll" "$compiler"; do
        [ -f "$file" ] || { echo "Missing $file" >&2; exit 1; }
    done
    build_project Stroke -p:PictoDir="$1"
    cd "$work/Stroke"
    # Use a newly-created prefix, never the game prefix. Keep mscoree enabled.
    WINEPREFIX=$(mktemp -d "$work/wine.XXXXXXXX")
    export WINEPREFIX WINEDEBUG=-all
    export WINEDLLOVERRIDES='winebrowser.exe,winemenubuilder.exe,winedbg.exe,mshtml=;dxgi,d3d11=n,b'
    "$bin/wine64" "$runtime/dotnet.exe" --list-runtimes
    "$bin/wineserver" -w
    local system32="$WINEPREFIX/drive_c/windows/system32"
    [ "$(absolute_dir "$system32")" = "$system32" ] || { echo "Unexpected Wine layout" >&2; exit 1; }
    for file in d3d11.dll dxgi.dll; do
        cp "$dxmt/$file" "$system32/$file.new"
        mv -f "$system32/$file.new" "$system32/$file"
    done
    win_path() { printf 'Z:%s' "$1" | sed 's|/|\\|g'; }
    "$bin/wine64" "$runtime/dotnet.exe" Stroke.dll "$(win_path "$1/Pictomancy.dll")" "$(win_path "$compiler")"
    "$bin/wineserver" -w
)
patch_plugin() {
    local input="$2/$3" candidate="$work/candidate/$1/$3"
    dotnet "$work/Patch/Compat.dll" "$input" "$candidate" "${@:4}"
    "$DOTNET_X64" "$work/Tests/Tests.dll" "$candidate" "$2" "$DALAMUD_HOME"
}
if [ "$b" != - ] || [ "$i" != - ]; then
    if [ -n "${STROKE_DIR:-}" ]; then
        shaders=$(absolute_dir "$STROKE_DIR")
    else
        src=$b
        if [ "$src" = - ]; then src=$i; fi
        compile_stroke "$src"
        shaders="$work/Stroke"
    fi
    if [ "$b" != - ]; then patch_plugin BOCCHI "$b" Pictomancy.dll "$shaders"; fi
    if [ "$i" != - ]; then patch_plugin ICE "$i" Pictomancy.dll "$shaders"; fi
fi
if [ "$g" != - ]; then patch_plugin GlamourLog "$g" clib.dll; fi
mv "$work/candidate" "$out/ready"
printf 'Verified outputs: %s/ready\n' "$out"
