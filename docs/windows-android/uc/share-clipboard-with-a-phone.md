---
nghiep_vu: share-clipboard-with-a-phone
domain: android
summary: Share the clipboard between a paired PC and an Android device, manage the PC from the device, and find the device by letting it ring
services:
  - repo: Lazy-Control
    classes: [SharedClipboard, ClipboardContent, ManagedPcs, ManagedPhone, ClipReader, ClipKeeper, ClipSending, SystemClipboard, PictureShelf, PictureProvider, SendClipboardActivity, SendClipboardTile, Ringer, BatteryWatch, HomeModel, LinkService]
api: []
db: { tables: [], status: [] }
related: [share-between-pcs, manage-another-pc, control-android-over-the-network]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: share the clipboard with a phone

This describes the code of the Android app. It has not been tried on a device; see part T of the [hardware test](../hardware-test.md). The messages are in the
[contract](../../protocol/pc-link.md), the reasons in the [design](../superpowers/specs/2026-12-29-android-clipboard-and-manage-design.md). "Device" means an Android phone or tablet.

## Purpose

Paste on the device what was copied on the PC and the other way round, manage the PC from the device, and find the device.

## Actors

- User: has the PC and the device.
- PC: a Windows PC that is paired with the device over the network.

## Preconditions

- The device and the PC are paired and connected. *Stay connected* keeps the connection while the app is closed.
- On the PC, *Shared clipboard with PCs and phones* and *Manage PCs and phones* are on under *Settings*, as far as they are wanted. On its *Devices* page the device has the permissions `Gets what I copy here`,
  `Sends what is copied there` and `May manage this PC`, as far as they are wanted.
- On the device, the card of the PC on *Connect* has the permissions *Gets the clipboard of this device*, *Sends its clipboard to this device* and *Sees the battery and rings this device*, as far as they are wanted. All three are off
  at first. A PC that pairs again and is still in the list keeps them.

## Main flow: from the PC to the device

1. The user copies a text or a picture on the PC.
2. The app puts it on the clipboard of the device, also while the app is not open. From Android 13 on, Android shows a preview.
3. The user pastes it on the device.

A text stays until Android clears it. The app writes no picture to a file: it holds the last one in memory for at most 1 hour, until the next content arrives, or until the permission is taken away. When Android ends the app, a picture can no longer be pasted.
While the device is locked, the content is marked as sensitive, so that Android shows no preview of it.

## Main flow: from the device to the PC

1. The user copies a text or a picture on the device.
2. The user chooses *Send clipboard* on *Home*, in the quick settings or in the notification of the app.
3. The page *Send clipboard* reads the clipboard once it has the focus, and sends the content to every connected PC that may get it and takes it.
4. The page says *Sent to* with the names of the PCs and closes after 2 s, or later when the user has asked Android for more time. It stays while TalkBack reads by touch.

Android lets an app read the clipboard only while it has the focus, so a copy on the device is never sent by itself. The page waits up to 15 s for a connected PC that has not said yet whether it takes the content, then sends to the others.
Formatted text goes as plain text. A picture in another format is turned into PNG.

## Other flows

**Share a text.** *Share* in another app, *Lazy Control*, choose the PC, *Send*. The page shows the number of characters, not the text. Pictures and files from *Share* are sent as files. A text that comes with a preview picture is sent as text.

**Add the tile.** While a PC may get the clipboard, *Connect* has a card for it. From Android 13 on its button asks Android to add the tile. Before that the card says how to add it by hand.

**Manage the PC.** The card of the PC on *Home* shows its battery and has volume, *Mute*, *Lock*, *Sleep* and *Ring*. *Restart* and *Shut down* are in the closed section *Power*. They ask first, with the focus on *Cancel*. During the
countdown of 30 s the card has *Cancel*. If the connection ends meanwhile, the PC stops the countdown.

**Find the device.** *Ring* on the PC lets the device ring for at most 30 s with the volume of alarms, which goes up to half when it is lower and back afterwards. *Stop* in the notification, on *Home* or on the PC ends it. It also ends when a call
begins, when the PC disconnects and when the permission is taken away.

**During control.** While a PC controls the device, the page *Send clipboard* is covered and reads nothing. What was started then is not sent afterwards. Content from a PC still arrives, and *Stop* still ends the ringing.

## Error paths

| Case | What the app does |
|---|---|
| The content is marked as private, or came from a PC | Sends nothing and says which of the two it is |
| No text or picture, or files | Says so. For files it names *Share* |
| Text over 1 MB, picture over 10 MB or 64 million pixels | Sends nothing. For a picture it names *Share* |
| No PC may get the clipboard | Reads nothing and names the permission on *Connect* |
| The PC does not take it | Names the two settings on the PC |
| Lazy Control on the PC is too old | Says that it needs an update |
| No PC is connected | Waits 15 s, then says so |
| The connection ends while sending | Says that it was not sent. No repeat |
| A received text has more than 200,000 characters, or Android refuses the content | Drops it. *Home* says so |
| The PC does not allow managing | *Home* names the two settings on the PC |
| No reply to a command within 5 s | Says that it is not confirmed and may still take effect |
| The device cannot ring: during a call, in total silence, or when Android does not let the service start | Refuses, and the PC says so |

## Rules

- Content of the clipboard is never logged, never written to a file and never part of an exception.
- The clipboard is read only when the user asks, never through the accessibility service.
- Each permission is checked for each content and each command. None can be added while a PC controls the device.
- The app carries out at most 20 commands per second of each PC.

## Not checked

- Nothing of this was tried on a device.
- Whether Android lets the app set the clipboard in the background on every version and maker.
- Whether other apps can paste a picture that comes from memory.
- Whether the tone is heard with silent mode, headphones or a Bluetooth speaker. In *Do not disturb* with alarms switched off the app cannot tell that the tone is silent, so it says that it rings.
