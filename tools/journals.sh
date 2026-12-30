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

cp -p "$own"/journal/????-??-??.jsonl "$to/mac/" 2>/dev/null || echo "Mac: chưa có nhật ký"
for report in "$HOME/Library/Logs/DiagnosticReports"/LazyControl-*.ips "$HOME/Library/Logs/DiagnosticReports/Lazy Control"-*.ips; do
    [ -f "$report" ] && cp -p "$report" "$to/mac/"
done

if [ -n "$ubuntu" ]; then
    scp -q -p "$ubuntu:$ubuntu_folder/journal/????-??-??.jsonl" "$to/ubuntu/" || echo "Ubuntu: chưa lấy được nhật ký"
    ssh "$ubuntu" 'ls /var/crash/*lazy-control.*.crash 2>/dev/null' | grep -Ex '[A-Za-z0-9._/-]+' | while read -r report; do
        ssh -n "$ubuntu" "grep -aE '^(Date|Signal|SignalName):' '$report'" > "$to/ubuntu/$(basename "$report").txt"
    done
else
    echo "Ubuntu: bỏ qua, chưa đặt LAZY_UBUNTU"
fi

if [ -n "$phone" ]; then
    found=0
    for ago in 0 1 2 3 4 5 6; do
        day=$(date -u -v-"${ago}"d +%F)
        xcrun devicectl device copy from --device "$phone" --domain-type appDataContainer --domain-identifier test.lazycontrol.phone \
            --source "Library/Application Support/LazyControl/journal/$day.jsonl" --destination "$to/iphone/$day.jsonl" >/dev/null 2>&1 && found=$((found + 1))
    done
    echo "iPhone: lấy được $found ngày"
else
    echo "iPhone: bỏ qua, chưa đặt LAZY_PHONE"
fi

python3 -I "$here/summary.py" "$to" && echo "$to/tong-hop.html"
