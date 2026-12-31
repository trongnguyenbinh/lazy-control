---
nghiep_vu: use-the-phone-as-touchpad
domain: android
summary: Use an Android device as touchpad, keyboard and presenter of a paired PC
services:
  - repo: Lazy-Control
    classes: [SteeredPcs, ControlLine, RemoteInput, Touchpad, TypedText, HeldKeys, OutgoingInput, RemoteModel, RemoteField, QuickRadio, Link]
api: []
db: { tables: [], status: [] }
related: [control-a-device, control-android-over-the-network, share-clipboard-with-a-phone]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: use the phone as touchpad

This describes the code of the Android app. It has not been tried on a device; see part W of the [hardware test](../hardware-test.md). The messages are in the [contract](../../protocol/pc-link.md), the reasons in the
[design](../superpowers/specs/2026-12-29-phone-as-remote-design.md). "Device" means an Android phone or tablet. The other side is in [Control a PC with a phone](control-a-pc-with-a-phone.md).

## Purpose

Move the pointer of a PC, type on it and run a presentation from the device.

## Actors

- User: has the device in hand and sees the screen of the PC.
- PC: a Windows PC that is paired with the device over the network.

## Preconditions

- The device and the PC are paired and connected.
- On the PC, `May control this PC` is on for the device on the *Devices* page. It is off at first.
- The PC is not locked, and its user has not stopped the device.

## Main flow

1. The user opens *Remote* on *Home*.
2. With several paired PCs, the user chooses one. Until then the app takes the first one that is ready. It stays with the PC the page shows once the user has given input there.
3. The page says whether the PC is ready, or what is missing.
4. The user chooses *Touchpad*, *Keyboard* or *Presentation* and starts. The first touch or key asks the PC for control. What was entered before the answer follows it.
5. 10 s after the last input the app gives control back. The next input asks again.

**Touchpad**

| Input | On the PC |
|---|---|
| Move one finger | The pointer moves. *Pointer speed* and *Reverse scrolling* are stored on the device for each PC |
| Tap | Left click |
| Tap, then touch within 200 ms and move | Drag until the finger lifts |
| Tap with two fingers | Right click |
| Move two fingers | Scroll up, down, left or right |
| *Left*, *Middle*, *Right* | Pressed as long as the finger stays |
| *Scroll up*, *Scroll down*, *Scroll left*, *Scroll right* | One step |

**Keyboard.** The user types into the field. A word goes to the PC when the keyboard has finished it, with *Send letters at once* each letter. A correction deletes on the PC and types again. *Send*, Enter, a click, a wheel step and every
other key send the open word first. Below the field are the keys that a keyboard of a phone lacks. Ctrl, Alt, Shift and Win act for the next key after one tap, stay pressed after two, and are released with the third.

**Presentation.** *Next*, *Previous*, *Start*, *Black screen* and *End* press the keys of PowerPoint. With *Google Slides*, *Start* presses Ctrl+F5. The screen of the device stays on, and the page shows the time since *Start*.
Below are the media keys.

## Other flows

**Type a password.** The switch *Password* hides the text, blocks screenshots and sends each letter at once. It turns off after Enter and when the user leaves the tab. The field is emptied then. A word that was not sent before the switch went on
is kept aside, so that it does not get in front of the password, and is back in the field when the switch goes off.

**Use it without gestures.** With a keyboard and the focus on the pad, the arrow keys move the pointer by 10 and Enter clicks. TalkBack offers the four movements as actions of the pad. The buttons click and scroll.

**Leave.** When the page closes, the app goes to the background, its window loses the focus, the screen turns off, the user chooses another PC, or a PC starts to control the device, the app ends control at once. Keys and buttons that were held
are not pressed again later. This also holds for Ctrl, Alt, Shift and Win that were tapped before control began.

**A word that is still open when the user leaves.** Leaving the tab or closing the page sends it when the PC takes text. When it cannot go out before control ends, or still waits for the limit of 5000 characters per second, the word stays in the field and is there when the user
comes back, until the app is closed. While the field is not shown, no click and no key sends it. When the user comes back, it goes out like any other open word: with the next letter, *Send*, a click or a key. After the user has chosen another PC, it
goes to that one in the same way. It is deleted when its PC is removed. A password never stays or comes back: the field is emptied when the device is rotated or the page is covered, when the user leaves the tab, closes the page or chooses another PC.

## Error paths

| Case | What the app does |
|---|---|
| The PC is not connected, or its app is too old | Says so |
| Not allowed, or stopped at the PC | Names `May control this PC` and `Allow again` on the PC |
| The PC is locked | Says so |
| Another device uses the PC, or no answer within 800 ms | Says that it is in use. Drops movement, clicks and keys, keeps the text in the field. Asks again only for new input, at least 2 s after the last time |
| The PC ends control | Says so. Asks again only for new input |
| Windows does not take input in the window in front | Says so and keeps the text in the field |
| Text comes back while the keyboard app is still changing the field, or while a new control waits up to 800 ms for the reply of the PC | Sends no text until the field shows it. A click or key in that moment, also Enter, goes out without the text. The field then shows the text, with a change that the keyboard app made meanwhile, and it goes with the next input |
| The user chooses another PC while the first one takes no data, and types there before the first one gives a word back | The new PC gets the new text at once. The word comes back into the field afterwards, so it stands behind that text when it goes to the new PC. Nothing is lost or sent by itself |
| A correction is under way when Windows stops taking input or control ends | Does not finish it. What was not deleted stays on the PC, and the field keeps only the new letters: `hello` corrected to `help` can leave `hello` on the PC and `p` in the field, and the next input makes it `hellop`. To repair it, the user empties the field, where Backspace is then a key for the PC, deletes the wrong letters and types the end again |
| A text over 5000 characters is pasted | Sends the first 5000 and names *Send clipboard* |
| The connection ends | Says so. Nothing is sent again by itself |

## Rules

- Typed text and keys are never logged, never written to a file and never part of an exception. Text that was sent stays in memory only as long as it can be corrected, at most 30 s after the last letter, and not after the field has gone away. A word that was not sent stays in memory as described above.
- The field asks the keyboard not to learn from it. The keyboard app sees everything that is typed, and the page says so.
- The device never sends input while a PC controls it. Its pages are covered then.
- A correction changes only text that was sent since the last click, wheel step or other key. The app does not see the cursor of the PC.
  So it never finishes a correction after Windows stopped taking input or control ended: another window or place can have the cursor by then, and Backspace would delete text that the phone did not send. The [contract](../../protocol/pc-link.md#control-of-a-pc-by-a-phone) forbids it for the same reason.

## Not checked

- Nothing of this was tried on a device: gestures, speed, the behaviour of keyboard apps, TalkBack, font size and the lock for Wi-Fi.
- Whether every keyboard app reports Backspace in the empty field.
- Whether programs on the PC delete an emoji of several parts with one Backspace.
