---
nghiep_vu: show-photos-to-a-pc
domain: android
summary: Allow a paired PC to look at the photos of an Android device, see when it looks and stop it
services:
  - repo: Lazy-Control
    classes: [PhoneContent, ContentAccess, ContentRights, ContentDesk, OpenRequests, LookMoment, ContentLink, LookAttempts, PhotoPermission, LookNotice, PhotosModel, PhotosState]
api: []
db: { tables: [], status: [] }
related: [notifications-on-android, control-android-over-the-network]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: show photos to a PC

This describes the code of the Android app. It has not been tried on a device; see part AA of the [hardware test](../hardware-test.md). The messages are in the
[contract](../../protocol/pc-link.md#content-of-a-phone), the reasons in the [design](../superpowers/specs/2026-12-29-phone-content-design.md). "Device" means an Android phone or tablet.

Only the first step exists: permissions, state, connection and notification. The app cannot list or send photos yet. Until it can, it tells every PC that photos are `off`, whatever the user allowed. The page says so.

## Purpose

Decide which PC may look at the photos and videos of the device, know when it does, and stop it.

## Actors

- User: has the PC and the device.
- PC: a Windows PC that is paired with the device over the network.

## Preconditions

- The device and the PC are paired.
- Lazy Control on the PC has version 4 of the contract and knows these messages.

All permissions are per PC and off at first, also after an update of the app. A PC that pairs again and is still in the list keeps them. None can be added while a PC controls the device.

## Main flow

1. The user opens *Connect*, then *Messages, calls and photos* on the card of the PC, and turns on *May see photos*.
2. A dialog says what the PC can see. It offers *Also while this device is locked* and, when the PC may not get files yet, *Gets files from this device*. Both are off. The user presses *Allow*.
3. Android may ask which photos Lazy Control may read, and from Android 13 on whether it may show notifications.
4. The page shows the access: *All photos*, *Only chosen photos* or *Not allowed*. On Android 14 and later, *Change the choice* opens the choice of Android again.
5. The app tells the PC the state of the photos, now and at each change.
6. When the PC begins to look, the device shows the notification *{PC} looks at your photos* with *Stop* before anything else happens. The page has the same line and button.
7. When the PC stops looking, the notification goes.

Steps 5 to 7 happen only once the app can list photos. Until then the state stays `off` and no PC can begin to look.

## Stopping

*Stop* ends the look and refuses this PC all photos until the user presses *Allow again* on the page. Other PCs are not affected. The stop is stored. It holds at once, also when it cannot be stored; then it ends when the app is closed, and the app says that the change could not be saved.

## Error paths

| Case | What the app does |
|---|---|
| Android gives no access, or it is taken away | The state is `missing`, and a look ends. The page says *Not allowed* and has *Give access to photos*. After a refusal it also leads to the page of the app in the settings, because Android may not ask again |
| The app may not show notifications, or the one for looking is turned off | The state is `missing`, also in the middle of a look. The page names the reason and leads to the settings |
| The device is locked and the PC may not look then | The state is `locked`. The connection stays, and requests for lists are answered with reason 4 |
| The device has not been unlocked since it was started | It counts as locked, whatever the user allowed |
| A PC controls the device | *Stop* works. Nothing can be allowed, and the buttons that ask Android for access are off |
| The PC has an older version | It gets no state. The page says that it is too old |
| A stored permission cannot be read | It counts as off, and a copy of the file is kept |
| A stored stop cannot be read, or is missing beside the permission | The PC counts as stopped |
| The connection of a look breaks | The side that opened the session opens it again, at the earliest 5 s after the last attempt began, and gives up after three failures in a row until the next look |
| The PC sends something invalid on this connection | Only this connection is closed |

## Rules

- The app checks permission, stop, access, notification and lock again for each request for a list.
- Requests are answered as the contract says for what the device does not have: lists with reason 1, pictures with reason 2, actions with `refused` and `unavailable`.
- While a PC looks, the service keeps running. The processor is kept awake only while a request is open.
- When the user swipes the notification away while a PC looks, the app posts it again. A notification that an ended process left behind is removed when the app starts.
- More than 20 changes of the look within 1 s are not refused. The rest waits, and with it everything else that this PC sent in the session.
- Nothing about photos is logged or written to a file. `pcs.json` holds only the permissions and the stop.

## Not checked

- Nothing of this was tried on a device.
- How the dialogs of Android look on each version and maker, and whether they come in the order of step 3.
- Whether the connection of a look survives when the screen is off for long and *Stay connected* is off.
