#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
library=$(./apple-bindings.sh | tail -1)
bindings="$(dirname "$(dirname "$library")")/swift"
app="$(dirname "$library")/Lazy Control.app"
mkdir -p "$app/Contents/MacOS"
swiftc -O ${LAZY_TRIAL:+-D TRIAL} -swift-version 6 -parse-as-library -module-name LazyControl -target arm64-apple-macos14.0 -I "$bindings/lazy_appFFI" \
    "$bindings/lazy_app.swift" apple/Shared/*.swift macos/Sources/*.swift "$library" -o "$app/Contents/MacOS/Lazy Control"
cp macos/Info.plist "$app/Contents/Info.plist"
mkdir -p "$app/Contents/Resources"
cp -R macos/Resources/* apple/Strings/* "$app/Contents/Resources/"
tools/licences.py lazy-app aarch64-apple-darwin > "$app/Contents/Resources/Licences.txt"
codesign --force --options runtime --sign "${LAZY_SIGN:--}" "$app"
echo "$app"
