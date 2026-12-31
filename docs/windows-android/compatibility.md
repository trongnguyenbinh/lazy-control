---
summary: Results of the hardware test per device
kb:
  type: reference
  status: draft
  owner: hlgaukll
  updated: 2026-12-28
  repos: [Lazy-Control]
---

# Compatibility

No device has been tested with the mouse and keyboard yet. Only devices listed here count as supported.

Run the [hardware test](hardware-test.md) and add one row per device and OS version. Write `pass`, `fail` or `not tried` in each
result column, and describe a failure below the table.

| Device | OS version | Bluetooth adapter | Windows build | Pair | Type | Mouse | Wheel | Media | Corner | Reconnect | 50 crossings | Telex paste | Date |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|

## Two PCs

No pair of PCs has been tested yet. The columns name the steps in part J of the hardware test.

| Windows builds | Network | Find, pair (64 to 67) | Control (68 to 76) | Clipboard (77 to 79) | Reconnect (80) | Date |
|---|---|---|---|---|---|---|

## Files with a phone or tablet

| Device | OS version | Pair over the network | Files from the PC | Files to the PC | Largest file | Above 4 GB | Screen off | Share | Date |
|---|---|---|---|---|---|---|---|---|---|
| Samsung Galaxy Tab S9 (SM-X710) | Android 15 | pass | pass | pass | 247 MB received | not tried | not tried | not tried | 2026-12-28 |

The connection of the Tab S9 was lost once for about 40 s and came back by itself. The cause is not known. File contents were not compared by hash.

## Columns of the device table

| Column | Steps in the hardware test |
|---|---|
| Pair | 3 to 5 |
| Type, Mouse, Wheel, Media | 6 to 10 |
| Corner | 11 |
| Reconnect | 12 and 13 |
| 50 crossings | 28 |
| Telex paste | 39 |
