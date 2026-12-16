#!/usr/bin/env bash
set -euo pipefail

# A separate Windows CLR process in the existing bottle. This script never starts
# the game, invokes a plugin constructor, sends input, or controls wine services.
keybound_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
keybound_dotnet="${KEYBOUND_DOTNET:-dotnet}"
keybound_wine="${KEYBOUND_WINE:-$HOME/.xlcore_cn/compatibilitytool/beta/wine/bin/wine64}"
keybound_prefix="${KEYBOUND_WINEPREFIX:-$HOME/.xlcore_cn/wineprefix}"
keybound_win_dotnet="${KEYBOUND_WINDOWS_DOTNET:-$HOME/.xlcore_cn/runtime/dotnet.exe}"
keybound_dalamud="${2:-${DALAMUD_HOME:-$HOME/.xlcore_cn/dalamud/Hooks/15.0.3.8}}"
keybound_plugin="${1:-$keybound_root/dist/KeyboundAuto.dll}"
keybound_harness="$keybound_root/tests/KeyboundAuto.HostCheck/bin/Release/net10.0/KeyboundAuto.HostCheck.dll"
# Match the existing launcher/server environment observed on this Mac. These
# variables apply only to the child process, never to the user's shell/config.
keybound_esync="${KEYBOUND_WINEESYNC:-1}"
keybound_msync="${KEYBOUND_WINEMSYNC:-1}"
keybound_overrides="${KEYBOUND_WINEDLLOVERRIDES:-msquic=,mscoree=n,b;d3d11=n;dxgi=n,b}"
keybound_run_wine() {
    WINEPREFIX="$keybound_prefix" WINEDEBUG=-all WINEESYNC="$keybound_esync" \
        WINEMSYNC="$keybound_msync" DOTNET_EnableWriteXorExecute=0 \
        WINEDLLOVERRIDES="$keybound_overrides" "$keybound_wine" "$@"
}

for keybound_required in "$keybound_wine" "$keybound_win_dotnet" "$keybound_plugin" "$keybound_dalamud/Dalamud.dll" "$keybound_dalamud/Dalamud.runtimeconfig.json"; do
    if [[ ! -f "$keybound_required" ]]; then
        printf 'Missing required file: %s\n' "$keybound_required" >&2
        exit 2
    fi
done
if [[ "$(readlink "$keybound_prefix/dosdevices/z:")" != '/' ]]; then
    printf 'This script requires the verified bottle mapping Z: -> /. Inspect your prefix before adapting paths.\n' >&2
    exit 2
fi
# All arguments below are absolute Mac paths, mapped only through the observed Z: link.
keybound_wine_path() {
    if [[ "$1" != /* ]]; then printf 'Expected absolute Mac path: %s\n' "$1" >&2; return 2; fi
    printf 'Z:%s' "${1//\//\\}"
}
"$keybound_dotnet" build "$keybound_root/tests/KeyboundAuto.HostCheck/KeyboundAuto.HostCheck.csproj" -c Release --nologo

printf '\nIndependent Wine Windows CLR dependency check:\n'
keybound_run_wine \
    "$(keybound_wine_path "$keybound_win_dotnet")" exec \
    --runtimeconfig "$(keybound_wine_path "$keybound_dalamud/Dalamud.runtimeconfig.json")" \
    "$(keybound_wine_path "$keybound_harness")" \
    "$(keybound_wine_path "$keybound_plugin")" \
    "$(keybound_wine_path "$keybound_dalamud")"

if [[ "${KEYBOUND_RUN_FAKE_TESTS:-0}" == '1' ]]; then
    for keybound_suite in Core Input Reading Detection Diagnostics CapturePolicy Observation InputObservation WordAutomation Commit WordFill KeyChannel AutoDuty Layout Memory; do
        keybound_project="$keybound_root/tests/KeyboundAuto.$keybound_suite.Tests/KeyboundAuto.$keybound_suite.Tests.csproj"
        "$keybound_dotnet" build "$keybound_project" -c Release --nologo
        keybound_test="$keybound_root/tests/KeyboundAuto.$keybound_suite.Tests/bin/Release/net10.0/KeyboundAuto.$keybound_suite.Tests.dll"
        printf '\nIsolated %s suite in Wine CLR (Memory uses self-owned pages, others use fakes):\n' "$keybound_suite"
        keybound_run_wine \
            "$(keybound_wine_path "$keybound_win_dotnet")" exec \
            --runtimeconfig "$(keybound_wine_path "$keybound_dalamud/Dalamud.runtimeconfig.json")" \
            "$(keybound_wine_path "$keybound_test")"
    done
fi
