---
nghiep_vu: control-a-device
domain: desktop
summary: Pair a phone or tablet, allow it, place it at a screen edge, calibrate it and control it with the PC's mouse and keyboard
services:
  - repo: Lazy-Control
    classes: [AppHost, MainWindow, UiBridge, UiState, DeviceCommands, DeviceProfileStore, Calibrator, SwitchController, TextTyper, HookInput, PillWindow, BlePeripheral]
api: []
db: { tables: [], status: [] }
related: [edge-switching, share-between-pcs, use-the-window]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: control a device

This describes the code. It has not been tried with a real device, neither over Bluetooth nor over the network; see [hardware test](../hardware-test.md).

## Purpose

Use the mouse and keyboard of a Windows PC on an Android device, iPhone or iPad. Over Bluetooth the device needs no app. An Android device with Lazy Control can be
controlled with the mouse over the network instead.

## Actors

- User: sits at the PC with the device next to it.
- Device: sees the PC as a Bluetooth mouse and keyboard.

## Preconditions

- Windows 10 build 19041 or later.
- A Bluetooth adapter that supports the peripheral role, turned on before Lazy Control starts.
- The Microsoft Edge WebView2 Runtime, for the window. Allowing, placing and calibrating a device need the window.
- On iPhone, *Settings > Accessibility > Touch > AssistiveTouch* is on, so that the pointer is visible.

## Main flow

1. The user opens Lazy Control. The app publishes its Bluetooth service, installs the mouse and keyboard hook and shows `Ready`.
2. The user opens Bluetooth settings on the device and chooses the PC. The device appears on the *Devices* page, under `Position and devices`, as `Not allowed yet`.
   If *Add a device* was open, the window changes to that tab by itself.
3. The user checks the name and chooses `Allow control`. Until then the app sends the device no input. The window stays where it is, and the next two
   controls appear on the tile. They are also under `One device`.
4. The user drags the tile of the device to an outer screen edge on the map, or chooses the edge under `Position` on the tile. One edge holds one device. The
   list offers free edges only; dropping a device on a taken edge clears the position of the device that was there.
5. The user chooses `Calibrate screen` on the tile. The app returns input to the PC, stops edge switching until the calibration ends, and moves the device's pointer into the top
   left corner, then slowly right. The user presses Enter when it touches the right edge. The app repeats this downwards for the
   bottom edge, then stores the width and height. The pointer lock stays as it was.
6. The user pushes the pointer past that edge. Mouse and keyboard now go to the device. The window and a
   label at the top of the primary screen (the status pill) show `Controlling <device>`.
7. The user pushes the pointer back past the same side of the device, or presses `Ctrl+Alt+Q`. Input returns to the PC
   and the pill shows `Back on this PC` for 1.5 seconds.

[Edge switching](../flows/edge-switching.md) describes steps 6 and 7 in detail.

## Shortcuts

| Keys | Works | Effect |
|---|---|---|
| `Ctrl+Alt+Q` | While a device is controlled, or while another PC or a phone controls this one | Returns to the PC. A phone is [stopped](control-a-pc-with-a-phone.md) until it is allowed again |
| `Ctrl+Alt+CapsLock` | Always | Next connected and allowed device, phones and tablets over Bluetooth first, then devices over the network; after the last one, the PC. An Android device over the network is left out while it is locked or its control is off |
| `Ctrl+Alt+ScrollLock` | Always | Locks or unlocks the pointer. While locked, the edges do not switch in either direction; the shortcuts do. The switch under `Mouse and keyboard` does the same |
| `Ctrl+Alt+R` | While a calibrated device is controlled | Swaps its width and height, and enters it again at the middle |
| `Ctrl+Alt+V` | While a device is controlled | Types the text copied on the PC. An Android device over the network gets the text itself, once it reports that it can type |

A device that has no position or is not calibrated can be controlled through `Ctrl+Alt+CapsLock`. The app then does not
estimate its pointer, so the way back is a shortcut.

## Other flows

**Options per device.** The button `Options` on a tile opens the device under `One device`. The card `Options` there has `Use Ctrl as Cmd (Apple devices)`, `Reverse scrolling` and `Pointer speed` (0.5, 0.75, 1, 1.25, 1.5, 2 or 3).
A change applies the next time the device is entered.

**Mouse and keyboard of this PC.** The tab `Mouse and keyboard` of *Devices* has three settings for all devices. A change applies at once.

| Setting | Effect | At first |
|---|---|---|
| `Lock the pointer to the current device` | The same lock as `Ctrl+Alt+ScrollLock`; each shows what the other changed. It is not saved, so the pointer is unlocked after a start | Off |
| `Cross only while holding` | `No key`, `Ctrl`, `Shift` or `Alt`. With a key, a push at an edge crosses only while it is held, out and back. [Key for crossing](../flows/edge-switching.md#key-for-crossing) has the details, also for PCs | `No key` |
| `Shake the mouse to find the pointer` | Shaking the mouse on this PC shows a ring around the pointer for 1.2 seconds. Not while a button is held | Off |

**An Android device over the network.** It needs Lazy Control on the device and no Bluetooth.

1. The user pairs it under *Add a device*, `Over the network`, as in [share between PCs](share-between-pcs.md).
2. In Lazy Control on the device, the user turns on `This PC can control this device` for this PC and follows the steps there.
3. On the PC, the user drags the tile to a screen edge or chooses the edge under `Position`. There is no calibration, because the device knows where its pointer is.
   The position is kept while the device is away, locked or its control is off.
4. The user pushes the pointer past that edge, chooses `Control` on the tile or under `One device`, or presses `Ctrl+Alt+CapsLock`. `Control` also works without a position; the way
   back is then `Ctrl+Alt+Q`.

The tile shows what is missing:

| State | Text |
|---|---|
| Not connected | `Not connected. Open Lazy Control on the device, …` |
| Control is off there, was stopped there, or the app there is too old | `Control is off. …` |
| Locked | `Locked. Unlock the device to control it.` |
| Ready, without a position | `Drag to a screen edge to set its position` |
| Ready | `Ready` |
| Controlled | `Receiving the mouse`, or `Receiving mouse and keyboard` once the device reports that it can type |
| Controlled, and Android does not take the input at this place | `The device does not accept input here. …` |

`Pointer speed` and `Reverse scrolling` are under `One device`. `Use Ctrl as Cmd` and `Ctrl+Alt+R` do not apply.

While the device is not joined with a Bluetooth entry, the card `Mouse and keyboard` under `One device` names both ways. While the device does not report that it can type, the card says
`Mouse only over the network. Connect Bluetooth to type.` `Pair over Bluetooth` there opens *Add a device* at the Android part. After step 2 of the main flow the device is in
the list a second time, under its Bluetooth name, with its own position and options. The card also names the choice that joins the two. For a joined device the card
has only the text about the network.

**One device, two ways.** An Android device that is paired over the network and allowed over Bluetooth can be joined into one device. Whoever joins nothing keeps two tiles.

1. The user opens either entry under `One device`. The card `This is the same device as…` lists the allowed entries of the other kind, those with the same name first. Without such
   an entry the card is not there. Entries with one name also show `Connected` or `Not connected`, or the end of their address when that does not tell them apart.
2. The user chooses the other entry. The window asks first, with the focus on `Cancel`, and says that joining gives the device no new permissions.
3. The two become one tile, with the name of the network entry and one position: that of the network entry, or that of the Bluetooth entry when the other has none.

Under `One device` the joined device has:

- `Way to control`: `Automatic`, `Bluetooth` or `Network`. `Automatic` uses Bluetooth when it is connected and calibrated, because it brings typing, a real right button and hovering.
  Otherwise it uses the network when the device is ready to be controlled there, and otherwise Bluetooth when it is connected, also without calibration. When none of these holds, it
  takes the network, and the tile names the reason. The way is chosen at each entry and does not change during control. When the connection in use is lost, control returns to the PC, and the next entry chooses again.
  `Bluetooth` and `Network` are strict: the other way is never used instead.
- `Over Bluetooth` and `Over the network`: pointer speed and scrolling for each way. `Use Ctrl as Cmd` and `Calibrate screen` belong to Bluetooth, the file permissions to the network. Files always use the network.
- `Separate`: two entries again. The position stays with the network entry.
- `Remove this device`: removes both entries, and the question names both. To remove only one, separate them first.

The tile says `Next control: over Bluetooth` or `Next control: over the network`, and `Now over Bluetooth` or `Now over the network` during control. The state above it is that of the
same way. The header and the pill show `Controlling <device> over Bluetooth` or `Controlling <device> over the network`.

**Paste text.** The app reads the clipboard only when the shortcut is pressed. It types at most the first 5000 characters. Accented
Vietnamese is typed in Telex, so the device needs a Telex keyboard. A line break is typed as Shift+Enter. The paste stops when
control leaves the device or the user switches device.

An Android device over the network gets the text itself and not keys, so it needs no Telex keyboard. The app does this only when the device reports that it can type.
The limit is 5000 characters too.

**Stop allowing a device.** `Stop allowing control` under `One device` asks first, with the focus on `Cancel`, then clears permission and position. If the device is being controlled, input returns to
the PC. The calibration is kept.

**Close the window.** The app keeps running in the system tray. `Exit` in the tray menu ends it. The tray menu also has
`Return mouse and keyboard to this PC`, and the header of the window has the button
`Back to this PC`. The PC's mouse cannot reach either while a device is controlled; use `Ctrl+Alt+Q`.

**Zoom the window.** `Ctrl+Plus`, `Ctrl+Minus` and `Ctrl+0` zoom in, zoom out and reset, between 25% and 500%.

## Error paths

Status messages appear under the page title, at the top of the window. While a device is controlled, that place and the pill show `Controlling <device>`, so a message
from that time is visible only after returning to the PC. There are two exceptions. `The device does not accept input here.` takes that place until input arrives again. The answers to
`Ctrl+Alt+V` take it for 4 seconds: nothing to paste, clipboard not readable, text too long, characters skipped, and mouse only.

When `Ctrl+Alt+CapsLock` or `Control` enters no device, the header shows the reason. `Control` on a device that has gone away in the meantime does nothing. The pill shows the same text for 4 seconds, counted from the last press, unless the window of
Lazy Control is the active one. It goes earlier when a device is entered.
The reasons that stand until something changes also go earlier when they no longer hold: control off, locked, and chosen way not connected. The others, such as `No device is connected`, stay for the full 4 seconds.
A message about files takes the place of the reason, and the next press shows the reason again. The pill takes neither the focus nor the mouse. A push at the edge shows its reason in the header only.

| Case | What the app does | Message |
|---|---|---|
| No Bluetooth adapter | Keeps running for other PCs, see [share between PCs](share-between-pcs.md). If those are turned on, the message is `Ready for devices on the network. …` | `This PC has no Bluetooth. Add an adapter with Bluetooth 5.0 or later.` |
| Adapter without the peripheral role | Same | `This Bluetooth adapter cannot act as a mouse and keyboard. Use one with Bluetooth 5.0 or later.` |
| Bluetooth off at startup | Same | `Bluetooth is off. Turn it on, then open Lazy Control again.` |
| Windows refuses the service or the advertising | Same | `Windows refused to set up Bluetooth (<reason>).` |
| Any other error at startup, such as Windows refusing the hook | Shows it | `Could not start: <reason>` |
| Windows stops the advertising later | Reports it; the user restarts the app | `Bluetooth stopped. Turn it back on, then open Lazy Control again.` |
| Windows reports that the controlled device disconnected | Returns to the PC | None; the device shows `Not connected` |
| Sending to the device fails or takes longer than 2 seconds, for example just before Windows reports a disconnect | Returns to the PC | `Back on this PC because of a connection error: <reason>` |
| On leaving a device that is still listed as connected, the release of its keys fails | Returns to the PC, or goes on to the next device | `Could not release the keys on the device: <reason>` |
| Windows dropped the mouse and keyboard hook while a device was controlled | Installs the hook again and returns to the PC | `Back on this PC because Windows stopped sending the mouse and keyboard to Lazy Control for a moment.` |
| The hook cannot be renewed | Keeps the old one and tries again every 5 seconds | `Could not renew access to the mouse and keyboard: <reason>.` and what to do |
| An error while handling a key or mouse event | Leaves the event to the PC and returns to the PC if a device was controlled. Reported once per run | `Could not handle the mouse or keyboard (<reason>). They stay with this PC.` |
| A connected device cannot be read | Leaves it out of the list | `Could not read the device list: <reason>` |
| Answering a device's Bluetooth request fails | Keeps running | `Could not answer a device: <reason>` |
| The user wants to enter an Android device over the network whose control is off | Stays on the PC. At the edge it says so once until the state changes | `Turn on control for this PC in Lazy Control on <device>. …` |
| The same while the device is locked | Same | `Unlock <device> first.` |
| The chosen way of a joined device is not connected, but the other one is; the user chooses `Control`, or presses `Ctrl+Alt+CapsLock` while no other device can be entered | Stays on the PC. A push at the edge does nothing and says nothing, as for any device that is not connected | `<device> is not connected over Bluetooth. …` or `<device> is not connected over the network. …`, until it no longer holds |
| The device refuses although it is ready | Stays on the PC | `<device> did not accept the mouse and keyboard. …` |
| Control is stopped on the device, or it is locked meanwhile | Returns to the PC | `Back on this PC because control ended on <device>.` |
| Android does not take the input at this place | Goes on. The header and the pill show the message instead of `Controlling <device>` until input arrives again | `The device does not accept input here.` |
| `Ctrl+Alt+V` on a device that takes only the mouse | Types nothing | `Mouse only over the network. Connect Bluetooth to type.` |
| No usable device for `Ctrl+Alt+CapsLock` | Stays on the PC | `No device is connected` |
| Calibration cancelled, confirmed too early, or window closed | Keeps the previous calibration | `Calibration did not finish` |
| Nothing to paste | Types nothing | `There is no copied text to paste.` |
| Clipboard cannot be read | Types nothing | `Could not read the copied text. Try again.` |
| Text longer than 5000 characters | Types the beginning | `The text is too long. Only the first 5000 characters are typed.` |
| Longer than 5000 characters, and some of the typed part cannot be typed | Types the rest of the beginning | `The text is too long, so its end is not typed. <n> characters that cannot be typed are skipped too.` |
| Characters that cannot be typed | Skips them | `Pasted. Skipped <n> characters that cannot be typed.` |
| Language, *Start with Windows*, the key for crossing or the shake cannot be changed | Keeps the old setting | `Could not change this setting: <reason>` |
| Device settings cannot be saved | Applies the change until the app closes | `Could not save the settings: <reason>` and what is lost |
| `devices.json` damaged or unreadable | Loads the valid entries; copies a damaged file to `devices.json.bad` | `Some saved devices could not be read, so they may be missing here.` and what to do |
| WebView2 Runtime missing | Shows text instead of the interface; shortcuts work | `This PC does not have the Microsoft Edge WebView2 Runtime.` and what to do |
| Interface process ends | Cancels a running calibration, shows text | `Could not open the interface: <reason>` |
| App already running | The second process exits | `Lazy Control is already running in the system tray.` |

While a window that runs as administrator is in front, Windows keeps input from the hook, so Lazy Control cannot take over there.

## API and database

The app has no API and no database.

## Settings

`%LOCALAPPDATA%\LazyControl\devices.json` holds a list with one entry per device:

| Field | Meaning | Default |
|---|---|---|
| `Address` | Bluetooth address, 12 hexadecimal digits; the key of the entry. A PC has `pc:` and its identity | |
| `Name` | Name the device reported when it was allowed | |
| `Approved` | The user allowed control | `false` |
| `Monitor`, `Edge` | Windows display name, and `Left`, `Top`, `Right` or `Bottom` | `null` |
| `Width`, `Height` | Calibrated size in mouse counts; 0 means not calibrated | `0` |
| `Speed` | Pointer speed | `1` |
| `AwayFactor` | How cautiously the app estimates movement away from the return edge, 1 to 10. Not in the interface | `2.4` |
| `ReturnMargin` | How far to push past the return edge, as a share of the screen, 0 to 0.5. Not in the interface | `0.04` |
| `SwapCtrlCmd` | Ctrl acts as Cmd | `false` |
| `ReverseScroll` | Scrolling is reversed | `false` |
| `Join` | On the network entry of a joined device: `With`, the address of its Bluetooth entry, and `Way`, which is `Automatic`, `Bluetooth` or `Network` | `null` |

Exit the app before editing the file. The app writes it through `devices.json.tmp`.

The registry key `HKCU\Software\LazyControl` also holds `CrossingKey`: `None`, `Ctrl`, `Shift` or `Alt`, and `FindPointer`: 1 when the shake is on. A missing or unknown value counts as `None` and off.

The registry holds the language in `HKCU\Software\LazyControl`, value `Language`, and *Start with Windows* in
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `LazyControl`. Without a saved language, the app follows the display
language of Windows, and uses English when that is neither English nor Vietnamese.
