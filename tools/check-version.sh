#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
wanted="${1#v}"
short="${wanted%%-*}"
cargo=$(sed -n 's/^version = "\(.*\)"$/\1/p' Cargo.toml)
mac=$(sed -n '/CFBundleShortVersionString/{n;s/.*<string>\(.*\)<\/string>.*/\1/p;}' macos/Info.plist)
phone=$(sed -n 's/^ *MARKETING_VERSION: "\(.*\)"$/\1/p' ios/project.yml)
failed=0
compare() {
    [ "$2" = "$3" ] || { echo "$1 has version $2, the tag asks for $3" >&2; failed=1; }
}
compare Cargo.toml "$cargo" "$wanted"
compare macos/Info.plist "$mac" "$short"
compare ios/project.yml "$phone" "$short"
grep -q "^## \[$wanted\]" CHANGELOG.md || { echo "CHANGELOG.md has no part for $wanted" >&2; failed=1; }
exit $failed
