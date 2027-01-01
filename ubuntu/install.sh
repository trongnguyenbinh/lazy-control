#!/bin/sh
set -eu
cd "$(dirname "$0")"
id=vn.veasy.lazycontrol.ubuntu
data="${XDG_DATA_HOME:-$HOME/.local/share}"
program="$HOME/.local/lib/lazy-control/lazy-control"
entry="$data/applications/$id.desktop"
icon="$data/icons/hicolor/scalable/apps/$id.svg"

if [ "${1:-}" = "--remove" ]; then
    rm -f "$program" "$entry" "$icon"
    rmdir "$(dirname "$program")" 2> /dev/null || true
    echo "Lazy Control is removed. Its key, settings and paired devices are still in $data/lazy-control."
    exit
fi

if [ "$(uname -m)" != x86_64 ]; then
    echo "This app is made for x86-64 processors. This computer has $(uname -m)." >&2
    exit 1
fi

case "$program" in
    *[!A-Za-z0-9/._\ -]*)
        echo "The path $program has a character that a desktop file cannot hold safely. Use the Debian package instead." >&2
        exit 1
        ;;
esac

missing=$(ldd ./lazy-control 2>&1 | grep 'not found' || true)
if [ -n "$missing" ]; then
    echo "This computer lacks something Lazy Control needs. It is made for Ubuntu 24.04 or later:" >&2
    echo "$missing" >&2
    exit 1
fi

install -D -m 755 lazy-control "$program"
install -D -m 644 icon.svg "$icon"
mkdir -p "$(dirname "$entry")"
sed "s|^Exec=.*|Exec=\"$program\"|" "$id.desktop" > "$entry"
echo "Lazy Control is installed for your account. Open it from the list of apps."
