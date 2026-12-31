---
nghiep_vu: run-automations
domain: desktop
summary: Let this PC do something by itself when a paired device connects, leaves, takes control or sends files
services:
  - repo: Lazy-Control
    classes: [Automations, AutomationActions, KnownDevice, AutomationRule, AutomationStore, AutomationCommand, AppHost, ActivityLog]
api: []
db: { tables: [], status: [] }
related: [see-the-activity, manage-another-pc, files-between-pcs, use-the-window]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: run automations

This describes the code. The rules and the page have automated tests with made-up devices. It has not been tried with real devices; see part AD of the [hardware test](../hardware-test.md).

## Purpose

This PC does something by itself when something happens with a paired device, for example it locks when the phone leaves.

## Actors

- User: makes the rules on the page *Automations*.
- Device: a paired PC, phone or tablet.

## Preconditions

- At least one paired device. `Run automations` is off at first.

## Main flow

1. The user opens *Automations* in the group *Control* and turns on `Run automations`. The switch is also under *Settings*, *Features*.
2. Under `New rule` the user chooses what happens, one device or `Any paired device`, and what this PC then does, and presses `Add the rule`.
3. The rule is in the list and runs from then on. The list shows when it last ran since the app was started.
4. The user turns a rule off or removes it in the list.

| When | Counts as soon as |
|---|---|
| A device connects | the connection exists, also for devices that connect when the app starts |
| A device leaves | it has not been connected for 30 seconds |
| A device takes control of this PC | it moves the pointer or types here. A phone that goes on within 10 minutes counts as the same use, as on the page *Activity* |
| Files arrive | a transfer has ended completely |

| Then | What this PC does |
|---|---|
| Lock this PC | ends the control in both directions, then locks Windows |
| Mute this PC, turn the sound of this PC on | changes the present sound output of Windows |
| Show a message | names the device and what happened, in the small window at the edge of the screen. While a PC controls this one, or this PC controls a device, it is not shown |

## Other flows

**Leaving.** A device that sleeps, loses its network or is out of reach has left, and so has every device when the network of this PC is gone for 30 seconds. Coming back in time stops the wait. Removing a device does not count as leaving. Turning off
`Over the network` counts only for a device that is also joined by Bluetooth and does not connect that way within the 30 seconds.

**Often in a row.** Each rule rests for 10 seconds after it ran. What happens in this time does not run it.

**One device in two ways.** A rule for one part of a joined device is for the whole device. It leaves when neither way is connected.

**Turning off.** `Run automations` stops all rules at once, also those that wait for the 30 seconds. The rules stay in the list.

## Error paths

| Case | What the app does | Message |
|---|---|---|
| The same rule exists, 32 rules exist, or the device is not paired | Adds nothing | `The rule was not added: …` |
| The device of a rule is removed | Keeps the rule, which does nothing. It works again when the device is paired again | `a device that is not paired any more` |
| Windows refuses to lock or to change the sound | Goes on | `A rule for {device} could not be carried out` |
| Control does not end within 10 seconds | Locks this PC all the same | The message above, for 1.5 seconds. It is seldom seen, because this PC is locked, and it is not shown while a PC still controls this one |
| The file with the rules is damaged | Keeps the entries that are valid, and a copy of the file as `automations.json.bad` | None |
| The file cannot be read | Starts without rules and does not replace the file until the next start | At a change: the message for settings that could not be saved |

## Safety

- A device sends no rule and sees none. It can only cause what the user chose, by connecting, leaving, taking control or sending files.
- No rule sends something to another device, starts a program, opens a file or runs a command. Events of notifications, calls and messages start no rule.

## API and database

The app has no API and no database. `protocol/` has no message for this.

## Settings

| Place | Name | Content |
|---|---|---|
| `HKCU\Software\LazyControl` | `Automations` | Switch, off at first |
| `%LOCALAPPDATA%\LazyControl\automations.json` | | For each rule: what happens, the identifier of the device or nothing, what to do, and whether it is on |

The times at which rules ran are only in memory.
