---
summary: Ordered checklist to try Lazy Control on real devices, starting with the Trial tool
kb:
  type: runbook
  status: draft
  owner: hlgaukll
  updated: 2026-12-28
  repos: [Lazy-Control]
---

# Hardware test

Nobody has run this list yet. It starts with the Trial tool because everything else depends on Windows accepting the Bluetooth
service. Work from top to bottom and write the results in [compatibility.md](compatibility.md).

## What you need

- A PC with Windows 10 build 19041 or later and a Bluetooth 5.0 adapter that supports the peripheral role.
- An Android phone, an iPhone or an iPad. To finish the test, one Android device and one iPhone or iPad.
- The .NET 10 SDK and the source code.
- For step 33, two monitors at different scales.
- For step 39, a Telex keyboard on the device.
- For steps 55 to 61, Inno Setup 6.3 or later.
- For part J, a second Windows PC on the same network. Part J needs no Bluetooth and no other part.
- Part N needs one PC, step 143 also a device, steps 144 and 145 the PCs of parts J and L.
- Part Z needs a PC and an Android device with a debug build of the Android app, on the same Wi-Fi.
- Part AA needs a PC and an Android device with a debug build of the Android app, on the same Wi-Fi. For steps 462 to 474 set `HAS_PHOTOS` in `Parts.kt` to `true` before the build, and use a Windows app that has the page *Photos and files*.
- Part AB needs a PC and an Android device whose app has part AA, paired over the network. For steps 483 to 492 the app also needs step 1b-A of the [design](superpowers/specs/2026-12-29-phone-content-design.md), because it keeps photos off until then. Step 493 needs a second Android device.
- Part Q needs a device with a position, step 202 a second PC.
- Part O needs one PC and an Android device with a debug build of the Android app, both on the same Wi-Fi, and *One device* in the Windows app with a position for a phone.
- Part Y needs two PCs, or a PC and an Android device whose app has notifications, paired over the network. Use messages without private content.
- Part R needs one PC and an iPhone and an Android phone without the app on the same Wi-Fi. It needs no Bluetooth and no pairing.

Run every command in PowerShell in the `desktop` folder. Do not run the Trial tool and the app at the same time.

Words in `code` or *italics* are the English texts of the app. Permissions are on the *Devices* page, under `Permissions` and under `One device`; `Options` on a tile opens `One device`.

If the mouse and keyboard seem stuck, press `Ctrl+Alt+Q`. If that fails, press `Ctrl+Alt+Del`. Keep a way to turn off Bluetooth on the
device within reach.

## A. Windows accepts the Bluetooth service

| Step | Do | Expected |
|---|---|---|
| 1 | Turn Bluetooth on in Windows | It is on |
| 2 | `dotnet run --project src\LazyControl.Trial` | The line that starts with `Open Bluetooth on the phone and choose this PC.` |

**Stop here** if the tool ends with another message, and report the message word for word:

| Message | Meaning |
|---|---|
| `This PC has no Bluetooth. …` | Windows finds no adapter |
| `This Bluetooth adapter cannot act as a mouse and keyboard. …` | No peripheral role; try another adapter |
| `Bluetooth is off. …` | Turn it on and repeat step 2 |
| `Windows refused to set up Bluetooth (<reason>).` | Windows rejects the service, so the app cannot work on this PC as it is |
| `Could not start: <reason>` | Unexpected error |

## B. The device accepts input from the Trial tool

Repeat this part for each device.

| Step | Do | Expected |
|---|---|---|
| 3 | iPhone only: turn on *Settings > Accessibility > Touch > AssistiveTouch* | A pointer can be shown |
| 4 | Open Bluetooth on the device, choose the PC, accept the pairing | `Connected: <name> [<address>]` |
| 5 | Check that the name is your device, then `use <address>` | `Sending to <address>.` |
| 6 | Open a notes app on the device, then `type hello` | `hello` appears |
| 7 | `move 100 100` | The pointer moves right and down |
| 8 | `click` | The device reacts to a click |
| 9 | Open a long page, then `wheel -3` | The page scrolls |
| 10 | `vol` | The volume goes up |
| 11 | `corner`, about 20 seconds | The pointer stops at the same point all 10 times, within about 5 mm |
| 12 | Turn Bluetooth off and on at the device | Note whether it reconnects by itself and whether the address is the same |
| 13 | `quit`, run the tool again, `use <address>`, `type hello` | Same notes. On Android you may have to tap *Connect* or pair again |

- Steps 4 to 10 fail on iPhone and iPad: stop and tell the project owner. The plan then looks at an
  ESP32 dongle.
- Step 11 fails: leave *Position* at *Not set* for this device and skip its edge steps.
- The address changes in step 12 or 13: stop and tell the project owner. Settings are stored by address.

## C. The app: pairing, shortcuts and the hook

Type `quit` in the Trial tool first.

| Step | Do | Expected |
|---|---|---|
| 14 | `dotnet run --project src\LazyControl.App` | The window opens on *Home* and shows `Ready` under the page title. Drag it by the header, then try minimize, maximize, restore and close |
| 15 | Connect the device from its Bluetooth settings | It appears on the *Devices* page as `Not allowed yet` |
| 16 | Press `Ctrl+Alt+CapsLock` before allowing it | The PC keeps the input; the window shows `No device is connected` |
| 17 | Choose `Allow control` | `Drag to a screen edge to set its position` |
| 18 | Press `Ctrl+Alt+CapsLock`, move, type, then press it again | Input goes to the device, then comes back |
| 19 | Go to the device again and press `Ctrl+Alt+Q` | Back on the PC at once |
| 20 | On the PC, press `Ctrl+Alt+ScrollLock` twice | `Pointer locked`, then `Pointer unlocked` |
| 21 | Turn Unikey on at the PC, go to the device and type `aa` | The device receives `aa`; the PC types nothing |

## D. Position, calibration and crossing the edge

| Step | Do | Expected |
|---|---|---|
| 22 | Drag the device to the right edge on the map | `Calibrate before crossing the edge` |
| 23 | With the keyboard only, set `Position` to `Not set`, then to the right edge again | The map follows |
| 24 | Choose `Calibrate screen` and press Enter when the pointer touches the right edge, then the bottom edge | The dialog closes; the device shows `Ready` |
| 25 | Push the mouse past the right edge of the PC's screen | Input goes to the device; the pointer enters at its left side, at a matching height |
| 26 | Push back past the left side of the device | Input returns; the cursor is just inside the right edge |
| 27 | Move around inside the device for a minute, with slow and fast movements | It never returns by itself from the middle |
| 28 | Cross 50 times in a row, fast flicks included | No throw-back, no stuck key |
| 29 | Hold Shift, cross the edge, release Shift, type on both sides | Shift is not stuck on either side |
| 30 | Drag a window to the edge | No switch while the button is held |
| 31 | Lock the pointer and push at the edge | No switch until it is unlocked |
| 32 | Rotate the device, press `Ctrl+Alt+R`, then return over the edge | The pointer goes back to the entry side; returning works |
| 33 | With two monitors at 100% and 150% scale, place the device at an outer edge and cross both ways | It enters and returns at that edge |

- Step 25 fails while step 18 passes: stop and tell the project owner. The code assumes that Windows reports positions beyond the
  screen when the mouse pushes at an edge.
- Step 27 or 28 throws the pointer back: exit the app, raise `AwayFactor` for the device in `%LOCALAPPDATA%\LazyControl\devices.json`
  in small steps up to 3.5, and try again. If it still fails, set `Position` to `Not set` and use shortcuts only.

## E. Options, window and paste

| Step | Do | Expected |
|---|---|---|
| 34 | Choose `Options` on the tile. Under `One device` change `Pointer speed` and `Reverse scrolling`, then enter the device | Both take effect |
| 35 | Apple devices: turn on `Use Ctrl as Cmd (Apple devices)`, then press `Ctrl+C` and `Ctrl+V` on the device | Copies and pastes there |
| 36 | Switch the language under *Settings*, `General`. With `Theme` at `System` under `Appearance`, switch Windows between the light and dark theme | Window and tray menu change language at once; the window is readable in both themes and languages |
| 37 | Close the window during a calibration | The device's pointer stops; Task Manager shows no WebView2 process under Lazy Control |
| 38 | Open the window from the tray, start a calibration and end the WebView2 renderer process in Task Manager, as described below | The pointer stops; the window shows `Could not open the interface: <reason>` |
| 39 | Copy `Xin chào, tôi đang gõ tiếng Việt`, go to a notes app on the device with the Telex keyboard on and press `Ctrl+Alt+V` | The same sentence appears |
| 40 | Copy a text of more than 5000 characters and paste it; press `Ctrl+Alt+Q` before it ends | Typing stops and input is back at once; the window shows that the text is too long |
| 41 | Go to a device and come back | The status pill at the top centre of the primary screen shows `Controlling <device>`, then `Back on this PC` for 1.5 seconds. Clicks pass through it and it takes no focus |
| 42 | Go to the device, paste a long text and press `Ctrl+Alt+CapsLock` before it ends | Typing stops at once. Input goes to the next device, or to the PC if this was the last one; no text appears there |
| 43 | In the window, press `Ctrl+Plus`, `Ctrl+Minus` and `Ctrl+0` | The interface grows, shrinks and returns to its normal size |
| 44 | Set `Pointer speed`, `Reverse scrolling`, `Use Ctrl as Cmd (Apple devices)`, the language and the Windows theme back to what they were | The next steps start from the usual settings |

After step 38, close the window and open it from the tray to get the interface back. If the device cannot type Telex from an external
keyboard, write that in the compatibility table.

For step 38, end the renderer process, not the other WebView2 processes. In Task Manager it is the `msedgewebview2.exe` on the
*Details* tab with the process ID that this command prints:

```powershell
Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" |
  Where-Object { $_.CommandLine -match '--type=renderer' -and $_.CommandLine -match 'LazyControl' } |
  Select-Object ProcessId
```

## F. The mouse and keyboard always come back

While a device is controlled, the PC sees neither mouse nor keyboard. Run the timed commands below in a second PowerShell window,
then go to the device within 10 seconds.

| Step | Do | Expected |
|---|---|---|
| 45 | Turn Bluetooth off on the device while controlling it | Input returns to the PC and the device shows `Not connected`. There is a message only if sending failed first: `Back on this PC because of a connection error: <reason>` |
| 46 | Carry the device out of range while controlling it and press `Ctrl+Alt+Q` | Back on the PC at once. The window may show `Could not release the keys on the device: <reason>` |
| 47 | `Start-Sleep 10; rundll32.exe 'user32.dll,LockWorkStation'`, then go to the device | Windows locks, the password can be typed, and no key is stuck after unlocking |
| 48 | Put the PC to sleep with its power button or lid while controlling the device, then wake it | The app still runs with input on the PC. The device reconnects, or the window says what to do |
| 49 | `Start-Sleep 10; Stop-Process -Name LazyControl -Force`, then go to the device | Mouse and keyboard work normally on the PC |
| 50 | Start the app, go to the device and unplug the USB Bluetooth adapter. With a built-in adapter, write `not tried` | Input returns to the PC. Write down the message in the window; `Bluetooth stopped. …` is expected if Windows reports it |

## G. Restart and privacy

| Step | Do | Expected |
|---|---|---|
| 51 | Exit the app, plug the adapter in, check that Bluetooth is on, start the app again and connect the device | It is still allowed, placed and calibrated |
| 52 | Turn on `Start with Windows` under *Settings*, `General`, restart the PC and sign in | The app is in the tray without a window; the device can be used again |
| 53 | Go to the device, type `zebraquartz47`, and paste the same word. Exit the app and run the command below | No output |
| 54 | Start the app, turn off `Start with Windows` and exit, then sign out and in again | The app does not start at the next sign-in |

```powershell
foreach ($encoding in 'UTF8', 'Unicode') {
  Get-ChildItem "$env:LOCALAPPDATA\LazyControl" -Recurse -File |
    Select-String -SimpleMatch 'zebraquartz47' -Encoding $encoding -List
}
```

## H. Installer

No installer has been built yet. Building it needs Inno Setup 6.3 or later. Exit the app, delete `publish` and both
`src\*\obj\Release` folders if they exist, then run:

```powershell
dotnet publish src\LazyControl.App -c Release -r win-x64 --self-contained -p:DebugType=none -o publish
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" installer\lazy-control.iss
```

The result is `dist\Lazy-Control-Setup-0.1.0.exe`. Try it on a PC without the source code if you can. It is not signed, so Windows
SmartScreen may warn.

| Step | Do | Expected |
|---|---|---|
| 55 | Run the installer and let it start the app | No administrator prompt. The window shows the interface, not an error |
| 56 | Allow a device, choose the other language, turn on `Start with Windows`, restart the PC and sign in | The app is in the tray in that language |
| 57 | Upgrade: with the app running, run the installer again | It says that Lazy Control is running and asks you to exit it. After *Exit* in the tray menu and *OK*, it finishes. The device is still allowed |
| 58 | With the app running, uninstall Lazy Control in Windows settings and choose *No* at the confirmation | Nothing is removed and the app keeps running |
| 59 | Uninstall again and choose *Yes* | The app closes and is removed |
| 60 | Run the commands below | `False`, nothing, `False`, `True` |
| 61 | Install again and start the app | The device is still allowed |

```powershell
Test-Path HKCU:\Software\LazyControl
(Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run).LazyControl
Test-Path "$env:LOCALAPPDATA\LazyControl\WebView2"
Test-Path "$env:LOCALAPPDATA\LazyControl\devices.json"
```

## I. Someone who does not know the app

| Step | Do | Expected |
|---|---|---|
| 62 | Set the app to the language this person reads best, English or Vietnamese. Ask them to pair, allow, place, calibrate and use a device with only the text in the app. One run in one language is enough | They finish without help. Note where they hesitate |
| 63 | Use the app daily for one week | No stuck key and no loss of the PC's mouse or keyboard |

## J. Two PCs

Run the app on both PCs, called A and B here. Use harmless text for the clipboard steps.

| Step | Do | Expected |
|---|---|---|
| 64 | On both, open *Add a device* and turn on *Over the network* | Each lists the other within 10 seconds. If not, choose `Allow in firewall` on both. Note whether Windows showed its own firewall question |
| 65 | On A, choose `Pair` next to B | Both show the same six digits |
| 66 | Choose `Cancel` on B | Both dialogs close, nothing is added |
| 67 | Pair again and choose `Digits match` on both. If B was not listed, type its address instead | Each PC has a tile for the other. It becomes connected within 10 seconds |
| 68 | On A, place B at the right edge | B places A at its left edge |
| 69 | Cross to B before allowing it | Input returns; A shows that B did not accept it |
| 70 | On B turn on `May control this PC`, then cross from A | The cursor enters at B's left edge at a matching height; both pills show the control |
| 71 | On B move over all its monitors, click, drag a window, scroll, type, hold a letter key, use `Win+E` and the volume keys | All work as with B's own mouse and keyboard. Note any lag |
| 72 | Push back past B's left edge, then cross 50 times | No throw-back and no stuck key |
| 73 | While A controls B, move B's mouse; cross again and press `Ctrl+Alt+Q` on B's keyboard | A has its input back at once each time |
| 74 | While A controls B, open Task Manager as administrator on B and click it | A says that B shows a protected window; `Ctrl+Alt+Q` returns |
| 75 | While holding Shift on B through A, unplug the network | A has its input back; Shift is not stuck on B. After plugging in, the PCs connect again by themselves |
| 76 | Allow control the other way and repeat steps 70 to 73 from B | Same results |
| 77 | On the *Clipboard* page turn on `Shared clipboard with PCs and phones` on both and the permissions there, then copy a text and a screenshot on A | Both can be pasted on B |
| 78 | Copy a password from a password manager on A and paste on B | B pastes the earlier content |
| 79 | Turn on `Windows+V` history on B and paste an older entry | Nothing goes back and forth between the PCs |
| 80 | Restart both PCs, start the app | They connect without pairing |
| 81 | On A open B with `Options` and choose `Remove this PC` | A asks first, with the focus on `Cancel`. After that B can no longer reach A |

## K. Files between two PCs

Continue with the PCs of part J, paired again if step 81 was done. Use harmless files.

| Step | Do | Expected |
|---|---|---|
| 82 | Open *Files* on A | It says that files are off |
| 83 | Turn on `Files with PCs and phones` on the *Files* page on both, and `Gets files from this PC` for B on A. Drop a file on the *Files* page of A | A says that B does not accept files |
| 84 | On B turn on `Sends files to this PC` for A, then drop a file and a folder with subfolders on A | Both are in `Downloads\Lazy Control` on B with their dates |
| 85 | Send a file of at least 5 GB. Pause and resume it on A, then on B. Compare `Get-FileHash` on both | Both PCs show the pause; the hashes are the same. Note the time and the network speed |
| 86 | While a large file is sent, control B from A | The pointer stays quick. Note any lag |
| 87 | While a large file is sent, unplug the network for 20 seconds | The transfer waits, then continues and completes |
| 88 | While a large file is sent, exit the app on A, then repeat and exit it on B | The transfer ends on the other PC. After the next start of B, nothing is left in the hidden folder `.lazy-control-partial` |
| 89 | Send the same file twice | The second one is called `name (2)` |
| 90 | Send a program that was downloaded with a browser and start it on B | Windows warns about it as on A |
| 91 | Choose a nearly full USB stick as receiving folder and send a file that does not fit | B says that there is not enough space |
| 92 | In Explorer on A, select files and a folder, then *Send to* and `Lazy Control`. Repeat with the app closed | They arrive on B; the pill on A names B. With the app closed a message says that nothing was sent |
| 93 | On A drop a file on `Shelf`. On B choose `Get` twice, then take it off the shelf | The file arrives twice. The entry goes away on B and stays on A |
| 94 | Turn off `Files with PCs and phones` on A | `Lazy Control` is gone from *Send to* |
| 95 | Turn on `Shared clipboard with PCs and phones` and its permissions on both. On A copy a file and a folder in Explorer, on B paste them into a folder | They arrive with their dates. The *Files* page of B lists the paste |
| 96 | Paste a file of several GB on B. While it runs, copy a text on A, then use another Explorer window on B | The paste ends well and Explorer stays usable. Afterwards B pastes the text |
| 97 | Copy a file on A, end the app on A, paste on B | Nothing is pasted |
| 98 | On A drag a file from Explorer to the edge where B is placed and let go on the strip | The strip lights up, the pill names B, and the file arrives in the receiving folder of B. It stays on A |
| 99 | Drag a window and a marked text to the same edge | Nothing is sent and the pointer stays on A |
| 100 | Repeat step 98 with two monitors of different scale, with swapped mouse buttons, and in a corner where two PCs meet | The strip covers the whole edge and is 4 pixels wide. The files go to the PC that the pill names |
| 101 | Use the *Files* page with the keyboard only | Every button can be reached and used, and the focus is always visible |

## L. Managing another PC

Continue with the PCs of part J. Save all work on both first: steps 107, 108 and 114 to 123 lock, suspend, restart or shut down B. Someone has to be at B.

| Step | Do | Expected |
|---|---|---|
| 102 | Look at the tile of B on A | Nothing about battery or volume |
| 103 | Turn on `Manage PCs and phones` under *Settings*, `Features` on both | The tile of B says what to turn on there |
| 104 | On B turn on `May manage this PC` for A | The tile shows the volume that Windows shows on B, and the battery if B has one |
| 105 | On A drag the volume slider, use it with the arrow keys, then `Mute` and `Unmute` | B follows. The slider does not jump back |
| 106 | Unplug or switch the sound output of B, then change the volume on B itself | The tile follows. Without an output it has no volume and no `Ring` |
| 107 | On both turn on the permissions for control and managing. From B control A, then choose `Lock` for B on the screen of A with the mouse of B | Control ends, no key is stuck, B is locked |
| 108 | Choose `Sleep`, then wake B by hand | B sleeps, wakes, and the PCs connect again. On a PC with Modern Standby this is trial 1 of the design; note the result of `powercfg /a` |
| 109 | Set B to 20 % and mute it, then choose `Ring` on A. Stop it with `Stop` on B; repeat with `Stop ringing` on A, and once without stopping | B rings at 50 % and names A. It ends at once or after 30 seconds, and B is at 20 % and muted again |
| 110 | While B rings, type a text on B. Then change to the window with `Alt+Tab` while typing | The text goes to the other program. Keys pressed while typing on do not stop the ringing |
| 111 | While B rings, unplug the network of A | The ringing ends within 15 seconds |
| 112 | On B turn off `May manage this PC` | The controls on A go away |
| 113 | Use the tile and the ringing window with the keyboard and with Narrator | Every control can be reached and is read with its name |
| 114 | On A open B with `Options` and choose `Restart` under `Power`, confirm, then `Cancel` on B. Repeat with `Cancel` on A | The countdown ends on both, B stays on |
| 115 | Start it again and unplug the network of A | The countdown on B ends within about 2 seconds, B stays on |
| 116 | Start it again and put B to sleep, then wake it | B does not restart |
| 117 | Let A be controlled by B, then choose `Restart` for B on A | The mouse of B is back on B at once and reaches `Cancel` |
| 118 | Open a text with unsaved changes on B, choose `Shut down` on A and wait. Choose `Cancel` on the screen of Windows | B stays on, Lazy Control still runs there, A says that B did not shut down |
| 119 | Save everything on B and choose `Restart` | B restarts. After signing in the PCs connect again |
| 120 | Lock B, then choose `Restart` on A | Trial 2 of the design: note whether B restarts |
| 121 | Put B to sleep, then choose `Wake` on A. Do it once with a cable and once over Wi-Fi | Trial 3 of the design: note both results and the adapter |
| 122 | Shut B down, then choose `Wake` | Note the result. Without an answer A says so after 90 seconds |
| 123 | On B sign out of Windows while the app runs, and once while B rings | Signing out is not held up. After signing in, volume and mute are as before |

## M. Clipboard history

Steps 124 to 132 need one PC, without Bluetooth. Step 133 needs the PCs of part J.

| Step | Do | Expected |
|---|---|---|
| 124 | Open *Clipboard* and turn on `Keep what I copy`. Leave `Shared clipboard with PCs and phones` off | The list is empty |
| 125 | Copy a text in a browser, a text in Notepad and a screenshot with `Win+Shift+S` | Three entries, the newest at the top, the screenshot with a preview |
| 126 | Choose `Copy` on the oldest text and paste it in Notepad. Do the same with the screenshot in Paint | The whole content is pasted; each entry moves to the top |
| 127 | Copy a password from a password manager, then a file in Explorer | Neither appears |
| 128 | Type a word of one text in `Search text`, then clear the field | Only that text, then all entries with their previews |
| 129 | Use the page with the keyboard and with Narrator: `Copy`, `Remove`, `Clear all` | Every control is read with its name, copying and removing are announced, the focus goes to the next entry after `Remove`. `Clear all` asks first, with the focus on `Cancel` |
| 130 | Copy a new text while the focus is on a button of the list | The focus stays on that button |
| 131 | Turn the switch off and on. Copy a text, quit Lazy Control from the tray and start it again | The list is empty both times, the switch is still on after the start |
| 132 | Search `%LOCALAPPDATA%\LazyControl` for the texts copied in this part | Nothing is found |
| 133 | Turn on `Shared clipboard with PCs and phones` as in step 77. Copy a text on B, then choose `Copy` on A on an older entry that was copied on A. Turn `Keep what I copy` off on A and copy again on both | The text from B has the name of B; the older entry can be pasted on B; sharing goes on with the history off |

## N. The window, with the keyboard only

Put the mouse aside. `Tab` and `Shift+Tab` move the focus, `Enter` or `Space` chooses. The focus has to be visible in every step.

| Step | Do | Expected |
|---|---|---|
| 134 | Start the app and open the window | It opens on *Home*. The menu has the groups *Devices*, *Share*, *Screens and sound*, *Control*, *Phone* and *App*, and *Settings* at the bottom |
| 135 | Open each of the 20 pages from the menu | The title is the name in the menu. 10 pages have content: *Home*, *Devices*, *Add a device*, *Files*, *Clipboard*, *Notifications*, *Photos and files*, *Activity*, *Shortcuts*, *Settings*. The other 10 show `Not available yet`, say what they will do and have no controls |
| 136 | On *Devices*, *Files* and *Settings* go through the tabs with the arrow keys | Each tab opens. `Shared folders` and `Protected windows` show `Not available yet` |
| 137 | Fold the group *Phone* with its title. Press `Ctrl+K`, type `photos` and press `Enter` | *Photos and files* opens and the group is unfolded. Fold it again, restart the app: it is still folded |
| 138 | Press `Ctrl+K`, type `appear`, press `Enter` | *Settings* opens at `Appearance` |
| 139 | Press `Ctrl+K`, type `qqqq`, then press `Escape` | `Nothing found`. After `Escape` the page is as before and the focus is back where it was |
| 140 | Switch the app to Vietnamese, press `Ctrl+K` and type `thiet bi` without accents. Switch back | The page *Devices* is in the list, with its Vietnamese name |
| 141 | Under *Settings*, `Appearance`, change `Theme` with the arrow keys to the one that Windows does not use. Choose *Exit* in the tray menu and start the app again | The theme changes at once and is the same after the start |
| 142 | Set `Theme` to `System` and switch Windows between light and dark | The window follows |
| 143 | Control a device with `Ctrl+Alt+CapsLock` while the window is visible, then press `Ctrl+Alt+Q` | While the device is controlled, the button `Back to this PC` is filled and the line under the title names the device. Afterwards neither is so |
| 144 | From B control A. With the keyboard of B, go to `Back to this PC` in the window on A and press `Enter` | The button was filled. A is no longer controlled, B has its input back, no key is stuck |
| 145 | Press `Ctrl+K` on A, type `lock` and choose `Lock` for B. Then choose the command that restarts B, and `Cancel` in the question | B is locked. The second command asks first, and B does not restart |
| 146 | Make the window as narrow as it gets, then repeat step 135 for the 7 pages with content | The menu shows symbols only. Every control can be reached and nothing is cut off |
| 147 | Repeat steps 135 to 138 with Narrator | Pages, tabs and results are read with their names, and `Not available yet` is read for the pages that have it |

## O. Control of an Android device over the network

This is the trial of section 11 of the [design](superpowers/specs/2026-12-28-android-lan-control-design.md). The number of its question is in brackets. Pair the device over the network first, and turn Bluetooth off on it.
Steps 154 to 156 need the debug build, USB debugging and the program `LazyControl.Trial` with the path of `adb.exe`: `lan <path of adb.exe> pair` once, then `click`, `drag` or `stop` in place of `pair`. The program is a PC of its own,
so allow it to control the device as in steps 148 and 149. It opens the page of the delay test itself.
For `pair` the device is on the same Wi-Fi as the PC and shows its page *Connect*. Choose *Exit* in the tray menu of the real Lazy Control on the PC before the program runs, and start it again for step 155 and after step 156.
At the end run `lan forget` and choose `Remove this PC` for `Lazy Control trial` on the device. Turn USB debugging off when the trial is over.
The person who tries it does steps 148 to 153 without help. Texts are those of the Android app.

| Step | Do | Expected |
|---|---|---|
| 148 | On *Connect*, open `Mouse of this PC` on the card of the PC | `This PC can control this device` is off. The page says what control means, and what typing needs on this version of Android |
| 149 | Turn the switch on | The state is `Allowed, but the service below is off.` |
| 150 | Follow the numbered steps under `Service of Lazy Control`. When Android refuses the switch, follow `If Android does not let you turn it on` (7). Do it in English and in Vietnamese, on a Samsung device and, if there is one, on another | The steps fit the menus of the device: the page that opens, the list, the state `Off` and the switch. Note every name that differs, and for restricted settings the exact name and whether it is in the menu with three dots or on the page itself. Back in the app the service is `On.` and both parts with steps are gone |
| 151 | Turn on `Stay connected`, close the app, and give the device a place at an edge on the PC | The PC shows that the device can be controlled |
| 152 | Push the pointer over that edge | The pointer and the sign with the name of the PC appear. The screen stays on |
| 153 | Click, click with the right button, turn the wheel both ways, press the *Back* button of the mouse, push back over the edge | A tap, a long press, scrolling, *Back*. The pointer returns to the PC, and pointer and sign go away |
| 154 | Run `click`, which measures 200 clicks (1). Then run `drag`, which drags on the page for 30 s (2) | `click`: half under 60 ms, 95 % under 120 ms, `passes`. `drag`: 95 % under 150 ms, `passes`, and `The finger stayed down.` The program subtracts the way back through the cable. Note both results, also the lost answers, and that the cable charges the device. The program does not measure Bluetooth |
| 155 | With the mouse of the PC hold the left button and drag without a break for 30 s each: a slider, a list, an icon on the home screen and a line in a drawing app (2) | Look at the thing that is dragged. The knob, the row and the icon stay under the tip of the pointer and come to rest with it. None is dropped before the button is released. The line has no gap and no straight piece where the mouse made a curve. Note what does not hold; there is no number for this step |
| 156 | Run `stop`. It clicks without pause in 10 rounds, then scrolls without pause in 10. In each round touch `Stop` on the sign once, within 20 s after the program asks for it, then choose `Allow again` in the app for the next round (3) | Control ends at the first touch, 20 times of 20. Count the touches: the program shows only when control ended and whether it was `Stop`. A round without a touch within 20 s is printed as `Failed.` It cannot enter before `Allow again` |
| 157 | Not with the program, because its clicks could land on quick settings such as Wi-Fi. Control the device by hand with the real Lazy Control and leave the mouse alone. Pull the notifications down with a finger and tap `Stop`, 10 times with `Allow again` in between | Note the result only |
| 158 | Touch `Move` during control, twice | The sign goes to the bottom and back. The pointer goes on |
| 159 | Hold a button, move an icon and select a text with the mouse. End each with `Ctrl+Alt+Q`, with `Stop` and by turning Wi-Fi off (4) | Nothing is pressed, dropped or changed |
| 160 | Click buttons in several apps, and in a dialog of Android that asks for a permission (5) | They work with the pointer above them. The tip of the pointer is the place that is touched |
| 161 | Turn the device during control, also while the left button is held | The held finger is cancelled. Pointer and sign stay on the screen, and clicks still hit the tip of the pointer |
| 162 | Restart the device, unlock it and do not open any settings (6) | The PC can control it. Note how long it took |
| 163 | Touch `Stop`, then restart the device | The PC cannot control it until `Allow again` |
| 164 | Send a file of 1 GB and move the pointer meanwhile (8) | No visible jump |
| 165 | Lock the device with the power button during control. Then try to enter while it is locked, and again after unlocking (9) | Control ends at once. Entering works only after unlocking |
| 166 | During control choose *Lockdown* in the power menu, if the device has it | Control ends within a second |
| 167 | With the mouse of the PC open Lazy Control, and share a photo to it. Then end control. Share a photo by hand, and only then control the device and end control again | During control both show only `The pages of Lazy Control are closed while a PC controls this device.` and `Stop`. Afterwards the first share says that a PC controlled the device and has no `Send`. The one shared by hand still has its photo and `Send` |
| 168 | By hand choose `Choose files`, then control the device and choose a file with the mouse of the PC. End control and open *Files* | Nothing is sent. The app says why |
| 169 | Touch the screen with a finger while the PC drags something | The drag ends. For 1 second the pointer moves but clicks do nothing, then the mouse works again |
| 170 | Turn the service off in the settings of Android during control. Do it again while the PC holds the left button on an icon of the home screen, with the settings beside it in split screen or a second person | Pointer and sign go away, and the PC has its pointer back. With the held button, look whether the icon stays lifted or a button stays pressed, and whether the next touch with a finger works at once. Note what happens to the icon: the app tries to lift the finger, but Android may no longer take it |
| 171 | Leave the device alone during control for longer than its screen timeout, then end control | The screen stays on during control and turns off afterwards |
| 172 | Use the page of step 148 with TalkBack and with a keyboard. Look at the sign with TalkBack | Every control is read with its name and can be reached. Each numbered step is read as one item with its number. The sign never has the focus of the keyboard |

## P. Typing on an Android device over the network

For Android 13 or later, tried on the Tab S9 after part O. Bluetooth stays off on the device. The number of the question in section 11 of the [design](superpowers/specs/2026-12-28-android-lan-control-design.md) is in brackets.
Turn the service of Lazy Control off and on once after the update. Use made-up text and a made-up password. All typing is done on the keyboard of the PC while it controls the device, unless a step says otherwise.

| Step | Do | Expected |
|---|---|---|
| 173 | Set the language of the device to English, then to Vietnamese, and look at `Vietnamese with Telex` on the page `Mouse of this PC` each time. Then change the switch and change the language again | Off in English, on in Vietnamese. After the change by hand it stays as chosen |
| 174 | Read the page of the service in the accessibility settings of Android | It says that the service types what the PC sends and keeps none of it, and that it compares the letters before the cursor with the word just typed. Note any new warning of Android |
| 175 | With Telex on, click into a notes app and type the keys `Tieengs Vieetj dduwowcj gox ddungs` at normal speed, 10 times (10) | `Tiếng Việt được gõ đúng` 10 times of 10. No letter is missing, doubled or in the wrong place |
| 176 | The same in a chat app, in the search field of an app, and in the address bar of a browser (10) | As in step 175. Note each app and how often it was right, also when the app completes words by itself |
| 177 | Press Enter in the notes app, the search field, the address bar and the chat app. Then press `Shift+Enter` in the chat app | A new line, the search, the page. For the chat app note what each of the two does |
| 178 | Type `aa1dd` into a password field with a button that shows the password, then into a field for an e-mail address. Type digits into a field for a phone number, with the keys above the letters and with the number pad | `aa1dd` in both, unchanged. The digits appear (11) |
| 179 | Turn Telex off and type `vieetj` in the notes app. Turn it on and repeat | `vieetj`, then `việt` |
| 180 | Type `vieetj`, press Backspace once and type `t`. Then hold Backspace | `việ` after one Backspace, then `việt`. Held, it deletes on until it is released |
| 181 | Hold `a` for 2 s | One letter, then after half a second it repeats evenly. It stops at the release, and no `â` appears |
| 182 | Move with the cursor keys, *Home*, *End*, and with Shift held. Type in the middle of a word | The cursor moves and the text is selected. The first key replaces the selection. What is typed goes where the cursor is |
| 183 | Press `Ctrl+A`, `Ctrl+C`, `End`, `Ctrl+V` in the notes app, the chat app and the browser | Everything is selected, copied and pasted once. Note each app that does something else |
| 184 | Copy Vietnamese text with several lines on the PC, click a field on the device and press `Ctrl+Alt+V`. Do it with Telex on and off | The text appears as on the PC both times. Note what a chat app does with the line breaks |
| 185 | Type `vie`, touch another place in the text with a finger, and type `etj` there | `ẹt` appears at the touched place. The first word does not change |
| 186 | Do steps 175 and 180 with the keyboard on the screen visible, then hidden. Then type half a word on the screen, without a space, and go on with the PC | The same result in both cases. The half word from the screen stays |
| 187 | Type a word, and press Tab or click the next field at once and go on typing. Then copy text on the PC, click a second field and press `Ctrl+Alt+V` at once | Each word is in its own field. Nothing is deleted in the second. Note where the copied text went |
| 188 | Type in a terminal app, if there is one: letters, `Ctrl+C`, cursor keys (11) | Note what works. Text without Telex is right there |
| 189 | Press keys while no field has the focus, on the home screen and in a list | Nothing happens, and no text appears later. Note each app where a key does something |
| 190 | Before control, open *Connect* in Lazy Control and touch the field for the address. Then control the device and type | The pages are covered. After control the field is empty |
| 191 | Hold a key and end control with `Ctrl+Alt+Q`, then with `Stop` | The repeating ends at once. Afterwards the keyboard on the screen works as before |
| 192 | Install on a device with Android 10 to 12, if there is one, turn the service on and open `Mouse of this PC` | The service starts. The page says that typing needs Bluetooth and has no switch for Telex. The mouse, `Esc`, the Windows key and `Alt+Tab` work |
| 193 | In a text of made-up words, type `vie` at the end, touch the middle of another word with a finger and at once press `t`, `j`. Do it 10 times, each time in another word, and once more with a click of the mouse instead of the finger | No letter that was there before is deleted or changed. The keys appear at the new place |
| 194 | In a field with a limit of characters, such as the name of a contact or a device, type until it is full. Then press `a`, `s` and `w` after a vowel | Nothing but the last word changes, and nothing before it is lost. When the full field already ends in the same letter as the key it refused, a following key can change that letter: this is known. Note what the field shows |
| 195 | With Telex on, type a made-up Vietnamese paragraph of about 50 words as fast as possible in a chat app, then in a browser: in the address bar and in a text field of a page | Every word is right. Note each wrong word, any word whose accents stayed letters, and whether the letters fall behind the keys |
| 196 | While the PC types fast in the same browser, touch `Stop` on the sign, 5 times | Control ends at the first touch without a delay |

## Q. Crossing the edge and finding the pointer

Needs a device with a position. Steps 198 to 200 once over Bluetooth, once with an Android device over the network and once with a second PC, as far as they are there. The settings are on *Devices*, `Mouse and keyboard`.

| Step | Do | Expected |
|---|---|---|
| 197 | Turn on `Lock the pointer to the current device` and push at the edge. Press `Ctrl+Alt+ScrollLock`, then turn the switch on again and restart the app | No crossing. The shortcut turns the switch off. After the restart it is off |
| 198 | Set `Cross only while holding` to `Ctrl`. Push at the edge without the key, then with it, and release it on the device. Type `a` there | Only the push with the key crosses. The device gets `a` and nothing else |
| 199 | Push back without the key, then with it. Release it on the PC and type `a` in Notepad | Only the push with the key returns. Notepad gets `a`; Ctrl is not stuck on either side |
| 200 | Cross out and back 10 times with the key held all the time. Repeat steps 198 and 199 with `Shift` and with `Alt`, left and right key | No stuck key. With `Alt`, note where the menu of a window opens |
| 201 | With each key chosen, go to the device and press `Ctrl+Alt+Q` | Back on the PC at once |
| 202 | From a second PC control this one, with a key chosen here and none there, then the other way round. Push back over the edge | Only the choice on the controlling PC counts |
| 203 | Set the key to `No key`. Turn on `Shake the mouse to find the pointer` and shake the mouse, on each monitor and at each scale | A ring appears around the pointer, follows it and goes after about a second |
| 204 | Shake while typing in Notepad, and click through the ring | Typing goes on in Notepad; the click reaches the window below |
| 205 | Work for 10 minutes: fast moves across all monitors, dragging windows, selecting text, drawing with a held button | No ring. Note each time it appears |
| 206 | Turn off `Animation effects` in the Windows settings and shake | The ring appears without growing or fading |
| 207 | Use the tab with the keyboard and with Narrator, in both themes | The two switches and the list are read with name and state and can be changed |

## R. Share by QR code

The rules are in the [use case](uc/share-by-qr.md). Use made-up files and texts: anyone on the network who gets the link can read them. Do steps 208 to 214 with both phones.

| Step | Do | Expected |
|---|---|---|
| 208 | Open *Files*, `QR code`. Choose three files, one with a Vietnamese name and one photo | A QR code, the address, the three names with sizes and the time of the end. Note whether Windows asks about the firewall |
| 209 | Scan the code with the camera app of the phone and open the link | The page with the three files appears. If not, choose `Allow in firewall` on the tab and try again; note which of the two it was, and whether Windows treats the network as private |
| 210 | Download each file and open it | Name and content are right. The tab counts the downloads |
| 211 | Share a file of more than 4 GB and download it. Look at the memory of Lazy Control in the Task Manager meanwhile | The file is complete. The memory does not grow with the file |
| 212 | Start the download again, turn Wi-Fi off on the phone for 10 s and on again, then continue the download in the browser | It continues, or the browser starts again. Note which, for each browser |
| 213 | Stop sharing, type a text with several lines and Vietnamese letters, choose `Share this text`, scan and touch `Copy`. Paste it into a notes app | The text is the same. The page says `Copied.` |
| 214 | Start a download that takes longer than the time left, and wait for the end of the link | The tab says that the link has ended. The download goes on to its end. The link cannot be opened again |
| 215 | Start a large download and choose `Stop sharing` | The download breaks off at once |
| 216 | Start a large download, then change the file on the PC. Then choose the file again on the phone | The download breaks off. The page says that the file was changed |
| 217 | Share a file and choose *Exit* in the tray menu | The link cannot be opened any more |
| 218 | With a second network on the PC, such as its mobile hotspot, share a file and choose the other entry under `Network of this PC` | The code changes, and a phone on that network can open it |
| 219 | Use the tab with the keyboard only and with a screen reader, in both themes and with reduced motion | Every control can be reached and is read with its name. The code is read as `QR code with the address`. The code can be scanned in the dark theme |
| 220 | Share a file, put the PC to sleep for more than 10 minutes and wake it with the tab open | The code disappears within a few seconds. The tab says that the link has ended, or that the PC no longer has its address; note which. The link cannot be opened |
| 221 | Share a file, lock the PC and open the link on the phone within the 10 minutes. Download the file | The page opens and the file is complete while the PC is locked |

## S. Phone clipboard and managing, Windows

For a PC and an Android device that are paired over the network, with versions of both apps that share the clipboard. Use made-up texts and pictures. The steps look at the PC. Bluetooth stays off except in step 249.
The name of a page or setting on the device may differ from the one here.

| Step | Do | Expected |
|---|---|---|
| 230 | Look at the permissions of the device on the *Devices* page, under `Permissions` and `One device`, and on the *Clipboard* page | `Gets what I copy here`, `Sends what is copied there` and `May manage this PC` are there and off. `May control this PC` is there and off too, and a hint says that it is the strongest permission |
| 231 | Turn on `Shared clipboard with PCs and phones` and `Gets what I copy here` for the device, and allow this PC's clipboard on the device. Copy a text with Vietnamese letters, then a screenshot | Both can be pasted on the device |
| 232 | Turn `Gets what I copy here` off and copy another text. Turn it on, turn the permission on the device off and copy again. Then the same with the switch on the PC | The new texts do not reach the device |
| 233 | Turn everything on again without copying | Nothing arrives until something new is copied |
| 234 | Copy a password from a password manager that marks it as private | It does not reach the device |
| 235 | Copy a file in Explorer | The device gets nothing, and the *Files* page of the PC shows no transfer to it |
| 236 | Turn on `Sends what is copied there`, copy a text on the device and choose *Send clipboard* there. Repeat with a picture | Both can be pasted on the PC. With `Keep what I copy` on, they are listed with the name of the device |
| 237 | Copy on the device without *Send clipboard* | Nothing arrives on the PC |
| 238 | With a second PC that gets what is copied here, repeat step 236 | The content does not go on to the second PC |
| 239 | Turn `Sends what is copied there` off and try *Send clipboard* again | The device says that the PC does not take it. The clipboard of the PC does not change |
| 240 | Turn the network of the device off and on. Copy a text on the PC once it is connected again | The text arrives |
| 241 | Turn on `Manage PCs and phones`, without allowing anything on the device | The tile says what to allow on the device. There is no `Ring` |
| 242 | Allow it on the device. Plug the charger in and out | The tile shows the battery of the device and whether it charges. It has no volume, `Lock` or `Sleep`, and `One device` has no `Power` |
| 243 | Choose `Ring` on the tile, then `Stop ringing`. Do the same from *Home*, from the search with `Ctrl+K`, and only with the keyboard | The device rings and stops each time |
| 244 | Choose `Ring` and stop it on the device | The tile offers `Ring` again |
| 245 | Choose `Ring` during a call, and with all sounds of the device silenced | It does not ring. The PC says that the device cannot ring now |
| 246 | Turn on `May manage this PC` for the device. From the device change the volume of the PC, let it ring, lock it, and after unlocking put it to sleep | Each happens on the PC. The window for ringing names the device |
| 247 | Save all work. From the device choose to restart the PC, then cancel on the PC. Repeat and cancel on the device. Repeat and turn the network of the device off | The window on the PC names the device. The PC stays on each time |
| 248 | Turn `May manage this PC` off while the device rings the PC | The ringing ends, and the device can no longer manage the PC |
| 249 | Pair the device over Bluetooth too and choose `This is the same device as…` | The one tile keeps the battery, `Ring` and the permissions |
| 250 | Connect a device with an older version of the app, if there is one, and copy a text on the PC | The device stays connected. Files and control work. The text does not arrive, and the tile has no battery |
| 251 | Set the PC to Vietnamese and look at the tile, `One device`, *Clipboard* and *Settings*, `Features` | All new texts are Vietnamese and none is cut |

## T. Phone clipboard and managing, Android

The number of the trial in section 14 of the [design](superpowers/specs/2026-12-29-android-clipboard-and-manage-design.md) is in brackets. Use made-up content. Pair the PC and the device again or keep the pairing, and turn on *Stay connected*.
On the PC turn on `Shared clipboard with PCs and phones` and `Manage PCs and phones` under *Settings*, and the three permissions of the device on the *Devices* page. Save all work on the PC before steps 283 to 286.

| Step | Do | Expected |
|---|---|---|
| 260 | Update the app over a version from before and open *Connect* | The pairing is still there. The three new switches on the card of the PC are off, the others as before |
| 261 | With the three switches off, copy a text on the PC and paste on the device. Choose *Send clipboard* on *Home* | The text does not arrive. The page names the switch on *Connect* |
| 262 | Turn on *Sends its clipboard to this device*. With a notes app in front, copy a text on the PC and paste it on the device, 10 times, each time another text (1) | The new text 10 times of 10. Note what Android shows |
| 263 | Do it 10 times with the screen of the device off, then turn it on and paste (1) | The new text 10 times of 10. No preview of the text on the lock screen |
| 264 | Repeat step 262 on a device with Android 10 to 12, if there is one (1) | As in step 262, without a preview |
| 265 | Copy a text of 200,000 characters on the PC and paste it, then one of 200,001 (3) | The first arrives whole. For the second, *Home* says that it is too long |
| 266 | Copy a picture on the PC and paste it into a chat app, a mail app and a notes app (4) | The picture appears. Note each app that does not take it |
| 267 | Copy a picture on the PC, turn *Sends its clipboard to this device* off, and paste | No picture. The app that pastes does not crash |
| 268 | Turn on *Gets the clipboard of this device*. Copy a text on the device and choose *Send clipboard* on *Home*, 10 times (2) | *Sent to* and the name of the PC, and the text can be pasted on the PC. The page closes by itself |
| 269 | Add the tile with the button on *Connect*. Copy in another app and choose the tile, 10 times (2) | As in step 268, and the other app is in front again |
| 270 | The same with the action in the notification, 10 times. Then look at the notification during a transfer (2) | As in step 268. During a transfer the action is missing |
| 271 | Lock the device and choose the tile | The device asks to unlock, then sends |
| 272 | Send a screenshot, a photo of the camera and formatted text from a browser | The screenshot arrives as a picture and the text as plain text. A photo that is too large is refused, and the page names *Share* |
| 273 | Copy a password in a password manager and choose *Send clipboard*. Then send a text that came from the PC | Both are refused, each with its reason |
| 274 | Turn off `Sends what is copied there` on the PC and send. Turn it on, close Lazy Control on the PC and send | The page names the two settings on the PC. The second time it waits 15 s and says that no PC is connected |
| 275 | Select a text in a browser, choose *Share*, *Lazy Control*, *Send* | The page shows the number of characters. The text can be pasted on the PC |
| 276 | Control the device with the mouse of the PC and choose the tile with it. End control | The page is covered. Afterwards it says that a PC controlled the device, and nothing was sent |
| 277 | During control copy a text on the PC and paste it on the device with the mouse | The text appears |
| 278 | Turn on *Sees the battery and rings this device*. Look at the tile of the device on the PC, then plug the charger in | The level is that of the device. Charging appears within about 2 s |
| 279 | Set the device to silent and the alarm volume to the lowest step. Turn the screen off and choose *Ring* on the PC (5) | The device is heard and stops after 30 s. Afterwards the alarm volume is the lowest step again |
| 280 | Let it ring and touch *Stop* on the lock screen, then in the app, then on the PC (8) | Each ends it at once, on the lock screen without unlocking |
| 281 | Choose *Ring* during a call, in *Do not disturb* with total silence, with alarms only, with headphones and with a Bluetooth speaker (5) | Refused during the call and in total silence, and the PC says so. Note the others |
| 282 | Leave the device with the screen off and without a charger for an hour, then choose *Ring* (6) | It rings within 10 s. Otherwise note what the PC shows |
| 283 | On *Home* change the volume of the PC by dragging, then use *Mute*, *Lock*, *Sleep* and *Ring* | The PC follows. The volume ends at the last value |
| 284 | Open *Power* and choose *Restart*, then *Cancel* in the question. Choose it again, confirm, and *Cancel* during the countdown | Nothing happens the first time. The countdown on the PC stops the second time |
| 285 | Choose *Shut down*, confirm and turn the screen of the device off (7) | The PC shuts down at the end, or stays on. Note which |
| 286 | Choose *Restart*, confirm and turn off Wi-Fi on the device | The PC stops the countdown within about 1 s and stays on. The app says so |
| 287 | Turn off `May manage this PC` on the PC | The controls on *Home* go away, and the card names the two settings |
| 288 | Use *Home*, the switches on *Connect* and *Send clipboard* with TalkBack and with a keyboard | Every control is read with its name and can be reached. The page *Send clipboard* stays open with TalkBack. In the question the focus is on *Cancel* |

## U. Activity

For a PC with at least one paired device. The steps with a second PC need *Manage PCs and phones* and files on both.

| Step | Do | Expected |
|---|---|---|
| 290 | Start Lazy Control and open *Activity* before a device connects | `Nothing has happened yet`. `Clear all` does nothing |
| 291 | Pair a device, turn a permission on and off, then remove the device | One entry each, newest first, with the name of the device. The permission has the name it has on the *Devices* page |
| 292 | Turn the network of a paired PC off and on three times within 5 minutes | One entry for connecting and one for disconnecting, each with the number of times and since when |
| 293 | Control a device from this PC and return. Let another PC control this PC and take the control back | Four entries that say who controlled whom |
| 294 | Send three files to a device, get one from it, refuse one and cancel one | Each entry has the device, the number and what became of it, and no name of a file |
| 295 | Let another device lock this PC, let it ring and start a restart, then cancel the restart here | Three entries that name the device. The one for the restart says that the countdown started |
| 296 | Let another device put this PC to sleep and wake it | The entry has the time at which it went to sleep |
| 297 | Send `Lock` and `Ring` to a device | Two entries that say what this PC told the device |
| 298 | Share a file by QR code and stop sharing. Share again and wait for the end of the link | Two entries for making a link and two for its end, without its address |
| 299 | Choose a device, then a kind, then a kind without entries | Only matching entries are shown, at last `No entry matches the choice.` |
| 300 | Change the language with the list filled | All sentences change. None is cut, also in a narrow window |
| 301 | Use the page only with the keyboard and with a screen reader while a device connects and disconnects | Filters and `Clear all` can be reached and are read with their name. The number of entries is read after choosing a filter. New entries are not read by themselves |
| 302 | Choose `Clear all`, cancel, choose it again and confirm. Then quit and start Lazy Control | The list stays after cancelling and is empty after confirming. After the start it holds only what happened since |
| 303 | Look at the page in both themes and with reduced motion | Everything can be read and nothing moves |

## V. Phone as touchpad and keyboard, Windows

For a PC and an Android device that are paired over the network, with a version of the app that can control a PC. Save all work first. The steps look at the PC. The name of a page on the device may differ from the one here.

| Step | Do | Expected |
|---|---|---|
| 310 | Without `May control this PC`, open the page for control on the device | It says that the PC does not allow it. The pointer of the PC does not move |
| 311 | Turn on `May control this PC` for the device and move a finger on it | The pointer moves from where it was. The header and the tile say `<device> is controlling this PC`, the pill says it for about 4 seconds |
| 312 | Look at the tray icon at 100 % and 150 % scale, on a light and a dark taskbar, during control and after it. Rest the pointer on it | During control it is a disc with a phone in it, otherwise the logo. The two can be told apart without colour. The tooltip names the device |
| 313 | Click, click right, drag a window, scroll, and scroll sideways | Each does what the mouse of the PC would do |
| 314 | Use the mouse and keyboard of the PC during control, for more than a few seconds | Both work at the same time. Control goes on |
| 315 | Shake the mouse of the PC during control, with `Shake the mouse to find the pointer` on. Then push it past the edge of another device | The ring appears. The other device is entered, and the phone loses control without being stopped |
| 316 | With a German and a Russian keyboard layout, press Ctrl+C, Ctrl+V and Ctrl+Z on the device | Copying, pasting and undoing work with each layout |
| 317 | Type a sentence with Vietnamese letters, an emoji and a line feed into Notepad, a browser, Word and a chat | The text is complete and in order. In the chat the line feed does not send the message |
| 318 | Send a text of 5000 characters at once into Notepad and press a key on the device afterwards | The whole text appears, then the key. Note how long it takes; the contract asks for 5000 units per second |
| 319 | Hold Backspace, then an arrow key, on the device | The PC repeats the key and stops when it is released |
| 320 | Press `Ctrl+Alt+Q` while the device drags a window | The drag ends at once and nothing stays pressed. The tile says that the device is stopped and offers `Allow again` |
| 321 | Try to control the PC again, restart Lazy Control, and try once more. Then choose `Allow again` | It works only after `Allow again` |
| 322 | Stop the device with the header, the tray menu and the tile, and by turning the permission off, each during control | Control ends each time and nothing stays pressed |
| 323 | Stop using the device and wait until control has ended. Look at the header and the tray menu, choose `Stop <device>` there, and allow the device again. Look at both 10 minutes after another control | Both offer the stop for 10 minutes, without the keys in the header, then `Back to this PC` again |
| 324 | Lock the PC during control. Try to control it, then unlock it | Control ends, the device says that the PC is locked, and after unlocking control works without `Allow again` |
| 325 | Bring Task Manager or a prompt of Windows to the front while a key is held on the device, and close it with the PC's mouse | The device says that the PC does not take input there. Afterwards no key stays pressed |
| 326 | Hold a key on the device and turn its Wi-Fi off | The key is released after about 1 second. Control works again after the device has connected |
| 327 | Control a second PC or a second device from this PC, and try to control this PC with the phone meanwhile | The phone is refused. It works again after returning |
| 328 | Let another PC control this PC and move this PC's own mouse | Control by the other PC ends as before. No phone is stopped |
| 329 | Control the phone from this PC with `Control` while the phone controls this PC | The phone loses control of the PC, then the PC controls the phone |
| 330 | Set the PC to Vietnamese and look at the header, the tile, `One device`, `Permissions`, the tray menu and the tooltip. Repeat with a narrow window and with the keyboard only | All new texts are Vietnamese and none is cut. Each control can be reached |
| 331 | Use the device several times within 15 minutes, with pauses of about a minute. Then leave it for 10 minutes and look at *Activity* | One entry for the start and one for the end, with the time of the last use |
| 332 | Choose `Exit` in the tray menu while the device controls the PC and holds a mouse button | The app closes within a few seconds, the button is released, and the device says that control has ended |

## W. Phone as touchpad, keyboard and presenter, Android

The number of the trial in section 10 of the [design](superpowers/specs/2026-12-29-phone-as-remote-design.md) is in brackets. Use made-up text. Pair the PC and the device, and turn on `May control this PC` for the device on the *Devices* page of the PC, except for step 340.

| Step | Do | Expected |
|---|---|---|
| 340 | With `May control this PC` off, open *Remote* on *Home* and move a finger on the pad | The page names the switch on the PC. The pointer does not move |
| 341 | Turn the switch on, then lock the PC and unlock it, each with the page open | The page says ready, locked and ready again |
| 342 | Click the X of a window 10 times and cross the screen with the pointer. Try three speeds (1) | 9 of 10 hit, and two strokes cross the screen at one of the speeds. Note the speed |
| 343 | Tap, tap twice, tap with two fingers, tap and drag a window, and hold *Left* while another finger moves on the pad | Click, double click, right click, and the window follows both times |
| 344 | Read a long page by scrolling with two fingers, also sideways, then with *Reverse scrolling* (2) | The content follows the fingers, then the other way round |
| 345 | Type "Tiếng Việt được gõ đúng" 10 times into Notepad, Word, a chat app and the address bar of a browser, with two keyboard apps. Repeat with *Send letters at once* (3) | Right 10 times of 10. Note which way is better |
| 346 | Correct a word with a suggestion, also while the window of step 358 is in front, delete Vietnamese letters, and delete an emoji and a Thai word (4) | One Backspace for each Vietnamese letter. The corrected word stands in the field once. Note emoji and Thai |
| 347 | Press and hold Backspace of the keyboard app in the empty field, with two keyboard apps (5) | The PC deletes. Note a keyboard with which it does not. The key *Backspace* on the page works in any case |
| 348 | Type a word without a space, then press Enter of the keyboard app, *Send*, *Tab* on the page, or tap on the pad | The word appears first each time, and the field is empty after it |
| 349 | Hold an arrow key and *Delete* on the page. Start to scroll the page with a finger on a key | The PC repeats the held key until the finger lifts. Scrolling presses no key |
| 350 | Tap Alt twice and Tab three times, then Alt again. Tap Ctrl once and type S. Leave Shift on for 30 s | The switch between windows works, the program saves, and Shift is released |
| 351 | Turn on *Password*, type into a password field of the PC and take a screenshot of the device. Press Enter | The text is hidden, the screenshot is refused or empty, and the switch is off after Enter |
| 352 | Rotate the device and send the app to the background with text in the field, then leave the tab and come back | The text that was not sent stays after rotating and coming back. Leaving the tab sends it. With the PC disconnected it stays in the field instead, but not with *Password* on |
| 353 | During a drag and with Ctrl held, each 10 times: turn Wi-Fi off, press the power button, change the app, open the notification shade, close the app (7) | Everything is released on the PC within about 1 s, 10 times of 10. Nothing is pressed again afterwards |
| 354 | Use the pad and the keyboard for 30 minutes on home Wi-Fi (6) | The connection ends at most once |
| 355 | Give a presentation of 30 minutes with PowerPoint and with Google Slides, with a pause of 5 minutes (8) | Every button works, the screen stays on, and the time counts from *Start* |
| 356 | Use the six media keys with a player on the PC | Each acts once |
| 357 | Let another device control the PC and move a finger on the pad. Then stop the device at the PC during control | The page says that the PC is in use, then that control ended and what to do on the PC |
| 358 | Bring a window that runs as administrator to the front and type | The page says that Windows does not take the input. The text stays in the field |
| 359 | Control the device with the mouse of the PC while *Remote* is open | The page is covered and control of the PC ends. The pointer does not run away |
| 360 | Paste a text of 5001 characters into the field | 5000 characters arrive, and the page says so |
| 361 | Use all three tabs with TalkBack, with a keyboard, with a font size of 200 %, and in light and dark | Every control has a name, can be reached and is not cut. The keys that stay pressed say so |
| 362 | Choose another PC during control. Set a different speed for it | The first PC is released. Each PC keeps its own speed after a restart of the app |
| 363 | Tap Ctrl once, choose another PC and type w and a space. Do the same with leaving the page and opening it again | A w appears after the space, with *Send letters at once* on right after the letter, and no window closes. The page shows Ctrl as not pressed |

## X. Connecting an Android device over a USB cable

This tries the use case [Connect over a USB cable](uc/connect-over-a-usb-cable.md). It needs one PC, a USB cable that carries data and an Android device that offers USB tethering, without USB debugging. USB tethering shares the internet of the device with the PC, so mind its mobile data. On a PC managed by an organisation the adapter can be blocked. Then note its state in step 372, do step 383 and ask the administrator; do not work around the block. Repeat the part on a PC that is not managed.

| Step | Do | Expected |
|---|---|---|
| 370 | Turn off Wi-Fi on the device and open *Connect* | The page says that there is no Wi-Fi or Ethernet, and the card *Connect with a USB cable* is there |
| 371 | Connect the cable, press *Open network settings* and turn on USB tethering. Go back to the app | Note which page opens and the name of the menu for tethering. The message about the missing network goes away within about 3 s. If it stays, the app does not know the name of the interface: note the device and its Android version |
| 372 | Open the network connections of Windows (`ncpa.cpl`) and note the name and the state of the new adapter: enabled, disabled or missing. If it is enabled, look at the network in the settings of Windows. If the PC does not appear on the device, set it to private | Note whether it was public or private. The PC appears under *PCs nearby*, and the device on the PC |
| 373 | Pair once from the device, remove the pairing on both, and pair once from the PC | Both work |
| 374 | Send a file of 1 GB each way, control the device with the mouse for a minute, and copy a text both ways | All work. Note the speed |
| 375 | Pull the cable out during a transfer, connect it again and turn on USB tethering again | The device connects again by itself and the transfer goes on |
| 376 | Turn on Wi-Fi in the network of the PC while tethering stays on, and restart Lazy Control on the PC | The device connects again. Pull the cable out: it connects over Wi-Fi |
| 377 | Use a Wi-Fi that keeps devices apart, such as a guest network, first without and then with the cable | Without it the PC does not appear, with it the PC does |
| 378 | Turn off tethering and turn on the Wi-Fi hotspot of the device. Connect the PC to it | The PC appears and connects |
| 379 | With mobile data only, no cable and no hotspot, open *Connect* | The page says that there is no Wi-Fi or Ethernet. No PC is found |
| 380 | Turn on a VPN on the device that takes all traffic. Repeat step 373 with the cable. If the PC does not list the device, type the address that *Connect* shows under `Or type its address` on the PC | *Connect* shows the address of the device over the cable. Pairing from the PC works. Note whether typing was needed and whether pairing also works from the device |
| 381 | Repeat steps 371 and 372 on a tablet without mobile data, on a Samsung device and on a device with Android 15 or later, if there are any | Note which of them offer USB tethering and which connect |
| 382 | Use the card with TalkBack, with a keyboard and in Vietnamese | It is read whole, the button can be reached, and no text is cut |
| 383 | On a PC where the adapter is disabled, open *Devices*, tab *Position and devices*, in both languages and with Narrator. On a PC that nobody manages, disable the adapter in the network connections first and enable it at the end | Within about 3 s the page says that a USB network adapter is disabled in Windows and, for a managed PC, to ask the administrator. If the page says nothing, note the hardware IDs, the compatible IDs and the problem code of the adapter in the Device Manager |
| 384 | Unplug the cable, or on your own PC enable the adapter again | The message goes away within about 3 s |

## Y. Notifications and what is playing

This tries the use case [Share notifications and what is playing](uc/share-notifications.md). "Device" is the other PC or the Android device. Steps 390 to 393 need only one PC.

| Step | Do | Expected |
|---|---|---|
| 390 | Open *Notifications* for the first time | All switches are off. Under *Settings*, *Features* the same two switches are off |
| 391 | Turn on *Share notifications* | The page says that Windows has not been asked. Windows asks nothing by itself. Note the text if it differs |
| 392 | Press *Ask Windows* and allow it | Note what Windows shows and whether the card goes away. If it says that Windows refuses or does not offer it, note the Windows build and skip steps 399 to 404 |
| 393 | Go through the page with <kbd>Tab</kbd>, the arrow keys and Narrator, in both languages and both themes | Everything can be reached and is read out |
| 394 | Allow this PC on the device, turn on `Shows its notifications here` for the device, and make a notification there | A window at the lower right shows app, device, title and text for 6 s. The entry is under *Recent* |
| 395 | Type in an editor while notifications arrive | No key is lost and the editor keeps the focus. Note whether Narrator reads the window |
| 396 | Let the pointer rest on the window, then choose *Dismiss* | It stays while the pointer is on it. The notification goes away on the device |
| 397 | Android device: choose *Reply* on a message, with the permission for replies there first off, then on | First *Not allowed there* and the text stays in the field, then the reply arrives once |
| 398 | Make a notification while a video is in full screen, while the PC is locked, and with *Do not disturb* | No window. The first two put a mark on the tray icon, which goes away when *Notifications* is opened |
| 399 | Turn on `Gets notifications of this PC` for the device. Let a program without a package, a Store app and a browser each show a notification | Each appears on the device within about 2 s with name and icon. Note which do not |
| 400 | Dismiss one on the device, and one on the PC | It goes away on the other side both times |
| 401 | Show a notification with a made-up text such as `Your code is 482913` | The device gets only the name of the app |
| 402 | Choose *Hide* for an app of this PC under *Rules* | What the device has of it goes away, and new ones do not arrive |
| 403 | Take the access back in the settings of Windows | The device loses the list within about 2 s, and the page names the reason |
| 404 | Watch Lazy Control in Task Manager for 5 minutes while it reads the notifications | Note the processor use |
| 405 | Turn on *Show what plays on other devices*, allow it on the device and play music there | *Home* shows title, artist, cover and position. All buttons work, and the position does not jump back |
| 406 | Allow `May see and control what plays here` for the device and play music on this PC, with a Store app and in a browser | The device shows it and can control it. Note players without cover or position |
| 407 | Break the connection for a minute, then connect again | List and player stay without buttons, then become current. No old notification opens a window |
| 408 | Turn each permission off again while connected | What the other side shows goes away within about 1 s |
| 409 | Search `%LOCALAPPDATA%\LazyControl` and the page *Activity* for the titles that were used | None is found. `notices.json` has only the apps whose rule was changed |

## Z. Notifications and media on an Android device

This tries the use case [Notifications on Android](uc/notifications-on-android.md). The number of the trial in section 10 of the [design](superpowers/specs/2026-12-29-notifications-and-media-design.md) is in brackets. It needs a paired PC whose app has part Y, and made-up messages from a second account. Steps 431 to 436 also need a PC that sends its own notifications. Leave them out when the Windows app cannot do that yet.

| Step | Do | Expected |
|---|---|---|
| 420 | On *Connect*, open *Notifications and media* on the card of the PC and turn on *Gets notifications of this phone*. Go back without confirming | The list of apps opens. The switch stays off |
| 421 | Do it again, turn off one app and press *Confirm and allow*. Follow the steps to the access, on Android 13 to 16 with an app installed by hand (3) | The steps match what Android shows, and the page says *On.* Note each difference |
| 422 | With three notifications present, connect the PC. Then send a new message to the device | The three appear on the PC without a window, the new one with a window |
| 423 | Dismiss one on the PC and one on the device | Each goes away on both |
| 424 | Send a message to the app that is turned off. Look at the PC during a call, a download, a timer and with music | None of these appears as a notification on the PC |
| 425 | Receive 20 one-time codes of real services, on Android 14 and on 15 (6) | The PC shows only the name of the app. Note how many get through, without the codes |
| 426 | Turn on *Do not disturb* on the device, with *Follow Do not disturb* on and then off | Silent on the PC with it on, announced with it off |
| 427 | Turn on *May reply to notifications* and answer a message from the PC, with the device unlocked and locked | The message arrives, or the PC says that it was not possible |
| 428 | Take the access away in the settings of Android, then give it back | The PC removes all, then lists them again silently |
| 429 | Turn on *Stay connected*, leave the device in a pocket for 24 h, then send a message (4). Compare the battery page of Android with a day before (9) | It arrives within 5 s. Less than 1 % more per day |
| 430 | Move the mouse on the device while 50 notifications arrive (7) | No visible stop |
| 431 | Turn on *Shows its notifications here* and let programs on the PC notify | Each is posted in a group with the name of the PC and is on the page *Notifications* |
| 432 | Press *Dismiss* on one and swipe another away | The first goes on the PC too. The second stays on the PC and on the page |
| 433 | Set Android to show all content on the lock screen. With a PIN, with swipe only and with an always-on display, turn the screen off with the button and by waiting, and let a notification arrive at that moment (10). Repeat with *Stay connected* off | No title or text of the PC is ever seen, only the number and the names of the apps |
| 434 | Unlock the device | All come back without a sound |
| 435 | Turn *Hide the text while the phone is locked* off and repeat step 433 once | The setting of Android decides |
| 436 | Let the PC make 15 notifications at once | At most 3 make a sound |
| 437 | Turn on *May see and control what plays here*. Play music with two apps, then a video in a browser and a radio stream | The PC shows title, artist, picture and position. Play, pause, next, previous and seek work as far as the app offers them. The stream has no length |
| 438 | Hide the music app under *Apps that the PC sees* | Its player goes from the PC |
| 439 | Turn on *Show what plays on the PC* and use the card on *Home* | All buttons and the slider work. After disconnecting, the card stays without buttons and the time stands still |
| 440 | Turn on all permissions of the PC on the device, also `This PC can control this device` and those for the clipboard. Remove the pairing on the PC only and pair again. Look at both sides, then turn on the permissions of the device on the PC again. Then remove the PC on the device and pair again | On the device all permissions stay the first time and are off the second time. On the PC they are off the first time and stay the second time |
| 441 | Use all pages and the posted notifications with TalkBack, with a keyboard, in Vietnamese and with a font size of 200 % | Every control has a name and can be reached. No text is cut |
| 442 | Run a debug build and look at logcat of Lazy Control during steps 422 to 439 | No name of an app, title or text |
| 443 | On Android 12 or later, turn off all notifications on the lock screen in the settings of Android, then send a message to the device | Note whether the PC gets it. The hint of *Gets notifications of this phone* says that it may get none |

## AA. Photos of an Android device

This tries the use case [Show photos to a PC](uc/show-photos-to-a-pc.md). The app cannot send photos yet, so a normal build keeps them off for every PC. Steps 462 to 474 need the build named under [What you need](#what-you-need). It says that photos are ready but answers every list with a refusal, so do not give it to anyone.

| Step | Do | Expected |
|---|---|---|
| 450 | Install the app over an older version that has a paired PC with permissions | The old permissions stay. On *Connect*, *Messages, calls and photos* says *Off. This PC sees no photos.* |
| 451 | Open it, turn on *May see photos* and press *Cancel* | The switch stays off, and Android asks nothing |
| 452 | Turn it on again and press *Allow* | The dialog comes first. Then Android asks for photos and, from Android 13 on, for notifications |
| 453 | On Android 14 or later, choose a few photos only | *Only chosen photos* with *Change the choice*, which opens the choice of Android again |
| 454 | Give access to all photos | *All photos*, without a button |
| 455 | Turn off the access in the settings of Android and open the page again. Press *Give access to photos* and refuse until Android no longer asks | *Not allowed*. After a refusal the page has *Open the page of the app*, which leads to the settings |
| 456 | Repeat steps 452 and 455 on Android 10 to 12 | One question of Android for the storage. The page shows *All photos* or *Not allowed* |
| 457 | Turn off the notifications of Lazy Control, then only the one named *A PC looks at your photos* | Each time the page says that Lazy Control cannot show its notification, and leads to the settings |
| 458 | In the dialog, turn on *Gets files from this device* and press *Allow* | The switch on the card of the PC is on, and so is *Files* |
| 459 | With everything allowed and the PC connected, look at both | The device says that this version cannot show photos on the PC yet. The PC says that the device does not let it see photos |
| 460 | Let a PC control the device and open this page with the mouse | The page is covered. No permission can be turned on |
| 461 | Restart the app | The permissions are as before |
| 462 | With the special build, open *Photos and files* on the PC | *{PC} looks at your photos* with *Stop* on the device, also on the page. The PC says that the device is ready |
| 463 | Press *Stop* in the notification | It goes. The PC says that the device does not let it see photos. The page has *Allow again* |
| 464 | Restart the app, look at the PC, then press *Allow again* | Still stopped after the restart. Then the notification comes back |
| 465 | Open *Photos and files* again and lock the device | The PC says that the device is locked. The notification stays |
| 466 | Press *Stop* on the lock screen | It works without unlocking |
| 467 | Turn on *Also while this device is locked* and repeat step 465 | The PC still says that the device is ready |
| 468 | While the PC looks, turn off the notification of looking in the settings of Android | The look ends at once, and the PC says that Android has not allowed it |
| 469 | While the PC looks, change the choice to a few photos, then remove the access | The PC says that only chosen photos are shown, then that Android has not allowed it |
| 470 | Turn off *Stay connected*, let the PC look, and leave the app for 10 minutes with the screen off | The service keeps running. Note whether the connection stays |
| 471 | While the PC looks, turn Wi-Fi of the device off and on | The notification goes and comes back once both are connected again |
| 472 | On Android 14 or later, swipe the notification away while the PC looks | It comes back at once, without a sound. *Stop* in it still works |
| 473 | While the PC looks, end the app with `adb shell am crash io.github.hlgaukll.lazycontrol`, then open it with the PC off | A notification that is left goes when the app starts |
| 474 | Let a PC control the device while another one looks, and press *Stop* in the notification | The look ends, control goes on |
| 475 | Use the page and the dialog with TalkBack, with a keyboard, in Vietnamese and with a font size of 200 % | Every control has a name and can be reached. A change of the state is read aloud. No text is cut |

## AB. Photos of a phone, Windows

This tries the use case [See the photos of a phone](uc/see-the-photos-of-a-phone.md). The page shows no albums and photos yet, so it only shows the state of the phone. Where a step says that the phone shows who is looking, look for the notice of the Android app. Leave out steps 483 to 492 until the Android app has step 1b-A of the design. Until then it keeps photos off, and the page stays at the result of step 482.

| Step | Do | Expected |
|---|---|---|
| 480 | Open *Photos and files* before the switch was ever used | The switch is off, and the page says *Photos and files of the phone are turned off* |
| 481 | Turn on the switch there. Open *Settings*, *Features* | The same switch is on there. *Open* leads back to the page |
| 482 | With the phone connected and this PC not allowed on it, look at the page | *{device} does not let this PC see photos*, and where to allow it |
| 483 | On the phone, allow this PC to see photos, but refuse the access that Android asks for | *Android has not allowed Lazy Control to do this* |
| 484 | Give the app access to all photos | *{device} is ready* within 5 s, with `Not available yet` for albums and photos. The phone shows who is looking |
| 485 | On Android 14 or later, give access to chosen photos only | *Only the photos that were chosen on the phone* |
| 486 | Lock the phone, without the permission to look then. Unlock it | *{device} is locked*, then *{device} is ready* |
| 487 | Open another page for 30 s and come back. Then stay away for 70 s | The phone shows who is looking during the 30 s. It stops about 60 s after the page was left |
| 488 | Come back, minimise the window for 70 s and restore it. Do the same with closing the window and opening the page again | The phone stops showing it after about 60 s, and shows it again when the page is back |
| 489 | Press `Win+L`, look at the phone, then unlock the PC | The phone stops showing it at once and shows it again after the unlock |
| 490 | Stop this PC on the phone while the page is open | The page says that the phone does not let this PC see photos |
| 491 | Turn off Wi-Fi on the phone, then turn it on again | *{device} is not connected* within 20 s, then *{device} is ready* without another action |
| 492 | Repeat step 484 twice: once after restarting the app on the PC, once after restarting the app on the phone | It works each time, whichever side connects first |
| 493 | Pair a second Android device and choose it on the page | A list with both devices appears. The page shows the state of the chosen one |
| 494 | Connect a phone with an older version of the Android app, without part AA | After about 5 s: *Lazy Control on {device} does not offer photos* |
| 495 | Move the mouse on the phone while the page is open and connected | No visible stop |
| 496 | Use the page with the keyboard only, with Narrator and in Vietnamese | Every control has a name and can be reached. Narrator reads each new state once |

## AD. Automations

This tries the use case [Run automations](uc/run-automations.md). It needs one paired PC or phone.

| Step | Do | Expected |
|---|---|---|
| 500 | Open *Automations* before the switch was ever used. Look at *Settings*, *Features* | The switch is off in both places. The list is empty |
| 501 | Turn it on. Add `A device connects`, `Any paired device`, `show a message`. Connect the device | The message names the device. The rule shows the time at which it ran |
| 502 | Add the same rule again | *The rule was not added* |
| 503 | Add `A device leaves`, the device, `lock this PC`. Turn off the Wi-Fi of the device for 20 s, then for 40 s | Nothing the first time. This PC locks about 30 s after the device was last connected the second time |
| 504 | Repeat with 40 s while this PC controls the device, and once while the device controls this PC | This PC locks. No key or button is held on either side |
| 505 | Add rules that mute this PC when the device takes control, and turn the sound on when files arrive. Do both | The sound output is muted, then not |
| 506 | Turn off one rule, then all with the switch, and repeat step 501 | Nothing happens |
| 507 | Remove the device, look at the page, pair it again | The rule says that the device is not paired any more, then it names the device again |
| 508 | Quit the app and start it again | The rules and the switch are as before |
| 509 | Use the page with the keyboard only, with Narrator and in Vietnamese | Every control has a name and can be reached. Narrator says that a rule was added |

## Report

For each failed step, write the step number, the device and OS version, the Bluetooth adapter, the Windows build and the exact message.
Do not include typed text of your own or Bluetooth addresses.
