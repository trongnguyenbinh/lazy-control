# Contract between two PCs, and between a PC and the app of a phone

- Version: 4. Version 3 does not tell a phone from a PC, version 2 has no managing, version 1 has no files either; everything else is the same.
  Type 29 and what [Phones](#phones) says about the clipboard, managing and control of a PC by a phone were added to version 4 later, see [Older apps of version 4](#older-apps-of-version-4).
  Types 30 to 39 for [notifications](#notifications) and [what is playing](#what-is-playing) were added after that, see [Older apps and types 30 to 39](#older-apps-and-types-30-to-39).
  Type 40 for the [shared folder](#shared-folder) and types 41 to 50 for [screens](#screens) were added after that too.
  Types 51 to 59 for the [terminal](#terminal) came next, and types 60 to 70 for the [content of a phone](#content-of-a-phone) last. The next free type is 71
- Status: draft. Pairing and files were tried between one PC and one Android tablet; nothing was tried between two real PCs. An app can lack some of the types 27 to 70, see [`hello`](#hello).
- Test data: [pc-link-samples.json](pc-link-samples.json)

Two PCs that run Lazy Control talk over the local network. One can control and manage the other, and they share the clipboard, files, a folder, notifications, what is playing, the picture of a screen and a terminal. The app of a phone uses the
same contract to exchange files, the clipboard and notifications with a PC, to manage it, to be controlled by it and to control it, see [Phones](#phones). It also shows its photos on the PC, see [Content of a phone](#content-of-a-phone). The contract for the screen size and text of
a phone over Bluetooth is separate, in [README.md](README.md).

## Identity

Each PC has one self-signed certificate with an ECDSA P-256 key. Its fingerprint is the SHA-256 hash of the certificate in DER form.
The fingerprint, as 64 lower-case hexadecimal digits, is the identifier of the PC. A PC that lost its certificate gets a
new identifier and has to be paired again.

## Discovery

Every 3 s a PC sends one UDP datagram to the multicast group `239.255.76.67`, port `48610`, on each network interface with an IPv4
address. The time to live is 1, so it stays in the local network. The content is JSON in UTF-8, at most 512 bytes:

| Field | Type | Meaning |
|---|---|---|
| `app` | text | `lazy-control` |
| `version` | number | Version of this contract |
| `id` | text | Identifier of the PC |
| `name` | text | Computer name; on a phone the device name that its user set, or the model |
| `port` | number | TCP port that accepts connections |
| `kind` | text | `pc` or `phone`. Missing or another value means `pc` |

The address to connect to is the source address of the datagram. The receiver ignores an announcement with another `app`, a
`version` below 1, an `id` that is not 64 lower-case hexadecimal digits or a `port` outside 1 to 65535. It cleans `name` as described
for `hello`, lists at most 64 PCs, and removes one it has not heard for 10 s.

The announcement is not protected. It only says where to connect; the certificate decides who the other side is.

## Connections

The preferred TCP port is `48610`. When it is taken, the PC uses any free port and announces it.

Each connection uses TLS 1.2 or later, and both sides show their certificate. The usual checks of certificate authority and name do
not apply. Instead:

- The side that opens a connection to a known PC compares the certificate with the identifier it expects before it sends anything.
  With another certificate it closes the connection and tells the user that the PC must be paired again.
- The side that accepts a connection takes the purposes `session`, `data`, `files`, `screen`, `terminal` and `content` only from a certificate it has stored. A `data`,
  `files`, `screen`, `terminal` or `content` connection has to show the certificate of its session.

The first message in each direction is `hello`, and its purpose decides what follows. For every purpose the side that opened the connection sends it first.
TLS and `hello` have to finish within 10 s. A PC
keeps at most 16 connections open that have not come that far, and closes further ones.

| Purpose | Who may open it | Use |
|---|---|---|
| `pair` | Anyone, while the user has the pairing page open | One pairing |
| `session` | A paired PC | Mouse, keyboard and short messages |
| `data` | A paired PC with a running session | Clipboard content, pictures of apps and covers |
| `files` | A paired PC with a running session, while files are on at both PCs | Lists and content of files |
| `screen` | A paired PC with a running session, while one PC watches the other, see [Screens](#the-screen-connection) | Pictures of screens and windows |
| `terminal` | A paired PC with a running session, while one PC has a terminal open on the other, see [Terminal](#the-terminal-connection) | Input and output of terminals |
| `content` | A paired PC or phone with a running session, while a PC looks at the content of a phone, see [Content of a phone](#the-content-connection) | Lists and pictures from a phone |

The PC with the lower identifier opens the session as soon as it knows an address. The other one opens it after 3 s without a
session, in case a firewall blocks the first direction. The 3 s count from the moment when it has no session and knows an address. While the address stays the same,
the attempt after a failed one begins at the earliest 5 s after that one began. A PC may take the address of a PC that it hears nearby for the first time, or
again after it removed that PC from its list, as a new address, also when the address is stored. Two attempts to the same address then begin at least 1 s apart. The PC that opened the session also opens the `data` connection, with the same
`session` value. When the `session` or the `data` connection closes, the other one closes too, and so do `files`, `screen`, `terminal` and `content`.

The PC that opened the session also opens the `files` connection, with the same `session` value, once both PCs have version 2 or later and have sent
`filesOn` with 1. There is at most one. It closes with the session, and when one of the PCs turns files off. When it closes for another reason, the
session stays, and the same PC opens it again after 5 s.

Two PCs have one session. When a second one arrives, the one opened by the PC with the lower identifier stays. When both were opened
by the same PC, the newer one stays, because that PC has restarted.

## Messages

| Part | Size | Content |
|---|---|---|
| Length | 4 bytes, little-endian | Number of content bytes, without the length and the type |
| Type | 1 byte | See below |
| Content | as given | |

| Type | Name | Content | Largest size | Connection |
|---|---|---|---|---|
| 1 | `hello` | JSON | 1024 | all |
| 2 | `pairHash` | 32 bytes | 32 | `pair` |
| 3 | `pairNumber` | 32 bytes | 32 | `pair` |
| 4 | `pairConfirm` | empty | 0 | `pair` |
| 5 | `alive` | empty | 0 | `session` |
| 6 | `enter` | JSON | 256 | `session` |
| 7 | `enterReply` | 1 byte: 1 accepted, 0 refused | 1 | `session` |
| 8 | `leave` | empty | 0 | `session` |
| 9 | `report` | 1 byte report number, then the report | 9 | `session` |
| 10 | `edge` | 8 bytes, little-endian IEEE 754 double | 8 | `session` |
| 11 | `takeBack` | empty | 0 | `session` |
| 12 | `blocked` | 1 byte: 1 blocked, 0 free | 1 | `session` |
| 13 | `place` | 1 byte: edge number | 1 | `session` |
| 14 | `text` | UTF-8 | 1048576 | `data` |
| 15 | `picture` | PNG | 10485760 | `data` |
| 16 | `filesOn` | 1 byte: 1 on, 0 off | 1 | `session` |
| 17 | `offer` | JSON | 4096 | `session` |
| 18 | `offerState` | JSON | 128 | `session` |
| 19 | `list` | JSON | 256 | `files` |
| 20 | `items` | JSON | 262144 | `files` |
| 21 | `read` | 36 bytes, see below | 36 | `files` |
| 22 | `bytes` | Request number, then the content | 1048580 | `files` |
| 23 | `readFailed` | Request number, then 1 byte: the reason | 5 | `files` |
| 24 | `manageState` | JSON | 1024 | `session` |
| 25 | `manage` | JSON | 256 | `session` |
| 26 | `manageReply` | JSON | 128 | `session` |
| 27 | `controlState` | JSON | 128 | `session` |
| 28 | `write` | UTF-8, not empty | 15000 | `session` |
| 29 | `clipboardOn` | 1 byte: 1 takes the clipboard, 0 does not | 1 | `session` |
| 30 | `noticesOn` | 1 byte: 1 takes notifications, 0 does not | 1 | `session` |
| 31 | `notice` | JSON | 10240 | `session` |
| 32 | `noticeGone` | 4 bytes: number of the notification, 0 for all | 4 | `session` |
| 33 | `noticeAct` | JSON | 8192 | `session` |
| 34 | `noticeDone` | Request number, then 1 byte: the result | 5 | `session` |
| 35 | `playingOn` | 1 byte: 1 wants to know what plays, 0 does not | 1 | `session` |
| 36 | `playing` | JSON | 4096 | `session` |
| 37 | `playingAct` | JSON | 128 | `session` |
| 38 | `imageAsk` | 16 bytes: name of the picture | 16 | `session` |
| 39 | `image` | 16 bytes: name of the picture, then the PNG | 65536 | `data` |
| 40 | `share` | JSON | 2048 | `session` |
| 41 | `screenState` | JSON | 128 | `session` |
| 42 | `sourcesAsk` | 1 byte: 0 screens, 1 windows | 1 | `session` |
| 43 | `sources` | JSON | 32768 | `session` |
| 44 | `watch` | JSON | 256 | `session` |
| 45 | `watchState` | JSON | 256 | `session` |
| 46 | `watchEnd` | 4 bytes: number of the view | 4 | `session` |
| 47 | `frame` | Number of the view, number of the picture, 1 byte, then the picture | 4194304 | `screen` |
| 48 | `frameShown` | Number of the view, number of the picture | 8 | `screen` |
| 49 | `frameAsk` | 4 bytes: number of the view | 4 | `screen` |
| 50 | `point` | Number of the view, then the position | 8 | `session` |
| 51 | `terminalState` | JSON | 256 | `session` |
| 52 | `terminalOpen` | JSON | 128 | `session` |
| 53 | `terminalReply` | JSON | 128 | `session` |
| 54 | `terminalInput` | Number of the terminal, then 1 to 4096 bytes UTF-8 | 4100 | `terminal` |
| 55 | `terminalOutput` | Number of the terminal, then 1 to 16384 bytes | 16388 | `terminal` |
| 56 | `terminalTaken` | Number of the terminal, number of bytes | 8 | `terminal` |
| 57 | `terminalSize` | Number of the terminal, columns, rows, number of locks | 12 | `terminal` |
| 58 | `terminalClose` | 4 bytes: number of the terminal | 4 | `terminal` |
| 59 | `terminalEnded` | Number of the terminal, 1 byte: the reason, exit code | 9 | `terminal` |
| 60 | `contentState` | JSON | 4096 | `session` |
| 61 | `contentOn` | 4 bytes: number of the look at the content of the phone, 0 for none | 4 | `session` |
| 62 | `contentAsk` | JSON | 1024 | `content` |
| 63 | `contentPage` | JSON | 262144 | `content` |
| 64 | `contentFailed` | Request number, then 1 byte: the reason | 5 | `content` |
| 65 | `contentCancel` | 4 bytes: request number | 4 | `content` |
| 66 | `pictureAsk` | Request number, entry, 1 byte: the size | 9 | `content` |
| 67 | `pictureGiven` | Request number, then a JPEG | 2097156 | `content` |
| 68 | `contentChanged` | 1 byte: the area | 1 | `content` |
| 69 | `contentAct` | JSON | 16384 | `content` |
| 70 | `contentDone` | JSON | 256 | `content` |

The content of a type with a fixed size has exactly that size. A message over its largest size, a content that cannot be read, a value
outside its range, or a message on the wrong connection closes the connection. A
message with a type number above 70 and at most 65536 bytes is skipped, so a later version can add messages. A larger one, and type 0, close the connection.

In JSON, a sender writes a number as a number, not as text, and writes every field unless its row says that it may be missing. A receiver may treat a number written as text
as an invalid message. Unknown fields are ignored. Texts are valid Unicode: a sender replaces half of a surrogate pair before it compares paths, and a receiver may treat
it as an invalid message.

Edge numbers: 0 left, 1 top, 2 right, 3 bottom.

### `hello`

| Field | Type | Meaning |
|---|---|---|
| `version` | number | Version of this contract |
| `name` | text | Computer name; on a phone the device name that its user set, or the model. The receiver removes control characters and keeps at most 64 UTF-16 units, without cutting a surrogate pair. It may also remove spaces at both ends |
| `purpose` | text | `pair`, `session`, `data`, `files`, `screen`, `terminal` or `content`. A receiver closes the connection when it does not know the purpose |
| `session` | text | 32 lower-case hexadecimal digits, random for each session. Empty for `pair` |
| `kind` | text | `pc` or `phone`. Missing or another value means `pc` |
| `look` | number | Only for `content`: the number from [`contentOn`](#contenton), 1 to 2147483647. A `hello` for `content` without it closes the connection. For another purpose it is ignored |

The side that accepted the connection answers with the same `purpose`, `session` and, for `content`, `look`. It closes the connection instead when it does
not accept.

Both sides use the lower of the two versions. When they differ, the app names the PC that needs an update.
Types 24 to 26 go only to a PC with version 3 or later. Types 27 to 29 go only between a phone and a PC that both have version 4 or later. Types 30 to 39 go between any two apps that both have version 4 or later. Types 40 to 59 go only between two PCs that both have version 4 or later. Types 60 to 70 go only between a phone and a PC that both have version 4 or later. An app of version 4 that is older than one of the types 27 to 70 skips it when it has at most 65536 bytes. So does an app that has a later one of these types but not an earlier one: a phone that knows types 60 to 70 and not 40 to 59 skips 40 to 59.

`kind` in `hello` decides what the other side is, because `hello` comes over the encrypted connection. The one in the announcement is only for showing. The kind is
stored with the device and updated at each session.

## Pairing

The user opens the pairing page on both PCs and chooses the other PC on one of them. That PC opens the connection. The 60 s for the
whole exchange start when TLS is ready.

1. Both sides send `hello` with the purpose `pair`.
2. Each side draws 32 random bytes and sends their SHA-256 hash as `pairHash`.
3. After it has sent its own hash and received the other one, each side sends its bytes as `pairNumber`.
4. A side that receives bytes that do not match the hash, or a hash equal to its own, closes the connection. `pairHash`, `pairNumber`
   and `pairConfirm` come once each and in this order; anything else closes the connection.
5. Each side shows six digits. The input of the SHA-256 hash is: lower fingerprint, higher fingerprint, number of the PC with the
   lower fingerprint, number of the other PC, each as 32 raw bytes, not as hexadecimal text. The first 4 bytes of the hash, read as a big-endian number, modulo
   1,000,000 give the digits, with leading zeros.
6. When the user confirms, the side sends `pairConfirm`. Pairing is complete for a side that has confirmed and has received
   `pairConfirm`. It then stores the fingerprint of the other side. A user who cancels closes the connection.

- A PC handles one pairing at a time. When both users choose each other, the connection opened by the PC with the lower identifier
  stays. The other one does not count as failed.
- A pairing that a PC accepted counts as failed when `pairHash` arrived and pairing did not complete, for any reason. After 5 failed
  ones in a row the PC accepts none for 10 minutes. A completed one sets the count to 0.
- The link can break after only one side has stored the other. The user then pairs again. A stored PC may pair again at any time, and
  keeps its position and permissions. The exception is the permission to open a [terminal](#terminal): it goes off and the user has to give it again.

## Control

| Step | Controlling PC | Controlled PC |
|---|---|---|
| 1 | Sends `enter` with `edge` and `fraction` | Checks permission, places its pointer, answers `enterReply` |
| 2 | Sends `report` for each change | Plays it |
| 3 | | Sends `edge` with the position along the edge when the pointer is pushed over the edge it came from |
| 4 | Sends `leave` | Releases everything it still holds |

`enter` is JSON. `edge` is the edge number on the controlled PC where the pointer appears, or missing when it stays where it is.
`fraction` is always present. It is the position along that edge from 0 (top or left) to 1 and has no meaning without `edge`. Without `edge`, control ends
only by `leave`, `takeBack` or the end of the session. The fraction in the `edge` message has the same range.

Reports have the format of the Bluetooth mouse and keyboard: number 1 keyboard (8 bytes), 2 mouse (7 bytes), 3 media keys (2 bytes).
Another number or length closes the session. A
keyboard report names key positions, so the keyboard layout of the controlled PC decides the characters. A report gives the whole state of its keys or buttons, not a change. Bytes are counted from 0, behind the report number.

| Report | Byte | Content |
|---|---|---|
| 1 keyboard | 0 | Modifier keys that are held, one bit each: `01` left Ctrl, `02` left Shift, `04` left Alt, `08` left Windows key, `10` right Ctrl, `20` right Shift, `40` right Alt, `80` right Windows key |
| | 1 | 0. The receiver ignores it |
| | 2 to 7 | Up to 6 other keys that are held, one byte each, as usages of the HID page `07` (Keyboard/Keypad) below `e0`. 0 is an empty place |
| 2 mouse | 0 | Buttons that are held: `01` left, `02` right, `04` middle, `08` back, `10` forward. A sender leaves the other bits 0 |
| | 1 and 2 | Horizontal movement since the last report, signed 16 bits, little-endian, -32767 to 32767. Positive is right |
| | 3 and 4 | Vertical movement, in the same form. Positive is down |
| | 5 | Wheel, signed 8 bits, -127 to 127. One unit is one step of a wheel. Positive scrolls up |
| | 6 | Sideways wheel, signed 8 bits, -127 to 127. Positive scrolls right |
| 3 media keys | 0 and 1 | The one media key that is held, as a usage of the HID page `0c` (Consumer), 16 bits, little-endian. 0 when none is held |

All numbers with letters or in code marks here are hexadecimal. A change of buttons in a mouse report takes effect before the movement and the wheel of the same report. A sender does not use the error usages `01` to `03` of the keyboard page, because receivers treat them differently.
A PC plays these media keys: `cd` play or pause, `b5` next, `b6` previous, `b7` stop, `e2` mute, `e9` louder, `ea` quieter and `0223` home page of the browser. A receiver ignores a usage that it cannot play.

- Control ends at `leave`, at `takeBack` and at the end of the session, whatever the reason. The controlled PC then releases every key
  and button it still holds and ignores reports until it accepts the next `enter`.
- It refuses `enter` without permission, while another PC controls it, and while it controls a device itself. A PC
  that waits for `enterReply` counts as controlling. The exception: when two PCs wait for each other's reply, the PC with the higher
  identifier accepts, and the one with the lower identifier refuses. This exception does not apply to a [phone that wants to control a PC](#control-of-a-pc-by-a-phone).
- No `enterReply` within 800 ms counts as refused, and a later one is ignored. A `takeBack` that arrives before the reply also counts
  as refused. The controlling PC then sends `leave`.
- `takeBack` tells the controlling PC that the controlled PC ended control: its user moved the mouse, pressed
  `Ctrl+Alt+Q`, took the permission away, started to control a device or closed the app. Control ends for both sides.
- `blocked` tells it that Windows drops the input because an admin window or a secure screen is in front.
- Each side sends `alive` when it has sent nothing for 5 s, and closes the session when it has heard nothing for 15 s. During control
  these times are 250 ms and 1 s. They start for the controlling PC when it sends `enter`, and for the controlled PC when it accepts.
  Each side sends `alive` at that moment and counts from it. They end with control. A countdown uses the same times, see [Managing](#managing).

A PC sends `place` when its user puts the other PC at an edge. The content is the edge of the receiver where the sender sits: a user who
puts the other PC at the right edge sends 0, left. The receiver uses it only when it has no position for the sender and the edge is
free.

## Clipboard

`text` and `picture` carry what was copied. The sender leaves out content that an app marked as private, and sends only
to PCs whose user permission allows them to receive. The receiver takes it only from a PC that is allowed to send, and does not send
it on to any PC.

- `text` is UTF-8 and not empty. `picture` is a PNG with at least 1 and at most 64,000,000 pixels: width times height, as its header gives them. A sender leaves out content that is
  larger than this or than the largest size, and tells its user.
- A receiver that takes the content closes the connection when it breaks these rules. For a `picture` it checks at least the first 24 bytes: the PNG signature, the length 13 and the name `IHDR` of the
  first chunk, and width and height. A fault behind them does not close the connection. The receiver drops a picture that it cannot use.
- A receiver that ignores the content need not check it.
- Between a PC and a phone, [Clipboard with a phone](#clipboard-with-a-phone) applies as well.

## Files

One PC offers files, the other one asks for the list and then for pieces of the files. The PC that offers never sends content that was not asked for.
Both PCs can offer at the same time.

Each PC sends `filesOn` at the start of a session and when its user turns files on or off. Until it arrives, files count as off on the other PC.
A PC sends `offer` and `offerState` only while files are on at both. `filesOn` with 0 ends all offers between the two PCs on both sides, without
further messages.

### Offers

A PC sends an offer, also one that is repeated, only to a PC that its user allows to get files, because an offer carries a file name. A `copy` offer
also needs what the clipboard needs: the shared clipboard is on, the receiver may get the clipboard, and the content is neither marked as
private nor received from another PC. The receiver of a `copy` offer checks that it accepts files and the clipboard from the sender.

| Field of `offer` | Type | Meaning |
|---|---|---|
| `id` | text | 32 lower-case hexadecimal digits, random for each offer |
| `kind` | text | `send`, `copy`, `drag` or `shelf` |
| `count` | number | Files and folders that the user chose, 1 to 100,000. The files inside a folder do not count |
| `name` | text | Name of the first one, only for showing. It is cleaned like the name in `hello`, with at most 255 UTF-16 units. When nothing is left, the receiver shows `?` |
| `again` | true or false | For `send`: true when the sender has already received an `offerState` for this offer. For the other kinds: true when the offer was already sent in an earlier session |

| `kind` | What the receiver does | Open at once, for each PC | Ends when |
|---|---|---|---|
| `send` | Fetches the files at once | 100 | The receiver sends `done`, `failed`, `refused` or `cancelled`, or the sender sends `cancelled` or `gone` |
| `copy` | Puts them on its clipboard and fetches them on paste | 1, and earlier ones that are being pasted | Something else is copied. When a paste is running: no request has come for 60 s after that |
| `drag` | Starts a drag with them when it gets the pointer | 1, a newer one replaces it | The receiver sends `done`, `failed` or `cancelled`, the crossing is refused, or the button is released before the drag has started |
| `shelf` | Shows them and fetches them when its user wants them | 100 | Either side sends `cancelled`, or the sender sends `gone` |

`offerState` has the fields `id` and `state`:

| `state` | Sent by | Meaning |
|---|---|---|
| `accepted` | Receiver | A `send` offer is allowed. The receiver starts to fetch it |
| `refused` | Receiver | A `send` offer is not allowed or above the number of open offers |
| `paused`, `running` | Both | The user of the side that sends it paused the transfer, or lets it go on. A transfer runs when neither side has paused it |
| `done`, `failed` | Receiver | The transfer ended with all files, or without some of them |
| `cancelled` | Both | The user ended the offer |
| `replaced` | Sender | Something else was copied. The receiver takes the offer off its clipboard. A paste that is running goes on, and `gone` follows when the offer ends |
| `gone` | Sender | The offer has ended |

- From a PC that is not allowed to send files, the receiver ignores a `copy` or `drag` offer and answers a `send` offer with `refused`.
  It remembers a `shelf` offer without showing it, and shows it when its user allows that PC later in the session.
- A `shelf` or `copy` offer above the number of open offers is ignored without an answer.
- Every offer goes to one PC and has its own `id`. A state for an unknown offer is ignored.
- `cancelled` and `gone` end an offer of every kind. `done` and `failed` leave a `copy` or `shelf` offer open, so that it can be fetched again.
- For a `shelf` offer, `paused`, `running`, `done` and `failed` are about the fetch that runs. A receiver whose user cancels the fetch sends `failed`, because `cancelled` takes the
  offer off the shelf.
- When the permission is taken away, the side that takes it away ends the offers of that direction: the sender with `gone`, the receiver with
  `cancelled`.
- A cancel can cross the end of a `send` transfer. A receiver that can no longer stop, because it is moving the finished files to their place, goes on and sends `done` or `failed` as if no
  `cancelled` had come. The sender accepts one `done` or `failed` for an offer that it ended with its own `cancelled`, as long as the same session lasts, and shows that result in place of the
  cancel. It keeps the cancel when a `failed` comes after it has answered a request for that offer with `readFailed` 1 since the cancel, because the cancel itself made that transfer fail. The offer stays ended: the sender gives no more content for it and does not send it again. A receiver that stopped because of the `cancelled` sends no `done` or `failed`. When the session ends before the result arrives, the sender goes on showing the cancel.
- A PC that lets the pointer cross with dragged files finishes sending the `drag` offer before it sends `enter` or `edge`.
- When `filesOn` with 1 has gone both ways in a new session, a PC sends each offer that is still open again, with the same `id`. Then both sides send `paused` for the ones their own user paused.
  A new session starts with no pause from the other side. The receiver treats an earlier offer that has not arrived 5 s after that moment as `gone`.
- A `send` offer that was sent but never answered goes out with `again` false, because the first one may have been lost with the session.
- The receiver looks for the `id` first. When it knows a `send` offer that is still open, it answers `accepted` and goes on with the same transfer, whatever `again` says.
  A receiver remembers how an offer that it accepted ended, at least as long as it is among the last 1000 transfers that ended and at most until its app closes, and answers with that state again. It does not remember a refused offer and judges it anew.
- When the receiver does not know a `send` offer, `again` decides. With true, the receiver has been restarted since it answered, and it answers `cancelled`. With false, it treats
  the offer as a new one. When the answer was lost and the receiver has been restarted, files can therefore arrive a second time. This is accepted, because the alternative loses files.
- The receiver ignores a `copy` offer with `again` true that it does not know, so that an old copy does not come back.
- A repeated `shelf` offer gets no answer while it is open, and `cancelled` when it has ended. One that the receiver does not know is new, whatever `again` says.

### Requests

The receiver numbers its requests from 0 to 4294967295. A number is not used again while its request is open. Numbers in `read`, `bytes` and `readFailed` are
little-endian.

| Message | Content |
|---|---|
| `list` | `request`: number. `id`: the offer. `from`: number of the first item wanted |
| `items` | `request`. `items`: the items from there on. `more`: true when others follow |
| `read` | Request 4 bytes, `id` 16 bytes, item number 4 bytes, position in the file 8 bytes, length 4 bytes |
| `bytes` | Request 4 bytes, then exactly the length asked for |
| `readFailed` | Request 4 bytes, reason 1 byte: 1 the offer is gone, 2 the file changed, 3 the file cannot be read |

| Field of an item | Type | Meaning |
|---|---|---|
| `path` | text | Relative to what the user chose, with `/` between the parts. A folder comes before its content |
| `size` | number | Bytes. Missing for a folder |
| `modified` | number | Time of the last change, in milliseconds since 1970 in UTC. A source without such a time sends the time when the list was made |
| `zone` | number | 3 or 4 when Windows marked the file as coming from the internet or a restricted site. Otherwise missing |

- The 16 bytes of `id` in `read` are its pairs of hexadecimal digits in order.
- Item numbers start at 0. An offer has at most 100,000 items. `items` with `more` holds at least one item. When `from` is
  past the end, `items` is empty and `more` is false.
- The length in `read` is 1 to 1048576, and the piece lies inside the size from the list.
- A receiver has at most 32 requests and 8388608 bytes open. While one of the two PCs controls the other, it
  makes a new request only when at most 1048576 bytes are open with it. The sender checks only the first two numbers.
  The open bytes are the sum of the lengths in the open `read` requests. A `list` counts as 0 bytes.
- After `readFailed` 2 or 3 for a `read` the receiver of a `send` or `shelf` offer leaves that file out and fetches the others, and the transfer ends with `failed`. After `readFailed` 1 the transfer fails at once.
  When the connection closes, the receiver asks for the open pieces again on the next one. It may give the transfer up when the other side answers nothing on several connections in a row.
- `list` and `read` for an offer that is unknown, was made to another PC, or whose PC is no longer allowed to get files are answered with `readFailed` 1.
- Before each answer to `read` the sender compares the size and the time of the last change with the list. If they differ, it answers `readFailed` 2.
- Each side goes on reading messages while an answer waits to be sent.
- A request without an answer for 30 s counts as failed. It stays open, like one that is no longer wanted, until its answer arrives or the
  connection closes. The receiver ignores that answer.

These close the `files` connection: too many open requests or bytes, a `read` outside the file, of a folder or of an item that is not in the list, an answer to a request that is not
open, `bytes` with another length, more than 100,000 items, sizes that add up to more than 2^63 - 1, a `size` below 0, a `modified` outside 0 to
253402300799999, a `zone` other than 3 or 4, and a path that is not allowed. When the error belongs to an offer, that offer ends too: the side that
found it sends `gone` as the sender or `cancelled` as the receiver.

### Paths

A path is allowed when all of this is true. The sender leaves other files out and tells its user. The receiver checks the list before it writes or
passes on anything.

- It has 1 to 1024 characters, and each part has 1 to 255, counted in UTF-16 units.
- No part is `.` or `..`, ends with a dot or a space, or contains a control character or one of `\ : * ? " < > |`.
- No part is a reserved name of Windows. The name is what stands before the first dot, without spaces at its end: `CON`, `PRN`, `AUX`, `NUL`,
  `CONIN$`, `CONOUT$`, `COM` or `LPT` with one of `0` to `9`, `¹`, `²`, `³`.
- No two paths of one offer are the same when upper and lower case are ignored. Case is compared by simple upper-case mapping, except that U+0131 and U+017F stay as they are, without regard to language. Platforms can differ in letters that are new in Unicode; the receiver decides with its own table.
- What stands before the last `/` is the path of a folder that comes earlier in the list.

The sender leaves out symbolic links and junctions.

## Managing

One PC shows the battery and volume of the other one, sends it commands, and wakes it. The PC that carries out the commands is the managed PC. Both
PCs can manage each other. For a phone on either side, see [Managing and a phone](#managing-and-a-phone).

A PC whose switch is off counts as one that nobody may manage: it sends `allowed` false at the start of a session and when the switch is turned off, and answers
`manage` with `refused`. It sends no `manage`, ignores `manageReply`, and keeps the last `manageState` in memory without showing or storing it, so that the tile
is right as soon as the switch is turned on.

### `manageState`

The managed PC sends it at the start of a session, when the permission or the switch changes, and when a value
changes. It reads the values once a second while at least one PC that may manage it is connected, and sends them only when they differ from the last ones.

| Field | Type | Meaning |
|---|---|---|
| `allowed` | true or false | False when the receiver may not manage this PC. The other fields are then missing |
| `battery` | number | 0 to 100. Missing without a battery |
| `charging` | true or false | True on mains power. Missing without a battery |
| `volume` | number | 0 to 100, of the default output. Missing without an output |
| `muted` | true or false | Missing without an output |
| `canSleep` | true or false | False when the app cannot put this PC to sleep |
| `locked` | true or false | The PC is locked |
| `ringing` | true or false | The PC is ringing, whoever asked for it |
| `countdown` | text | `restart` or `shutDown` while a countdown runs, whoever started it. Otherwise missing |
| `wake` | list of text | Hardware addresses of the physical network adapters, also of those not connected now, at most 8, each as 12 lower-case hexadecimal digits |

### `manage`

| Field | Type | Meaning |
|---|---|---|
| `request` | number | 1 to 2147483647, a new one for each command of the session |
| `action` | text | See below |
| `value` | number | Only for `volume`: 0 to 100 |

| `action` | Effect |
|---|---|
| `volume` | Sets the volume and leaves mute as it is |
| `mute`, `unmute` | Sets mute |
| `ring` | Starts ringing. While the PC rings already, it is accepted and changes nothing |
| `stopRing` | Ends ringing, also when another PC asked for it |
| `lock`, `sleep` | At once |
| `restart`, `shutDown` | Starts the countdown of 30 s |
| `cancel` | Stops the countdown, and a `restart` or `shutDown` of the same PC that still waits. Only the PC that started it may do that |

### `manageReply`

| Field | Type | Meaning |
|---|---|---|
| `request` | number | From the command |
| `result` | text | See below |
| `reason` | text | Present with `refused` and `failed`, otherwise missing |

| `result` | Meaning |
|---|---|
| `accepted` | The command is allowed and starts. For `restart` and `shutDown`: the countdown runs |
| `ending` | The countdown has run out and the call into Windows follows. It comes after `accepted` |
| `refused` | Nothing was done |
| `failed` | The command did not have its effect. It can follow `accepted` |
| `cancelled` | The countdown ended without effect. It follows `accepted` |

| `reason` | Meaning |
|---|---|
| `notAllowed` | No permission, or `cancel` from a PC that did not start the countdown |
| `busy` | Another countdown runs, or there were too many commands |
| `unavailable` | No output, no way to sleep, no countdown to cancel, or an unknown action |
| `locked` | Not possible while the PC is locked |
| `stopped` | Windows, a program or the user stopped the restart or shutdown after the countdown, or it was given up because it took too long |
| `error` | Windows reported an error |

- `ending`, `cancelled` and a later `failed` carry the number of the `restart` or `shutDown`. `cancel` itself is answered with `accepted` or `refused` under its own number.
- An unknown `action` does not close the session, so that a later version can add one. A missing field or a value outside its range
  closes it, like every other invalid message.
- The managed PC checks the switch and the permission for each command, not only at the start.
- It carries out at most 20 commands per second from one PC.
- A `cancel` that stops something does not count, does not wait for earlier commands and may be answered before them. A `restart` that still waited gets `accepted` and then
  `cancelled`. A `cancel` for a countdown whose `ending` is sent is `refused` with `unavailable`.
- When the call into Windows cannot follow `ending` within 5 s, for example because the PC slept, the PC stays on and the reply is `failed`: with `stopped`, or with `error` when
  sending `ending` or ending control fails or does not finish.
- Without a reply within 5 s the managing PC shows that the command was not confirmed. It does not repeat it. The command may still take effect.

### Sign of life during a countdown

Without control a PC notices a lost connection only after 15 s, which is too late for a countdown of 30 s. During a countdown both PCs therefore use the times of
control: `alive` after 250 ms, end of the session after 1 s of silence. They start for the managing PC when it sends `restart` or `shutDown`, and for
the managed PC when it accepts. They end for each side with the first `refused`, `cancelled`, `failed` or `ending` that carries the number of that request, also when the
switch of the managing PC is off by then. Other replies and the end of control do not change them. A short network fault then
stops the countdown, which is the safe side.

### Rules

- Before `lock`, `sleep` and the call that follows `ending`, the managed PC ends control in both directions. It sends `takeBack` to a PC that controls it.
- When a countdown starts, the managed PC ends its own control of others at once, so that its user can reach *Cancel*.
- `accepted` is sent before the command is carried out. After `sleep` the session ends without a further message.
- `lock` on a PC that is locked already is accepted and changes nothing.
- The countdown also stops when the permission is taken away, when the switch on either PC is turned off and when the session with the PC that started it ends. A PC that
  turns its switch off first sends `cancel` for a countdown it started.
- Ringing lasts at most 30 s. It ends with the session of the PC that asked for it, and when that PC loses the permission.
- An address in `wake` that is all zeros or a group address, which has the lowest bit of its first byte set, closes the session.

### Waking

A sleeping PC has no session. The managing PC sends a UDP datagram to port 9 of the broadcast address of each of its IPv4 networks, for each stored address, three times
with 1 s between. It has 102 bytes: `ff` six times, then the hardware address 16 times. It is not protected.

The addresses come from the last `manageState`. A new list replaces the old one, an empty one keeps it. `allowed` false and removing the PC delete it.

## Notifications

A device shows the notifications of another one, dismisses them there and, where a notification offers it, replies. The device where a notification was made is the source, the one that shows it is the viewer.
Both devices can be both at the same time. This section, [What is playing](#what-is-playing) and [Pictures of apps and covers](#pictures-of-apps-and-covers) apply to two PCs and to a PC and a phone, from version 4 on.
Types 30 to 39 belong to them. No side sends one of these types to a device of a lower version.

Each side sends `noticesOn` at the start of each session and when the answer changes, also with 0. 1 means: the side that sends this message shows notifications of the side that receives it. Until it arrives, it counts as 0.
It carries no permission of the other direction.

The source sends `notice` only while the last `noticesOn` from the viewer is 1 and its own user allows the viewer to get its notifications. It checks both for each message.

### `notice`

One notification that appeared or changed. A `notice` with a known `id` replaces the whole earlier one.

| Field | Type | Meaning |
|---|---|---|
| `id` | number | 1 to 2147483647, chosen by the source. It stays the same while the notification changes, and stands for no other one in the same session |
| `app` | text | Name of the app, 1 to 64 UTF-16 units |
| `appId` | text | What the system of the source calls the app, 1 to 255 units. The viewer uses it for its rules per app and never as a path or a command |
| `title` | text | 1 to 200 units. Missing when there is none or it is held back |
| `text` | text | 1 to 1000 units. Missing when there is none or it is held back |
| `time` | number | When it was made, in milliseconds since 1970 in UTC, 0 to 253402300799999. Only for showing, because clocks differ |
| `quiet` | true or false | True when the viewer only lists it and does not announce it |
| `reply` | true or false | True when the viewer may send a reply to it now |
| `icon` | text | Name of the [picture](#pictures-of-apps-and-covers) of the app. Missing without one |

- The source cuts longer texts without splitting a surrogate pair. A longer text than allowed, or an empty one, is an invalid message. The largest size leaves room for a sender that writes every unit as `\uXXXX`.
- The viewer removes control characters from the texts, except line feed in `text`. A text that is empty after that counts as missing, and an empty `app` is shown as `?`. It shows the texts as plain text and follows no link by itself.
- `quiet` is true when the notification made no sound at the source, when it changed without asking for attention again, when the source is in *Do not disturb* and its user wants the viewers to be quiet then, and for one that the source has sent to this viewer before. After a new start of its app the source sends all that are present as quiet.

### `noticeGone`

The content is an `id` as a 4-byte little-endian number, 0 to 2147483647. The notification was dismissed, opened or taken back at the source, or may no longer be sent, and the viewer removes it. 0 means all notifications of the source.

- The source answers each `noticesOn` with 1 with `noticeGone` with 0. When its user allows the viewer, a `notice` for each notification that is present follows. It does the same when its user gives the permission later.
- When the user of the source takes the permission away, or its system takes away the access to notifications, the source sends `noticeGone` with 0. When the access comes back, it sends `noticeGone` with 0 again and then a `notice` with `quiet` true for each one that is present.
- An unknown `id` is ignored.
- When the session ends, the viewer keeps its list and marks it as not current. It sends no action for it. The `noticeGone` with 0 of the next session clears it.
- When the viewer sends `noticesOn` with 0, it clears its list and ignores what still arrives.

### `noticeAct`

| Field | Type | Meaning |
|---|---|---|
| `request` | number | 1 to 2147483647, a new one for each action of the session |
| `id` | number | 1 to 2147483647, from `notice` |
| `action` | text | `dismiss` or `reply` |
| `text` | text | Present only with `reply`: 1 to 1000 units. Its only control character (Unicode category Cc) is line feed. The viewer turns carriage return with line feed, and carriage return alone, into line feed, replaces a tab by a space, removes the others, and then cuts at 1000 units without splitting a surrogate pair. It sends nothing when no text is left |

The source answers each one with `noticeDone`: `request` as 4 bytes, little-endian, and 1 byte:

| Result | Meaning |
|---|---|
| 1 | Handed to the system or to the app. For a reply this does not say that the app sent it |
| 2 | Not allowed |
| 3 | Not possible: the notification is gone, takes no reply or is locked, the action is unknown, or too many came at once |

- The source checks for each action that its user allows the viewer to get notifications, that it sent this `id` to this viewer in this session, and that it has sent no `noticeGone` for it, or for all, since its last `notice` for this `id`. For `reply` it also checks the separate permission to reply, and that the last `notice` had `reply` true.
- After a `dismiss` with result 1 the source sends `noticeGone` once the notification is gone. The viewer hides it at once. It shows it again when the result is 2 or 3, and when no `noticeGone` for it has come 5 s after the `noticeAct`.
- The source carries out at most 10 actions per second from one viewer and answers further ones with 3.
- Without `noticeDone` within 5 s the viewer shows that the action was not confirmed. It never repeats a reply by itself, because the first one may have been sent.
- A user who only clears the list of the viewer sends nothing. The entries come back when they change or in the next session.

### What the source never sends

- Notifications of Lazy Control itself, and so none that it shows for another device. What came from one device goes to no other one.
- Ongoing ones, progress, the player of a media app, calls, the summary of a group whose members are sent, and those that the app marked as for this device only or as secret on the lock screen.
- Notifications of an app that the user of the source has hidden.
- The title and text of a notification in which the source, or its system, finds a one-time code. It sends the name of the app without `title` and `text`. The source cannot find every code.
- One that equals a notification that this viewer sent to the source in the last 60 s: the same title and the same text, as they would be sent. One without title and text is never compared. This stops a loop through another app that also carries notifications. A real one with the same title and text is not sent either during these 60 s.

The same app on both devices gives two notifications. Apart from the rule against loops they are not compared, and a rule per app hides one of them.

### Limits

- The source has at most 50 notifications at one viewer. For a further one it first sends `noticeGone` for the oldest. The viewer removes the oldest itself when a source does not keep to this.
- The source sends at most 10 `notice` and `noticeGone` per second to one viewer, and at most one `notice` per second for the same `id`. While one waits, only the newest state of each `id` is kept. A `noticeGone` replaces a waiting `notice`, and `noticeGone` with 0 replaces everything that waits.
- The viewer protects itself, whatever the source sends. For each device it announces at most 3 at the same time and at most 10 within 60 s, and puts the others only into its list. It joins what arrives and changes what it shows at most 4 times per second, always to the newest state.
- When more than 300 `notice` and `noticeGone` from one device arrive within 10 s, the viewer sends `noticesOn` with 0, clears the list and tells its user. It sends 1 again only after its user has turned the notifications of that device on again. A source that keeps to its 10 per second stays below that also when the connection stood still for the 15 s after which a session ends: 10 times 25 is 250.
- Showing a notification never takes the focus from what the user of the viewer does.
- While the viewer is locked, it shows at most the name of the app outside the lock, unless its user chose otherwise.

## What is playing

A device shows what plays on another one and controls it. The words source and viewer have the same meaning as above.

Each side sends `playingOn` at the start of each session and when the answer changes, also with 0. 1 means: the side that sends this message wants to know what plays on the side that receives it. A viewer may send 0 while it shows no player.
The source answers each `playingOn` with 1 with a `playing`, also when nothing plays, and sends a new one at each change until 0 arrives. When its user gives the permission or the access of its system comes back, it sends the state of the player. When one of them is taken away, it sends `off`.

### `playing`

| Field | Type | Meaning |
|---|---|---|
| `state` | text | `playing`, `paused`, `none`: nothing to control, or `off`: the user of the source does not allow this viewer, or the system of the source gives the app no access to the player. Another text counts as `none` |
| `app` | text | Name of the app, 1 to 64 UTF-16 units |
| `track` | number | 1 to 2147483647. Another number means another title |
| `title`, `artist` | text | 1 to 200 units each. Missing when unknown |
| `position` | number | Milliseconds from the start at the moment of sending, 0 to 2147483647. Missing when unknown |
| `length` | number | Milliseconds, 1 to 2147483647. Missing when unknown, endless, 0 or below |
| `speed` | number | Percent of the normal speed, 1 to 1000. Missing means 100. The source leaves out a speed of 0 or below. When the state is `playing` with such a speed, it leaves out `position` too, so that the viewer does not count |
| `can` | list of text | The actions that work now, see below. At most 16 entries of at most 32 units. Unknown ones are ignored |
| `cover` | text | Name of the [picture](#pictures-of-apps-and-covers) of the title. Missing without one |

- Only `playing` and `paused` have the other fields. `app`, `track` and `can` are then always present. With another state the viewer does not read them.
- Texts are cut, cleaned and checked like those of a `notice`.
- The source describes one player: the one that its system names first. An app that the user has hidden, and Lazy Control itself, are left out.
- While the state is `playing`, the viewer counts the position on from the moment of arrival. The source sends no message only because time passes. It sends one when the position jumps by more than 2 s.
- When the session ends, the viewer stops counting, marks the player as not current and offers no action, until the next `playing` arrives.
- The source sends at most 5 `playing` per second to one viewer, and always the last state. When more than 150 arrive from one device within 10 s, the viewer sends `playingOn` with 0 and tells its user, and sends 1 again only after its user has asked for it. A source that keeps to the 5 stays below that in the same way.

### `playingAct`

| Field | Type | Meaning |
|---|---|---|
| `action` | text | `play`, `pause`, `next`, `previous` or `seek` |
| `track` | number | Only with `seek`: the `track` that the viewer shows |
| `position` | number | Only with `seek`: the new position in milliseconds, 0 to 2147483647 |

- The viewer sends an action only while the last `can` holds it.
- The source checks the permission for each one. It ignores an action that is not allowed, unknown or not possible, a `seek` whose `track` is not the current one, and all above 10 per second from one viewer. A position behind the end is cut to the length.
- There is no reply. The next `playing` shows the effect. A viewer that sees none after 5 s shows the last state again.
- `play` works only while a player exists. No app is started.

## Pictures of apps and covers

`icon` in `notice` and `cover` in `playing` hold the name of a picture: the first 16 bytes of the SHA-256 hash of its PNG, as 32 lower-case hexadecimal digits. The viewer asks for a picture only when it does not have it.

- `imageAsk` holds the 16 bytes of the name. `image` holds these 16 bytes and then the PNG. It goes over the `data` connection, so that mouse and keyboard do not wait for it.
- A picture is a PNG of 1 to 128 pixels in width and height, and small enough for the largest size of `image`. A source makes a larger one smaller and leaves out one that does not fit. An opaque picture of 128 by 128 pixels with 24 bits per pixel always fits.
- The source gives a picture only when it named it to this viewer in this session and the permission still holds. Otherwise it does not answer. It answers at most 20 per second for one viewer.
- The viewer has at most 10 questions open. One without an answer after 10 s counts as failed, and the viewer shows its own sign in its place.
- An `image` closes the connection when its name is not the hash of its PNG, or when the first 24 bytes break the rule for a `picture` in [Clipboard](#clipboard) with 128 pixels as the limit. A fault behind them does not close it. The viewer drops a picture that it cannot use.
- The viewer ignores a valid `image` that it did not ask for.
- The viewer holds at most 64 pictures for each device, in memory only. For a further one, the picture that was not used for the longest time goes. It drops all of them when its user no longer takes notifications and players from that device or removes it.

## Older apps and types 30 to 39

These types came to version 4 after apps with that version existed. No case below closes a connection.

| Viewer | Source | What happens |
|---|---|---|
| New | Older app of version 4 | It skips `noticesOn` and `playingOn` and sends nothing. The viewer shows nothing |
| Older app of version 4 | New | The source never receives `noticesOn` or `playingOn` with 1, so it sends no content. The older app skips the `noticesOn` and `playingOn` of the source |
| New | Version 1 to 3 | Neither side sends one of these types |

A new app always sends `noticesOn` and `playingOn`, so a side that has received no `noticesOn` 5 s after the start of a session with a device of version 4 may tell its user that the other app needs an update. A phone still shows one such hint, not one for each missing message.
An app that has only one of the two parts sends the message of the other part with 0 and ignores the valid messages of that part.

## Shared folder

One PC can give another PC access to one folder. The files go through the file sharing of Windows (SMB), not through this connection. `share` tells the other PC whether it has access, and with which user name and password.
Both PCs can give each other access at the same time, each to its own folder.

### `share`

| Field | Type | Meaning |
|---|---|---|
| `state` | text | `ready`: the receiver has access, and all other fields are there. `off`: it has none. A sender then leaves the other fields out, and a receiver does not read them |
| `name` | text | Name of the folder to show, at most 64 UTF-16 units from the sender. Empty text is not valid. The receiver cleans it like the name in [`hello`](#hello) and shows `?` when nothing is left |
| `access` | text | `read`, or `change`: also create, change and delete |
| `user` | text | Name of the PC that has the folder, 1 to 15 characters from `A` to `Z`, `a` to `z`, `0` to `9`, `-` and `_`, then `\LazyControl-` and 8 lower-case hexadecimal digits |
| `password` | text | 1 to 127 characters from U+0020 to U+007E |

An example, with line breaks that are not sent:

```json
{
  "state": "ready",
  "name": "Lazy Control Shared",
  "access": "read",
  "user": "DESK\\LazyControl-0123abcd",
  "password": "aB3dEf-Gh4jKm-Np5qRs-Tu6vWx"
}
```

- The PC with the folder sends `ready` at the start of each session while the user gives the receiver access and the folder can be reached with this user name and password, or later in the session as soon as this is so. It sends `ready` again when a field changed, and `off` when the access ends. The last message counts.
- It sends nothing to a PC that has no access and had none in this session. It never tells one PC the user name or password of another one.
- A receiver that has received no `share` 5 s after the start of a session treats the state as `off`. A later `ready` counts.
- The name of the share is always `LazyControl`. The receiver connects to `\\<address>\LazyControl` with the address of the other side of the session. It takes no address, no name of a PC and no path from the message.
- The receiver connects only after its user has asked for it, and may then connect again by itself until the user ends that. `ready` alone opens nothing.
- A changed `access` alone needs no new connection.
- The end of a session is not `off`. The receiver may keep its connection to the folder for a while.
- A receiver that has no use for the message still checks it.
- `share` goes only between two PCs. A PC sends none to a phone and a phone sends none. A valid one from or to a phone is ignored.
- A PC sends at most one `share` per second to one PC, except `off`, which goes at once. While a `ready` waits, only the newest one is kept, and an `off` drops it.

An older app of version 4 skips `share`. A new receiver gets nothing from it and shows no folder after 5 s.

## Screens

One PC can show another PC one of its screens or windows, and be controlled in that picture. The *watched* PC sends the pictures, the *watching* PC shows them. A *view* is one screen or window that one PC watches. Both PCs can watch each other at the same time.
The design is in [the spec](../docs/superpowers/specs/2026-12-29-screen-view-design.md).

The watched PC shows its user for the whole time of a view who is watching, with a way to stop it. When it cannot show that, it ends the view with `failed`. What sections 2, 6 and 7 of the spec say about this sign, about the checks for a single window and about safety belongs to this contract.

These messages go only between two PCs. One from or to a phone is ignored when it is valid.

All numbers in binary messages are unsigned and little-endian. The number of a view and the number of a picture have 4 bytes and start at 1. 0 is not valid.

### The `screen` connection

- There is at most one for each session. It carries the pictures of all views in both directions. Mouse, keyboard and all other messages stay on `session`, so they never wait behind a picture.
- A view is accepted when `watchState` answers its `watch` with `live` or `paused`. While there is an accepted view and no `screen` connection, the PC that opened the session opens one, with the same `session` value.
- The other PC takes it only while there is an accepted view. The answer and the new connection can arrive in either order, so it waits up to 5 s for the answer before it refuses the connection.
- A new `screen` connection of the same session replaces the old one, which the other PC closes. The old one may be broken without its knowledge.
- A message that is not allowed on `screen` closes only this connection. The session stays.
- The PC that opened it closes it 5 s after the last view has ended, unless a new one was accepted by then. It closes with the session.
- When it closes for another reason, the session stays and the views stay, but no picture goes out, and the watching PC ends control in a picture. While there is an accepted view, the same PC opens it again after 5 s. The first picture of each live view then stands alone.
- After three failed attempts in a row that PC ends all views: it sends `watchEnd` for each view in which it watches, and `watchState` with `ended` and `failed` for each view in which it is watched. A connection that stayed open for 10 s sets the count back to 0. One that closed earlier counts as a failed attempt, unless it closed because no view was left or a new one replaced it.

### `screenState`

| Field | Type | Meaning |
|---|---|---|
| `state` | text | `off`: sharing is off, the receiver has no permission, or the user of the watched PC stopped it. `locked`: allowed, but the PC is locked. `ready`: the receiver may ask. Another value counts as `off` |

- Each PC sends it at the start of each session and again when the value for this receiver changes. Until it arrives, it counts as `off`.
- The watching PC sends `sourcesAsk` and `watch` only while the last state is `ready`. `watchEnd`, `frameShown` and `frameAsk` go also in other states.
- The watched PC checks its switch, the permission and the lock again for each `sourcesAsk` and `watch`, because the state can change while they are on the way.
- With `off` all views of this watching PC end, each with a `watchState` of its own. With `locked` they pause.

### `sourcesAsk` and `sources`

`sourcesAsk` is one byte: 0 asks for the screens, 1 for the windows. The watching PC sends the next one after the answer, or 5 s after the last one when no answer has come. The watched PC answers each one with `sources`:

| Field | Type | Meaning |
|---|---|---|
| `kind` | text | `screens` or `windows`, as asked |
| `items` | list | At most 16 screens or 64 windows. Empty when there is none, and when the watching PC may not ask at this moment |

A `sources` that was not asked for is ignored.

Each entry of `items`:

| Field | Type | Meaning |
|---|---|---|
| `id` | number | 1 to 4294967295, random. Each one is only once in the list |
| `name` | text | Name of the screen or title of the window, at most 64 UTF-16 units from the sender. The receiver cleans it like the name in [`hello`](#hello), shows `?` when nothing is left, and shows it as plain text |
| `width`, `height` | number | Size in pixels, 1 to 65535 |

- A screen or window keeps its `id` for the whole session, also in later lists. An `id` is not used for another one in the same session.
- The list holds titles of windows, so it goes out only as an answer.

### `watch`

| Field | Type | Meaning |
|---|---|---|
| `view` | number | Number of the new view, 1 to 4294967295. The watching PC counts its views up in each session |
| `source` | number | `id` of a screen or window, 1 to 4294967295 |
| `width`, `height` | number | Largest picture that the watching PC wants: 320 to 3840 and 240 to 2160 |
| `rate` | number | Most pictures per second, 1 to 60 |
| `bits` | number | Highest bit rate in kbit/s, 1000 to 40000 |
| `restore` | true or false | True only after the user of the watching PC chose to restore a minimized window. Missing means false |

- A `view` that is not higher than the one of the last `watch` in this direction and session closes the connection.
- The watched PC answers each `watch` with `watchState`. When none has come after 10 s, the watching PC sends `watchEnd` and treats the view as `failed`.
- It restores a minimized window only when `restore` is true and the watching PC also has the permission for mouse and keyboard.
- To change the size, rate or bit rate, the watching PC ends the view and starts a new one.

### `watchState`

| Field | Type | Meaning |
|---|---|---|
| `view` | number | Number of the view |
| `state` | text | `live`, `paused` or `ended`. Another value counts as `ended` with the reason `failed`, and the watching PC then also sends `watchEnd` |
| `width`, `height` | number | Only with `live`: size of the picture, 1 to 3840 and 1 to 2160 |
| `software` | true or false | Only with `live`: true when no hardware compresses the pictures |
| `reason` | text | Only with `paused` and `ended`, see below. An unknown or missing one counts as `failed` |

| Reason | Sent with | Meaning |
|---|---|---|
| `locked` | `paused` | The watched PC is locked |
| `minimized` | `paused` | The window is minimized |
| `closed` | `ended` | The window or screen is gone, or no entry has this `id` |
| `refused` | `ended` | Sharing is off, or the watching PC has no permission |
| `stopped` | `ended` | The user of the watched PC stopped it. The watched PC takes no view from this PC until its user allows it again |
| `busy` | `ended` | The watched PC has as many views as it takes. It takes at most 4 from all PCs together, and paused ones count |
| `failed` | `ended` | The capture or the compression does not work |

- `live` comes again when the size of the picture changes. The next picture then stands alone.
- While a view is paused, the watched PC sends no picture of it. The view goes on with `live`, and the next picture stands alone.
- `ended` is the last message about a view. It needs no answer, and a `watchEnd` that comes after it is ignored.
- A receiver does not read fields that do not belong to the state.

### `watchEnd`

The number of the view. The watching PC ends the view. The watched PC sends no more pictures of it and does not answer.

### `frame`

| Bytes | Content |
|---|---|
| 0 to 3 | Number of the view |
| 4 to 7 | Number of the picture, counted up in each view |
| 8 | 1: the picture stands alone, 0: it needs earlier ones |
| 9 and later | H.264 with start codes (Annex B), 8 bit, 4:2:0, Constrained Baseline, Main or High profile, level 5.1 or lower, at least 1 byte. A picture that stands alone begins with its parameter sets |

- The first picture of a view stands alone. A picture depends only on earlier ones, never on later ones.
- A number of a picture that is not higher than the last one of the view, or another value in byte 8, closes the connection.
- `session` and `screen` are separate, so a `frame` can overtake `live`. The watching PC takes pictures of a view from its `watch` on. The size that counts for showing is the one in the video, after its cropping. When that size, or the one in `live`, is larger than `width` or `height` of the `watch`, the watching PC sends `watchEnd` and treats the view as `failed`.
- The content goes only to a decoder that runs in a process apart from the app.

### `frameShown` and `frameAsk`

The watching PC sends both only for a view of which a `frame` has arrived over the present `screen` connection.

`frameShown` has the number of the view and the number of the picture, 4 bytes each. The watching PC sends it after it has shown the picture, and also after it has dropped it, for example because of a fault in decoding or a pause. So each picture is reported in the end. It counts for all earlier ones too, so it may leave some out. A number above the last picture that was sent closes the connection. One that is not higher than the last `frameShown` of the view is ignored.

The watched PC compresses a new picture only while fewer than 3 pictures of the view are on the way. A picture is on the way until a `frameShown` for it or a later one has arrived. The count goes back to 0 only with a new `screen` connection. The number of the picture goes on counting then too.

`frameAsk` has the number of the view. The watching PC sends it after a fault in decoding. The next picture then stands alone. The watched PC sends at most one such picture per second for each view. A request that comes earlier waits for the rest of that second.

### `point`

The number of the view, 4 bytes, then two numbers of 2 bytes: the position in the picture from the left and from the top. 0 is the first pixel, 65535 the last one.

- Control in a picture begins with `enter` without `edge`, and all rules of [Control](#control) apply. After `enterReply` with 1 the watching PC sends one `point` before any `report`, also when the user began with a key. This `point` tells the watched PC which view is controlled, until the end of this control. When it names a view that is paused or has ended, the watched PC plays no `report` of this control and sends `takeBack`. A control without `point` is the usual one, without a picture.
- `point` goes at most 125 times a second, and always before a button. Buttons and the wheel go as mouse reports without movement, keys as keyboard reports.
- The watched PC takes `point` only from the PC that controls it, and only for a live view of that PC. Another one, also one for a second view during the same control, is ignored when it is valid.
- Crossing an edge is off during this control: the watched PC sends no `edge`.
- The watching PC ends this control when its window loses the focus, when the view is paused or has ended, when it sends `watchEnd`, and when the `screen` connection closes. It releases every key and button that it holds there, then sends `leave`.
- When the watched PC pauses or ends the controlled view, it does not wait for that. It releases every key and button itself and sends `takeBack`.
- For a single window the watched PC brings the window to the front when control starts. Before each press of a button or key, each step of the wheel and each repeat of a held key it checks that the target is the watched window, a window that it owns directly or through others, or a Windows menu or combo box list of the thread of the watched window. A press that fails is dropped, and that key or button counts as not pressed until the watching PC has released it. A held key is released when the check fails at a repeat.

### Views that have ended

A message for a view that has ended is ignored, because it can have been on the way. One for a number above the highest `view` of that direction in this session closes the connection. `watchState` and `frame` are about views of the receiver, all other messages about views of the sender.

### Older apps and types 41 to 50

An older app of version 4 skips `screenState` and never sends it. A new app therefore sends it none of the other types. When no `screenState` has come 5 s after the start of a session with a PC of version 4, the app may say that the other PC needs an update.

## Terminal

One PC can open a terminal on another PC and type commands there. The *host* is the PC on which the shell runs, the *viewer* the PC on which the user types. A PC can be both at the same time, also towards the same PC.
The design is in [the spec](../docs/superpowers/specs/2026-12-29-terminal-design.md). What its section 2 says about the permission, the sign that the user of the host sees, the record, the lock, elevation and company PCs belongs to this contract.

These messages go only between two PCs. One from or to a phone is ignored when it is valid.

All numbers in binary messages are unsigned and little-endian. The number of a terminal has 4 bytes and is 1 to 2147483647. Both PCs may use the same number for their own terminals: the type of a message says whether its sender is the viewer or the host.

### The `terminal` connection

- There is at most one for each session. It carries input and output of all terminals in both directions. Mouse, keyboard and all other messages stay on `session`, so they never wait behind output.
- A terminal is accepted when `terminalReply` answers its `terminalOpen` with `accepted`. While there is an accepted terminal and no `terminal` connection, the PC that opened the session opens one, with the same `session` value. When an attempt fails, the next one begins at the earliest 5 s after that one began, and only while a terminal is accepted and not given up.
- The other PC takes it only while there is an accepted terminal. The reply and the new connection can arrive in either order, so it waits up to 5 s for the reply before it refuses the connection.
- The shell of a terminal starts on this connection, at the first [`terminalSize`](#terminalsize). The terminal then belongs to this connection. When the connection closes, for whatever reason, all terminals that belong to it end on both sides, without a further message. It is not opened again for them.
- A terminal that is accepted and has not started does not end with the connection. It starts on the next one. When the session ends, every terminal ends on both sides, started or not.
- A new `terminal` connection of the same session replaces the old one, which the other PC closes. The old one may be broken without its knowledge. Once the new one stands, neither side processes anything more from the old one.
- A message that is invalid, or not allowed on `terminal`, closes only this connection. The session stays.
- The PC that opened it closes it 5 s after the last terminal has ended, unless a new one was accepted by then. It closes with the session.

### `terminalState`

| Field | Type | Meaning |
|---|---|---|
| `state` | text | `ready`: the receiver may send `terminalOpen`. `locked`: allowed, but the host is locked. `prevented`: the user of the host allows it, but the host cannot offer a terminal now. `off`: the switch is off, the receiver has no permission, or the user of the host stopped it. Another value counts as `off` |
| `locks` | number | Only with `ready` and `locked`: 0 to 2147483647. The host begins with 0 in each session and adds 1 each time it is locked, see [Lock](#lock) |
| `shells` | list of text | Only with `ready`: the shells that the host offers, first choice first. 1 to 8 names, each with 1 to 16 characters from `a` to `z`, `0` to `9` and `-`. Known names are `powershell`, `pwsh` and `cmd`. The viewer does not offer another one, and a repeated one counts once |

- Each PC sends it at the start of each session with a PC of version 4 or later, and again when a value for this receiver changes, `locks` included. Until it arrives, it counts as `off`.
- It gives no reason for `prevented`. The host shows the reason to its own user.
- `off` and `prevented` end all terminals of this viewer on this host, started or not, on both sides. The message itself is the end: the host sends no `terminalEnded` for them. With `locked` they pause.
- The viewer does not read a field that does not belong to the state.

### `terminalOpen`

| Field | Type | Meaning |
|---|---|---|
| `terminal` | number | Number of the new terminal, 1 to 2147483647. The viewer counts its terminals up in each session |
| `shell` | text | One name from `shells`, with the same characters |

- A `terminal` that is not higher than the one of the last `terminalOpen` in this direction and session closes the connection.
- The viewer sends it only while the last state is `ready`. The host checks everything again, because the state can change while the message is on the way.
- The message names a shell and nothing else. Path, arguments and start folder come from the host.

### `terminalReply`

| Field | Type | Meaning |
|---|---|---|
| `terminal` | number | From `terminalOpen` |
| `result` | text | `accepted` or `refused`. Another value counts as `refused` |
| `reason` | text | Only with `refused`, see below. An unknown or missing one counts as `unavailable` |

| Reason | Meaning |
|---|---|
| `notAllowed` | The state is `off` or `prevented` |
| `locked` | The host is locked |
| `busy` | The host has as many terminals as it takes, or too many requests came. It takes at most 4 terminals from all PCs together, and from one PC at most 4 new ones in 10 s and 60 in an hour |
| `unavailable` | The host does not have this shell |
| `noRecord` | The host cannot write the beginning of the terminal to its record |

- The host answers each `terminalOpen`. When no answer has come after 5 s, the viewer treats the terminal as refused.
- When `accepted` comes later than that, the viewer sends `terminalClose` instead of the first `terminalSize`: at once when a `terminal` connection stands, otherwise when the host opens one. The viewer opens none only for this. Without a connection the host gives the terminal up after its 10 s.
- A `terminalReply` for a number that waits for no answer is ignored, apart from that late `accepted`.

### `terminalSize`

| Bytes | Content |
|---|---|
| 0 to 3 | Number of the terminal |
| 4 and 5 | Columns, 20 to 500 |
| 6 and 7 | Rows, 5 to 200 |
| 8 to 11 | `locks` from the last `terminalState`, 0 to 2147483647 |

- `terminalSize` starts a terminal, opens its input after a lock and changes its size. The viewer sends it only while the last state is `ready`:
  - for a terminal that was just accepted, as soon as a `terminal` connection stands
  - on a new `terminal` connection, for every accepted terminal of which neither output nor an end has arrived
  - when `terminalState` brings a higher `locks` with `ready`, for every terminal that has not ended, started or not, also when the size is the same
  - when the size changes
- The host compares `locks` with its own number. A lower one was sent before a lock: the host ignores the message. It also ignores each one that arrives while it is locked. A higher one closes the connection. `terminalLock` in the samples shows this.
- At the first `terminalSize` that counts, the host checks everything again and starts the shell with this size. When something other than the lock is missing, it starts none and sends `terminalEnded` with reason 3. No shell starts while the host is locked.
- When the shell has not started 10 s after `accepted`, the host gives the terminal up and, if the connection stands, sends `terminalEnded` with reason 3. When neither output nor an end has come 15 s after `accepted`, the viewer gives it up and, if the connection stands, sends `terminalClose`. Both times stop during a lock and begin anew with the next `ready`.
- The host answers a `terminalSize` for a terminal that has ended, was refused or was given up with `terminalEnded` with reason 3, so the viewer learns of an end that was lost with an earlier connection. This comes before the rules about `locks`. It answers at most once for each terminal on each connection, and not while the own `terminalEnded` of that terminal still waits or after it was sent on this connection. A viewer that knows the end already ignores the answer.
- The host uses at most 10 changes of the size per second for each terminal, always the last one. One that starts a terminal or opens its input always counts.

### `terminalInput`

The number of the terminal, then 1 to 4096 bytes: what the user typed or pasted, and the answers of the terminal to questions in the output. The bytes are valid UTF-8 by themselves.

- The viewer divides a longer text only between two characters (code points of Unicode), never within one. Each message except the last one holds as many whole characters as fit. A letter and an accent that is a character of its own may come in two messages. `terminalPaste` in the samples shows it.
- The viewer pastes at most 65536 bytes at once. It sends control characters as they are, such as `03` for Ctrl+C.
- The viewer sends input for a terminal only after a `terminalSize` with the present `locks` on the present connection. It need not wait for output.
- The host drops input for a terminal that arrives before a `terminalSize` that counts, and input that arrives during a lock. Dropped input does not count for any limit, and nothing else happens.
- After that `terminalSize`, input waits until the shell takes it, also while the shell is still starting. When more than 262144 bytes wait for one terminal, the host ends it with reason 5.

### `terminalOutput` and `terminalTaken`

`terminalOutput` has the number of the terminal, then 1 to 16384 bytes as the shell gives them. They can end within a character or a sequence, and need not be valid UTF-8. The viewer puts them together, and treats them as untrusted.

`terminalTaken` has the number of the terminal, then 4 bytes: how many bytes of output the viewer has processed since its last `terminalTaken` for this terminal, 1 to 262144. The viewer sends it after every 32768 bytes, and for the rest 100 ms after the last output.

- Bytes that were sent and not yet reported are *waiting*. Only the bytes of the output count, not the number in front of them. Each terminal has its own count.
- The window is 262144 bytes, and 65536 while one of the two PCs controls the other. The host sends at most the window minus the waiting bytes. When the window shrinks, it sends nothing until less than the new window waits.
- The viewer closes the connection when more than 262144 bytes wait. It does not check the smaller window, because the start of control can cross the output.
- A `terminalTaken` for more bytes than wait closes the connection.
- The host sends at most 2097152 bytes of output per second for all its terminals together, and 524288 while one of the two PCs controls the other.
- `terminalFlow` in the samples shows the count.

### `terminalClose`

The number of the terminal. The viewer ends the terminal. The host ends the shell and what runs in it, and answers with `terminalEnded` with reason 2.

### `terminalEnded`

| Bytes | Content |
|---|---|
| 0 to 3 | Number of the terminal |
| 4 | Reason |
| 5 to 8 | Exit code of the shell. The receiver reads it only with reason 1, the sender writes 0 with the others |

| Reason | Meaning |
|---|---|
| 1 | The shell ended by itself |
| 2 | The viewer closed the terminal |
| 3 | The host ended this terminal or did not start it, for example because a policy now forbids this shell. Another value than those in this table counts as 3 |
| 4 | The shell could not be started |
| 5 | Too much input waited |

- It is the last message of the host about a terminal and needs no answer.
- It keeps its place behind the output of its terminal. With reason 1 all output goes out first, within the window. With the others the host drops output that it has not sent.

### Order

Each side sends waiting `terminalInput`, `terminalSize`, `terminalTaken` and `terminalClose` before waiting `terminalOutput`, and hands the network at most 65536 bytes of output at a time. So Ctrl+C does not wait long when both PCs are host for each other. Among themselves the messages about one terminal keep their order.

### Lock

- When the host is locked, it first stops writing to the shells, adds 1 to `locks`, discards the input that waits and sends `locked`. It drops input that still arrives and holds the output back.
- While the last state is `locked`, the viewer sends no `terminalInput` and no `terminalSize`. `terminalTaken` and `terminalClose` go also then.
- After unlocking the host sends `ready` with the same `locks`. Output goes on at once, input of a terminal only after a `terminalSize` with this number. So what was typed before a lock does not reach the shell after it, however short the lock was.
- A host that is unlocked before `locked` has gone out may send only the `ready` with the new number. The viewer treats a higher `locks` as a lock, whether or not it saw `locked`. At `locked` and at a higher `locks` it discards all input that it has not yet handed to the connection, the rest of a paste included, and does not send it later.

### Terminals that have ended

A message for a terminal that has ended, was refused or was given up is ignored, because it can have been on the way. Only `terminalSize` gets an [answer](#terminalsize). A message on `terminal` for a number above the highest `terminal` of that direction in this session closes that connection. `terminalReply`, `terminalOutput` and `terminalEnded` are about terminals of the receiver, all other messages about terminals of the sender.

### Older apps and types 51 to 59

An older app of version 4 skips `terminalState` and never sends it. A new app therefore sends it none of the other types and opens no `terminal` connection to it. When no `terminalState` has come 5 s after the start of a session with a PC of version 4, the app may say that the other PC needs an update.

An app that does not know the purpose `terminal` closes a connection whose `hello` has it, without an answer, and keeps the session. The PC and Android apps from before these types do this. They never meet it, because a new app opens the connection only for an accepted terminal, so version 4 is enough.

## Phones

A phone follows this contract like a PC: discovery, pairing, sessions and files are the same, and "PC" above includes it. These rules limit what goes to and comes from a phone:

- Neither side sends the other one `place`, `share`, one of the types 41 to 59 or an offer of the kind `copy` or `drag`.
- A PC sends `enter` and `write` only as [Control of a phone](#control-of-a-phone) allows, a phone only as [Control of a PC by a phone](#control-of-a-pc-by-a-phone) allows.
- `text` and `picture` go both ways as [Clipboard with a phone](#clipboard-with-a-phone) allows, and the messages about managing as [Managing and a phone](#managing-and-a-phone) allows.
- [Notifications](#notifications), [what is playing](#what-is-playing) and their pictures go both ways without further limits, also while a PC controls the phone.
- Types 60 to 70 and the `content` connection exist only between a phone and a PC, see [Content of a phone](#content-of-a-phone).
- A PC of version 2 or 3 takes a phone for a PC and may send what is forbidden here. A phone answers `enter` from such a PC with 0, and ignores `leave` and `report`
  from it, and `text` and `picture` too. From a PC of any version it ignores `place` and those offers. The connection stays open.
- A PC of version 4 ignores `place` and those offers from a phone, whose content is not used and need not be checked. It also ignores a valid `write` from a PC, but an invalid one closes the connection.
- A phone may end the session and stop listening when its app is not in use. That is not an error.

The system can suspend or close the app of a phone at any time. For offers this means:

- **Suspended.** The PC ends the session after 15 s of silence. Open offers stay open on both sides without a time limit, and an open transfer waits. In the next session
  each side repeats its offers with the same `id`, and the receiver goes on with the pieces that are missing. The app has to keep the offers and their state in memory for this.
- **Closed.** The app has lost its offers and counts as restarted. It answers a repeated `send` offer with `again` true with `cancelled`, and takes one with `again` false and
  every `shelf` offer as new. It does not repeat its own offers, so the PC treats them as `gone` 5 s after `filesOn` has gone both ways in the next session.
- The PC may still hold the old session when the phone comes back. When the PC has the lower identifier and opened that session, it closes a new one from the phone until the old one
  has ended. The phone then tries again.

### Clipboard with a phone

Each side tells the other one with `clipboardOn` whether it takes clipboard content from it. 1 means: the side that sends this message takes `text` and `picture` from the side that receives it.

- Both sides send it at the start of each session, and again when the answer changes. Until it arrives, it counts as 0. It carries no permission of the other direction.
- A PC sends 1 while its shared clipboard is on and its user accepts the clipboard of that phone. A phone sends 1 while its user accepts the clipboard of that PC.
- A side sends `text` or `picture` only while the last `clipboardOn` from the other side is 1 and its own user allows the other side to get the clipboard. When the other side sends 0, or the user takes the permission away, the side drops content that still waits to be sent.
- The receiver checks its own permission for each content and ignores what it does not accept. Content that crosses a 0 is not an error.
- A PC sends what is copied, as to another PC. A phone may send only when its user asks for it, because the system of a phone can keep an app from reading the clipboard at other times.
- Content that an app marked as private in the way of its system is not sent, also when the user asks for it.
- Received content is not sent to any device, also not back. A phone marks what it puts on its clipboard, so that it knows it again.
- A phone may hold received content in memory until it can put it on its clipboard, but only the newest. When its clipboard cannot hold the content, the phone drops it and tells its user. The connection stays open.
- The sender does not learn what became of the content. It may say that it was sent, not that it arrived on the clipboard.
- A phone sends no clipboard content while a PC controls it. It goes on taking content.
- `clipboardOn` between two PCs is ignored.

### Managing and a phone

**The phone manages the PC.** The section [Managing](#managing) applies, with the phone as the managing PC.

- A phone has no switch for managing. It counts as on.
- The phone sends `manage` only while the last `manageState` of the PC has `allowed` true.
- The times for a countdown apply to the phone too. When its system suspends the app during a countdown, the session ends and the PC stays on.
- The phone does not wake a PC. It ignores `wake` and does not store it.

**The PC sees the battery of the phone and lets it ring.** Nothing else of a phone is managed.

- The phone sends `manageState` at the start of a session with a PC of version 3 or later. To a PC of version 4 or later `allowed` is true while the user of the phone allows this for that PC. To a PC of version 3 it is always false, because that PC would offer commands that a phone does not have.
- With `allowed` true the phone sends `battery` and `charging`, both missing when it cannot read them, and `ringing`. `canSleep` and `locked` are always false and `wake` is empty, because these fields may not be missing. `volume`, `muted` and `countdown` are missing.
- The PC shows nothing about `locked`: false does not mean that the phone is unlocked. [`controlState`](#control-of-a-phone) tells that.
- The phone sends a new state when its user gives or takes away the permission, and when one of the values changes. Changed values go out at most once a second, a changed permission at once. It need not read the battery every second.
- The switch for managing on the PC applies to phones too. While it is off, the PC sends the phone no `manage` and shows neither its battery nor its ringing. As between PCs, it keeps the last `manageState` in memory.
- The PC sends only `ring` and `stopRing`, and only while the last `manageState` of the phone has `allowed` true. The phone answers another action with `refused` and `unavailable`, and every action without permission with `refused` and `notAllowed`.
- The phone carries out at most 20 commands per second from one PC and answers further ones with `refused` and `busy`.
- The phone answers `ring` with `refused` and `unavailable` when it cannot be heard or may not ring now, for example during a call or while its user has silenced everything.
- The other rules for ringing are those of [Rules](#rules): at most 30 s, and the end of the session or of the permission ends it. The user of the phone can stop it there too.
- `ring` and `stopRing` work also while a PC controls the phone.

### Older apps of version 4

These rules came to version 4 after apps with that version existed. No case below closes a connection.

| App | What it does |
|---|---|
| PC without type 29 | Skips `clipboardOn` and sends none. Sends a phone no `text` or `picture` and ignores those that a phone sends. Sends a phone `manageState` with `allowed` false, ignores its `manage` without an answer, and shows nothing of its `manageState` |
| Phone without type 29 | Skips `clipboardOn` and sends none. Ignores `text` and `picture`. Sends `manageState` with `allowed` false, answers `manage` with `refused` and `notAllowed`, and ignores the `manageState` of the PC |

A newer app needs no special case for them. It sends `text`, `picture` and `manage` only after a message that an older app never sends, and an older app reads or skips `clipboardOn` and `manageState`.
In a session between a phone and a PC that both have version 4 or later, a side that has received no `clipboardOn` after 5 s may tell its user that the other app needs an update. Two PCs never do this.

The same holds for [Control of a PC by a phone](#control-of-a-pc-by-a-phone), which came later still:

| App | What it does |
|---|---|
| PC without it | Sends a phone no `controlState`, so the phone sends no `enter`, `report` or `write`. Would answer `enter` from a phone with 0 and ignore the others |
| Phone without it | Reads or skips the `controlState` of the PC and does nothing with it. Sends no `enter` |

A phone that has received no `controlState` 5 s after the start of a session with a PC of version 4 or later may tell its user that the app on the PC needs an update. For a PC of version 1 to 3 the lower version in `hello` already says so. A phone shows one such hint, not one for each missing message. A PC cannot see whether a phone has a touchpad.

### Control of a phone

A PC can control a phone when the user of the phone allows it for that PC. The section [Control](#control) applies, with the phone as the controlled PC, except for the rules below.
For the other direction see [Control of a PC by a phone](#control-of-a-pc-by-a-phone).

The phone tells with `controlState` whether it can be controlled:

| Field | Type | Meaning |
|---|---|---|
| `state` | text | `ready`: this PC may send `enter`. `locked`: the PC is allowed, but the screen of the phone is off or its lock screen is shown. `off`: not allowed, not set up, or stopped by the user of the phone. Another text counts as `off`, so that a later version can add one |
| `typing` | true or false | Whether the phone can type text. It has a meaning only with `ready` and `locked` |

- The phone sends it to a PC of version 4 or later at the start of each session and at each change. Until it arrives, the state is `off`. A PC ignores one that comes from a PC.
- A PC sends `enter` only while the last state is `ready`. The phone checks its own state again for each `enter` and answers 0 when it is not `ready`, so a message that crosses a change does no harm.
- When the state changes from `ready` during control, the phone sends `takeBack` first and then `controlState`. A PC that controls the phone, or waits for `enterReply`, takes a state other than `ready`
  like `takeBack`. A later `ready` does not start control again; that takes a new `enter`.
- The phone also sends `takeBack` when its user stops control, when its app closes, and when more changes of keys and buttons wait than it can hold.
- A touch on the screen of the phone does not end control. For a short time after it the phone may carry out nothing of the mouse and keyboard. It still reads every report, so a
  release is never lost, and counts a held button or key as released until the PC releases it.
- However control ends, the phone cancels a finger that it still holds down instead of lifting it, as far as Android allows, so that nothing is pressed or dropped. So a PC that ends control of a phone sends
  `leave` without a report that releases the mouse buttons before it.
- The phone plays changes of buttons and keys in the order of the reports. It may add movement and wheel steps together.
- The state stays `ready` while another PC controls the phone. `enter` is then refused.
- `edge` in `enter` and the position in the `edge` message are those of the screen as the user holds it. Control goes on when the screen turns, and the edge keeps its number: left stays left.
- The phone may have no counterpart for a mouse button, a key or a media key. It ignores what it cannot play, and the connection stays open.
- A keyboard report still names key positions, and the phone decides the characters. With `typing` false it types none, and the PC still sends the reports. Keys that it uses for an action, such as *Back*, work in both cases.
- `blocked` with 1 tells the PC that Android does not carry out the input, with 0 that it does again. The phone sends it only at a change. Control starts as if 0 had been sent.

`write` carries text that the PC's user chose to type on the phone.

- It has 1 to 5000 UTF-16 units. Its only control characters (Unicode category Cc) are line feed and tab. The sender turns carriage return with line feed, and carriage return alone, into line feed, removes the others, and then cuts at 5000 units
  without splitting a surrogate pair. It sends nothing when no text is left.
- A PC sends it only when its user asks for it, during control and while `typing` is true. It sends a report that releases all keys before it.
- The phone types it into the field that has the focus, in the order of the reports before and after it. Without such a field it drops the text and tells nobody.
- The phone ignores a valid `write` that arrives without control or while `typing` is false. That can happen when the state changes, and is not an error.
- When control ends, the phone drops text that it has not typed yet.
- An invalid `write` or `controlState` closes the connection like every other invalid message, on a phone and on a PC, also without control. Nothing of it is typed.

### Control of a PC by a phone

A phone can be the touchpad, keyboard and presenter of a PC when the user of the PC allows it for that phone. The section [Control](#control) applies, with the phone as the controlling PC, except for the rules below.
No message is new. The PC tells with `controlState` whether it takes input, and the phone sends `enter`, `report`, `write` and `leave`.

**State.** The PC sends `controlState` to a phone of version 4 or later at the start of each session and at each change. Until it arrives, the state is `off`.

| `state` | Meaning |
|---|---|
| `ready` | This phone may send `enter` |
| `locked` | The phone is allowed, but the PC is locked |
| `off` | Not allowed, or stopped by the user of the PC. Another text counts as `off` |

- `typing` is true when the PC can type text from `write`. With false the phone sends no `write`; its keyboard reports still work.
- The phone sends `enter` only while the last state is `ready`. The PC checks permission, lock and stop again for each `enter` and answers 0 when one of them forbids it.
- When the state changes from `ready` during control, the PC sends `takeBack` first and then `controlState`. A phone that controls the PC, or waits for `enterReply`, takes a state other than `ready` like `takeBack`.
- The state stays `ready` while another device controls the PC or the PC controls one. `enter` is then refused.
- The PC refuses a phone also while it waits for the `enterReply` of any device, this phone included, whatever the identifiers are. A phone that waits for `enterReply` and receives `enter` from the PC drops its own attempt without a `leave`, ignores the reply to it, and judges the `enter` of the PC as
  if it had not tried.

**Start and end.**

- The phone sends `enter` without `edge`, and the pointer stays where it is. The PC ignores an `edge` in it, and sends no `edge` message.
- The phone sends `enter` when its user gives input, and holds that input back until `enterReply`. When the reply is 0 or does not come, it drops movement, clicks and keys. Text may wait where the user sees it. After a refusal or a `takeBack` it sends `enter` again only for input that begins later.
- The phone leaves at least 2 s between two `enter` to the same PC. It drops movement, clicks and keys that begin earlier. The PC answers 0 to an `enter` that arrives less than 1 s after the one before from the same phone. A phone that got its reply within 800 ms and keeps the 2 s always arrives later than that.
- The phone sends `leave` 10 s after the last input when no key or button is held, and at once when its page for control is no longer visible or loses the focus, when its screen turns off, when its user chooses another PC and when a PC takes control of the phone. The next input
  starts control again. So the short times for the sign of life hold only while the phone is used.
- At `leave`, at `takeBack` and at every other end of control the phone forgets all keys and buttons that are held or stay pressed after a tap. None of them is sent again in the next control.
- On the `leave` of the phone the PC still plays what arrived before it, in order, and then releases everything. Until then the phone counts as controlling for other devices, and its own next `enter` is accepted and played after it. When there is a reason for `takeBack` meanwhile, or the session ends, the PC drops the rest.
- A movement of the PC's own mouse and a key on its own keyboard do not end control. Both sides work at the same time.
- The PC sends `takeBack` when its user stops the phone, when it starts to control a device, also this phone, when it is locked, when the permission is taken away and when its app closes. When it starts to control the phone, `takeBack` goes out before `enter`.
- When the user of the PC stops the phone, the state is `off` until that user allows it again there, also after a restart of the app or the PC. The phone cannot change this.

**Mouse.**

- A movement of 1 in a mouse report moves the pointer by 1 pixel of the PC. Speed and acceleration are the business of the phone. Positions are never sent.
- The phone sends at most 125 reports per second that change no button and no key. It adds up movement and wheel steps in between, and never across a change of a button.

**Keys.**

- In a keyboard report from a phone, the usages `04` to `27` (hexadecimal) stand for the letters A to Z and the digits 1 to 9 and 0. The PC presses them by the virtual keys of Windows, `VK_A` to `VK_Z` and `VK_0` to `VK_9`, not by position. So Ctrl+Z stays Ctrl+Z on every layout, also on one without Latin letters.
  The other usages name key positions as between PCs.
- The PC repeats a held key, as between PCs. The phone sends only the press and the release.
- A phone releases a key or button that its user cannot release any more, for example because the system of the phone ended the touch. It releases a key that stays pressed after a tap, such as Ctrl, after 30 s without input.

**Text.** `write` carries what the user types with the phone's own keyboard. The rules for its content are those of [Control of a phone](#control-of-a-phone).

- The phone sends it only during control. It releases every key it holds before it. It sends at most 5000 UTF-16 units per second.
- The PC types the text into the window that has the focus, in the order of the reports before and after it, whatever its keyboard layout is. A tab is the Tab key. A line feed is Shift+Enter, so that a text of several lines stays one message in a chat.
  The Enter key itself comes as a keyboard report.
- The phone brings text into the Unicode form NFC before it compares or sends it.
- To correct text that it has sent, the phone presses and releases Backspace once for each user-perceived character (extended grapheme cluster of Unicode) that has to go, and then sends the rest with `write`. The pressed key deletes what stands before the cursor of the PC,
  which the phone does not see. So a phone corrects only text that it sent since its last click, wheel step or other key, and only in the same control.
- One correction has at most 200 Backspaces. The text that can still be corrected has at most 200 UTF-16 units: after a `write` that brings it over 200, which every `write` of more than 200 units does, nothing sent so far can be corrected.
- A phone need not send a word before its keyboard has finished it. `remoteTyping` in the samples shows both rules together.
- The PC ignores a valid `write` that arrives without control. That can happen when control ends, and is not an error. When control ends in another way than by the `leave` of the phone, it drops text that it has not typed yet.

**Limits and blocked input.**

- The PC plays changes of keys and buttons and text in their order, and may add up movement. It can hold at least 2000 reports that change a key or button and 10,000 UTF-16 units of text that wait, and plays at least 1000 such reports and 5000 units per second.
- A phone sends at most 1000 `enter`, `leave`, `report` and `write` messages per second, all together, and waits with the rest. So a phone that follows the rules stays below the limits of the PC, also when 1 s of its messages arrives late and at once.
- When more waits than the PC can hold, or more than 2000 of these messages arrive within one second, the PC ends control with `takeBack`, when there is control, and the state becomes `off` as if its user had stopped the phone.
- `blocked` has the meaning it has between PCs: Windows drops the input because a window that runs as administrator or a secure screen is in front. Control starts as if 0 had been sent. The phone tells its user. While the last value is 1, it sends no `write`, and nothing sent so far can be corrected any more. It goes on sending reports, so that a release is not lost.

## Content of a phone

A PC looks through the photos and videos of a phone and lets the phone send chosen ones. "Phone" is the side that gives content, "PC" the side that looks. The design is in [the spec](../docs/superpowers/specs/2026-12-29-phone-content-design.md).
Its later steps add folders, messages, contacts and calls. They need further values and types, and [Areas and values that come later](#areas-and-values-that-come-later) says what an app does with one that it does not know.

The phone shows its user for the whole time who is looking, with a way to stop it, before the first content goes out. When it cannot show that, the state of every area is `missing`.

All numbers in binary messages are unsigned and little-endian, and have 4 bytes unless said otherwise. A request number is 1 to 2147483647, an entry 1 to 4294967295.

These messages go only between a phone and a PC. The receiver ignores a valid one of the types 60 and 61 between two PCs, a `contentOn` from a phone and a `contentState` from a PC. On the `content` connection a message in the wrong direction closes that connection. The PC sends `contentAsk`, `contentCancel`, `pictureAsk` and `contentAct`, the phone the others.

### `contentState`

| Field | Type | Meaning |
|---|---|---|
| `photos` | text | State of the area photos for this PC, see below. Missing means `off` |
| `place` | true or false | True when saved photos and videos keep the place where they were taken. Missing means false |
| `can` | list of text | The actions that this PC may ask for now, see [`contentAct`](#contentact-and-contentdone). At most 16 entries of 1 to 32 UTF-16 units. Unknown ones are ignored. Missing means none |

| State | Meaning |
|---|---|
| `off` | The user of the phone does not allow it or has stopped this PC. Another text counts as `off` |
| `none` | The device cannot do it |
| `missing` | Allowed for this PC, but the system has not given the app the access |
| `locked` | Allowed and accessible, but the phone is locked and its user does not allow this PC to look then. A phone that has not been unlocked since it was started counts as locked, whatever its user allows |
| `some` | Ready, with only the part that the user of the phone chose for the app |
| `ready` | Ready |

- An area is *open* while its state is `locked`, `some` or `ready`, and *usable* while it is `some` or `ready`. When several states fit, the first one in the table counts.
- The phone sends it at the start of each session with a PC of version 4 or later, and again when a value changes for this PC. Until it arrives, every area counts as `off`.
- `can` holds `get` while photos are usable, files are on at the phone and its user allows this PC to get files.
- The phone checks permission, stop, access and lock again for each request, and once more just before it writes each answer. The state only tells the PC what to offer.
- When an area is no longer open, the PC drops its lists and pictures. With `locked` it keeps what it shows and gets nothing new. When the area is usable again, it asks for the first page again.

### `contentOn`

4 bytes: the number of a *look*, 1 to 2147483647, or 0 when the PC does not look. It counts as 0 at the start of each session until a number arrives. The PC begins with 1 in each session and adds 1 for each new look, also when a 0 stood between them. A number that is not 0 and not higher than every earlier one of the session closes the session. A 0 after a 0 changes nothing. After 2147483647 the PC can send only 0 and begins no further look in this session. `contentLookOrder` in the samples shows this.

- The PC begins a look as soon as all of this is true: it is unlocked, its user has the feature turned on, a page is visible that needs a usable area, and the last value sent in this session is 0 or none was sent. So it also begins one in a new session, after the PC was unlocked, and when a permission comes back while the page is visible.
- It sends 0 when no such page was visible for 60 s, when none of the areas that the page needs is open any more, when the PC is locked, and when its user turns the feature off. A lock of the phone does not end the look.
- An action without its last answer holds back the 0 for a page that is not visible, but at most until 15 s after the action was sent. It does not hold back the others.
- The PC can also replace a running look by a new one, without a 0, see [below](#the-content-connection). It does that only while an area that the page needs is open. That includes a locked phone.
- Each new value ends the connection of the look before: the PC closes it after sending the value, the phone when it reads it. The phone sends nothing more on it and forgets its entries and tokens. A transfer that `get` started goes on.

### The `content` connection

- It belongs to one look, which its `hello` names in `look`. It exists while this look is the last value of `contentOn` and at least one area is open. There is at most one for each session. Mouse, keyboard and all other messages stay on `session`, so they never wait behind a list or picture.
- The side that opened the session, PC or phone, opens it when both conditions hold, with the same `session` value: at once for a new look.
- The other side compares `look` with the last value of `contentOn`, because the `hello` can overtake a message on `session`. `contentLooks` in the samples shows this.
  - The phone takes the connection when both are equal and an area is open. When `look` is higher than every number that has arrived in this session, it waits up to 5 s for that number. Otherwise it refuses the connection.
  - The PC takes it when both are equal and an area is open. When they are equal and no area is open, it waits up to 5 s for the `contentState`. Otherwise it refuses the connection.
- A new `content` connection of the same look replaces the old one, which the other side closes. The old one may be broken without its knowledge.
- When a condition ends, both sides close it. When it closes for another reason, the session stays and the same side opens it again for the same look, at the earliest 5 s after the last attempt began.
- After three failed attempts in a row that side opens none until the next look. A connection that stayed open for 10 s, and each new look, set the count back to 0. One that closed earlier counts as a failed attempt, unless a condition ended or a new one replaced it.
- The PC offers its user to try again when it has had no connection for 30 s although both conditions hold, and when a request has had no answer for 15 s. When the user does that, the PC replaces the look by a new one.
- The PC also replaces the look by itself when the connection closes while both conditions hold and an action has no answer. So a phone that has not noticed the end of the connection does not go on with the action. After a 0, or when no area is open any more, this is not needed: the phone has dropped the action then.
- While the phone is locked, a new look brings a connection on which the phone answers everything with reason 4 or `locked`. The PC goes on showing what it has. Because the old entries mean nothing on the new connection, it ends the selection. It asks for the first page when the area is usable again.
- Request numbers, entries and tokens belong to one connection. They mean nothing on the next one, and everything that was open ends with it, without an answer.
- A message that is invalid, or not allowed on `content`, closes only this connection. The session stays.
- Each side goes on reading messages while an answer waits to be sent.

### Requests and their limits

`contentAsk`, `pictureAsk` and `contentAct` carry a request number. All three count in one row: a number that is not higher than every earlier one on this connection closes the connection.

The phone answers each `contentAsk` with one `contentPage` or `contentFailed`, each `pictureAsk` with one `pictureGiven` or `contentFailed`, and each `contentAct` with `contentDone`. The answers can come in any order. An answer of the wrong type, or to a request that is not open, closes the connection.

| Limit | Value | Above it |
|---|---|---|
| Open `contentAsk` | 4 | The phone closes the connection |
| Open `pictureAsk` for a small picture, and with an unknown size | 8 | The phone closes the connection |
| Open `pictureAsk` for a large picture | 2 | The phone closes the connection |
| Open `contentAct` | 4 | The phone closes the connection |
| `contentAsk` within 1 s | 10 | The phone answers with reason 5 |

- A request is open until its answer is written, for the PC until the answer has arrived. A cancelled one is open like the others.
- While one of the two devices controls the other, the PC has at most 2 small and 1 large picture open. The phone does not check this.
- When no answer has come after 15 s, the PC tells its user and offers to try again. The request stays open.
- `contentCancel` names a `contentAsk` or `pictureAsk` that the PC no longer needs. The phone stops when it can and still answers once: with the content when it was ready, otherwise with reason 6. A cancel for a number above the highest request so far closes the connection. Another one that names no open `contentAsk` or `pictureAsk` is ignored.
- `contentLimits` in the samples shows the count.

`contentFailed` is the request number, then the reason:

| Reason | Meaning |
|---|---|
| 1 | Not allowed: the area is not open, or the phone does not know it |
| 2 | The entry is unknown or forgotten, or what it stands for is gone |
| 3 | It cannot be read, or has no picture of this size. Another value than those in this table counts as 3 |
| 4 | The phone is locked |
| 5 | Too many requests |
| 6 | Cancelled |
| 7 | The entry is of the wrong kind for this request |
| 8 | `after` is unknown, forgotten or from another question |

### `contentAsk`

| Field | Type | Meaning |
|---|---|---|
| `request` | number | Request number |
| `area` | text | `albums` or `photos`, 1 to 32 UTF-16 units. Another one is answered with reason 1, and its other fields are not checked, except `request` |
| `count` | number | Most entries wanted, 1 to 200 |
| `after` | text | `next` of an earlier page, 32 lower-case hexadecimal digits. Missing for the first page |
| `place` | number | Only for `photos`: the entry of an album. Missing for all photos |
| `before` | number | Only for `photos`: only those with a lower `time`, 0 to 253402300799999. Missing for all times |

A field that does not belong to the area is ignored like an unknown one. Both areas have the state `photos`.

The phone checks in this order: the number of requests within 1 s (5), the area (1 or 4), `after` (8), and whether `place` is known (2) and an album (7).

### `contentPage`

| Field | Type | Meaning |
|---|---|---|
| `request` | number | From `contentAsk` |
| `items` | list | At most as many entries as `count` asked for. The phone sends fewer when they would not fit into the largest size |
| `next` | text | Token for the next page, 32 lower-case hexadecimal digits. Missing on the last page |

| Field of an entry | Type | In | Meaning |
|---|---|---|---|
| `entry` | number | both | Number of the entry, 1 to 4294967295 |
| `name` | text | both | 1 to 255 UTF-16 units. A sender writes `?` when there is none |
| `count` | number | `albums` | Photos and videos in the album that the app can see, 0 to 2147483647 |
| `cover` | number | `albums` | Entry of the newest photo or video of the album. Missing when the album is empty |
| `kind` | text | `photos` | `photo` or `video`. The PC leaves out an entry with another text and does not check its other fields, except `entry` |
| `time` | number | `photos` | When it was taken, in milliseconds since 1970 in UTC, 0 to 253402300799999. Without that time, the time of the last change. The phone sends 0 for an earlier one |
| `size` | number | `photos` | Bytes, 0 to 9007199254740991, only for showing. Missing when unknown |
| `width`, `height` | number | `photos` | Pixels as the picture is shown upright, 1 to 1000000. Both are missing when unknown. One without the other is invalid |
| `length` | number | `photos` | Only for a video: milliseconds, 0 to 2147483647. Missing when unknown |

- The phone sorts `photos` from the highest `time` to the lowest. Among photos with the same time it keeps one order. It sorts `albums` by name.
- A photo or video that is there and unchanged during the whole time comes exactly once when the PC goes from the first page to the last, whatever is added or removed meanwhile. One that is added meanwhile above the place that the PC has reached comes only with a new first page.
- The fields of an entry are those of the area that the PC asked for with this `request`. `contentEntries` in the samples shows them.
- An empty page is valid, also with `next`. After 10 empty pages in a row the PC asks for no further one until its user wants it.
- The PC cleans a `name` like the one in [`hello`](#hello), keeps up to 255 units, shows `?` when nothing is left, and shows it as plain text. It never uses it as a path.
- When an `entry` comes twice in one page, the PC takes the first one.

**Entries.** The phone chooses the numbers. On one connection a photo keeps its number, also in later pages and as `cover`, and a number never stands for something else. The phone remembers at least the 100,000 entries that it gave out last, each with its area and kind. The PC can use only entries that the phone gave out on this connection, so a guess gives nothing.
A photo that was forgotten gets a new number when it is given out again.

**Tokens.** `next` is random and tells nothing about the photos. The phone keeps in memory which place it stands for, and which `area`, `place` and `before` the question had. The PC repeats these fields with `after`; `count` may be another one. A token can be used more than once. The phone keeps at least the last 64 of a connection. After reason 8 the PC begins with the first page.

`contentSteps` in the samples shows both.

### `pictureAsk` and `pictureGiven`

| Bytes of `pictureAsk` | Content |
|---|---|
| 0 to 3 | Request number |
| 4 to 7 | Entry of a photo or video. For a video the picture is one frame of it |
| 8 | Size: 1 small, 2 large. Another one is answered with reason 3 |

| Size | Longest side | Largest JPEG |
|---|---|---|
| 1 small | 256 pixels | 65536 bytes |
| 2 large | 2048 pixels | 2097152 bytes |

`pictureGiven` is the request number, then the JPEG.

- The phone checks in this order: whether the entry is known (2), its kind (7), its area (1 or 4), whether the size is 1 or 2 (3), whether the photo is still there (2) and can be read (3).
- The phone makes the picture upright, never larger than the photo, and lowers the quality until it fits. It writes no EXIF and no other data about the photo into it: no place, time, camera or file name, and no second picture such as a thumbnail or a gain map for HDR.
- The PC walks through the JPEG before it hands it to a decoder, and hands over exactly these bytes. The walk allows less than the JPEG standard does, so that it cannot read another size than the decoder.

The JPEG begins with `ffd8`. Up to the first `da` only these segments follow, one directly behind the other. Each has `ff`, the marker, and a length of 2 bytes, big-endian, that counts itself and the content:

| Marker | Segment | Rule |
|---|---|---|
| `c4`, `db`, `dd` | Tables | Any number. The PC skips them by their length |
| `e0` | JFIF | The content begins with `JFIF` and a 0 byte, and the length is 16, so it holds no thumbnail |
| `e2` | Colour profile | The content begins with `ICC_PROFILE` and a 0 byte, and the length is at least 16 |
| `c0`, `c2` | Frame header | Exactly one before the first `da`. Its content is 1 byte precision, always 8, 2 bytes height, 2 bytes width, both big-endian, 1 byte number of components, 1 or 3, and 3 bytes for each component. So its length is 11 or 17 |
| `da` | Begin of the picture data | After the frame header |

- These close the connection: a byte other than `ff` where a segment has to begin, any other marker, an `e0` or `e2` against its rule, a length below 2, a segment that goes beyond the end, a second frame header before the first `da`, a `da` before the frame header or none at all, a frame header against its rule, a width or height of 0 or above the longest side, and a JPEG that is too large for the size asked for.
- So markers without a length, `01` and `d0` to `d8`, and the fill bytes `ffff` and `ff00` close it too. A decoder steps over them without reading a length, and a frame header could hide behind them. `c8` and `cc` are not needed: `c8` is reserved, and `cc` belongs to arithmetic coding, which `c0` and `c2` do not use.
- Every other `e` segment and the comment `fe` close it as well. The decoder would get them, and some point to a second picture that nobody checked, such as an `e2` with `MPF` or the name of ISO 21496-1 and an `e1` with XMP. An `e1` with EXIF is not needed, because the picture is upright.
- The phone keeps to this list, because it writes the JPEG itself from a decoded picture and never passes on bytes of the photo.
- Behind the first `da` the PC walks on. In the picture data, `ff` is followed by `00` or `d0` to `d7`. Another marker ends the data. It has to be `c4`, `da`, `db` or `dd`, with a length as above, or `d9`, which ends the JPEG with its last byte. When something else comes, for example a second frame header, a second picture or no `d9`, the PC drops the picture and does not decode it. The connection stays. It also drops a picture that the decoder cannot read.
- `contentPictures` in the samples shows these rules.
- The PC asks for pictures that are visible, and for one screen before and after them.

### `contentChanged`

1 byte: 1 means that photos or albums were added, changed or removed. Another value is ignored.

- The phone sends it only for an area that the PC has asked for on this connection, only while the area is usable, and at most once per second. While one waits, further changes add none.
- It needs no answer. The PC asks for the first page again when it wants to show the change.

### `contentAct` and `contentDone`

| Field of `contentAct` | Type | Meaning |
|---|---|---|
| `request` | number | Request number |
| `action` | text | `get`, 1 to 32 UTF-16 units. Another one is answered with `refused` and `unavailable`, and its other fields are not checked, except `request` |
| `entries` | list of number | For `get`: 1 to 1000 entries of photos and videos. One that comes twice counts once |

| Field of `contentDone` | Type | Meaning |
|---|---|---|
| `request` | number | From `contentAct` |
| `result` | text | `accepted`, `refused`: nothing was done, or `failed`. Another text counts as `failed` |
| `reason` | text | Only with `refused` and `failed`, see below. An unknown or missing one counts as `error` |
| `offer` | text | Only with `accepted`: the `id` of the offer, 32 lower-case hexadecimal digits. An `accepted` for `get` without it counts as `failed` |
| `left` | number | Only for `get`: how many files the phone left out because it cannot read them without the place where they were taken, 0 to 100000. Missing means 0 |
| `missing` | number | Only for `get`: how many files it left out because they are gone or cannot be read, 0 to 100000. Missing means 0 |

A field that does not belong to the `result` or the `action` is ignored like an unknown one, whatever its value: `offer` with `refused`, `failed` or an unknown result, `reason` with `accepted`. `left` and `missing` are checked with every result of a `get`.

| Reason | Meaning |
|---|---|
| `notAllowed` | The area is not open, or this PC may not get files |
| `locked` | The phone is locked |
| `gone` | An entry is unknown or forgotten, or none of the files is there any more |
| `wrongKind` | An entry is not a photo or video |
| `place` | No file remains, and at least one was left out because of the place |
| `tooMany` | As many offers are open as [Files](#offers) allows |
| `unavailable` | The phone does not know the action |
| `error` | Something else |

`get` asks the phone to send the photos and videos as files. The phone checks in this order: whether all entries are known (`gone`), their kind (`wrongKind`), their area (`notAllowed` or `locked`), files and the permission to get them (`notAllowed`), the open offers (`tooMany`), and the files themselves (`place` or `gone`).

- The phone then makes one `send` offer with these files on `session`. Everything in [Files](#files) applies to it. `contentDone` with `accepted` and the offer can come in either order, and the PC joins them by the `id`.
- The PC sends `get` only while `can` holds it, files are on at the PC and its user accepts files from this phone. It never repeats a `get` by itself.
- `path` of each item is the file name, without a folder. Two files with the same name get different ones, and a name that [Paths](#paths) does not allow is changed into one that it allows.
- With `place` false, the phone reads each file without the place where it was taken. It leaves out a file for which it cannot do that. With `place` true it sends the file as it is, or leaves it out when the system does not give it that way. The value at the moment of the `get` counts. When its user turns `place` off, transfers to this PC that were started with true end.
- The phone remembers with the offer that it came from the area photos. Before it sends or repeats the offer, and before each answer to `list` and `read`, it checks that photos are usable for this PC and that the system still gives it the file. This comes in addition to the permission to get files. When photos are no longer usable, also because of a lock, the phone ends the offer: it sends `gone` and answers open requests with `readFailed` 1.
- When only one file is gone, the rules of [Requests](#requests) about `readFailed` 3 apply.
- The end of the `content` connection or of the look and a lock of the PC do not end the transfer.

### Areas and values that come later

Later steps add areas, fields, actions, reasons and kinds to the types 60 to 70, and further types. No app needs to know which steps the other one has. This is how an app that knows only what is above treats the rest:

| What it does not know | What it does |
|---|---|
| Field in a JSON message or in an entry | Ignores it, whatever its value |
| State of an area | Takes it as `off` |
| Entry in `can` | Ignores it |
| `area` in `contentAsk` | Answers with reason 1 |
| Size in `pictureAsk` | Answers with reason 3 |
| Reason in `contentFailed` | Takes it as 3 |
| `kind` of an entry in `photos` | Leaves the entry out |
| Value in `contentChanged` | Ignores it |
| `action` | Answers with `refused` and `unavailable` |
| `result` and `reason` in `contentDone` | Takes them as `failed` and `error` |
| Type above 70 | Skips it, up to 65536 bytes |

For the steps that add something, this means:

- A new area gets a field of its own in `contentState`. A PC asks for it only while that field says that it is usable. A phone without the step does not send the field, so the area is `off`.
- A new action gets its word in `can`, and a PC sends it only then. A new `result` comes only for a new action.
- A new field in a request of an area or action that exists would be ignored without a word. A step that needs an answer to it announces it in `can` first.
- A new type of more than 65536 bytes goes only to an app that has shown that it knows it.

### Older apps and types 60 to 70

| App | What it does |
|---|---|
| Phone without these types | Skips `contentOn` and sends no `contentState`, so every area stays `off`, the PC begins no look, and nobody opens a `content` connection |
| PC without these types | Skips `contentState` and never sends `contentOn`, so no content goes out and nobody opens a `content` connection |

When no `contentState` has come 5 s after the start of a session with a phone of version 4 or later, the PC may tell its user that the app on the phone needs an update. A phone gives no such hint about these types, because it cannot tell an old PC from one that does not look.

An app that does not know the purpose `content` closes a connection whose `hello` has it, without an answer, and keeps the session. The PC and Android apps from before these types do this. They never meet it, because both conditions of [the connection](#the-content-connection) need messages that such an app never sends, so version 4 is enough.

## Privacy

Typed keys, the text in `write` and clipboard content are never written to a log or a file. A phone keeps text that it has sent to a PC only in memory, only as long as it can still correct it, and asks its keyboard not to learn from it where its system allows that. Neither are the messages about managing written to a log. Names and paths of files are never written to a log.

The content of `notice`, `noticeAct`, `playing` and `image` is never written to a log or a file: no app name, title, text, reply or picture. A viewer keeps it in memory until it is removed, the device is removed or the app closes. A rule per app may be stored with the `appId` and name of that app.
The pictures in `frame`, the names in `sources` and the positions in `point` are never written to a log or a file. Nothing is recorded. Both PCs keep them in memory only as long as they need them for the view or the list.
The user name and the password in `share` are never written to a log. The receiver keeps them in memory only, and drops them when the state becomes `off`, the PC is removed or the app closes.
What `terminalInput` and `terminalOutput` hold, its length and the name of the shell are never written to a log or a file. The host keeps only what waits, in memory. The viewer keeps the output in memory until its user closes the terminal, the device is removed or the app closes. The shell on the host can keep a history of the commands by itself.
A phone that shows a notification of a PC hands it to its own system, which can keep a history of its own.
What `contentPage` and `pictureGiven` hold, and which entries `pictureAsk` and `contentAct` name, is never written to a log or a file: no name, time, size or picture. The PC keeps it in memory only, and drops it 60 s after its user left the page, when the area is no longer open, when the PC is locked, when the session ends and when the app closes. A photo that its user saves with `get` is a normal file.
The phone keeps entries and tokens in memory, as long as the `content` connection lasts, and the area of an offer as long as the offer is open.

## Using `pc-link-samples.json`

| Field | Meaning |
|---|---|
| `messages` | Type, content in hexadecimal and the full message in hexadecimal |
| `invalid` | Messages that must close the connection |
| `pairing` | Two fingerprints, two numbers, their hashes and the six digits |
| `paths` | Paths that are allowed and paths that are not |
| `phoneMessages` | Like `messages`, for type 29 and for what goes between a PC and a phone. In a field of its own, so that tests of older apps keep passing |
| `phoneInvalid` | Like `invalid`, for type 29 |
| `clipboard` | Type and content of `text` and `picture`: `accepted` ones, and `refused` ones that close the connection when the receiver takes the clipboard |
| `remoteMessages` | Like `messages`, for control of a PC by a phone |
| `noticeMessages` | Like `messages`, for types 30 to 34, 38 and 39 |
| `noticeInvalid` | Like `invalid`, for the same types |
| `playingMessages` | Like `messages`, for types 35 to 37 |
| `playingInvalid` | Like `invalid`, for the same types |
| `shareMessages` | Like `messages`, for type 40 |
| `shareInvalid` | Like `invalid`, for type 40 |
| `screenMessages` | Like `messages`, for types 41 to 50. The pictures in `frame` are made-up bytes, not a video |
| `screenInvalid` | Like `invalid`, for the same types |
| `terminalMessages` | Like `messages`, for types 51 to 59 and `hello` for the `terminal` connection |
| `terminalInvalid` | Like `invalid`, for types 51 to 59 |
| `terminalPaste` | A `text` that is sent to the terminal with the number `terminal`, and the full `messages` that it becomes |
| `terminalFlow` | Output of one terminal, beginning with nothing waiting and a window of 262144 bytes. A step is `output` or `taken` with a number of bytes, or `control`, true when one of the two PCs begins to control the other and false when that ends. After it, `waiting` is the number of waiting bytes and `room` how many the host may send at most. `closes` true marks a step that closes the connection; it is the last one |
| `terminalLock` | A `terminalSize` that reaches the host while its own number is `locks` and `locked` tells whether it is locked now. `size` is the full message. `effect` is `counts`, `ignored` or `closes`: the connection |
| `contentMessages` | Like `messages`, for types 60 to 70 and `hello` for the `content` connection |
| `contentInvalid` | Like `invalid`, for types 60 to 70 and `hello` for the `content` connection. Each one is wrong whatever was asked before |
| `contentEntries` | The PC asked for `count` entries of the `area` with the number 7. `message` is the full `contentPage`. `accepted` false marks one that closes the connection |
| `contentPictures` | A `pictureAsk` with the `size` was sent with the number 7. `message` is the full `pictureGiven`. `accepted` false marks one that closes the connection. The `accepted` ones have `walk`: true when the walk passes to the end, false when it finds a fault behind the first `da` and the PC drops the picture without decoding it. With `walk` true they have `usable`: false when it is no real picture, so that a decoder may refuse it, and the PC then drops it |
| `contentLookOrder` | The `values` of `contentOn` that a PC sends in one new session, in this order. `closes` true means that the last one closes the session, and the ones before it do not |
| `contentLooks` | A `hello` with `look` reaches the `side`, `phone` or `pc`, that takes the connection. `on` is the last value of `contentOn` in this session, `highest` the highest one, and `open` tells whether an area is open there. `effect` is `takes`, `waits` or `refuses` |
| `contentLimits` | Requests on one new connection. A step is `list`, `small`, `large` or `act` with a request number that the PC sends, `cancel` with a number, or `answer` with the number of the request that the phone has answered. `closes` true marks a step after which the phone closes the connection; it is the last one. All steps take more than 1 s together, so the limit within 1 s plays no part |
| `contentSteps` | One new connection, both conditions hold, photos `ready`, files allowed. See below |
| `remoteTyping` | What a phone sends while its user types. Each entry starts with nothing sent. `text` is the content of the field, as the keyboard gives it, before it is brought into NFC, and its first `finished` UTF-16 units are words that the keyboard has finished. `messages` are the full messages for this step |

Each entry of `contentSteps` has `photos`, all photos of the phone from the highest `time` to the lowest, in the order that the phone keeps. `photo` is a name for the sample only. A photo is called `photo:` and that name, an album `album:` and its name, and `number:` and a number is an entry that the phone never gave out. The steps:

| Step | Meaning |
|---|---|
| `ask` | The PC sends a `contentAsk` with these fields. `place` holds a name as above. `after` is the label of a token, or a token that the phone never gave out when it has 32 characters. The answer has `items`: the names of the photos or albums in this order, and `next`: the label for its token, missing when the page is the last one. Or it is `contentFailed` with the reason `failed` |
| `picture` | A `pictureAsk` with `size`. `given` true, or the reason `failed` |
| `get` | A `contentAct` with these entries. The answer has `result` and, where they are given, `reason` and `missing` |
| `state` | The state of photos becomes this one. With `closes` true both sides close the connection |
| `add` | A photo is added |
| `remove` | The photo with this name is removed |
| `connection` | `new`: a new connection takes the place of the old one |

`repeat` is how often a step is done. Each new label replaces an older one with the same name.
