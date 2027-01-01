#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."
library=$(./apple-bindings.sh | tail -1)
bindings="$(dirname "$(dirname "$library")")/swift"
out="$(mktemp -d)"
trap 'rm -rf "$out"' EXIT
swiftc -swift-version 6 -module-name Checks -target arm64-apple-macos14.0 -I "$bindings/lazy_appFFI" "$bindings/lazy_app.swift" \
    macos/Sources/InputTap.swift macos/Sources/SystemTap.swift macos/Sources/CursorHold.swift macos/Sources/Shortcut.swift macos/Sources/Finding.swift macos/Sources/SystemGestures.swift macos/Checks/gestures.swift macos/Checks/main.swift "$library" -o "$out/checks"
"$out/checks"
