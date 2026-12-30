#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."
library=$(./apple-bindings.sh | tail -1)
bindings="$(dirname "$(dirname "$library")")/swift"
out="$(mktemp -d)"
trap 'rm -rf "$out"' EXIT
swiftc -swift-version 6 -I "$bindings/lazy_appFFI" "$bindings/lazy_app.swift" \
    ios/Sources/Page.swift ios/Sources/Keys.swift ios/Sources/PadTracker.swift ios/Sources/Demo.swift ios/Sources/KeyRepeat.swift ios/Checks/main.swift \
    "$library" -framework Security -framework SystemConfiguration -o "$out/checks"
"$out/checks"
