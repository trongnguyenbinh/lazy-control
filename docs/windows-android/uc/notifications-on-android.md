---
nghiep_vu: notifications-on-android
domain: android
summary: Show the notifications of an Android device on a paired PC and those of the PC on the device, and see and control what is playing
services:
  - repo: Lazy-Control
    classes: [Mirror, NoticeSource, NoticeViewer, PlayerSource, PlayerViewer, HeldPictures, NoticeListener, NoticeFeed, NoticeReader, NoticeAnswers, PlayerWatch, PostingApps, CodeFinder, PcNoticeShow, PostingPlan, NoticePoster, ScreenLock, LockEvent, MirrorModel, AppsModel, NoticesModel, PlayersModel]
api: []
db: { tables: [], status: [] }
related: [share-clipboard-with-a-phone, control-android-over-the-network, use-the-phone-as-touchpad]
kb:
  type: spec
  status: draft
  owner: hlgaukll
  updated: 2026-12-29
  repos: [Lazy-Control]
---

# Use case: notifications on Android

This describes the code of the Android app. It has not been tried on a device; see part Z of the [hardware test](../hardware-test.md). The messages are in the
[contract](../../protocol/pc-link.md#notifications), the reasons in the [design](../superpowers/specs/2026-12-29-notifications-and-media-design.md). "Device" means an Android phone or tablet.

## Purpose

See and dismiss the notifications of the device on the PC and those of the PC on the device, and control the player of the other one.

## Actors

- User: has the PC and the device.
- PC: a Windows PC that is paired with the device over the network.

## Preconditions

- The device and the PC are paired and connected. *Stay connected* keeps the connection while the app is closed.
- Lazy Control on the PC knows these messages, and its user turned on there what is wanted.

All permissions are per PC and off at first. A PC that pairs again and is still in the list keeps them. None can be added while a PC controls the device.

## Main flow: notifications of the device on the PC

1. The user opens *Connect*, then *Notifications and media* on the card of the PC, and turns on *Gets notifications of this phone*.
2. The first time, the page *Apps that the PC sees* opens. The user turns off the apps that must stay on the device and presses *Confirm and allow*. Only this gives the permission.
3. The page explains the access to notifications and the steps to it. The user presses *Open access to notifications* and turns it on in the settings of Android.
4. The app sends the notifications that are present, silently, and then each new one.
5. The user dismisses one on the PC. The app dismisses it on the device.

With *May reply to notifications* on, the PC can also answer a notification that has a text field for it. Turning off *Gets notifications of this phone* turns this off too.

## Main flow: notifications of the PC on the device

1. On the same page the user turns on *Shows its notifications here* and lets Android show notifications.
2. The app posts the notifications of the PC, grouped by PC. *Notifications* on *Home* lists them all.
3. *Dismiss* removes one on the PC as well. Swiping it away hides it on the device only.

At most 3 are announced within 6 s and 10 within 60 s. The others arrive silently. Android shows the 20 newest, the page up to 50 for each PC.

## Main flow: what is playing

- With *May see and control what plays here* on, the PC sees title, artist, picture and position, and can play, pause, skip and seek. This needs the access to notifications and the confirmed list of apps too.
- With *Show what plays on the PC* on, under *Notifications*, *Home* has a card with the player of each PC that allows it. The app asks the PC only while it is open.

## Locked device

While *Hide the text while the phone is locked* is on, which it is at first, the app removes all notifications of the PC when the screen turns off and posts one for each PC in their place, with the number and the names of the apps. After unlocking they come back without a sound.
The posted notifications with text are marked as secret for the lock screen, so they do not show there either when Android ended the app before it could remove them. At its next start the app removes old ones. A device without a screen lock shows the text again as soon as the screen turns on.
With the switch off, the settings of Android for the lock screen decide. Where they hide the content, only the name of the PC shows.

## Error paths

| Case | What the app does |
|---|---|
| Access to notifications is missing | The page of the PC says so and shows the steps. From Android 13 on it also has the steps for a restricted setting |
| The access is taken away, or Android ends the listener | The PC removes all notifications, and the player goes. When the access is still given, the app asks Android to start the listener again |
| The device cannot give the access: little memory on Android 10 | The page says so. Notifications of the PC still work |
| Android does not let the app show notifications | *Notifications* lists them and says so |
| The app on the PC is too old, or does not show notifications | The page says which of the two it is |
| The PC refuses to dismiss, or does not confirm within 5 s | The entry comes back with *Not allowed there*, *No longer possible* or *Not confirmed* |
| More than 300 messages about notifications within 10 s | The app turns *Shows its notifications here* off for this PC and says so |
| More than 150 states of the player within 10 s | The app hides the player until the user presses *Show again* |
| A picture does not arrive within 10 s | The app shows its own icon and asks again when the entry is next shown |
| The session ends | The posted notifications go. The list and the player stay without buttons |
| The stored list of hidden apps cannot be read | Nothing is sent until the user confirms the list again |

## Rules

- These never leave the device: notifications of Lazy Control, of another user or work profile, ongoing ones, those with a progress bar, of a player, a call or a service, group summaries, those marked as local, and those of hidden apps.
- Nor do those that are secret on the lock screen: marked so by their app, by the settings of their channel or, from Android 12 on, by Android. When the user turned off all notifications on the lock screen, Android 12 and later marks every one like this, and then the PC gets none. Older versions do not tell the app. A change of these settings counts for the next notification or change, not for what the PC already has.
- The player of another user or work profile is not sent, because Android gives an app only the players of its own user.
- The list of apps has those with an icon in the launcher and those that have posted a notification since the app started. The second part is kept in memory only. An app whose name Android does not tell is listed by its identifier.
- Of a notification with a one-time code only the name of the app goes out. The app looks in every text of the notification, also in those it does not send, for 4 or more digits, with or without separators, or for letters mixed with digits, together with a word from a list in both languages. It holds back some that have no code, such as many messages about a payment. It does not find every code, for example one of letters only.
- A permission that is taken away also stops what waits to be sent. It cannot take back what the connection of Android already holds.
- What a PC sent is not sent back to it for 60 s. If it is still there after that, it goes out silently.
- Titles, texts and pictures are never logged and never written to a file. `settings.json` holds the identifiers and names of the hidden apps only.
- What comes from a PC is checked and shown as text. No link is opened.
- While a PC controls the device, *Dismiss* in a notification does nothing.

## Not checked

- Nothing of this was tried on a device.
- Whether the listener survives a day, and whether the names of the settings of Android fit each maker.
- Whether TalkBack reads *Not allowed there* and the like by itself.
- Whether a title or text is ever seen on the lock screen in the moment after the screen turns off.
- Which players give a position and a picture. A picture that a player names only by its address is not sent.
