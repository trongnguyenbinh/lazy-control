# Journal

Each app writes one JSON line per event to `journal/<UTC day>.jsonl` in its own folder. Files older than 7 days go, and so do the oldest when all exceed 5 MB, when the app opens and when a new day begins. A file that reaches 5 MB takes no more lines.

Every line has the time `t`, the build `build`, the system `on` and the event `k`. A paired device is a letter, `peer`, with its kind. The letters are kept in `journal/peers.json`, which is never exported or gathered.

| `k` | Meaning |
|---|---|
| `started`, `stopped`, `unclean` | App opened, closed, or found that it did not close the last time |
| `connected`, `lost` | `why` is `here`, `there`, `silent` or `network` |
| `quiet`, `heard` | The other side is silent for 1 second, and heard again after `ms` |
| `controls`, `controlEnds`, `guest`, `guestLeaves`, `refused` | Control starts, ends or is not allowed |
| `crash` | Place in the Rust code, or the numbers of an iOS report |
| `note` | A right or a system service changed |

Keys, text, clipboard, app names, device names and addresses are never written. Raw pointer moves go to `journal/detail.log` only while the switch on the Journal page is on. It turns off after an hour, and the file is not exported.

`tools/journals.sh` copies the journals of the three machines to the Mac and writes `tong-hop.html`. It is run by hand and only reads. Set `LAZY_UBUNTU` to the ssh name and `LAZY_PHONE` to the device identifier. `LAZY_UBUNTU_FOLDER` names another folder of the app on Ubuntu than `.local/share/lazy-control`.
