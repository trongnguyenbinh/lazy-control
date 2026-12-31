---
nghiep_vu: see-the-activity
domain: desktop
summary: List what happened between this PC and its devices since Lazy Control was started
services:
  - repo: Lazy-Control
    classes: [ActivityRecorder, PhoneUses, ActivityLog, ActivityDevices, ActivityEntry, ActivityPage, ActivityCommand]
api: []
db: { tables: [], status: [] }
related: [use-the-window, control-a-device, share-between-pcs, files-between-pcs, share-by-qr, manage-another-pc]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: see the activity

This describes the code. The list and the page have automated tests, and the page was checked in a browser with sample entries. It has not been tried with real devices; see part U of the [hardware test](../hardware-test.md).

## Purpose

See which device was connected, who controlled whom, what was sent and which commands were carried out, without having watched the screen.

## Actors

- User: opens the *Activity* page.
- Device: a paired PC, phone or tablet.

## Preconditions

- Lazy Control is running. Nothing has to be turned on.

## Main flow

1. The user opens *Activity* in the group *App*. The list shows the newest entry first.
2. Each entry has an icon, a sentence, the time and the kind. A time that is not today has its date. An entry about files also has their size, if it is known.
3. The user chooses a device under `Device`, a kind under `Kind`, or both. The list shows the entries that match.
4. New entries appear at the top while the page is open.

## What is listed

| Kind | Entries |
|---|---|
| Connections | A device was paired or removed, connected or disconnected |
| Control | This PC began or stopped controlling a device; a device began or stopped controlling this PC. For a phone see [A phone in control](#other-flows) |
| Files and links | Files or folders arrived, were sent, failed, were not accepted or were cancelled, with their number; a link by QR code was made or ended |
| Managing | A device locked this PC, put it to sleep, let it ring, or started the countdown to restart it or shut it down; this PC sent one of these commands |
| Permissions | A permission of a device was turned on or off |

- The list is only in memory, holds at most 500 entries and is empty after Lazy Control quits. The oldest entries go first.
- Typed keys, copied content, shared text, names of files, addresses and the address of a link are never part of an entry.
- Locking this PC is listed when Windows confirms it within 3 seconds, sleep with the time at which it started, and the entry stands where that time belongs.
- An entry for a sent command says that it was sent, not that the device carried it out.
- Left out are sharing the clipboard, changes of volume, stopping a ring, cancelling a countdown, waking a PC, devices that are not allowed, and copied or waiting files offered by this PC that the
  *Files* page does not list either.

## Other flows

**A phone in control.** A phone ends control whenever it is not used for a while, so a presentation would fill the list. A longer use is therefore one entry for the start and one for the end. It counts as ended when the phone was away
for 10 minutes, was stopped, or lost its connection or its permission to control this PC. The entry for the end has the time at which the phone was last in control and stands where that time belongs, so it can appear 10 minutes later.
Locking this PC, or control by another device in between, does not end the use.

**The same thing again.** When a device connects, disconnects, or begins or stops controlling or being controlled again within 5 minutes of the last such entry, that entry moves to the top and shows how many
times it happened and since when. Other entries are never joined.

**Clear.** `Clear all` asks first, with the focus on `Cancel`, then takes out all entries, also those that the filter hides. Nothing else changes.

**Another language.** The sentences change with the language of the app.

**One device in two ways.** Entries of a phone from before its two ways to connect were joined are found under the joined device
while the two are joined. After they are separated, each entry belongs to the part it was recorded for.

**Devices with the same name.** The filter puts a number after each of these names.

**The clock is set back.** A new entry is still at the top, and it is not joined with an entry that has a later time.

**Opening the page again.** Both filters are back to all.

## Error paths

| Case | What the app does | Message |
|---|---|---|
| Nothing has happened yet | Shows no list | `Nothing has happened yet` |
| Nothing matches the filter | Shows no list | `No entry matches the choice.` |
| The chosen device has no entry any more | Shows all devices | None |
| A device has no name | Never shows its address | `A device without a name` |
| The saved devices could not be read at the start | Reads them before the next change and lists only that change | None |
| The page sends an unknown kind, a number or several kinds | Ignores it | None |

## API and database

The app has no API and no database.

## Settings

None. Nothing is written to the registry, the settings folder or a log.
