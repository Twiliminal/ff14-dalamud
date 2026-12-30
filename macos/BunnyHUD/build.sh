#!/bin/bash
# Usage: bash build.sh /path/to/new/BunnyHUD.app
set -euo pipefail
if [[ $# -ne 1 || "$1" != *.app || -e "$1" || -L "$1" ]]; then
    echo "请指定尚不存在的 .app 输出路径，避免覆盖正在使用的 BunnyHUD。" >&2
    exit 2
fi
dest=$1
here=$(cd "$(dirname "$0")" && pwd)
temp=$(mktemp -d)
trap 'rm -rf -- "$temp"' EXIT

xcrun swiftc "$here/Layout.swift" "$here/Voice.swift" "$here/Tests.swift" -o "$temp/layout-tests"
"$temp/layout-tests"
src="$temp/src"
git -c advice.detachedHead=false clone --quiet --depth 1 --branch v2.0.2 https://github.com/marzent/Bunny-HUD.git "$src"
test "$(git -C "$src" rev-parse HEAD)" = 9bbb71a6ad5e3e86d86625ab8200ebfcc505f934
git -C "$src" submodule update --init --depth 1 -- BunnyHUD/act-overlays
git -C "$src" apply --unidiff-zero "$here/BunnyHUD.patch"
cat "$here/Layout.swift" "$here/GameWindow.swift" "$here/Follow.swift" "$here/Voice.swift" >> "$src/BunnyHUD/AppDelegate.swift"

xcodebuild -quiet -project "$src/BunnyHUD.xcodeproj" -scheme BunnyHUD -configuration Release \
    -derivedDataPath "$temp/Derived" -destination "platform=macOS,arch=$(uname -m)" \
    CODE_SIGN_IDENTITY=- DEVELOPMENT_TEAM= CODE_SIGN_STYLE=Manual ONLY_ACTIVE_ARCH=YES \
    CURRENT_PROJECT_VERSION=502 build
app="$temp/Derived/Build/Products/Release/BunnyHUD.app"
codesign --verify --strict --deep "$app"
ditto "$app" "$dest"
codesign --verify --strict --deep "$dest"
printf '已生成 %s\n' "$dest"
