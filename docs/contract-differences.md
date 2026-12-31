# Where the Mac, Ubuntu and iPhone apps differ from pc-link.md

The contract is [`protocol/pc-link.md`](../protocol/pc-link.md). Its author is [@hlgaukll](https://github.com/hlgaukll), and the Windows and Android apps in this repository follow it. "This app" below means the Mac, Ubuntu and iPhone apps. The two groups have not been tried with each other, and these differences are not yet discussed.

## Silence during control does not end the session

The contract, "Control": during control each side sends `alive` after 250 ms without sending, and closes the session when it has heard nothing for 1 s.

This app:

- sends `alive` after 100 ms during control, which the contract allows;
- after 1 s of silence ends control only. The controlled side releases every key and button and sends `takeBack`. The controlling side frees its mouse and sends `leave`. The session stays;
- drops `report` and `write` that arrive late, because control has ended;
- sends no `enter` until it has heard the other side again;
- closes the session after 15 s of silence, as outside control.

Why: on a home network the connection stood still for 0.75 s to 1 s several times. Closing the session cost another second to connect again.

With an app that follows the contract: that app closes the session after 1 s, and this app connects again as before. `takeBack` and `leave` have their usual meaning, so it needs to know nothing new.

What to ask the author: may silence during control end control without ending the session?

## Gestures of the phone go as the keys F13 to F22

No message is new. The phone presses and releases one key without a modifier. A computer with this app reads it as a gesture only when a phone controls it, and presses its own shortcut.

| Usage | Gesture |
|---|---|
| `68` | Back |
| `69` | Forward |
| `6a` | Zoom in |
| `6b` | Zoom out |
| `6c` | Desktop to the left |
| `6d` | Desktop to the right |
| `6e` | All windows |
| `6f` | Windows of the app |
| `70` | List of apps |
| `71` | Show the desktop |

With the Windows app, a gesture does nothing: its table of keys (`windows/src/LazyControl.Core/KeyMap.cs`) ends at F12, so it ignores these usages. The Android app has no such keys either.

What to ask the author: may the contract name these gestures?

## Devices are not found by themselves

The contract, "Discovery": each app announces itself on the local network every 3 s.

This app sends no announcement and listens for none. It pairs and connects by an address that the user types.

With an app that follows the contract: neither side shows the other in its list of nearby devices. The user types the address on one of them.
