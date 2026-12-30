#!/bin/sh
set -eu
[ $# -eq 2 ] || { echo "usage: ios/sign.sh <profile.mobileprovision> <signing identity>" >&2; exit 1; }
profile="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
identity="$2"
[ -f "$profile" ] || { echo "missing profile: $1" >&2; exit 1; }
cd "$(dirname "$0")"
CARGO_TARGET_DIR="$PWD/../target/m2-ios" ../apple-bindings.sh aarch64-apple-ios
xcodegen generate --quiet
out="$PWD/../target/phone"
app="$out/Debug-iphoneos/LazyControlPhone.app"
xcodebuild -quiet -project LazyControlPhone.xcodeproj -target LazyControlPhone -sdk iphoneos -configuration Debug \
    PRODUCT_BUNDLE_IDENTIFIER="${LAZY_PHONE_ID:-test.lazycontrol.phone}" CODE_SIGNING_ALLOWED=NO SYMROOT="$out" OBJROOT="$out/obj" build
id=$(plutil -extract CFBundleIdentifier raw "$app/Info.plist")
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
security cms -D -i "$profile" > "$work/profile.plist"
team=$(plutil -extract TeamIdentifier.0 raw "$work/profile.plist")
plutil -create xml1 "$work/rights.plist"
plutil -insert application-identifier -string "$team.$id" "$work/rights.plist"
plutil -insert 'com\.apple\.developer\.team-identifier' -string "$team" "$work/rights.plist"
plutil -insert get-task-allow -bool true "$work/rights.plist"
plutil -insert keychain-access-groups -json "[\"$team.$id\"]" "$work/rights.plist"
cp "$profile" "$app/embedded.mobileprovision"
find "$app" -name '*.dylib' -exec codesign --force --sign "$identity" {} \;
codesign --force --sign "$identity" --entitlements "$work/rights.plist" --generate-entitlement-der "$app"
echo "$app"
