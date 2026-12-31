---
nghiep_vu: edge-switching
domain: desktop
summary: How mouse and keyboard input moves from the PC to a device at a screen edge or by shortcut, and back
services:
  - repo: Lazy-Control
    classes: [InputHook, HookInput, InputRouter, ScreenLayout, EdgePush, EventQueue, SwitchController, PointerModel, MotionScaler, BlePeripheral, MouseCenter, ShakeDetector, RingWindow]
api: []
db: { tables: [], status: [] }
related: [control-a-device, control-a-pc-with-a-phone]
kb:
  type: flow
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Flow: edge switching

This describes the code in `windows/src/LazyControl.Core`. It has not been tried with a real device. The user's view is in
[Control a device](../uc/control-a-device.md).

## States

| State | Input goes to |
|---|---|
| Local | The PC. The app only watches |
| Remote | One device. The hook hides mouse and keyboard input from the PC |

| State | Event | Next state |
|---|---|---|
| Local | Push past an edge where an allowed, calibrated device is placed | Remote |
| Local | `Ctrl+Alt+CapsLock` with a connected, allowed device | Remote |
| Local | `Ctrl+Alt+CapsLock` without a device that can be entered | Local. The header names the reason, and the pill too for 4 seconds unless the window is the active one |
| Remote | The pointer estimate passes the return edge | Local |
| Remote | `Ctrl+Alt+Q`, `Ctrl+Alt+Del`, *Return mouse and keyboard to this PC* in the tray menu, or `Back to this PC` in the header of the window | Local |
| Remote | `Ctrl+Alt+CapsLock` | Remote on the next device, or Local after the last one. Local with the reason, shown as above, when the next device refuses |
| Remote | `Ctrl+Alt+R` on a calibrated device | Remote on the same device, entered again |
| Remote | Device disconnected, permission withdrawn, or sending failed | Local |
| Remote | Windows dropped the hook, or handling an event failed | Local |
| Remote | Session switch such as locking or unlocking Windows, sleep, or wake | Local |
| Remote | Calibration of any device starts | Local |

The tray item and the button in the window cannot be clicked with the PC's mouse while a device is controlled, because that mouse moves the device's pointer. Use
`Ctrl+Alt+Q`.

A device that reconnects never takes over by itself.

While a phone controls this PC, the state stays Local and the PC's own mouse can cross an edge. Movement that the phone causes is injected input, which `HookInput` ignores, so the phone cannot push the pointer over an edge or press the
shortcuts. When a device is entered, the phone gets `takeBack` before the device gets `enter`. `Ctrl+Alt+Q` then stops the phone, see [control a PC with a phone](../uc/control-a-pc-with-a-phone.md).

## Path of an event

1. `InputHook` receives mouse and keyboard events from Windows. `HookInput` decodes them and ignores input injected by other programs.
2. `InputRouter` decides whether an event belongs to the PC or the device, and recognises the shortcuts. In Remote it hides the event
   from Windows.
3. `EventQueue` keeps the order. Consecutive movements with the same buttons are added up; keys and clicks are never merged.
4. `SwitchController` handles one event at a time and waits 8 ms after each movement report.
5. `BlePeripheral` sends the report to the selected device only.

## Entering at an edge

1. The hook reports a mouse position outside every screen. `ScreenLayout` finds the nearest screen, the edge and how far along it the
   pointer is.
2. `EdgePush` adds up the distance beyond the edge. It fires at 15 pixels, and starts again after 500 ms without a push or when the
   edge changes.
3. Nothing happens if the pointer is locked, the [key for crossing](#key-for-crossing) is not held, a calibration is running, a mouse button is held on the PC, or the edge has no allowed and calibrated device. If the
   device is not connected, input stays on the PC.
4. The router switches to Remote. The PC's cursor moves to the centre of the primary screen, where it stays.
5. `PointerModel` sends the device's pointer into a corner on the entry side, waits 150 ms, moves it to the matching height or width
   just inside the edge, and waits 150 ms again. Movement collected meanwhile is dropped; clicks and keys are kept.

A key held on the PC while crossing stays with the PC: its release goes to the PC and the device never sees it.

## Returning at an edge

The device does not report its pointer, so `PointerModel` estimates how far it is from the return edge.

- Movement away from the edge counts `AwayFactor` times (default 2.4), limited to the calibrated size. Movement towards it counts once.
  An error then means a longer push, not an early return.
- After the estimate reaches the edge, the user must push on by more than `ReturnMargin` of the screen (default 4%). The push starts
  again after 400 ms without a push past the edge, or on any movement away.
- During entry and the first 500 ms after it, the model does not return.
- The app does not return while a mouse button is held, the pointer is locked or the key for crossing is not held.

On return, a device that is still connected gets reports that release every key and button. The PC's cursor then appears 3 pixels inside the edge, at the
matching position. After `Ctrl+Alt+Q` it stays at the centre of the primary screen.

## Key for crossing

The user can choose Ctrl, Shift or Alt under *Devices*, `Mouse and keyboard`. The left and the right key count. Without a choice the push alone crosses.

| Way | Who decides | What happens |
|---|---|---|
| From this PC to a device | This PC | Only pushes made while the key is held are added up |
| Back from a device over Bluetooth | This PC, with its estimate | The estimate goes on without the key; the return waits for a push while the key is held |
| Back from a PC or an Android device over the network | The other device reports the push with `edge`; this PC decides whether to send `leave` | This PC ignores an `edge` that arrives while the key is not held. The other device reports the next push again |
| Another PC controls this one | The other PC, with its own choice | This PC sends `edge` at every push. The choice made here has no effect |
| A phone controls this PC | This PC, for its own mouse | This PC sends no `edge` to a phone. Pushes with its own mouse cross as without a phone |
| The controlled device ends control with `takeBack` | The controlled device | Control ends at once, without the key |
| An Android device controls a PC, seen from the device | The user of the device | No edge and no key. The first touch or key on the page *Remote* sends `enter` without `edge`. `leave` follows 10 s after the last input, or at once when the page goes away, see [use the phone as touchpad](../uc/use-the-phone-as-touchpad.md) |

The shortcuts, `Control` and `Back to this PC` need no key.

- Held on the way out, the key belongs to the PC, as every key held while crossing: the device gets neither the key nor its release.
- Pressed for the way back, the key goes to the device like any other key, because the app cannot know that a push follows. On return the device gets its release, and the PC sees neither the rest of the press nor the release.
- Pressing and releasing Alt alone can open the menu of the window in front, on this PC on the way out and on a controlled PC on the way back. Ctrl and Shift do not do this.
- The app knows the held keys from the hook. When a window that runs as administrator comes to the front while the key is held, Windows hides the release from the hook. The key then counts as held until it
  is pressed and released again.

## Finding the pointer

With `Shake the mouse to find the pointer` on, `ShakeDetector` gets each position of the pointer on this PC. A shake is 5 changes of direction within 800 ms, left and right or up and down, with at least 80 pixels
between them. Moves with a held button do not count and start the count again. After a shake the detector rests for 1 second.

The hook only compares and stores numbers. `RingWindow` draws the ring on the thread of the interface, follows the pointer for 1.2 seconds and disappears earlier when control starts. Clicks pass through it and it refuses the focus.
When animations are off in Windows, the ring appears and disappears without growing or fading; it still stays around the pointer.
While this PC controls a device or is controlled by another PC, nothing is detected. While a phone controls it, a shake of the PC's own mouse is detected.

## Leaving safely

- `Ctrl+Alt+Q` turns Remote off inside the hook, before any Bluetooth traffic. The release reports follow from the queue.
- Once a return is waiting, the app drops a waiting entry, device switch, rotation or paste, so none of them can take the input again.
- Before another device takes over, the current one gets the release reports.
- A send that takes longer than 2 seconds counts as failed.
- A key pressed on the device and released after returning is not passed to the PC.
- After locking, unlocking, sleep or wake, the router forgets every held key.
- The hook is installed again in those cases, on entering a device, and every 5 seconds. If Windows had dropped the old hook while a
  device was controlled, input returns to the PC.
- If the process ends, its hook ends with it.

## API and database

None. Permission, position, calibration and the factors above come from `devices.json`, described under
[Settings](../uc/control-a-device.md#settings). The key for crossing and the switch for the shake are in the registry, described there too.
