---
nghiep_vu: keep-clipboard-history
domain: desktop
summary: List the texts and pictures copied on this PC for 8 hours and copy one of them again
services:
  - repo: Lazy-Control
    classes: [ClipboardCenter, WindowsClipboard, ClipboardFormats, ClipboardHistory, HistoryExpiry, ClipboardPage, ClipboardCommand, PicturePreview, ClipboardSharing]
api: []
db: { tables: [], status: [] }
related: [share-between-pcs, use-the-window]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-28
  repos: [Lazy-Control]
---

# Use case: keep a clipboard history

This describes the code. The list, its limits and the page have automated tests or were checked in a browser with sample content. It has not
been tried with the real clipboard of Windows; see part M of the [hardware test](../hardware-test.md). The reasons are in the
[design](../superpowers/specs/2026-12-28-clipboard-history-design.md).

## Purpose

Copy something again that was copied earlier, without going back to the program it came from.

## Actors

- User: copies in any program and opens the *Clipboard* page.

## Preconditions

- Windows 10 build 19041 or later, with Lazy Control running. Neither Bluetooth nor *Over the network* is needed.

## Main flow

1. On the *Clipboard* page the user turns on `Keep what I copy`. It is off at first. The same switch is under *Settings*, `Features`.
2. The user copies a text or a picture in any program. It appears at the top of the list with the time.
3. The user types in `Search text`. The list shows the texts that contain it, whatever the case of the letters. Pictures are left out
   while there is a search text.
4. The user chooses `Copy` on an entry. The whole content is on the clipboard, the page says `Copied to the clipboard.`, and the entry moves to the top.

While the switch is on, *Home* shows the newest entries too, with `Show all` to open the page.

The page shows the first 300 characters of a text, without spaces and line breaks around it, and a preview of a picture with sides of at most
320 pixels.

## What is kept

- The list is only in memory. It is empty after Lazy Control quits and after the switch is turned off.
- An entry is removed 8 hours after it was last copied, or when the PC wakes if that time passed while it slept. The list holds at most 100 entries and 64 MB; the oldest go first.
- The same content copied again moves to the top and is listed once.
- Left out are files, texts over 1 MB, pictures over 10 MB or 64 million pixels, and content with one of the private marks that
  [Shared clipboard with PCs and phones](share-between-pcs.md) respects. A password copied from a program that sets no mark is listed like any other text.

## Other flows

**Content from a paired device.** With *Shared clipboard with PCs and phones* on, content received from a PC, phone or tablet is listed with the name of that device. A picture that cannot be decoded is left out.

**Copy with *Shared clipboard with PCs and phones* on.** `Copy` counts as copying by the user: the content goes to the paired devices that may get what is copied here. Content
that came from another device is not sent on, and Windows does not put it into its cloud clipboard, as when it arrived.

**Remove.** `Remove` on an entry takes it out of the list, `Clear all` asks first, with the focus on `Cancel`, then takes out all entries, also those that the search
hides. If something new is copied before the answer, the question closes and nothing is removed. The clipboard of Windows keeps its content.

**Turn it off.** The list is emptied at once. *Shared clipboard with PCs and phones* goes on as before; the two switches do not depend on each other.

## Error paths

| Case | What the app does | Message |
|---|---|---|
| Another program keeps the clipboard busy | Tries 10 times, 30 ms apart, then gives up | `Could not read or change the clipboard. …` |
| The entry expired before `Copy` | Copies nothing; the entry leaves the list | None |
| The entry is removed while `Copy` waits for a busy clipboard | Copies nothing | None |
| Something else is copied while `Copy` waits for a busy clipboard | Keeps the newer content | None |
| A preview cannot be made | Lists the picture without a preview | None |
| The page sends an unknown entry or a search text over 200 characters | Ignores it | None |

## API and database

The app has no API and no database.

## Settings

The registry key `HKCU\Software\LazyControl` holds `KeepClipboard`, 1 for on. It is off without a value. No content is written to the
registry, the settings folder or a log.
