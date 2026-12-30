# Where this app differs from pc-link.md

The contract is the protocol of the Lazy Control apps for Windows and Android. Its author is [@hlgaukll](https://github.com/hlgaukll). These differences are not yet discussed.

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

With an app that follows the contract, a gesture presses F13 to F22, which seldom does anything.

What to ask the author: may the contract name these gestures?
