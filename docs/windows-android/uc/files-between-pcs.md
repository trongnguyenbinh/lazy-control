---
nghiep_vu: files-between-pcs
domain: desktop
summary: Send files and folders from one paired Windows PC to another
services:
  - repo: Lazy-Control
    classes: [FileSharing, FileOffer, FileSource, FileTransfer, FileLink, FileList, FileNames, ReceivedFiles, SendToMenu, FlickEdge, EdgeDrop, RemoteFiles, FilePaste, VirtualFiles, WindowsClipboard, PcNetwork, PcSession, PcLink, UiBridge]
api: []
db: { tables: [], status: [] }
related: [share-between-pcs, use-the-window]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: files between PCs

This describes the code. Two copies of the app on one PC have sent a file of 4.7 GB and a folder with 10,000 files, checked with SHA-256.
It has not been tried with two PCs; see part K of the [hardware test](../hardware-test.md). The messages are in the
[contract](../../../protocol/pc-link.md), the reasons in the design.

## Purpose

Move files and folders to the other PC without a network share or a USB stick.

## Actors

- Sender: the user of the PC that has the files.
- Receiver: the other PC. Nobody has to confirm each transfer there, because its user has given the permission before.

## Preconditions

- The PCs are paired and connected, see [share between PCs](share-between-pcs.md).
- `Files with PCs and phones` is on at the top of the *Files* page on both. The same switch is under *Settings*, `Features`. It is off at first.
- On the *Devices* page, under `Permissions` or `One device`, `Gets files from this PC` is on at the sender and `Sends files to this PC` is on at the receiver. Both are off at first.
- Both PCs have a version of the app that knows files.

## Main flow

1. The sender opens *Files*, `Send and receive`, and drops files or folders there, or uses `Choose files` or `Choose folders`. The card `Send files` on *Home* does the same. With several PCs, `Send to` picks one.
2. The app reads the list of files and offers it. The receiver accepts it, checks the names and the free space, and fetches the files.
3. Both PCs list the transfer with its progress. Either side can pause, resume or cancel it.
4. The files arrive in a hidden folder first and move to the receiving folder once all are there. An existing name is kept: the new file becomes
   `name (2)`. The receiver shows a message.

The receiving folder is `Downloads\Lazy Control` until the user changes it on the *Files* page. `Open folder` opens the folder and never a received file.

## Copy and paste

Preconditions besides the ones above: `Shared clipboard with PCs and phones` is turned on on the *Clipboard* page on both, and the two clipboard permissions are on.

1. The user copies files or folders in Explorer. The app tells the other PC the number of them and the name of the first one, and nothing else.
2. The other PC puts files on its clipboard that have no content yet.
3. The user pastes into a folder there. Explorer asks for the list and the content, which the app fetches at that moment, and shows its own progress. The paste is in the
   list of the *Files* page too, where it can be cancelled. Explorer pauses it, so there is no `Pause` there. A paste that stands still in Explorer for an hour counts as failed.

- When something else is copied on the first PC, the files leave the clipboard of the other one. A paste that is running goes on, until no request has come for
  about a minute. This also ends a paste that is paused in Explorer.
- Turning off the shared clipboard on the other PC ends its pastes and takes the files off the clipboard.
- The app reads the list of files at the first paste. Later pastes use the same list.
- Files that were cut are copied. They stay in their place.
- What a program marked as private and what came from another PC is not offered.
- Programs that take only files on a disk, for example some upload fields, cannot use these files. Paste them into a folder first.

## Send to

While `Files with PCs and phones` is on, the *Send to* menu of Explorer has the entry `Lazy Control`.

1. The user selects files or folders, then chooses *Send to* and `Lazy Control`.
2. With one connected PC that may get files, they go there at once, and the status pill says so unless a device is being controlled. With several, the *Files* page opens and asks which one.
   Without any, the page opens and says what is missing. Nothing is kept for later.

Windows limits a command line to 32,767 characters. For a larger selection Windows does not start the entry, so nothing is sent, not even a part. The user sends
the folder instead. In a trial, 200 files with a line of 26,409 characters arrived, and 400 files did not start it.

The entry starts `LazyControl.exe --send <paths>`, which hands the paths to the running app through a pipe open only to the same Windows user.

## Drop at the screen edge

1. The user drags files or folders to the screen edge where a connected PC is placed that may get files. Within 40 pixels of the edge, while a mouse button is
   held, the app shows a strip of 4 pixels along it. The strip lights up when files are over it, and the status pill says `Let go to send to <name>`.
2. The user lets go there. The files go to the receiving folder as in the main flow, and the originals stay.

The drop has not been tried with a real drag yet; see steps 98 to 100 of the hardware test. An edge between two monitors takes no files. Dragged text,
windows and files of a program that allows only moving are left alone. Dragging on into a folder on the other PC is not possible yet. It works only with the mouse of the PC that has the
files, not while another PC controls it. With the keyboard, use *Send to* or the *Files* page.

## Shelf

The shelf offers files without sending them.

1. The user drops files on `Shelf` on the *Files* page, or chooses them there. Every connected PC that may get files shows the entry; a PC that connects or
   is allowed later shows it then. When a permission is taken away the entries of that PC go away; those already there do not come back when it is given again,
   and the files are put on the shelf anew.
2. On the other PC, `Get` fetches the files as in the main flow, as often as wanted. Only that PC lists the transfer.
3. `Take off the shelf` on the PC that offers removes the entry everywhere. `Remove from list` on the other PC removes it only there.

The app reads the list of files when it offers the entry to a PC. A file that is changed or deleted after that does not arrive and is named. When files cannot be
read at that moment, the PC that offers says so. The shelf holds up to 100 entries and is empty after the app was closed or the
switch was turned off.

## Rules

- Links and files that cannot be read are left out, and so are names that Windows does not allow. For *Send* the sender sees how many.
- The date of a file is kept. Every received file gets the mark of Windows for files from the internet, so Windows warns before it opens a program or a document with macros. A stricter mark of the sender is kept. Pasted files get the same mark.
- A file that changes while it is being sent does not arrive.
- While the mouse and keyboard control the other PC, the app fetches less at a time, so that input stays quick.
- The PC does not go to sleep while a transfer runs.
- File names, paths and content are never written to a log.
- The list of transfers is empty after the app was closed.

## Other flows

**Lost connection.** The transfer waits and continues where it stopped once the PCs are connected again. A pause lasts through this.

For a paste the app waits 30 seconds for the connection, then Explorer shows its own error.

**An app was closed.** The transfer ends on the other PC at once. If the app was ended by force, the PC lost power or the connection was down, the other PC waits until
that app is back, and ends the transfer then. Parts that had arrived are deleted, at the latest at the next start of the receiver with files turned on. If the user chose another receiving folder in
between, parts left in the old one stay in its hidden folder `.lazy-control-partial`.

**Other tabs.** `Shared folders` on the *Files* page has the mark `Not available yet`. `QR code` is for devices without the app, see [share by QR code](share-by-qr.md).

**A permission or the switch is turned off.** Transfers that depend on it end on both PCs.

**A cancel that comes too late.** When the receiver is already moving the finished files to their place, the transfer still ends there. The sender first shows the cancel, then the real result. If the connection ends before that, the sender goes on showing the cancel.

**The disk is full.** The transfer pauses at the receiver. Its user frees space and chooses `Resume`.

## A phone in place of a PC

A phone or tablet that is paired over the network takes part like a PC. The Android app has to be open on it for pairing, and for
files unless `Stay connected` is on there.

- Under `One device` it has `Gets files from this PC`, `Sends files to this PC`, `Remove this device`, a position, `Control`, options and the card `Mouse and keyboard`. It also has the permissions for the [clipboard](share-between-pcs.md#with-a-phone-or-tablet) and for
  [managing this PC](manage-another-pc.md#with-a-phone-or-tablet), and can show its battery and `Ring`.
- While the app on the phone is closed, the tile says `Not connected. Open Lazy Control on the device, …`. This is not an error.
- With a position it also takes files that are dropped at that screen edge, as described above for a PC. They go as an ordinary offer to send, like files from the *Files* page.
- The mouse of the PC can control it over the network, see [control a device](control-a-device.md). Typing needs Bluetooth for now. Texts and pictures can be shared through the clipboard, but copied files are not offered to it.
- The same phone can be paired over Bluetooth as well. It then has a second tile, until the user
  joins the two with `This is the same device as…`, see [control a device](control-a-device.md). The card
  `Mouse and keyboard` under `One device` says so, and `Pair over Bluetooth` there opens *Add a device* at the Android part.

## Error paths

| Case | What the app does | Shown |
|---|---|---|
| No connected PC can receive | Hides the area for sending | `No connected device can get files from here. …` |
| The receiver has not allowed the sender | Ends the transfer | `Not accepted by the other device` and `<name> does not accept files from this PC. …` |
| The receiver could not take all files | Ends the transfer | On the sender `Not complete` and `The other device shows the reason.`; the reasons below on the receiver |
| Too little space | Receives nothing | `There is not enough space on the disk …` |
| A file of 4 GB or more for a FAT32 disk | Receives nothing | `The disk of the receiving folder uses FAT32, …` |
| The receiving folder cannot be written to | Ends the transfer | `The receiving folder cannot be written to. …` |
| A file was changed or cannot be read or saved | Keeps the other files and names the missing ones; of a folder, the files that did arrive are kept | `Some files were changed or could not be read or saved.` |
| The other PC sends a list or an answer that is not valid | Ends the transfer and the files connection | `The other device sent a list of files that is not valid.` |
| The app is not running, or the switch is off, when *Send to* is used | Sends nothing | `The files were not sent. Start Lazy Control …` |
| A path is longer than the 259 characters that Windows allows for a paste | Pastes nothing | `These files cannot be pasted because a path is longer than Windows allows. …` |
| Copied files are gone or cannot be read at the first paste | Pastes nothing, or the ones that can be read. The PC where they were copied reports it | There `Some or all of the offered files cannot be read, …`. When nothing is left also `The files copied on <name> cannot be read. …` |
| A copied file was changed or deleted after the first paste | Explorer shows its own error for the file. The user copies the files again | `The files copied on <name> cannot be read. …` |
| The shelf is full | Adds nothing | `The files could not be put on the shelf. …` |

## API and database

The app has no API and no database.

## Settings

The registry key `HKCU\Software\LazyControl` holds `Files`, 1 for on, and `ReceivingFolder`, a path. `devices.json` has two more fields for a PC:

| Field | Meaning | Default |
|---|---|---|
| `ReceivesFiles` | It may fetch files that are sent from here | `false` |
| `SendsFiles` | This PC accepts files from it | `false` |

The entry in the *Send to* menu is `Lazy Control.lnk` in the `SendTo` folder of the user. The switch creates and deletes it, and the uninstaller deletes it.

## Speed

Measured on 2026-12-28 between two copies on one PC: 4.7 GB took 12.5 seconds, a pause included. 10,000 small files took 18 to 52 seconds. Half of that and more
passed after the last byte, while Windows moved the finished folder: the security software of that PC checks the folder during the move.
The same code moved 3,000 files in 1 second inside the test program. A paste of the 4.7 GB took 7.8 seconds in a
trial program that hands the files of the app to the same part of Windows that Explorer uses. The speed between two PCs is not measured.
