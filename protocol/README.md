# Contract between the PC and the phone app

- Version: 1
- Status: draft, waiting for the project owner's approval. Not tried on real devices.
- Test data: [samples.json](samples.json)

Controlling a phone with the PC's mouse and keyboard needs no phone app: the phone sees the PC as a Bluetooth mouse and
keyboard. The phone app adds what that channel cannot do, which is sending data back to the PC.

| Job | Benefit |
|---|---|
| Report the screen size and orientation | The PC knows when the phone rotates, without `Ctrl+Alt+R` |
| Send text both ways | Copy on the phone and paste on the PC, and the reverse |

## Who writes what

| Part | Owner | Language |
|---|---|---|
| This contract and its samples | Desktop developer | |
| PC side, with a simulated phone for testing | Desktop developer | C# |
| Android app | Desktop developer | Kotlin |
| iOS app | iOS developer | Owner's choice |

Each app writes its own encoder and decoder from this document and runs `samples.json` in its own tests. When every sample
passes, the apps understand each other's data.

## Channel

The PC adds a GATT service next to the mouse and keyboard service. The phone connects to it over the Bluetooth link, and with
the encryption, that pairing already set up.

| Item | UUID | Properties |
|---|---|---|
| Service | `74d4d137-d5fd-4787-8d65-a478d3af63f8` | |
| PC to phone | `c20e2f9f-10dc-494b-9b34-3f5b8049bbdb` | Notify, encryption required |
| Phone to PC | `8d4c1c6b-4712-4bd7-9ff5-fe5d2a8b8df8` | Write with response, encryption required |

- iOS: find the PC with `retrieveConnectedPeripherals(withServices:)`, because a PC that is already connected may not show up
  in a scan.
- Android: take the PC from the list of bonded devices and call `connectGatt`.

## Frames

A message is one JSON object in UTF-8, at most 65536 bytes. It is cut into frames. A frame is 1 flag byte followed by data.

| Bit of the flag byte | Meaning |
|---|---|
| 0 | First frame of the message |
| 1 | Last frame of the message |
| 2 to 7 | Reserved, sent as 0 |

`maxFrame` is the largest frame in bytes, flag byte included. It is the smaller of `MTU - 3` and 512. Every frame except the last
is exactly `maxFrame` bytes long. The receiver accepts any length, because the two directions may use different limits.

| Side | Where to get `MTU - 3` (not checked on devices) |
|---|---|
| PC | `GattSession.MaxPduSize - 3` |
| Android | The `mtu` value of `onMtuChanged`, minus 3 |
| iOS | `maximumWriteValueLength(for: .withoutResponse)` |

A message that fits in one frame has flag byte `03`. Each direction sends one message at a time. A cut can fall inside a UTF-8
character, so join all bytes before decoding text.

The receiver handles bad input like this:

| Case | Action |
|---|---|
| A first frame arrives before the previous message ended | Drop the unfinished message, start the new one |
| A later frame arrives with no first frame | Drop the frame |
| The frame is empty or has a reserved bit set | Drop the frame and the unfinished message |
| The data exceeds 65536 bytes | Drop the message, answer `too_large` |
| The link is lost | Drop the unfinished message |

## Messages

Every message has a string `type`. Ignore unknown fields. Ignore a message with an unknown `type`, so old and new versions can
still talk.

| `type` | Direction | Fields |
|---|---|---|
| `hello` | Both | `version`: integer, 1 or more. `name`: string, 1 to 64 characters |
| `screen` | Phone to PC | `width`, `height`: integers from 1 to 10000 |
| `clipboard` | Both | `text`: string, not empty |
| `error` | Both | `code`: one of the codes below |

- `width` and `height` describe the screen as it is being held, in dp on Android and points on iOS.
- The length of `name` counts Unicode code points. Senders shorten a longer device name.
- Senders write integers without a fraction or exponent: `820`, not `820.0`. Receivers may accept or reject `820.0`.

| Error code | When |
|---|---|
| `not_approved` | The user has not allowed this device on the PC |
| `bad_message` | Broken JSON, missing field, wrong type or value out of range |
| `too_large` | The message exceeds 65536 bytes |

Never answer an `error` with an `error`, or the two sides could go on forever. An incoming `error` that is itself invalid is dropped
without a reply; for that sample, the `error` field in `samples.json` is only the decoder's verdict.

## Session

A session starts with `hello` and ends when the link is lost or the phone turns Notify off. A new link always starts a new session.

1. The phone connects, turns Notify on and sends `hello`.
2. If the device is allowed, the PC answers `hello` and the session is open. If not, it answers `error` with `not_approved` and
   waits for another `hello`.
3. Both sides use the lower of the two `version` numbers.
4. The phone sends `screen`, and sends it again after every rotation.
5. Either side sends `clipboard` when its user asks for it.

- Before the session is open, the PC answers only `hello`. A broken `hello` gets `bad_message`; anything else is dropped silently.
- Another `hello` during a session restarts it from step 2.
- After `not_approved`, the phone sends `hello` again when the user opens the app or taps retry.
- If the user removes permission on the PC, the PC sends `not_approved` and the session ends.

## Privacy

- Send the clipboard only when the user asks. Never watch it: iOS, and Android from version 10, block background apps from
  reading it.
- Never write clipboard text to a log or file.
- Data travels only over the Bluetooth link between the two devices. No server is involved.

## Using `samples.json`

| Group | Test to write |
|---|---|
| `frames` | Cutting `message` with `maxFrame` gives exactly `frames` (hex). Joining `frames` gives exactly `message` |
| `valid` | Decodes to the right `type` and fields |
| `ignored` | Decodes without an error and does nothing |
| `invalid` | Is refused with the given `error` code |
| `brokenFrames` | Feeding `frames` in order gives only the messages in `messages` |

`message` and the entries of `valid`, `ignored`, `invalid` and `messages` are raw JSON text, compared byte by byte as UTF-8. The
65536 byte limit has no sample because of its size; each app builds that case in its own test.

## Changing the contract

- New optional field or new `type`: keep the version, add samples.
- Changed meaning, changed type or removed field: raise the version.
- Every change is its own pull request, reviewed by the iOS developer before it is merged.

## To check on real devices

- Does iOS let an app see this service while the PC is connected as a mouse and keyboard?
- Does Android keep both services working on one link?
- Does the screen size from the app match the pointer distance measured by calibration? If not, one calibration is still needed
  to find the ratio.
