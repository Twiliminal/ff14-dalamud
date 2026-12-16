#!/usr/bin/env bash
set -euo pipefail
keybound_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$keybound_root"
keybound_dotnet="${KEYBOUND_DOTNET:-dotnet}"
: "${DALAMUD_HOME:?Set DALAMUD_HOME to the target host Dalamud assembly directory}"
"$keybound_dotnet" build KeyboundAuto.sln -c Release
for suite in Core Input Reading Detection Diagnostics CapturePolicy Observation InputObservation WordAutomation Commit WordFill KeyChannel AutoDuty Layout Memory; do
  "$keybound_dotnet" run --project "tests/KeyboundAuto.${suite}.Tests/KeyboundAuto.${suite}.Tests.csproj" -c Release --no-build
done
mkdir -p dist/images
cp src/KeyboundAuto/bin/Release/KeyboundAuto.dll dist/
cp src/KeyboundAuto/bin/Release/KeyboundAuto.Core.dll dist/
cp src/KeyboundAuto/bin/Release/KeyboundAuto.json dist/
cp src/KeyboundAuto/bin/Release/KeyboundAuto.deps.json dist/
cp src/KeyboundAuto/bin/Release/images/icon.png dist/images/icon.png
cp src/KeyboundAuto/bin/Release/KeyboundAuto/latest.zip dist/KeyboundAuto-plugin.zip
printf '%s\n' "Build and offline checks passed. Install every DLL and manifest from dist/. Real-client loading and input acceptance are separate checks."
