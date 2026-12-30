#!/usr/bin/env bash
# Compile and compare against a complete, untouched Sonar installation, offline.
set -euo pipefail
if [[ $# -ne 2 || ! -d "$1" || -e "$2" || -L "$2" ]]; then
    echo 'usage: DALAMUD_HOME=... DOTNET_X64=... bash build.sh original-15.758.0.0 new-output' >&2
    exit 2
fi
root=$(cd "$(dirname "$0")" && pwd -P)
original=$(cd "$1" && pwd -P)
parent=$(cd "$(dirname "$2")" && pwd -P)
result="$parent/$(basename "$2")"
[[ "$parent/" != "$original/"* && -f "$DALAMUD_HOME/Mono.Cecil.dll" && -x "$DOTNET_X64" ]]
work=$(mktemp -d "$parent/.sonar-build.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
for project in Patch Tests; do
    dotnet build "$root/$project" -c Release --artifacts-path "$work/build-$project" \
        -o "$work/$project" -v:q -p:NuGetAudit=false
done
dotnet "$work/Patch/Patch.dll" "$original" "$work/output"
mkdir "$work/patched"
cp "$original"/*.dll "$work/patched/"
cp "$work/output/SonarUtils.dll" "$work/patched/"
run_test() {
    "$DOTNET_X64" "$work/Tests/Tests.dll" "$1" "$DALAMUD_HOME" "$2"
}
run_test "$work/patched" sizes
run_test "$original" original > "$work/reference.txt"
run_test "$work/patched" patched > "$work/actual.txt"
diff -u "$work/reference.txt" "$work/actual.txt"
tail -n 4 "$work/actual.txt"
[[ ! -e "$result" && ! -L "$result" ]]
mv "$work/output" "$result"
printf 'OK  %s\n' "$result"
