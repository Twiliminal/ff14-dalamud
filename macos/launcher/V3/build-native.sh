#!/bin/sh
set -eu
base=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
vendor="${XDELTA3_DIR:-$base/vendor/xdelta3}"
[ -f "$vendor/xdelta3.c" ] || { echo "请设置 XDELTA3_DIR，详见 macos/README.md" >&2; exit 1; }
temporary=$(mktemp -d)
trap 'rm -rf "$temporary"' EXIT HUP INT TERM
for architecture in arm64 x86_64; do
    xcrun clang -arch "$architecture" -mmacosx-version-min=11.0 -O2 \
        -DXD3_USE_LARGEFILE64=1 -DXD3_WIN32=0 -DXD3_POSIX=1 -DXD3_STDIO=0 \
        -DSIZEOF_SIZE_T=8 -DSIZEOF_UNSIGNED_LONG=8 -DSIZEOF_UNSIGNED_LONG_LONG=8 \
        -DSIZEOF_UNSIGNED_INT=4 -DEXTERNAL_COMPRESSION=0 -DHAVE_CONFIG_H=0 \
        -DHAVE_UNISTD_H=1 -DHAVE_SYS_STAT_H=1 -DHAVE_FCNTL_H=1 -DHAVE_SYS_TYPES_H=1 \
        -DSIZEOF_OFF_T=8 -I "$vendor" "$base/mac_vcdiff_cow.c" "$vendor/xdelta3.c" \
        -o "$temporary/helper-$architecture"
done
lipo -create "$temporary/helper-arm64" "$temporary/helper-x86_64" -output "$base/mac-vcdiff-cow"
codesign --force --sign - "$base/mac-vcdiff-cow"
codesign --verify --strict "$base/mac-vcdiff-cow"
