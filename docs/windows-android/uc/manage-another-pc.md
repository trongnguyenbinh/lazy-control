---
nghiep_vu: manage-another-pc
domain: desktop
summary: See the battery and volume of a paired Windows PC, lock it, put it to sleep, wake it, restart it, shut it down and let it ring; let a phone do the same, see its battery and let it ring
services:
  - repo: Lazy-Control
    classes: [AppHost, ManageWindow, SessionEnd, ManagedPc, PowerCountdown, WakeSender, PcManager, ManageCommand, ManageState, WindowsMachine, Ringing, PcNetwork, PcSession, PcLink, UiBridge]
api: []
db: { tables: [], status: [] }
related: [share-between-pcs, files-between-pcs, use-the-window]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: manage another PC

This describes the code. Tests with a replaced machine cover it. No command has been tried on a real PC; see part L of the
[hardware test](../hardware-test.md). The messages are in the [contract](../../protocol/pc-link.md), the reasons in the
[design](../superpowers/specs/2026-12-28-manage-pc-design.md).

## Purpose

Look after the other PC without walking to it.

## Actors

- Managing PC: its user sees the state of the other PC and sends commands.
- Managed PC: it carries out commands. Nobody confirms each one there, because its user has given the permission before.

## Preconditions

- The PCs are paired and connected, see [share between PCs](share-between-pcs.md).
- `Manage PCs and phones` is on under *Settings*, `Features` on both. It is off at first.
- On the *Devices* page of the managed PC, `May manage this PC` is on for the managing PC, under `Permissions` or `One device`. It is off at first and works in one direction.
- Both PCs have a version of the app that knows managing.

## Main flow

1. The user opens *Devices* on the managing PC. The tile of the other PC shows its battery, if it has one, and its volume.
2. The user chooses a command on the tile. `One device` has the same controls and, under `Power`, also `Restart` and `Shut down`. *Home* has `Lock`, `Ring` and `Wake` as buttons
   with a symbol, and the search with `Ctrl+K` has these three, `Sleep`, restarting and shutting down.
3. The managed PC checks its switch and the permission, answers, and carries out the command.
4. The tile shows the new state, up to 1 second later.

| Command | What happens on the managed PC |
|---|---|
| Volume, `Mute`, `Unmute` | The default sound output changes |
| `Lock` | All control from and to this PC ends, also of a phone, then Windows locks. While it is locked the tile says `Locked` |
| `Sleep` | All control from and to this PC ends, then Windows goes to sleep |
| `Ring` | A tone plays for up to 30 seconds, and a window names the PC that asked. Mute is turned off, and a volume below 50 % is raised to 50 %. `Stop` or `Escape` there, closing the window, or `Stop ringing` on the tile ends it |
| `Restart`, `Shut down`, under `Power` on `One device` | See the next section |
| `Wake` | See the section after it |

## Restart and shut down

1. The user chooses `Options` on the tile, which opens `One device`, then under `Power` chooses `Restart` or `Shut down` and confirms.
2. A window on the managed PC names the PC that asked and counts down from 30 seconds. Control of other devices from there ends at once, so that its user can reach `Cancel`. `Escape` and closing the window cancel as well. The window does not take the keyboard when it opens.
3. At the end all control ends and Windows restarts or shuts down. Programs with unsaved work can stop it, because nothing is forced.

The countdown stops, and the PC stays on, when:

- someone chooses `Cancel` on the managed PC, or the user who started it does on the tile
- the permission or the switch on either PC is turned off
- the connection to the PC that asked is lost; this takes about 1 second to notice
- the managed PC goes to sleep, or the app there is closed
- giving back control takes more than 5 seconds at the end

Another managing PC or phone sees the countdown without `Cancel`.

## Wake

1. The tile of a PC that is not connected shows `Wake`, if that PC was connected before with managing allowed.
2. The app sends the wake packet to every IPv4 network of this PC, three times. For up to 90 seconds the tile says that it is waking.
3. When the PC connects, the tile shows its state again.

Waking depends on the network adapter and its settings on the other PC. Many adapters wake only over a cable, and only from sleep, not after shutting down.

## With a phone or tablet

This part has been tested only with a simulated phone; see part S of the [hardware test](../hardware-test.md). The [design](../superpowers/specs/2026-12-29-android-clipboard-and-manage-design.md) has the reasons.
The device is paired over the network, and `Manage PCs and phones` is on.

**The phone manages this PC.** `May manage this PC` for the phone is off at first. With it, the phone sends the same commands as a managing PC, and this PC checks and answers them in the same way. The
windows for ringing and for the countdown name the phone. A countdown stops when the connection to the phone is lost. If the phone is lost, turn the permission off or choose `Remove this device`.

**This PC sees the battery of the phone and rings it.** The user allows this in the app on the phone. The tile, `One device`, *Home* and the search then offer `Ring` and `Stop ringing`, and the tile shows the battery.
There is no volume, `Lock`, `Sleep`, `Power` or `Wake` for a phone, whatever it reports. For a device joined with its Bluetooth entry, this belongs to the network part.

## Rules

- After ringing, volume and mute go back to what they were. A change that someone made meanwhile stays.
- Ringing ends after 30 seconds, with either stop button, when the PC that asked disconnects, when permission or switch is turned off on the managed PC, before sleep and when the
  app exits. When a second PC asks meanwhile, the first one stays the one that asked.
- A managed PC takes at most 20 commands per second from one PC.
- Volume and `Ring` are offered only when the managed PC has a sound output, `Sleep` only when it reports that it can sleep.
- The ringing window does not take the keyboard when it opens. After it was chosen, it takes keys only once no key was pressed for half a second.
- The managed PC also sends whether it is locked or ringing and the hardware addresses of its network adapters, which are needed to wake it.
- State and commands are never written to a log.
- The hardware addresses are stored on the managing PC in `devices.json`. They go when the managed PC takes the permission away or turns its switch off while connected, and with `Remove this PC`.

## Error paths

| Case | What the app does | Shown on the managing PC |
|---|---|---|
| The managed PC has not given permission, or its switch is off | Carries out nothing | A hint on the tile that names both settings |
| The permission is taken away while a command waits | Carries out nothing | `<name> does not let this PC manage it. …` |
| Too many commands | Leaves out the rest | `<name> did not carry out the command because it is busy. …` |
| There is no sound output | Leaves out the volume | `<name> cannot do this now. …` |
| A phone has not allowed this PC, or has an older version of the app | Offers no `Ring` | A hint on its tile that names the app on the device |
| A phone cannot ring, for example during a call | Rings nothing | `<name> cannot ring now, …` |
| The other PC has an older version of the app | Offers no managing | The notice that names the PC that needs an update |
| Windows reports an error, or does not lock within 3 seconds | Reports it | `<name> could not carry out the command …` |
| A device does not give control back within 10 seconds | Neither locks nor sleeps | The same message |
| No answer comes within 5 seconds | Sends nothing again | `<name> did not confirm the command. It may still take effect.` |
| A program or a person on the managed PC stops the restart at the screen of Windows, or that PC slept or was too slow at the end | Stays on, and the app there keeps running | `<name> did not restart or shut down. …` |
| A PC does not connect within 90 seconds after `Wake` | Ends the waiting | `<name> did not answer. …` |
| The app cannot see when Windows ends | Starts all the same. It closes when a restart is only tried, and has to be opened again | On the *Devices* page: `Lazy Control cannot see when Windows ends. …` |

## API and database

The app has no API and no database.

## Settings

The registry key `HKCU\Software\LazyControl` holds `ManagePcs`, 1 for on. `devices.json` has two more fields for a PC: `ManagesThisPc`, `false` at first, and
`WakeAddresses`, the hardware addresses for `Wake`.
`Remove this PC` turns the first off and deletes the addresses.
