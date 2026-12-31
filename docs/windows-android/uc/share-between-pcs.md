---
nghiep_vu: share-between-pcs
domain: desktop
summary: Pair two Windows PCs on one network, then use one mouse and keyboard and one clipboard on both
services:
  - repo: Lazy-Control
    classes: [PcLink, PcNetwork, PcDiscovery, PcIdentity, Pairing, PcSession, PcEntrance, RemoteControl, ReportPlayer, InputPlayer, ClipboardSharing, PhoneClipboards, ClipboardCenter, WindowsClipboard, DecodedContent, Firewall, DeviceCommands]
api: []
db: { tables: [], status: [] }
related: [control-a-device, control-a-pc-with-a-phone, edge-switching, files-between-pcs, use-the-window]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: share between PCs

This describes the code. Two copies of the app on one PC have paired, connected and shared a text and a picture. It has not been
tried with two PCs; see part J of the [hardware test](../hardware-test.md). The messages between the PCs are in the
[contract](../../../protocol/pc-link.md).

## Purpose

Use the mouse and keyboard of either PC on the other one, and paste on one PC what was copied on the other.

## Actors

- User: sits at both PCs.
- Controlling PC: the PC whose mouse and keyboard are used.
- Controlled PC: the PC that receives them.

## Preconditions

- Windows 10 build 19041 or later on both PCs, with Lazy Control running. Bluetooth is not needed.
- Both PCs are on the same network and can reach each other.
- Windows Firewall lets Lazy Control receive connections on at least one of them, and on both for finding each other.

## Main flow

1. On both PCs the user opens *Add a device* and turns on *Over the network*. The app creates its identity the first time, listens on TCP port
   48610 (another port if that one is taken) and announces itself on the local network through UDP port 48610.
2. The user chooses `Pair` next to the other PC, or types the address that the other PC shows. The other PC answers only while its *Add a device* page is open.
3. Both PCs show six digits. The user compares them and chooses `Digits match` on both. The button waits 1 second whenever other digits appear, and it confirms only the digits that were on the screen.
4. Each PC now lists the other on the *Devices* page. All permissions are off. A window that shows *Add a device* opens the new PC under `One device`, with its
   position and its permissions.
5. The user sets the position of the other PC while the PCs are connected. If the opposite edge is free on the other PC and it has no position for this one yet,
   that PC takes it.
6. On the PC to be controlled, the user turns on `May control this PC` on the *Devices* page, under `Permissions` or `One device`.
7. The user pushes the pointer past that edge, or presses `Ctrl+Alt+CapsLock`. The controlled PC moves its own cursor over all its
   screens. Its status pill shows `<name> is controlling this PC`; the pill of the controlling PC shows `Controlling <name>`.
8. The user pushes the pointer back past the entry edge or presses `Ctrl+Alt+Q`. The controlled PC releases every key and button.

There is no calibration, because the controlled PC knows where its cursor is.

## Shared clipboard

For files, see [files between PCs](files-between-pcs.md).

1. The user turns on `Shared clipboard with PCs and phones` on the *Clipboard* page on both PCs. The same switch is under *Settings*, `Features`. It is off at first.
2. Under `Permissions` on the same page, or on the *Devices* page, the user turns on `Gets what I copy here` on the PC that sends and `Sends what is copied there` on the PC that
   receives.
3. A text up to 1 MB or a picture up to 10 MB and 64 million pixels goes to the other PC when it is copied.

- Content that carries a private mark of Windows stays on its PC. Password managers set these marks: `ExcludeClipboardContentFromMonitorProcessing`,
  `Clipboard Viewer Ignore`, or `CanIncludeInClipboardHistory` or `CanUploadToCloudClipboard` with the value 0. A password copied from a program
  that sets no mark is sent like any other text.
- Received content is not sent on, and is marked so that Windows does not upload it.
- Copied files are not shared; [send them](files-between-pcs.md) instead. Formatted text arrives as plain text.

### With a phone or tablet

An Android device that is paired over the network shares texts and pictures with the PC. This part has been tested only with a simulated phone; see part S of the [hardware test](../hardware-test.md).
The design has the reasons.

1. The user turns on `Shared clipboard with PCs and phones` on the PC. For the device, `Gets what I copy here` and `Sends what is copied there` are off at first, each for one direction.
2. The app on the device has its own permissions for this PC, also off at first.
3. What is copied on the PC goes to the device while the switch and `Gets what I copy here` are on and the device says that it takes the clipboard. The marks for private content and the sizes are the same as between PCs.
4. The device sends its clipboard only when its user chooses *Send clipboard* there. The PC takes it while the switch and `Sends what is copied there` are on.

- The PC tells the device whether it takes its clipboard, when they connect and at each change of the switch or the permission.
- Content that still waits to be sent is dropped when the switch or the permission is turned off, when the device no longer takes the clipboard, and when it connects again.
- Copied files are not offered to a phone or tablet. [Send them](files-between-pcs.md) instead.
- With an older app on the device nothing is sent. Files and control go on as before.
- When a PC in the list turns out to be a phone or tablet, or the other way round, it loses the permissions for control, for the clipboard and for managing that it had before.

## Other flows

**Take the controlled PC back.** For a phone that controls this PC other rules apply, see [control a PC with a phone](control-a-pc-with-a-phone.md). For a PC its user moves its own mouse by at least 20 pixels, with no pause longer than half a second, or presses `Ctrl+Alt+Q` there. `Back to this PC` in the header of the window there does the same.
The controlling PC gets its input back.

**Both PCs cross at once.** One of them gives way, chosen by identity, so exactly one ends up in control.

**Remove a PC.** `Remove this PC` on the *Devices* page, under `One device`, asks first, with the focus on `Cancel`, then ends the connection and clears its position and permissions on this PC. Remove it on the
other PC too. To use it again, pair again.

**Turn it off.** Turning off *Over the network* on *Add a device*, or under *Settings*, `Features` or `Network`, closes the connections and the port. Paired PCs are kept.

**Firewall.** `Allow in firewall`, on *Add a device* and under *Settings*, `Network`, runs the `netsh` tool of Windows as administrator, after the Windows prompt. It removes existing inbound rules for this
program, including one that blocks it, and adds one that allows it on private networks.

## Error paths

| Case | What the app does | Message |
|---|---|---|
| The address cannot be read | Does not connect | `That is not an address. …` |
| The other PC is not reachable, its page is closed, or its user cancels | Ends the pairing | `Could not pair with <name or address>. …` |
| The digits differ | The user cancels, also after choosing `Digits match`; nothing is saved | None on the PC where the user cancels |
| This PC is controlled by another device, or was less than 60 seconds ago | Refuses to pair and to turn permissions on, see [control a PC with a phone](control-a-pc-with-a-phone.md#other-flows) | `While another device controls this PC, …` |
| Five failed pairings | Refuses pairing for 10 minutes | `Could not pair with <name>. …` on the other PC |
| A paired PC cannot be found | Tries again every 5 seconds | `Not found. …` on its tile |
| A paired PC shows another identity | Does not connect | `<name> now has another identity. …` |
| The other PC does not accept input | Returns to this PC | `<name> did not accept the mouse and keyboard. …` |
| The link stops while a PC is controlled | The controlled PC releases all keys after at most 1 second; the controlling PC gets its input back | None, or the connection error |
| The user of the controlled PC takes it back | Returns to the controlling PC | `Back on this PC because <name> took back its own mouse and keyboard.` |
| A window that runs as administrator is in front on the controlled PC, or it is locked | Input does not reach it; keys are released once it is gone | `<name> shows a window that Windows protects, …` |
| The copied content is too large | Does not send it | `The copied content is too large to share. …` |
| A received picture cannot be decoded | Puts it neither on the clipboard nor into the list of copied content | `Could not read or change the clipboard. …` |
| Another program keeps the clipboard busy | Tries again, then gives up | `Could not read or change the clipboard. …` |
| The link cannot be started | Turns the switch off for this run and tries again at the next start | `Could not start the link to other devices: <reason>` |
| The firewall cannot be changed | Changes nothing further | `Could not change Windows Firewall.` Nothing if the user declines the prompt |

## API and database

The app has no API and no database.

## Settings

The registry key `HKCU\Software\LazyControl` holds `OtherPcs` and `SharedClipboard`, 1 for on. Both are off without a value.

A PC has an entry in `%LOCALAPPDATA%\LazyControl\devices.json` like any device, see [control a device](control-a-device.md), with these
additions:

| Field | Meaning | Default |
|---|---|---|
| `Address` | `pc:` and the SHA-256 of the other PC's certificate | |
| `Host` | Last network address of that PC | `null` |
| `ControlsThisPc` | It may control this PC | `false` |
| `ControlStopped` | Only for a phone or tablet: the user stopped it, and it has to be allowed again. Not written when it is off | `false` |
| `ReceivesClipboard` | It gets what is copied here | `false` |
| `SendsClipboard` | This PC accepts what is copied there | `false` |

The identity of this PC is the certificate `%LOCALAPPDATA%\LazyControl\pc.cer` and the private key `LazyControl` in the Windows key store
of the user. The key cannot be exported. Deleting the certificate creates a new identity, and every PC has to be paired again.

Uninstalling keeps the paired PCs, the identity and the firewall rule.

## Trying two copies on one PC

`LazyControl.exe --instance <name>` starts a separate copy with its own settings, identity and data folder `LazyControl-<name>`. The name has
1 to 20 letters or digits; with any other name the app does not start. Such a copy listens only on this PC, at a port that Windows chooses at each start, and does not search the network, so pair
it by typing the address that the other copy shows.
