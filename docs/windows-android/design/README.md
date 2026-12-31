# Interface design of both apps

- Status: draft
- Date: 2026-12-28
- Covers: the whole Windows app and the whole Android app, with pages for features that do not exist yet
- Feature list: section 5 of the [full feature design](../superpowers/specs/2026-12-28-desktop-full-features-design.md) and the parts of the [Android app](../superpowers/specs/2026-12-28-android-app-design.md)

Open `windows.html` or `android.html` with a double click. They need no server and load nothing from the network. All content is invented.
A button without an effect in the prototype says so in the dark bar at the top.

## Files

| File | Content |
|---|---|
| `windows.html`, `windows.js` | The Windows app |
| `android.html`, `android.js` | The Android app: phone, phone sideways, tablet |
| `ui.css` | Tokens, components, both frames |
| `ui.js` | Component functions, languages, state bar, dialogs |
| `icons.js` | Icon symbols, one `<symbol>` per line, ready to copy into `index.html` of the app |
| `strings.en.js`, `strings.vi.js` | All texts, with the same keys |

The bar at the top belongs to the prototype, not to the app. It chooses the state of the page (normal, empty, not connected, switched off, missing
permission, error), the size, the language and the theme. `Show` opens the first start, the pairing dialog, the small windows outside
the main window, the Share page, the notifications of Android and the widgets. The address in the browser holds these choices, so a view can be linked:
`windows.html#page=files&tab=qr&state=normal&theme=dark`.

## Principles

1. What is real stays visible. A feature that does not exist has the mark `Not available yet`, one under construction has `In progress`. One switch in the bar hides the marks. In the
   menu the same marks are a hollow and a half-filled dot.
2. Every page of a feature has the same order: mark, switch of the feature, device, content, permissions. The switch starts off in the app; the prototype shows most pages switched on so that
   their content can be seen.
3. Permissions belong to a device. *Devices*, *Permissions* shows all of them in one table; a feature page shows only its own rows of that table.
   A paired browser is not a device with a position: its permissions are in the same kind of table on *Browser access*, one column per browser.
4. Restart, shut down, sharing a screen, opening a terminal and deleting ask first. The focus starts on *Cancel* where the action is destructive. Deleting means: a paired device or browser, a saved layout, an app on
   the phone, and *Clear all* of a list. A single Deck button is removed at once and can be brought back with *Undo*, which stays until it is used or another button is removed. Taking one entry out of a list
   (copied content, notification, transfer, shelf) acts at once and has no undo; it deletes no file.
5. `Ctrl+Alt+Q` is in the header of every page at every window size, and first on *Shortcuts*. While another device is controlled, its button is filled.
6. A device that is watched, heard or controlled shows who does it, with a button to stop. The same holds for its microphone, its camera and a terminal that is open on it. Windows shows a small window and a line on the
   page of the feature, Android a notification and a line on the page.
7. Both apps use the same tokens, components, names and icons.

## Menu of the Windows app

20 pages in 6 groups. *Home* stands above the groups and *Settings* stays at the bottom while the rest scrolls. Groups fold.

| Group | Page | Tabs | Phase | State |
|---|---|---|---|---|
| | Home | | 1 to 3, order of cards 6 | New page. The cards for devices and files show data that exists today |
| Devices | Devices | Position and devices, Permissions, Mouse and keyboard, One device | 1, 3 | Works today: positions, tiles, permissions, managing, media keys. Planned: the parts with a mark |
| | Add a device | | 1 | Works today: network, address, firewall, Bluetooth. Planned: QR code (5), Wi-Fi Direct, Bluetooth link, joining all (6) |
| | Browser access | Access, Notes and pictures | 5 | Planned |
| Share | Files | Send and receive, Shared folders, QR code | 2 | *Send and receive* and *QR code* work today. *Shared folders* is planned |
| | Clipboard | | 1, 6 | Shared clipboard, on Windows also with a phone, and the list of copied content work today. The QR code is planned |
| | Notifications | Recent, Rules | 3 | Built on Windows, not tried with a device. Copying one-time codes is left out |
| | Continue | | 6 | Planned |
| Screens and sound | Screens | View, Share, Apps in windows, Extra display | 4, 7, 9, A6, A8 | Planned |
| | Sound and media | | 3, 4, 7 | Planned |
| | Camera | | 4, 7, A6 | Planned |
| Control | Remote and Deck | Deck, Remote, Window layouts | 5, 7 | Planned |
| | Terminal | | 3 | Planned |
| | Automations | | 6 | Planned |
| Phone | Messages and calls | Messages, Calls | A7, 9 | Planned |
| | Photos and files | Photos, Files on the phone | A5 | Switch, choice of the phone and states work today, albums and photos are planned |
| App | Activity | | 3, not in the feature list | Works today |
| | Shortcuts | | 1, 6 | List works today. A shortcut per device and changing them are planned |
| | Plugins | Installed, Browse | 6 | Planned |
| | Settings | General, Features, Appearance, Network, Protected windows, About | 1, 6, 8 | Start with Windows, language and four switches work today |

"Works today" was read from the code of `develop`; it was not tried on hardware for this design.

What was merged, and why:

| Merged | Reason |
|---|---|
| View, share, app windows, moving windows and extra display into *Screens* | They share the picture connection, the quality setting and the permission |
| Now playing into *Sound and media* | One card is too little for a page, and both change what is heard |
| Remote, Deck and window layouts into one page | On the PC all three only decide what a phone may do |
| Shelf, transfers, shared folder, synced folder and QR code into *Files* | The user looks for a file, not for the way it travels |
| Mouse and keyboard settings into *Devices* | They depend on the position map, which is there |
| Phone tools (ring, unlock, internet) into *Devices*, *One device* | They act on one phone |
| Features, appearance, protected windows and updates into *Settings* | Set once and rarely opened |

Where the design leaves the feature list:

| Feature list | Design | Reason |
|---|---|---|
| Automations come in phase 6 as a plugin | *Automations* is a page of its own, with its own switch | A rule acts on devices, files and calls, and the user has to see which rules run and stop them in one place. A plugin is something one installs first; the page can still be delivered by a plugin of ours |
| AI agents, key mapping, crossing animations, LocalSend, command line, notepad and canvas as plugins | On *Plugins*, as listed. Crossing animations also have a choice in *Devices*, *Mouse and keyboard* | The choice belongs to crossing the edge |

*Activity* stays a page of its own: it answers who did what on this PC, which matters more as more devices get access.

## Menu of the Android app

| Tab or page | Part | State |
|---|---|---|
| Home | A1, A2 | In progress, with the battery, volume and commands of the PC (A2). *Remote* has a button here; the other shortcuts are A4 |
| Connect | A1 | In progress. QR code, cable and phone to phone are planned |
| Screen | A6, 7 | Planned |
| Files | A1, A5 | In progress. Throwing a file is A5 |
| More: Clipboard, Notifications, Activity | A3 | Planned. *Send clipboard* is a page of its own, opened from *Home*, the tile and the notification |
| More: Remote and Deck | A4 | In progress. Touchpad, keyboard, presentation and media keys are on the page *Remote*, opened from *Home*. Air mouse, gamepad and Deck are planned |
| More: Sound and media, Camera | A3, A6 | Planned |
| More: Messages, calls and photos | A5, A7 | *May see photos* works today for each PC, without photos on the PC. Messages and calls are planned. The content itself is in the phone's own apps |
| More: Continue | phase 6 | Planned, in no part of the Android spec |
| More: General | A1 to A3, A8 | Name, staying connected and licences are in progress |
| Share page, notification of a transfer | A1 | In progress |
| Tile *Send clipboard* | A3 | In progress |
| Notifications from the PC | A3 | Planned |
| Widgets | A2 | Planned. The spec names no part for them; A2 brings their first data |

The Android spec lists *Media* and *Sound* as two pages. The design has one, as on Windows. From 760 px width on, a list at the left holds all pages and *More* disappears. A phone turned sideways shows
the same list as icons only.

## Tokens

Colours are CSS variables in `:root` of `ui.css`, written with `light-dark()`. The first ten names are those of `app.css`, with the same values.

| Token | Light | Dark | Use |
|---|---|---|---|
| `--text` | `#1d1a2b` | `#f3f1fb` | Text |
| `--muted` | `#5b5670` | `#b3adc9` | Hints, headings of groups |
| `--page` | `#ece8f8` | `#14121d` | Background |
| `--glow-a` | `#d5cbff` | `#34246e` | Glow at the top left |
| `--glow-b` | `#ffdcec` | `#1d2f57` | Glow at the right |
| `--panel` | `#ffffffb8` | `#26233899` | Cards |
| `--control` | `#ffffff` | `#353049` | Buttons, fields, dialogs |
| `--line` | `#1d1a2b1f` | `#ffffff24` | Borders |
| `--accent` | `#7a5cf0` | `#7a5cf0` | Main button, switch, progress. Text on it is white |
| `--accent-text` | `#5134c4` | `#c3b7ff` | Icons, focus ring, accent as text |
| `--accent-soft` | `#7a5cf01f` | `#a08bff2e` | Information, soft icon background |
| `--good`, `--good-soft` | `#17663a`, `#dcf3e5` | `#8fdcae`, `#1c3a2b` | Success |
| `--warn`, `--warn-soft` | `#7a4a00`, `#fdeccb` | `#f3c77a`, `#40311a` | Warning, missing permission, planned |
| `--bad`, `--bad-soft` | `#a3192b`, `#fde0e3` | `#ffb0b8`, `#4a2029` | Error, dangerous action |
| `--bad-solid` | `#b3202f` | `#b3202f` | Confirming a dangerous action. Text on it is white |

An accent colour chosen by the user replaces only `--accent` in the prototype. For the app, each accent also needs its own `--accent-text` and `--accent-soft`.

| Kind | Windows | Android |
|---|---|---|
| Font | Segoe UI Variable Text, Segoe UI | Font of the system |
| Page title | 20 px, weight 600 | 24 px, weight 600 |
| Card title | 14 px, weight 600 | 15 px, weight 600 |
| Text | 14 px, line height 1.5 | 15 px, line height 1.5 |
| Hint | 12.5 px (`app.css` has 12 px) | 13 px |
| Smallest target | 34 px (`--target`) | 44 px |
| Space | 4, 8, 12, 16, 24 px (`--space-1` to `--space-5`) | same |
| Between cards | 10 px | 12 px |
| Corners | control 10, card 16, dialog 24 px | control 14, card 16, dialog 24 px |
| Motion | 0.15 s colour, 0.22 s `--spring` for switch and press; none with reduced motion | same |

Width of the Windows window: above 1020 px everything is shown; below that the header shows shortcuts without words; below 760 px the menu shows icons; below 520 px the header takes two lines.

## Components

Names that exist in `app.css` keep their meaning: `card`, `tile`, `row`, `label`, `hint`, `icon`, `head`, `choices`, `join`, `rows`, `switch`, `volume`, `drop`, `monitor`, `slot`, `primary`, `active`, `away`.

| Component | Class | Function in `ui.js` |
|---|---|---|
| Card with title and tools | `card`, `card-head` | `card` |
| Card with lines between rows | `card list`, `list-rows` | `listCard` |
| Row with icon, title, hint and control | `row`, `label` | `row`, `switchRow`, `choiceRow` |
| Entry of a list (was `exchange`) | `entry`, `about` | |
| Button | `button`, with `primary`, `quiet`, `danger`, `icon-only` | `button` |
| Tabs of a page | `tabs` | `tabs` |
| Choice of a few values | `segmented` | `segmented` |
| Device of a page | `picker` | `picker` in `windows.js` |
| Message in a page | `banner` with `info`, `good`, `warning`, `error` | `banner` |
| Page without content | `card state` | `stateCard` |
| Page of a feature | | `featurePage` |
| Table of permissions | `table-scroll` | `matrix` in `windows.js` |
| Slider with its value | `volume` | `slider` |
| Mark of what is missing | `mark`, `dot`, `planned-note` | `mark`, `plannedNote` |
| Dialog | `overlay`, `dialog`, `actions` | `openDialog`, `confirmFirst` |
| Short message | `#toast` | `toast` |
| Window outside the app | `pill`, `popup` | |

## Moving a page into the Windows app

- `ui.css` styles `button.button`; `app.css` styles every `button`. Move the class, or the menu and the tabs get the look of a button.
- The frame is `.windows` inside `#frame`. In the app `body` takes its place, and `@container frame` needs `container: frame / inline-size` on an element around it.
- Keep `app-region: drag` and the glyphs of the window buttons from `app.css`. The prototype has neither.
- Dialogs are `div` elements so that the bar stays usable. The app keeps its `<dialog>` elements.
- Texts: keys without a prefix that exist in `en.json` have the same text there. The others are new. Keys that start with `a.` are for Android; without the prefix they are
  names in `strings.xml`, and `{0}` becomes `%1$s`. Leave out `bar.*`, `mark.*`, `sample.*` and `qr.sample`; they belong to the prototype.
- Pictures of screens, cameras, photos and QR codes are drawn with CSS and stand for real content.

## Windows pages: what exists and what is missing

This list was made before the menu came into the app. [Pages in the Windows app](#pages-in-the-windows-app) says what was added since.

"Exists" names actions that the page sends today and fields of `UiState`, `UiFiles` and `UiManaged`.

| Page | Exists | Missing |
|---|---|---|
| Frame | `minimize`, `maximize`, `close`, `state.status` | An action to return to this PC (the tray has it), whether a device is controlled as its own field, number of open transfers, search |
| Home | `state.devices`, `files.exchanges`, `chooseFiles`, `chooseFolders`, `lock`, `ring`, `wake` | Order and choice of cards, all cards of planned pages |
| Devices, position | `place`, `unplace`, `calibrate`, `hit`, `cancelCalibration`, `approve`, `volume`, `mute`, `unmute`, `lock`, `sleep`, `ring`, `stopRing`, `wake` | Commands to all PCs at once |
| Devices, permissions | `controlsThisPc`, `receivesClipboard`, `sendsClipboard`, `receivesFiles`, `sendsFiles`, `managesThisPc`, `sendsNotices`, `receivesNotices`, `repliesToNotices`, `seesPlaying` | Permissions for deck, terminal, shared folder, synced folder, continuing (two directions), seeing the screen, controlling what is seen, sound, microphone, camera. A phone or tablet has all of the existing ones. For `controlsThisPc` a hint next to the switch says what it allows |
| Devices, mouse and keyboard | Media keys, volume, Caps Lock and Num Lock go to the controlled device as key presses (`KeyMap`), without a setting; the page only says so. The pointer lock exists only as a shortcut | An action and a field for the pointer lock, every other row. No code was found that keeps the state of Caps Lock and Num Lock the same on both devices |
| Devices, one device | `swapCtrlCmd`, `reverseScroll`, `speed`, `revoke`, `restart`, `shutDown`, `cancel`; `battery`, `charging`, `volume`, `canRing`, `canLock`, `canPower`, `hint`. A phone or tablet shows its battery and `ring` | Address, version and kind of connection of a device, the other phone tools, do not disturb |
| Add a device | `otherPcs`, `pair`, `pairSame`, `pairCancel`, `pairingPage`, `allowFirewall`; `pcs.nearby`, `pcs.ownAddress`, `pcs.question` | QR code, other ways to connect. The permissions right after pairing use existing actions, but the dialog is new |
| Browser access | | Everything. The name `lazycontrol.local` is planned with phase 5, like the local name in the feature list; the page also shows the address, for devices that do not find the name |
| Files, send and receive | `files`, `sendFiles`, `sendWaiting`, `dropWaiting`, `fetchFiles`, `unshelveFiles`, `pauseFiles`, `cancelFiles`, `removeFiles`, `openFolder`, `changeFolder` | Pause all, order, shelf by shaking. `sendFiles` is what dropping does, see below. The card for files that wait after *Send to* (`files.waiting`) exists; it is drawn under `Show`, `Small windows` |
| Files, shared folders and QR code | | Everything |
| Clipboard | `sharedClipboard`, and the two permissions for each PC, phone and tablet. For the list: `keepClipboard`, `searchClipboard`, `copyClipboard`, `removeClipboard`, `clearClipboard`, `clipboardPage`; `UiClipboard` with `UiKept` | Showing a text as QR code |
| Notifications | `noticesPage`, `seeNotices`, `sharedNotices`, `shownPlayers`, `quietNotices`, `allowNotices`, `dismissNotice`, `replyNotice`, `clearNotices`, `hideApp`, `ruleApp`, `resetRules`; for the player on *Home* `player`, `showPlayer`; `UiNotices` | Copying one-time codes, which is left out |
| Photos and files | `photosPage`, `phonePhotos`, `photosPhone`, `retryPhotos`; `UiPhotos` | Albums, photos, the large view, saving, files on the phone, backup |
| Continue, Screens, Sound and media, Camera, Remote and Deck, Terminal, Messages and calls, Plugins | | Everything |
| Automations | `automations`, `addAutomation`, `turnAutomation`, `removeAutomation`; `UiAutomations` with `UiAutomation` | Time, battery and calls as events, ready-made rules, sending a file, editing a rule |
| Activity | `activityPage`, `filterActivity`, `clearActivity`; `UiActivity` with `UiActivityEntry` | None |
| Shortcuts | The five shortcuts | A shortcut per device, changing a shortcut |
| Settings | `startup`, `language`, `sharedClipboard`, `files`, `managePcs`, `otherPcs`, `zoomIn`, `zoomOut`, `zoomReset` | Theme, accent, menu, setup check, first start, service, updates |
| Small windows | Pill, ringing, countdown, dropping at the edge, files that wait, tray menu, notification | A button to stop in the window *controls this PC*, call, being watched, heard, microphone in use, camera in use, open terminal, continuing |

*Activity* never lists typed keys or copied content.

Dropping files, action `sendFiles`: the targets are the two cards with a dashed area on *Files*, *Send and receive*. The card *Send files* sends to the device chosen in *Send to*; the card *Shelf* sends no address and offers the files.
While files are dragged over a card, its border and area take the accent colour; the prototype does this too. Dropping on a tile in *Devices* does nothing, because a tile is dragged itself to change its position. Dragging to
the edge of the screen shows the small window *Let go to send to*.

Not decided, and therefore not said in the texts of the app:

| Row | Open point |
|---|---|
| Android, *Screen*, *Wireless debugging* | Whether the screen and apps in windows need it is decided in part A6. Mouse and keyboard over the network do not, see the [spec](../superpowers/specs/2026-12-28-android-lan-control-design.md) |
| *Messages and calls*, iPhone over Bluetooth | Calls only after a trial, phase 9 |
| *Remote and Deck*, gamepad as a real controller; *Sound and media*, microphone for other apps | Which driver, phase 7 |
| *Screens*, AirPlay | Whether it is built, phase 9 |

## Android pages: what exists and what is missing

The first pages of the Android app are being written. Its texts and icons for A1 exist in that branch; the design uses those texts unchanged, with three exceptions: the number of files on the Share page is a plural there, the
page *General* is new, and the app says *this device* where the design still says *this phone*.

| Page | Needs |
|---|---|
| Home, Connect, Files, Share page, notification of a transfer | Part A1: session, pairing, switch *Files*, two permissions per PC, transfers, shelf of the PC, *Stay connected* |
| Home, card of the PC | A2: `manage` and `manageState` of the contract. The app shows them, see [clipboard and managing](../superpowers/specs/2026-12-29-android-clipboard-and-manage-design.md) |
| Clipboard, Notifications, Activity | A3: new messages in `protocol/` for notifications. `text` and `picture` go in both directions. The switch and the list of the page are not built |
| Remote and Deck | A4: input from a phone is in the contract. The buttons of the Deck are missing |
| Screen, Camera, Sound | A6 |
| Messages, calls and photos | A5 and A7, with the permissions of Android |
| Unlocking, phone to phone, cable | A8. The cable has no part in the Android spec |

## Features without a page

| Feature | Reason |
|---|---|
| Brightness keys, Android TV | Not planned |
| iPhone app, its signing and refreshing | Its owner designs it |
| More languages | The language list grows; no new page |
| Session with an iPhone over Bluetooth (phase 9) | One row on *Messages and calls*. Its battery and media would use the tile and *Sound and media* |

## Icons

[Lucide](https://github.com/lucide-icons/lucide), ISC licence. 48 symbols come from `index.html` of the Windows app. The others were taken on 2026-12-28 from the folder `icons` of the official repository, at commit
`89204a69c8cfa63369fdf300cd89540144ec69be` of `main`. The name in brackets is Lucide's, where it differs:

`home` (house), `notifications` (bell), `quiet` (bell-off), `activity` (rotate-ccw-clock), `continue` (redo-dot), `screens` (screen-share),
`sound` (headphones), `media` (disc-3), `camera`, `remote` (gamepad-2), `deck` (layout-grid), `terminal` (square-terminal), `automations` (zap),
`messages` (message-square), `calls` (phone), `endCall` (phone-off), `photos` (images), `plugins` (puzzle), `browser` (globe), `play`,
`previous` (skip-back), `skip` (skip-forward), `microphone` (mic), `clipboard` (clipboard-list), `copy`, `search`, `check`,
`warning` (triangle-exclamation-point), `error` (circle-exclamation-point), `info`, `right` (chevron-right), `back` (arrow-left), `up` (arrow-up),
`down` (arrow-down), `qr` (qr-code), `refresh` (refresh-cw), `fullScreen` (maximize), `show` (eye), `hide` (eye-off), `appearance` (palette),
`password` (key-round), `fingerprint` (fingerprint-pattern), `battery` (battery-medium), `bluetooth`, `cable`, `edit` (pencil), `upload`,
`apps` (app-window), `extend` (monitor-up), `mouse`, `touchpad` (pointer), `keyboard`, `presentation`, `airMouse` (rotate-3d), `light` (flashlight),
`zoom` (zoom-in), `switchCamera` (switch-camera), `more` (ellipsis), `link`, `note` (sticky-note), `code`, `reply`, `time` (clock), `video`,
`document` (file-text), `syncFolder` (folder-sync), `sharedFolder` (hard-drive), `protected` (shield), `features` (sliders-horizontal), `tablet`,
`laptop`, `ai` (bot), `animation` (sparkles), `picture` (image), `person` (user-round), `drop` (messages-square), `voice` (audio-lines),
`pen` (pen-tool), `connect` (plug), `widgets` (layout-dashboard), `mapping` (keyboard-music), `general` (sliders-vertical), `about` (badge-info),
`internet` (router), `layout` (panels-top-left), `webcam`, `maximize` (square), `minimize` (minus), `textSize` (a-large-small).

## Checks

Done on 2026-12-28 with Microsoft Edge without a window, driven by a script that is not in the repo:

- Every page, tab and state in both languages, light and dark: Windows at 1300, 900 and 480 px, Android as phone, phone sideways, tablet and full width. Looked for cut texts, content outside the frame, sideways
  scrolling, controls without a name, icons and texts that do not exist, contrast below 4.5:1, and on Android targets below 44 px. Nothing is left.
- Contrast was calculated from the colours against `--page`, `--glow-a` and `--glow-b`. Text on drawn pictures was not measured.
- Every button in the content of every page was clicked once, with the dialogs that follow. This and the first check were repeated after the changes from the review.
- Keyboard on Windows: order of the focus, tabs with arrow keys, search, focus kept inside a dialog, `Escape`, `Ctrl+Alt+Q`.
- Both text files have the same keys.

Not checked: a screen reader, high contrast of Windows, other browsers, a real phone. Dragging a device on the map was only tried with events sent by the script.

## Decisions for the apps

Taken by the lead on 2026-12-28; the project owner can change them.

- The Windows app shows the whole menu. A page without a working part carries the mark `Not available yet`, says in one or two sentences what it will do, and has no controls and no invented content.
- *Activity* gets a page on Windows, kept in memory only, together with phase 3.
- The clipboard list stays at 8 hours in memory.
- *Remote*, *Deck* and *Clipboard* keep their English names in the Vietnamese app.

## Pages in the Windows app

The menu of this design is in the Windows app with all 20 pages. This was read from the code on 2026-12-28.

| Pages | State in the app |
|---|---|
| Home, Devices, Add a device, Files, Clipboard, Notifications, Activity, Shortcuts, Settings | With content |
| Photos and files | Switch, choice of the phone and the state of its photos. Albums and photos are `Not available yet` |
| Browser access, Continue, Screens, Sound and media, Camera, Remote and Deck, Terminal, Messages and calls, Plugins | `Not available yet` and what the page will do |
| Tab *Mouse and keyboard* of Devices | Pointer lock, key for crossing and shaking to find the pointer. The other rows of the design are left out |
| Tabs *Shared folders* of Files, *Protected windows* of Settings | `Not available yet` and what the tab will do |

Added with the menu: search with `Ctrl+K`, the action `returnLocal` for the button *Back to this PC*, the action `theme`, and the fields `Theme`, `Version` and `IsBusy` of `UiState` and `KeepsClipboard` of `UiPcs`.

Added for a phone that controls this PC: the actions `stopControl` and `allowControl`, `UiReturn` for the text of the button in the header, and `IsControlling`, `MayBeStopped` and `ControlStopped` of `UiDevice`. The tray icon has a second shape
during that control, a disc with a phone. The page *Remote and Deck* stays without content; the switch is on *Devices*.

Different from the design:

- *Restart* and *Shut down* are only under *One device*.
- The search has no single switches.
- Shaking the mouse shows a ring around the pointer. In the design the pointer grows.
- *QR code* of Files has a field for the text on the tab, not in a dialog. It shows when the link ends, not the time left. It takes no folders. It works while *Files with PCs and phones* is off. The actions are `shareFiles`,
  `shareText`, `chooseNetwork` and `stopSharing`, the state is `UiShare`.
- Not in the app: the accent colour, the order and hiding of pages, the order of the cards on *Home*, the dialog with permissions right after pairing, the first start and the setup check.
- The parts with a mark inside a page that works are left out. Only whole pages and tabs carry the mark.
