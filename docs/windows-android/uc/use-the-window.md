---
nghiep_vu: use-the-window
domain: desktop
summary: Find a page, a setting or a command in the window, return to this PC from it and choose the theme
services:
  - repo: Lazy-Control
    classes: [MainWindow, UiBridge, UiState, UiTheme, UiMenu, AppHost]
api: []
db: { tables: [], status: [] }
related: [control-a-device, share-between-pcs, files-between-pcs, manage-another-pc, keep-clipboard-history, see-the-activity]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-28
  repos: [Lazy-Control]
---

# Use case: use the window

This describes the code. The steps to try it are in part N of the [hardware test](../hardware-test.md). The reasons for the menu are in the
[interface design](../design/README.md).

## Purpose

Reach every page, setting and command of the app with the mouse or with the keyboard alone.

## Actors

- User: works in the window of Lazy Control.

## Preconditions

- The Microsoft Edge WebView2 Runtime. Without it the window shows only a text.

## Menu

The window opens on *Home*. A group folds and unfolds with its title and stays that way after a restart. Opening a page of a folded
group unfolds it.

| Group | Pages that work | Pages with the mark `Not available yet` |
|---|---|---|
| | Home | |
| Devices | Devices, Add a device | Browser access |
| Share | Files, Clipboard, Notifications | Continue |
| Screens and sound | | Screens, Sound and media, Camera |
| Control | Automations | Remote and Deck, Terminal |
| Phone | Photos and files, without albums and photos yet | Messages and calls |
| App | Activity, Shortcuts | Plugins |
| At the bottom | Settings | |

A page with the mark says in one or two sentences what it will do and has no controls. In the menu it has a small circle, which a screen reader
reads as `Not available yet`. Four pages have tabs:

| Page | Tabs that work | Tabs with the mark |
|---|---|---|
| Devices | Position and devices, Permissions, Mouse and keyboard, One device | |
| Files | Send and receive, QR code | Shared folders |
| Notifications | Recent, Rules | |
| Settings | General, Features, Appearance, Network, About | Protected windows |

*Home* shows up to 5 devices, sending files, the 3 latest transfers, what plays on devices that allow it and, while `Keep what I copy` is on, copied content. Without a device it shows `Start here` with three steps.

## Where the switches are

| Switch | Places |
|---|---|
| Start with Windows | Settings: General |
| Over the network | Add a device; Settings: Features and Network |
| Shared clipboard with PCs and phones | Clipboard; Settings: Features |
| Keep what I copy | Clipboard; Settings: Features |
| Files with PCs and phones | Files; Settings: Features |
| Share notifications, Show what plays on other devices | Notifications; Settings: Features |
| Photos and files of the phone | Photos and files; Settings: Features |
| Manage PCs and phones | Settings: Features |
| Run automations | Automations; Settings: Features |
| Lock the pointer to the current device, Shake the mouse to find the pointer | Devices: Mouse and keyboard |

The places show the same switch, so a change in one is seen in the others. All are off at first.

## Search

1. The user presses `Ctrl+K` in the window or chooses `Search` in the header.
2. The user types one or more words. The list shows the pages, tabs, devices and commands that contain every word. Case and Vietnamese accents do not matter.
3. The user chooses an entry with the arrow keys and `Enter`, or clicks it. `Escape` closes the search.

Commands are returning to this PC, `Send files` to a connected device, `Open folder`, and for a PC that may be managed `Lock`, `Sleep`, `Ring`, `Wake`, restarting and shutting
down. The last two ask first. Single switches are not in the list; their tab is.

## Return to this PC

The button `Back to this PC` with `Ctrl+Alt+Q` is in the header of every page. It is filled while this PC controls a device or is controlled by another PC, and
the line under the page title names that device. In a window up to 1020 pixels wide only the keys are shown on the button.

While this PC controls a device, its own mouse and keyboard do not reach the button; `Ctrl+Alt+Q` always works. While another PC controls this one, the
button takes control back.

While a phone controls this PC, the button says `Stop <phone>` and stops it until it is allowed again. After the phone has ended control the button keeps this text for 10 minutes, not filled and without the keys, because `Ctrl+Alt+Q` stops a phone
only during control. The menu of the tray icon has the same entry. See [control a PC with a phone](control-a-pc-with-a-phone.md).

## Theme

Under *Settings*, `Appearance`, `Theme` is `System`, `Light` or `Dark`. `System` follows Windows and is the choice at first. The change is seen at once and kept after a restart.

## Countdown of another PC

While a PC that may be managed counts down to a restart or to shutting down, its tile and *Home* show it. Every other page and tab shows a line with its
name at the top. A screen reader reads the countdown on all of them.

## Error paths

| Case | What the app does | Message |
|---|---|---|
| No entry matches the search | Shows no list | `Nothing found` |
| `Ctrl+K` while a dialog is open | Nothing | None |
| The saved theme is not one of the three | Uses `System` | None |
| A saved folded group is unknown | Leaves it out | None |

## API and database

The app has no API and no database.

## Settings

The registry key `HKCU\Software\LazyControl` holds `Theme`: `System`, `Light` or `Dark`, and `FoldedGroups`: the folded groups
of `devices`, `share`, `screens`, `control`, `phone` and `app`, separated by commas. The open tab is not saved.
