#!/bin/sh
set -eu
cd "$(dirname "$0")"
app=../../target/MacBluetoothTrial.app
mkdir -p "$app/Contents/MacOS"
swiftc -O main.swift -o "$app/Contents/MacOS/trial"
plutil -create xml1 "$app/Contents/Info.plist"
set_text() { plutil -replace "$1" -string "$2" "$app/Contents/Info.plist"; }
set_text CFBundleIdentifier test.lazycontrol.mac-bluetooth
set_text CFBundleExecutable trial
set_text CFBundleName "Lazy Control Bluetooth Trial"
set_text CFBundlePackageType APPL
set_text NSBluetoothAlwaysUsageDescription "Checks whether this Mac may act as a Bluetooth keyboard."
plutil -replace LSUIElement -bool true "$app/Contents/Info.plist"
codesign --force --sign - "$app"
echo "built $app, not opened"
