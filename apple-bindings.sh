#!/bin/sh
set -eu
cd "$(dirname "$0")"
CARGO_TARGET_DIR="${CARGO_TARGET_DIR:-$PWD/target/m2}"
mkdir -p "$CARGO_TARGET_DIR"
CARGO_TARGET_DIR="$(cd "$CARGO_TARGET_DIR" && pwd)"
export CARGO_TARGET_DIR
export MACOSX_DEPLOYMENT_TARGET=14.0 IPHONEOS_DEPLOYMENT_TARGET=17.0
export RUSTFLAGS="${RUSTFLAGS:-} --remap-path-prefix=$HOME=/build"
export CFLAGS="${CFLAGS:-} -ffile-prefix-map=$HOME=/build"
cargo build --release -p lazy-app ${1:+--target "$1"}
library="$CARGO_TARGET_DIR/${1:+$1/}release/liblazy_app.a"
out="$CARGO_TARGET_DIR/swift"
cargo run -q -p lazy-app --features bindgen --bin bindgen -- generate --library "$library" --language swift --out-dir "$out"
mkdir -p "$out/lazy_appFFI"
mv "$out/lazy_appFFI.h" "$out/lazy_appFFI/"
mv "$out/lazy_appFFI.modulemap" "$out/lazy_appFFI/module.modulemap"
echo "$library"
