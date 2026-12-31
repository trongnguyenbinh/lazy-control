---
nghiep_vu: control-android-over-the-network
domain: android
summary: Let a paired PC control an Android device with its mouse and keyboard over the network, without Bluetooth
services:
  - repo: Lazy-Control
    classes: [RemoteControl, ControlService, ControlPresence, TouchStage, ControlSign, PointerWindow, ControlModel, CoveredActivity, LinkService, FieldInputMethod, TextGate, TelexSetting, ControlledDevice]
api: []
db: { tables: [], status: [] }
related: [control-a-device, share-between-pcs, edge-switching]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: control an Android device over the network

This describes the code of the Android app. A first trial on a Galaxy Tab S9 (SM-X710, Android 15, Vietnamese) showed that the owner could not find the switch of the service, see step 3 of the set up. The rest has no result here; see parts O and P of the [hardware test](../hardware-test.md). The reasons are in the
[design](../superpowers/specs/2026-12-28-android-lan-control-design.md), the messages in the [contract](../../protocol/pc-link.md).

## Purpose

Move the pointer of the PC to an Android phone or tablet that is paired over the network only. From Android 13 on the keyboard types too. On Android 10 to 12 typing needs Bluetooth, and the page of the PC says so.

## Actors

- User: sits at the PC with the device next to it.
- Controlling PC: a paired PC that the user allowed.
- Device: Android 10 or later with Lazy Control.

## Preconditions

- The PC and the device are paired and on the same network.
- The device is unlocked.
- Lazy Control on the PC has version 4 of the contract or later.

## Set up, once

1. On *Connect* the user opens `Mouse of this PC` on the card of the PC. The page says what control means and what is missing.
2. The user turns on `This PC can control this device`. It is off at first. A PC that pairs again and is still in the list keeps it.
3. The user turns on the service of Lazy Control in the accessibility settings of Android. The page lists the way as numbered steps, see [Finding the service](#finding-the-service).
4. The user turns on `Stay connected`. Without it the PC reaches the device only while the app is open.
5. On Android 13 or later the user may change `Vietnamese with Telex`. Until then it is on when the app is in Vietnamese and off otherwise. It holds for every PC.

## Finding the service

The steps stand on `Mouse of this PC` while the service is off. The app takes the names of Samsung when the manufacturer that Android reports is Samsung, and the usual names of Android on every other device.

| | English | Vietnamese | Source |
|---|---|---|---|
| Samsung, page | `Accessibility` | `Hỗ trợ` | English: [Samsung](https://www.samsung.com/us/support/answer/ANS10001906/). Vietnamese: seen on the Tab S9 |
| Samsung, list | `Installed apps` | `Ứng dụng đã cài đặt` | The same. The orange dot for something new was seen on the Tab S9 |
| Samsung, state of Lazy Control | `Off` | `Tắt` | Vietnamese: seen on the Tab S9. English: not checked |
| Others, page | `Accessibility` | `Hỗ trợ tiếp cận` | Vietnamese: [Google help](https://support.google.com/accessibility/android/answer/6007100?hl=vi). English: not checked on a device |
| Others, list | `Downloaded apps` | `Ứng dụng đã tải xuống` | Not checked. On Android 10 and 11 the name can differ, and it can be a heading instead of an entry |
| Restricted settings, all devices | `Allow restricted settings` | `Cho phép các chế độ cài đặt bị hạn chế` | Google help in [English](https://support.google.com/android/answer/12623953?hl=en) and [Vietnamese](https://support.google.com/android/answer/12623953?hl=vi). The name on Samsung devices is not checked, so the step says that it can differ |

The button opens the accessibility settings, not the page of the service: the [reference of `Settings`](https://developer.android.com/reference/android/provider/Settings) has no action for the page of one service.

From Android 13 on a second, smaller part `If Android does not let you turn it on` has the steps for restricted settings and a button that opens the page of the app in the settings. The app cannot know whether Android refused, so this part is there whenever the service is off.

## Main flow

1. The user pushes the pointer of the PC over the edge where the device is placed.
2. The device shows a pointer and a sign: `<PC> controls this device`, `Stop` and `Move`. The screen stays on.
3. The left button is a finger, the right button a long press, the wheel a swipe. *Back* on the mouse goes back.
4. The user pushes the pointer back over the edge, or presses `Ctrl+Alt+Q` on the PC. Pointer and sign go away.

## Typing

From Android 13 on. The user clicks a text field with the mouse of the PC and types.

- The keys are those of a US keyboard. The keyboard on the screen of the device keeps working beside it.
- With `Vietnamese with Telex` on, letters become Vietnamese while they are typed. Fields for passwords, numbers, phone numbers, dates, times and e-mail addresses never use it.
- Enter performs the action that the field names, such as *Search*. In other fields, and with Shift or Ctrl, it goes to the app as a key.
- Backspace, Tab, the cursor keys and `Ctrl` combinations go to the app as keys. What they do is up to the app.
- A held key repeats.
- `Ctrl+Alt+V` on the PC types the copied text as it is, without Telex.
- Without a field in focus a key does nothing. An app that offers a field for keys only, as some terminals do, gets letters as keys and without Telex.
- Nothing is typed into Lazy Control on the device.
- Typed text is not stored, shown or written to a log. The app keeps only the word being typed in memory and forgets it at the latest when control ends.

On every version `Esc` is *Back*, the Windows key is *Home* and `Alt+Tab` shows the recent apps.

## Stop

`Stop` on the sign acts at the first touch, also while the app is still cancelling a held finger. The notification has `Stop` too, but it needs a full tap, which the next click of the PC can cancel. After that no PC can control the device, also after a restart of the app or the device, until the user chooses `Allow again` on the
page of a PC or in the notification.

The notification shows `Allow again` while no file is being transferred. From Android 12 on it works there, and Android asks to unlock a locked device first. On older versions it opens the app, where the user allows control on the page of a PC.

## Rules

- `Move` puts the sign at the bottom of the screen or back at the top. It cannot be hidden.
- While a PC controls the device, every page of Lazy Control shows only a notice with `Stop`, *Share* included. The notification then offers only `Stop`, and a tap on the rest of it opens nothing. Running transfers go on.
- Files that were being chosen when a PC took control are not sent. The user chooses them again.
- Files that another app shares with Lazy Control during control are not taken. The page says why and has nothing to send. A share opened before control stays.
- While a PC controls the device, no right can be given to a PC. Taking one away works.
- Locking the device or turning its screen off ends control.
- A touch by the user during a click, a drag or a swipe of the mouse cancels it. For 1 second after that the pointer still moves, but clicks, the wheel and the other buttons do nothing. A button held at that moment has to be pressed again.
- A touch while the mouse only moves or rests is not noticed: there is no pause, and the next click of the PC cancels that touch.
- During control the app keeps the processor and Wi-Fi awake.
- The app does not read the screen. To set the accents of a word with Telex, it compares the letters before the cursor with the word it has just typed. When they differ, it deletes nothing and the key stays a letter. It keeps, stores and sends nothing of what it compared. Fields without Telex are never read. It writes no gesture to a log.

## Error paths

| Case | What the app does |
|---|---|
| The service is off | The page says so. The PC cannot enter |
| Android restricts the setting | The app does not notice it. From Android 13 on the page lists the steps to allow it while the service is off |
| Advanced Protection is on | The service cannot be turned on. The page names Bluetooth as the other way |
| Android 10 to 12 | The page says that typing needs Bluetooth. The mouse and the keys for *Back*, *Home* and recent apps work |
| The focus moves to another field while keys are waiting | A waiting key goes to the field that has the focus when its turn comes. Only a key already on its way to the previous field is dropped |
| The app on the device does not say what stands before the cursor, or answers slowly | Telex does nothing there, and the keys arrive as letters |
| The user empties the field or moves the cursor by touch in the middle of a word | The next word can stay without accents until a space. Nothing is deleted |
| The PC has an older version | The page asks for an update of the PC |
| The PC is not connected | The page says so |
| `Allow again` while the last gesture has not ended | `Not possible right now. Try again in a moment.` In the notification this text stays until control is allowed |
| The sign cannot be shown | Control ends. No PC can enter until `Allow again` or until the app restarts |
| A change cannot be stored | `The change could not be saved.` A stop still holds until the app restarts |
| The stored settings cannot be read | A copy is kept and control counts as stopped |
| The service ends during control | Control ends and the PC has its pointer back. The app tries to lift a held finger |

## API and database

The app has no API and no database.

## Settings

`pcs.json` holds `controls` for each PC, off at first. `settings.json` holds `controlStopped` and, once the user has chosen, `telex`. A wrong value of `telex` counts as not chosen, and a copy of the file is kept.
