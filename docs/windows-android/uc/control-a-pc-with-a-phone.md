---
nghiep_vu: control-a-pc-with-a-phone
domain: desktop
summary: Allow a paired phone or tablet to be the touchpad and keyboard of this PC, see when it is used, and stop it
services:
  - repo: Lazy-Control
    classes: [RemoteControl, RemotePhones, PhoneInput, PhoneControl, RecentPhone, ReportPlayer, InputPlayer, PcSession, PcEntrance, DeviceProfile, DeviceCommands, AppHost, PcLink, TrayLook, PillWindow, UiBridge]
api: []
db: { tables: [], status: [] }
related: [share-between-pcs, control-android-over-the-network, use-the-window, edge-switching]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: control a PC with a phone

This describes the code of the Windows app. It has been tested only with a simulated phone and without real input; see part V of the [hardware test](../hardware-test.md). The messages are in the
[contract](../../../protocol/pc-link.md#control-of-a-pc-by-a-phone), the reasons in the design. The other side is in [Use the phone as touchpad](use-the-phone-as-touchpad.md).

## Purpose

Use a phone or tablet as touchpad, keyboard and presenter of this PC.

## Actors

- User of the PC: decides which phone may control it, and stops it.
- User of the phone: moves the pointer and types. Often the same person.

## Preconditions

- *Over the network* is on, and the phone or tablet is paired over the network and connected. A device that is paired over Bluetooth only cannot control the PC.
- The app on the phone has a page for controlling a PC.

## Main flow

1. The user of the PC opens the *Devices* page and turns on `May control this PC` for the phone, under `Permissions` or `One device`. It is off at first. A hint says that it is the strongest permission: the phone can then do
   everything the user can, start programs and turn on other permissions.
2. The PC tells the phone that it may start.
3. The user of the phone moves a finger, presses a key or types. The PC accepts, and the pointer moves from where it is.
4. The header of the window and the tile say `<phone> is controlling this PC`. The icon in the tray becomes a disc with a phone in it, and its tooltip says the same. The pill at the top of the screen says it for 4 seconds, at the
   first control after the phone has connected and after 10 minutes without control.
5. The phone ends control when it has not been used for a while. The PC plays what arrived before, in order, and then releases every key and button. The next input on the phone starts control again.

The mouse and keyboard of the PC go on working and do not end control. The edges, the shake that finds the pointer and dropping files at an edge work as without a phone.

## What the PC plays

| From the phone | On the PC |
|---|---|
| Movement, buttons, wheel | As they come. Speed and acceleration are the business of the phone |
| Letters and digits as keys | By their meaning, so Ctrl+Z is Ctrl+Z on every keyboard layout |
| Other keys | By their position, as from another PC |
| Text | As Unicode, whatever the layout is. A line feed is Shift+Enter, a tab is the Tab key |

Input that waits is played in its order. Movement may be added up, never across a change of a button.

## Other flows

**Stop the phone.** During control the user presses `Ctrl+Alt+Q`, or chooses `Stop <phone>` in the header of the window or in the menu of the tray icon. The header and the tray menu offer it for 10 minutes after the last control too, for the phone
that controlled last, unless this PC controls a device or another PC controls this one. The tile and `One device` offer it at any time for each phone that has the permission. What still waits is dropped, and keys and buttons are released.

**Allow again.** After a stop the phone cannot control the PC, also after a restart of the app or of Windows. The tile and `One device` say so and offer `Allow again`. Turning `May control this PC` off and on does the same. The phone cannot lift the stop.

**Control something from this PC.** When this PC starts to control a device, the phone loses control without being stopped. The same holds when it starts to control that phone.

**Lock Windows.** Control ends. The phone cannot start it or unlock the PC until Windows is unlocked.

**Take the permission away.** Control ends at once.

**Pair or allow something during control.** While a phone or another PC controls this PC, and for 60 seconds after, this PC pairs no device, approves none, turns no permission on and does not `Allow again`. Otherwise the controlling device could
click its way to more rights. Turning a permission off, `Remove this device` and stopping always work. The switches of whole features, such as `Files with PCs and phones`, are not held back. The app does not remember the 60 seconds after a restart.
A device in control can still open other programs, so this closes the easiest way and not every way.

**The device turns out to be a PC.** When a phone in the list turns out to be a PC, or the other way round, it loses `May control this PC` with the permissions for the clipboard and for managing.

## Error paths

| Case | What the app does | Message |
|---|---|---|
| Another PC or phone controls this PC, or this PC controls a device | Refuses the phone | None on this PC |
| The phone starts again less than 1 second after its last attempt | Refuses it | None |
| The phone sends more than 2000 messages within one second, or more waits than 2000 changes of keys and buttons or 10,000 characters of text | Ends control and stops the phone, as the user would | `<phone> sent more input at once than allowed, so this PC stopped it. …` in the header, and on the pill for 4 seconds unless the window is the active one |
| The phone is silent for 1 second during control, or the connection ends | Releases every key and button and closes the connection | None |
| A window that runs as administrator or a prompt of Windows is in front | Windows drops the input. The PC tells the phone, and repeats a missed release when the window is gone | None on this PC |
| The user pairs a device, turns a permission on or chooses `Allow again` during control or less than 60 seconds after | Changes nothing | `While another device controls this PC, …` in the header |
| The stop cannot be saved | Stops the phone until the app is restarted | `Could not save the settings: …` |

## Privacy

Typed keys and text are played and forgotten. They are not logged, not saved and not part of an error message.

## API and database

None. The permission and the stop are in `devices.json` as `ControlsThisPc` and `ControlStopped`, described under [Settings](share-between-pcs.md#settings).
