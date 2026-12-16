#!/bin/bash
set -euo pipefail

usage() {
  cat <<'USAGE'
Usage:
  package-app.sh [--binary PATH | --scratch-path DIRECTORY] [--sign IDENTITY]
                 [--joystick-driver APP --joystick-license FILE] DESTINATION.app

Builds or packages TartarusApp. The destination must not exist.
The default signature is ad-hoc. Pass an available code-signing identity
to retain a stable signing identity across local rebuilds.
Use the original signed OpenJoystickDriver 0.6.0-alpha.3 bundle and the license
from its matching source revision to include the virtual gamepad component.
USAGE
}

binary=
scratch_path=
identity=-
joystick_driver=
joystick_license=
while [[ $# -gt 0 ]]; do
  case "$1" in
    --binary)
      [[ $# -ge 2 ]] || { usage >&2; exit 2; }
      binary=$2
      shift 2
      ;;
    --scratch-path)
      [[ $# -ge 2 ]] || { usage >&2; exit 2; }
      scratch_path=$2
      shift 2
      ;;
    --sign)
      [[ $# -ge 2 ]] || { usage >&2; exit 2; }
      identity=$2
      shift 2
      ;;
    --joystick-driver)
      [[ $# -ge 2 ]] || { usage >&2; exit 2; }
      joystick_driver=$2
      shift 2
      ;;
    --joystick-license)
      [[ $# -ge 2 ]] || { usage >&2; exit 2; }
      joystick_license=$2
      shift 2
      ;;
    --help|-h) usage; exit 0 ;;
    --) shift; break ;;
    -*) usage >&2; exit 2 ;;
    *) break ;;
  esac
done

if [[ $# -ne 1 || "$1" != *.app || ( -n "$binary" && -n "$scratch_path" ) ]]; then
  usage >&2
  exit 2
fi
if [[ ( -n "$joystick_driver" && -z "$joystick_license" ) ||
      ( -z "$joystick_driver" && -n "$joystick_license" ) ]]; then
  usage >&2
  exit 2
fi

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
project_dir=$(cd -- "$script_dir/.." && pwd)
destination_dir=$(cd -- "$(dirname -- "$1")" && pwd)
destination="$destination_dir/$(basename -- "$1")"
if [[ -e "$destination" || -L "$destination" ]]; then
  printf 'Destination already exists: %s\n' "$destination" >&2
  exit 1
fi

if [[ -z "$binary" ]]; then
  build=(swift build --package-path "$project_dir" -c release --product TartarusApp)
  if [[ -n "$scratch_path" ]]; then
    build+=(--scratch-path "$scratch_path")
  fi
  "${build[@]}"
  binary_dir=$("${build[@]}" --show-bin-path)
  binary="$binary_dir/TartarusApp"
fi
if [[ ! -f "$binary" || ! -x "$binary" ]]; then
  printf 'No executable found: %s\n' "$binary" >&2
  exit 1
fi

stage_dir=$(mktemp -d "$destination_dir/.tartarus-package.XXXXXX")
trap 'rm -rf -- "$stage_dir"' EXIT
app="$stage_dir/Tartarus.app"
contents="$app/Contents"
iconset="$stage_dir/Tartarus.iconset"
mkdir -p "$contents/MacOS" "$contents/Resources" "$iconset"
install -m 755 "$binary" "$contents/MacOS/TartarusApp"
if [[ -n "$joystick_driver" ]]; then
  upstream_info="$joystick_driver/Contents/Info.plist"
  source_commit=7c152a67f34894fc6f75880173969603dfa0fd12
  if [[ ! -r "$joystick_license" ||
        "$(/usr/bin/plutil -extract CFBundleIdentifier raw "$upstream_info")" != com.openjoystickdriver ||
        "$(/usr/bin/plutil -extract CFBundleShortVersionString raw "$upstream_info")" != 0.6.0-alpha.3 ||
        "$(/usr/bin/plutil -extract OJDSourceCommit raw "$upstream_info")" != "$source_commit" ]]; then
    printf 'Expected the matching OpenJoystickDriver 0.6.0-alpha.3 release and license.\n' >&2
    exit 1
  fi
  upstream_requirement='identifier "com.openjoystickdriver" and anchor apple generic and certificate leaf[subject.OU] = "9PQP6CDMQT" and entitlement["com.apple.developer.hid.virtual.device"] = true'
  /usr/bin/codesign --verify --deep --strict --requirement "$upstream_requirement" "$joystick_driver"
  mkdir -p "$contents/Helpers" "$contents/Resources/ThirdParty"
  /usr/bin/ditto "$joystick_driver" "$contents/Helpers/OpenJoystickDriver.app"
  ln -s OpenJoystickDriver.app/Contents/MacOS/OpenJoystickDriver "$contents/Helpers/ojd"
  install -m 644 "$joystick_license" "$contents/Resources/ThirdParty/OpenJoystickDriver-LICENSE"
  cat > "$contents/Resources/ThirdParty/OpenJoystickDriver.txt" <<NOTICE
OpenJoystickDriver 0.6.0-alpha.3 by Krystian Järveäär and contributors.
The bundled driver is the original signed release, licensed under MPL-2.0.
Source: https://gitlab.com/xte/openjoystickdriver/OpenJoystickDriver
Revision: $source_commit
NOTICE
fi
mkdir "$contents/Resources/WineControllerProbe"
for resource in TartarusWineProbe.dll TartarusWineProbe.runtimeconfig.json TartarusWineProbe.deps.json; do
  install -m 644 "$script_dir/wine-probe/resources/$resource" "$contents/Resources/WineControllerProbe/$resource"
done
cat > "$contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key>
  <string>zh-Hans</string>
  <key>CFBundleDisplayName</key>
  <string>RAZER驱动</string>
  <key>CFBundleExecutable</key>
  <string>TartarusApp</string>
  <key>CFBundleIconFile</key>
  <string>AppIcon</string>
  <key>CFBundleIdentifier</key>
  <string>local.tartarus.v2pro.arrows</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleName</key>
  <string>RAZER驱动</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleShortVersionString</key>
  <string>2.2.0</string>
  <key>CFBundleVersion</key>
  <string>9</string>
  <key>LSApplicationCategoryType</key>
  <string>public.app-category.utilities</string>
  <key>LSMinimumSystemVersion</key>
  <string>13.0</string>
  <key>LSUIElement</key>
  <true/>
</dict>
</plist>
PLIST

swift "$script_dir/app-icon.swift" "$iconset"
/usr/bin/iconutil -c icns -o "$contents/Resources/AppIcon.icns" "$iconset"
/usr/bin/plutil -lint "$contents/Info.plist"
/usr/bin/codesign --force --sign "$identity" --timestamp=none "$app"
/usr/bin/codesign --verify --deep --strict "$app"

if [[ -e "$destination" || -L "$destination" ]]; then
  printf 'Destination appeared during packaging: %s\n' "$destination" >&2
  exit 1
fi
mv -h -- "$app" "$destination"
printf '%s\n' "$destination"
