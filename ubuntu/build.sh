#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
links="$PWD/target/libraries"
mkdir -p "$links"
for name in glib-2.0 gobject-2.0 gio-2.0 gmodule-2.0 graphene-1.0 cairo cairo-gobject pango-1.0 gdk_pixbuf-2.0 gtk-4 adwaita-1; do
    found=$(ls /usr/lib/"$(uname -m)"-linux-gnu/lib$name.so.[0-9] 2>/dev/null | head -1)
    [ -n "$found" ] || { echo "missing library: $name" >&2; exit 1; }
    ln -sf "$found" "$links/lib$name.so"
done
. ubuntu/env.sh
export RUSTFLAGS="-L native=$links"
nice -n 15 cargo build --release --locked -j 8 -p lazy-control ${LAZY_TRIAL:+--features trial}
