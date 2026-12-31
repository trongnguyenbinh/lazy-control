#!/bin/sh
set -u
umask 077
here=$(cd "$(dirname "$0")" && pwd)
own="$HOME/Library/Application Support/Lazy Control"
to="${LAZY_GATHER:-$own/gom}"
ubuntu="${LAZY_UBUNTU:-}"
ubuntu_folder="${LAZY_UBUNTU_FOLDER:-.local/share/lazy-control}"
phone="${LAZY_PHONE:-}"
mkdir -p "$to/mac" "$to/ubuntu" "$to/iphone"

cp -p "$own"/journal/????-??-??.jsonl "$to/mac/" 2>/dev/null || echo "Mac: no journal yet"
for report in "$HOME/Library/Logs/DiagnosticReports"/LazyControl-*.ips "$HOME/Library/Logs/DiagnosticReports/Lazy Control"-*.ips; do
    [ -f "$report" ] && cp -p "$report" "$to/mac/"
done

if [ -n "$ubuntu" ]; then
    scp -q -p "$ubuntu:$ubuntu_folder/journal/????-??-??.jsonl" "$to/ubuntu/" || echo "Ubuntu: could not get the journal"
    ssh "$ubuntu" 'ls /var/crash/*lazy-control.*.crash 2>/dev/null' | grep -Ex '[A-Za-z0-9._/-]+' | while read -r report; do
        ssh -n "$ubuntu" "grep -aE '^(Date|Signal|SignalName):' '$report'" > "$to/ubuntu/$(basename "$report").txt"
    done
else
    echo "Ubuntu: skipped, LAZY_UBUNTU is not set"
fi

if [ -n "$phone" ]; then
    found=0
    for ago in 0 1 2 3 4 5 6; do
        day=$(date -u -v-"${ago}"d +%F)
        xcrun devicectl device copy from --device "$phone" --domain-type appDataContainer --domain-identifier test.lazycontrol.phone \
            --source "Library/Application Support/LazyControl/journal/$day.jsonl" --destination "$to/iphone/$day.jsonl" >/dev/null 2>&1 && found=$((found + 1))
    done
    echo "iPhone: got $found days"
else
    echo "iPhone: skipped, LAZY_PHONE is not set"
fi

python3 -I "$here/summary.py" "$to" > "$to/summary.html" && echo "$to/summary.html"
