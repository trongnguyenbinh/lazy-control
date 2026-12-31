---
nghiep_vu: see-the-screen-of-another-pc
domain: desktop
summary: Ask a paired PC for its screens and windows, watch one of them, and stop being watched
services:
  - repo: Lazy-Control
    classes: [ScreenSharing, SharedView, ScreenViews, ScreenView, FramePace, ScreenMessage, ScreenLine, PcNetwork, PcSession, PcPort, DeviceProfile]
api: []
db: { tables: [], status: [] }
related: [share-between-pcs, manage-another-pc]
kb:
  type: flow
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: see the screen of another PC

Only the core exists: messages, permission, views, pace and the connection for the pictures. The app does not use it yet. It has no
capture, no window that shows the pictures and no switch, so a user cannot see a screen today. Tests with two peers in one process
and made-up pictures cover the core; it was not tried between two PCs. The messages are in the
[contract](../../protocol/pc-link.md), the reasons in the [design](../superpowers/specs/2026-12-29-screen-view-design.md).

## Purpose

See a screen or a window of another PC without walking to it.

## Actors

- Watching PC: asks for the list and starts and ends views.
- Watched PC: checks the permission, sends the pictures and can stop at any time.

## Preconditions

- Both are PCs, paired and connected. Phones get none of these messages.
- The switch of the watched PC is on (`ScreenSharing.IsOn`, off at first).
- The profile of the watching PC on the watched PC has `SeesThisPc`. It is off at first and works in one direction.
- The watched PC is not locked.

## Main flow

1. After connecting, and at each change, the watched PC sends whether it is off, locked or ready.
2. The watching PC asks for the screens or the windows. The watched PC answers with names, sizes and random numbers that hold for this session.
3. The watching PC starts a view with the largest size, rate and bit rate it wants.
4. The watched PC starts the capture and answers `live` with the size. The PC that opened the session opens a connection for the pictures.
5. The first picture stands alone. Later ones go out only after a change of the source, with at most 3 that were not reported back.
6. Either side ends the view. The connection for the pictures closes 5 seconds after the last one.

## Other flows

| Case | What happens |
|---|---|
| No permission, or the switch is off | The list is empty and a view ends with `refused` |
| *Stop* on the watched PC | All views of that PC end with `stopped`. New ones too, until the user allows it again; this is stored |
| The watched PC is locked | Each view is paused and sends no picture. It goes on after unlocking |
| 4 views are running or paused | The next one ends with `busy` |
| The window was closed, or its number is not known | `closed` |
| The capture does not start, or the video is larger than asked | `failed` |
| No answer to a new view for 10 seconds | The watching PC ends it with `failed` |
| The connection for the pictures breaks | It opens again after 5 seconds, and the next picture stands alone. After 3 failed attempts the views end with `failed` |
| The session breaks | The views end on both sides without a message |
| A message on the connection for the pictures is not allowed | Only this connection closes |
| The other app is older | No `screenState` for 5 seconds: `ScreenViews.NeedsUpdate` |

## Bit rate

`FramePace` starts at half of the bit rate that was asked for. When a picture takes longer than 150 ms from sending to its report, the bit rate
goes down to three quarters, at most once a second and not below 1,000 kbit/s. After 5 calm seconds it goes up by a tenth.

## Data

- `SeesThisPc` and `SeeingStopped` are stored in the profile of the device. Revoking the pairing removes them.
- Pictures, names of screens and titles of windows are neither stored nor logged.
