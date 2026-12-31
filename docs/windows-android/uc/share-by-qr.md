---
nghiep_vu: share-by-qr
domain: desktop
summary: Share chosen files or a text with a device that has no app, by a link shown as QR code
services:
  - repo: Lazy-Control
    classes: [QuickShare, ShareServer, ShareLink, ShareContent, ShareRequest, ByteRange, ShareHead, SharePages, ShareNetwork, QrCode, QrCorrection, QrMask, SharePage, UiBridge, AppHost, Firewall]
api: []
db: { tables: [], status: [] }
related: [files-between-pcs, use-the-window]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: share by QR code

This describes the code. The code, the web server and its limits have automated tests on the address 127.0.0.1. Both pages were looked at in Microsoft Edge with sample content.
It has not been tried with a phone; see part R of the [hardware test](../hardware-test.md).

## Purpose

Give files or a text to a phone, tablet or PC that does not have Lazy Control.

## Actors

- User: works in the window of Lazy Control.
- Receiver: anyone who opens the link in a browser on the same network. The receiver needs no app, no pairing and no permission.

## Preconditions

- The PC has an IPv4 address on a private network (`10.x`, `172.16.x` to `172.31.x`, `192.168.x`) or a self-given one (`169.254.x`). No other address is offered.
- The other device is on the same network.
- Windows Firewall lets Lazy Control through. The tab has the same button `Allow in firewall` as *Add a device*. Nothing is changed in the firewall without it.

`Files with PCs and phones` and `Over the network` do not have to be on. They are for paired devices.

## Main flow

1. The user opens *Files*, `QR code`, and uses `Choose files`, or types a text and chooses `Share this text`.
2. The app opens a port that Windows chooses, on one address of this PC, and shows a QR code, the address and the time when the link ends.
3. The receiver scans the code. The page shows the names and sizes of the files, or the text with a button `Copy`. It is in the language of the app.
4. The receiver chooses a file and the browser downloads it. The tab counts the running and the finished downloads.
5. The user chooses `Stop sharing`, or the link ends by itself after 10 minutes.

No port is open for this before step 2 and after the end of the link.

## The link

- It holds a random secret of 256 bits, new for each link. The page and the files are only found with it.
- It covers the chosen files and nothing else. A file has a number in the link. The server never uses a name or path from a request.
- One link holds up to 200 files, or a text of up to 100,000 characters. Folders cannot be shared this way. Only one link is open at a time.
- After 10 minutes nothing new starts. Downloads that are running then go on, and `Stop sharing` still ends them.
- `Stop sharing`, a new link and the end of the app stop everything at once, downloads included. Closing the window does not stop the link. Locking the PC does not stop it either: the link stays up until its end.
- With several networks, `Network of this PC` lists them, those with a router first. Choosing another one moves the link there with a new port; the old address stops working, and running downloads go on.
- When the PC loses the address of the link, for example because Wi-Fi was turned off, the link and its downloads stop. A network that is added or removed beside it only changes the list.
- The app compares the time with the end of the link every second. After sleep past the end, the port closes and the code disappears within about a second.

## What is not protected

The link uses plain HTTP, because a browser on a phone rejects a certificate that the PC made itself. The tab says so: anyone on the same network who gets the link can read what is shared. Someone who
can record the traffic of the network can read the link and the content.

## Downloads

- Files are read and sent in pieces of 128 KB, never as a whole in memory.
- A browser can continue a broken download with a range request while the link is open.
- The size and the time of the last change are compared with those from when the link was made, before the download and after each piece. A changed file is not sent; a running download breaks off. A file that is deleted during a download is still sent to the end, because the app holds it open; a new download of it gets the answer 410.

## Requests from the network

| Rule | Value |
|---|---|
| Time to send the request | 10 seconds |
| Size of the request without content | 8 KB |
| Time without progress while sending | 60 seconds. It starts again after each part of 8 KB, so a slow device that keeps reading is not cut off |
| Connections at a time | 32, and 10 from one device |
| Methods | `GET` and `HEAD` |
| `Host` header | Has to be exactly the address and port of the link. This stops a web page elsewhere from reaching the server through its own name |

Every address that is not part of the link gets the same answer 404, also with a wrong `Host` or method.

## Error paths

| Case | What the app does | Shown |
|---|---|---|
| No chosen file can be read | Makes no link | `None of the chosen files can be read. …` |
| Some files cannot be read | Shares the others | `… left out, because they cannot be read` |
| More than 200 files | Makes no link | `One link can hold up to 200 files.` |
| The text is empty or too long | Makes no link | `Type a text first.` or `One link can hold a text of up to 100,000 characters.` |
| No address on a private network | Makes no link | `This PC has no address on a private network. …` |
| The port cannot be opened | Tries the other networks, then makes no link | `The link could not be opened on this network. …` |
| The PC loses the address of the link | Ends the link and its downloads | `This PC no longer has the address of the link, so the link has ended. …` |
| A file was changed or deleted after the link was made | Answers 410 for this file | In the browser `This file was changed or can no longer be read. …` |
| The link has ended | The port is closed | The browser cannot reach the page |
| The browser does not let the page copy | Selects the text | In the browser `The browser did not copy the text. …` |

## API and database

The app has no database. The web server answers `/<secret>` with the page and `/<secret>/<number>` with a file. This is not part of the [contract](../../../protocol/README.md) between the apps.

## Settings

None. The link, the names and the text are only in memory. They are not written to a log, the registry or a file.
