---
nghiep_vu: share-notifications
domain: desktop
summary: Show notifications of paired devices on this PC, let them see those of this PC, and show and control what plays
services:
  - repo: Lazy-Control
    classes: [NoticeSharing, NoticesIn, NoticesOut, NoticeList, NoticeSender, NoticeRules, OneTimeCode, PictureExchange, PlayersIn, PlayersOut, NoticeCenter, NoticePage, NoticeWindow, WindowsNotices, WindowsPlayers]
api: []
db: { tables: [], status: [] }
related: [share-between-pcs, share-clipboard-with-a-phone, manage-another-pc, use-the-window]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: share notifications and what is playing

This describes the code of the Windows app. It has not been tried with a second device; see part Y of the [hardware test](../hardware-test.md). The messages are in the [contract](../../protocol/pc-link.md), the reasons in the
[design](../superpowers/specs/2026-12-29-notifications-and-media-design.md).

## Purpose

Read, dismiss and answer notifications of a phone or another PC on this PC, let a device see those of this PC, and control the player of a device.

## Actors

- User: has the PC and the devices.
- Device: a phone, a tablet or a PC that is paired over the network.

## Preconditions

- The device is paired and connected, and its app knows these messages.
- *Share notifications* is on for notifications, *Show what plays on other devices* for the player. Both are on the page *Notifications* and under *Settings*, *Features*, and off at first.
- The permissions below are on for the device, as far as they are wanted. All are off at first.

| Permission on this PC | Meaning |
|---|---|
| `Shows its notifications here` | This PC asks the device for its notifications |
| `Gets notifications of this PC` | The device reads the notifications of this PC and may dismiss them |
| `May reply to notifications` | Not available, because Windows gives apps no way to answer notifications of other apps |
| `May see and control what plays here` | The device sees the player of this PC and may play, pause, skip and change the position. It does not depend on *Share notifications* |

The other device has its own permissions for this PC.

## Main flow: a notification of a device

1. The device tells this PC about a new notification.
2. A window at the lower right edge of the primary screen shows the app, *From* with the name of the device, the title and the text. It takes no focus and is meant to be read out by a screen reader. It goes away after 6 s and stays while the pointer is on it.
3. The user chooses *Dismiss* or *Reply* there, or later on the page *Notifications* under *Recent*.
4. *Reply* opens a field on the page. *Send* hands the text to the device, which gives it to the app there.
5. The device says whether it worked.

The page does everything the window does, so the window is not needed when working with the keyboard.

## Main flow: notifications of this PC on a device

1. The user turns on *Share notifications*. While Windows has not been asked, the page has the button *Ask Windows*. Lazy Control asks only then.
2. The user turns on `Gets notifications of this PC` for the device.
3. While such a device is connected, the app reads the notifications of Windows once per second and sends what is new, changed or gone. What is there at the start is sent as quiet.
4. When the device dismisses one, it goes away in Windows.

## Main flow: what is playing

1. A device that allows it tells this PC what plays. *Home* shows title, artist, cover, position and the buttons that the player offers.
2. The user plays, pauses, skips or moves the position. The card changes when the device reports the new state. The position that the user chose stays for up to 5 s.

## Other flows

**Do not disturb.** Under *Rules*, notifications then only go into the list.

**Full screen, presentation or locked PC.** No window appears. The tray icon gets a mark until the page *Notifications* is opened.

**Rules for apps of the devices.** *Show*, *List only* or *Hide* decide what this PC shows. The device still sends them.

**Rules for apps of this PC.** With *Hide*, neither notifications nor the player of the app leave this PC. A new app starts with *Send*.

**Remove all.** Asks first, then clears the list on this PC only.

**The device disconnects.** Its notifications and its player stay, marked as not current and without buttons. The next connection replaces them.

## Error paths

| Case | What the app does |
|---|---|
| Windows refuses the access or does not offer it | `Gets notifications of this PC` cannot be turned on, and the page says why. It can still be turned off. Notifications of other devices still appear |
| The user takes the access back in Windows | The app checks before each read, and the devices remove what they got |
| The device refuses, or the notification is gone | The entry stays with *Not allowed there* or *No longer possible* |
| No answer within 5 s | *Not confirmed*. A reply is never sent again by itself. Its text stays in the field, with the hint that it may have been sent |
| A device sends more than 300 messages in 10 s | `Shows its notifications here` is turned off for it, and a message says so |
| A device sends more than 150 changes of its player in 10 s | The player is hidden until the user chooses *Show again* |
| The file with the rules is damaged | A copy is kept. No notification and no player leaves this PC until the user chooses *Start with new rules* |
| No picture | The first letter of the app, or a sign for music |

## Rules

- Names of apps, titles, texts, replies and pictures are never logged, never part of *Activity* and never written to a file. One exception: `notices.json` holds the identifier and name of apps whose rule the user changed.
- When a notification seems to hold a one-time code, only the name of the app is sent. This finds common messages and misses others, which the page says.
- Notifications of Lazy Control itself and those that came from the same device within 60 s are not sent.
- The list holds at most 50 notifications and 64 pictures per device, in memory.
- At most 3 windows are shown at once and at most 10 in 60 s per device.
- What a device sends is shown as text only.

## API and database

None. The messages are types 30 to 39 of the contract.

## Settings

| Setting | Place |
|---|---|
| *Share notifications*, *Show what plays on other devices*, *Do not disturb* | User registry, `SharedNotices`, `ShownPlayers`, `QuietNotices` |
| Permissions | `devices.json` |
| Rules per app | `notices.json` |

## Not checked

- Nothing of this was tried with a second device, real notifications or a real player.
- Whether Windows gives the access to an app that is installed without a package, and whether it reports it when the access is taken back.
- Whether Windows names the app of every notification. The app leaves out one without a name.
- Windows shows no sign for calls, progress or ongoing notifications, so the app cannot leave them out as the contract asks.
- Whether a screen reader reads the notification window.
