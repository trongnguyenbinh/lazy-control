---
nghiep_vu: see-the-photos-of-a-phone
domain: desktop
summary: Look through the photos of a paired Android device on this PC. This part covers the switch, the connection and the states of the page
services:
  - repo: Lazy-Control
    classes: [ContentLooks, LookNumber, ContentLine, ContentRequests, ContentState, ContentPage, JpegWalk, PcSession, PcNetwork, PcLink, PhotosPage, PhotosCommand]
api: []
db: { tables: [], status: [] }
related: [use-the-window, share-between-pcs, files-between-pcs]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: see the photos of a phone

This describes the code of the Windows app. It has not been tried with a phone; see part AB of the [hardware test](../hardware-test.md). The messages are in the [contract](../../protocol/pc-link.md#content-of-a-phone), the reasons in the
[design](../superpowers/specs/2026-12-29-phone-content-design.md).

The page shows only whether the photos of the phone can be seen. Albums, photos, the large view and *Save* do not exist yet. Where they will be, the page has the mark `Not available yet`.

## Purpose

See on the PC whether a phone lets it look at its photos, what is missing when it does not, and open the connection on which the photos will come.

## Actors

- User: has the PC and the phone.
- Phone: an Android phone or tablet that is paired over the network. It decides what this PC may see.

## Preconditions

- The phone is paired and connected.
- *Photos and files of the phone* is on. The switch is on the page *Photos and files* and under *Settings*, *Features*, and off at first.
- On the phone, this PC is allowed under *Messages, calls and photos*.

## Main flow

1. The phone tells the PC the state of its photos at the start of each connection and after each change.
2. The user opens *Photos and files* and turns on the switch. With several phones the user chooses one. The page starts with the first one that is connected when it opens. A choice of the user stays until the window is closed.
3. When the photos are usable, the PC begins a *look*: it sends a number to the phone, and a connection for the content opens beside the session.
4. The page says that the phone is ready. When the user of the phone chose only some photos, the page says that too.

## End of a look

The PC ends the look, and with it the connection and everything that came over it, in these cases:

| Case | When |
|---|---|
| The PC is locked | At once |
| The switch is turned off | At once |
| The phone no longer allows it, was told to stop this PC, or Android took the access away | At once |
| The session ends | At once |
| The page is not visible: another page, another phone, a closed or minimised window | After 60 s. Coming back earlier keeps the look |

When the reason is gone and the page is visible, a new look begins by itself. A lock of the phone does not end the look.

## States of the page

| State | Title | What the page adds |
|---|---|---|
| No phone is paired | *No Android phone or tablet is paired yet* | Button *Add a device* |
| Switch off | *Photos and files of the phone are turned off* | To turn on the switch |
| Not connected | *{device} is not connected* | Open the app there, or *Stay connected* |
| Connected, no state yet | *Asking {device}* | |
| No state 5 s after the connection, or at once with a protocol version below 4 | *Lazy Control on {device} does not offer photos* | The app there may need an update |
| `off` | *{device} does not let this PC see photos* | Allow this PC under *Messages, calls and photos* |
| `none` | *{device} cannot show its photos here* | |
| `missing` | *Android has not allowed Lazy Control to do this* | Open the app there and allow it to see photos |
| `locked` | *{device} is locked* | Unlock it, or allow it there also while it is locked |
| Usable, connection not open yet | *Connecting to {device}* | |
| Usable, connection lost | *Connecting again to {device}* | |
| No connection for 30 s | As above | The reason and the button *Try again*, which begins a new look |
| `some` | *{device} is ready* | *Only the photos that were chosen on the phone* |
| `ready` | *{device} is ready* | |

## Error paths

| Case | What the app does |
|---|---|
| The connection for the content closes early | When this PC opened the session, it opens the connection again, at the earliest 5 s after the last attempt began. After 3 failures in a row it waits for the next look. Attempts for different looks begin at least 1 s apart. Otherwise the phone does this |
| The phone sends something invalid, an answer without a question or a picture against the rules on this connection | Only this connection closes. The session stays |
| An invalid state on the session | The session closes, as for every invalid message there |
| The phone opens a connection for an old look or one that the PC never began | It is refused |
| The phone opens the connection before its state has arrived | The PC waits up to 5 s for the state |
| The phone changes its state very often | The page changes at most 4 times per second |

## Rules

- Names of photos and albums, pictures, entries and tokens are never logged, never part of *Activity*, never written to a file and not in the text form of the objects in the code.
- What a phone sends is shown as text only.
- `JpegWalk` checks the headers of a picture before it is accepted. It says whether the picture may be decoded. Nothing decodes a picture yet.
- The connection carries at most the open requests that the contract allows. The PC refuses to send more.

## API and database

None. The messages are types 60 to 70 of the contract.

## Settings

| Setting | Place |
|---|---|
| *Photos and files of the phone* | User registry, `PhonePhotos` |

The chosen phone is not saved.

## Not checked

- Nothing of this was tried with a phone or with the Android app.
- Whether Windows reports a lock in every case, for example with fast user switching.
- The page with a screen reader.
