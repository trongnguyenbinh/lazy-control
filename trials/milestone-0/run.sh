#!/bin/bash
set -u
cd "$(dirname "$0")/../.." || exit 1
program=target/release/milestone-0
result=ket-qua.txt
[ -x "$program" ] || { echo "Chưa có $program"; exit 1; }
: > "$result"
step() {
    echo; echo "=== $2"
    read -rp "Enter để làm, s rồi Enter để bỏ qua: " answer
    if [ "$answer" = s ]; then echo "$1: bỏ qua" >> "$result"; return; fi
    local start=$SECONDS
    "$program" "$1" 2>&1 | tee -a "$result"
    echo "$1: $((SECONDS - start)) giây" | tee -a "$result"
}
step esc "1/4 Nhả chuột bằng Esc, khoảng 2 phút"
step crash "2/4 Nhả chuột khi app chết đột ngột, khoảng 3 phút"
step type "3/4 Gõ tiếng Việt vào 3 app, khoảng 2 phút"
if [ -d /sys/class/bluetooth ]; then
    step bluetooth "4/4 iPhone nhận bàn phím và chuột từ Ubuntu, khoảng 4 phút"
else
    echo "bluetooth: máy này không có Bluetooth, tự bỏ qua" | tee -a "$result"
fi
echo; grep 'KẾT QUẢ' "$result"
