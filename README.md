<h1 align="center">
  <img src="ubuntu/icon.png" alt="" width="64" valign="middle" /> Lazy Control
</h1>

<p align="center">
  <a href="https://github.com/trongnguyenbinh/lazy-control/actions/workflows/ci.yml"><img src="https://github.com/trongnguyenbinh/lazy-control/actions/workflows/ci.yml/badge.svg?branch=main" alt="CI" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-Apache--2.0-7a5cf0?style=flat" alt="Licence: Apache-2.0" /></a>
  <img src="https://img.shields.io/badge/macOS%20%7C%20Windows%20%7C%20Ubuntu%20%7C%20iOS%20%7C%20Android-4493F8?style=flat" alt="Platforms: macOS, Windows, Ubuntu, iOS and Android" />
  <img src="https://img.shields.io/badge/status-experimental-orange?style=flat" alt="Status: experimental" />
</p>

<p align="center">
  <b>English</b> · <a href="docs/readme/README.vi.md">Tiếng Việt</a>
</p>

<h2 align="center">One mouse and keyboard for your Mac, Windows and Ubuntu computers, with your phone as a trackpad</h2>

<p align="center">
  Everything stays inside your own network. No account, no server.
</p>

<p align="center">
  <img src="docs/images/hero.webp" alt="The home page of the Mac app with an Ubuntu computer and an iPhone connected, and the iPhone app as a trackpad in front of it" width="960" />
</p>

<p align="center">
  <sub>Real screens of the Mac app and of the iPhone app in the simulator, with sample names. The apps speak English and Vietnamese, by the language of the device or your choice in Settings. The Android app always follows the device.</sub>
</p>

> [!WARNING]
> **This is an experiment. Nothing is released yet.** There are no ready-made apps to download, settings and messages can change at any time, and there has been no professional security audit. Do not use it where a mistake would be costly.

> [!IMPORTANT]
> There are two groups of apps: one for **Mac, Ubuntu and iPhone**, one for **Windows and Android**. Both follow the same [protocol](protocol/pc-link.md), but they have **not yet been tried with each other**. [What is known to differ](docs/contract-differences.md) is listed.

## Features

### Mac, Ubuntu and iPhone

<table>
<tr>
<td width="50%" valign="middle">

### Over the edge of the screen

Push the pointer over the edge of the Mac and it goes on in Ubuntu, with clicks, scrolling and keys. Push it back to return. A shortcut brings the mouse and keyboard home: `Ctrl+Option+Q` on the Mac, where you can choose another, and `Ctrl+Alt+Q` on Ubuntu, unless GNOME has another one set. The button at the top of the window does the same.

</td>
<td width="50%">
  <img src="docs/images/edge.webp" alt="The home page of the Mac app while it controls Ubuntu, with the button that brings the mouse and keyboard back" width="100%" />
</td>
</tr>
<tr>
<td width="50%" valign="middle">

### iPhone as a trackpad

Move, click, drag and scroll on either computer. Two to five fingers go back and forward, zoom, change desktops and show all windows.

</td>
<td width="50%">
  <img src="docs/images/trackpad.webp" alt="The trackpad page of the iPhone app, light and dark" width="100%" />
</td>
</tr>
<tr>
<td width="50%" valign="middle">

### Direct typing and shortcuts

Write a line and send it, or switch on direct typing and every key goes at once, also after Ctrl or Cmd. Another page has the modifiers, arrows and media keys.

</td>
<td width="50%">
  <img src="docs/images/typing.webp" alt="The iPhone app typing directly into a Mac, and its page with shortcut and media keys" width="100%" />
</td>
</tr>
<tr>
<td width="50%" valign="middle">

### Six digits, then permissions for each device

Two devices pair when you see the same six digits on both. A paired computer or iPhone may do nothing on a computer until you allow it there, one permission at a time. You can turn a permission off at any moment, and input that still waits is dropped.

</td>
<td width="50%">
  <img src="docs/images/pairing.webp" alt="The Mac app asking whether both devices show the digits 482 915" width="100%" />
</td>
</tr>
<tr>
<td width="50%" valign="middle">

### Copied text goes along

Copy on one computer and paste on the other, or send the clipboard of the iPhone. Text only. On the computers each direction has its own switch for each device, and what a password manager marks as private is not sent. The iPhone has neither: it takes copied text from every paired computer, and its button sends whatever is on the clipboard.

</td>
<td width="50%">
  <img src="docs/images/clipboard.webp" alt="The permissions of one device in the Mac app: control, receive copied text, send copied text" width="100%" />
</td>
</tr>
<tr>
<td width="50%" valign="middle">

### A journal without private content

Each app keeps seven days of events, such as a lost connection, to find faults. It holds no keys, text, clipboard, app names, device names or addresses, and the app sends it nowhere.

</td>
<td width="50%">
  <img src="docs/images/journal.webp" alt="The Activity page of the Mac app with four events, where the other device is called Computer A" width="100%" />
</td>
</tr>
</table>

**Not there in these three apps:** sending files, copying pictures, finding devices by itself, more than one screen layout tested. Typing letters with accents into a terminal on Ubuntu does not work, because text is pasted with Ctrl+V.

### Windows and Android

<p align="center">
  <img src="docs/windows-android/images/dark.jpg" alt="Preview of the Windows app with sample devices: its devices, copied texts, sending files and the latest transfers" width="800" /><br />
  <sub>A preview of the interface with sample devices. A hollow dot in the menu marks a page that is not available yet.</sub>
</p>

This is what the code is written to do. On real devices, only pairing one Android tablet with a PC and sending files both ways has been tried so far.

- **Over the edge of the screen** to another Windows PC or to an Android device over the network, or to an Android device, iPhone or iPad over Bluetooth, where the PC acts as a mouse and keyboard and the phone needs no app.
- **An Android phone or tablet as touchpad and keyboard** of a PC.
- **Files and folders** between PCs and Android devices, and by QR code to a phone without the app. The QR way is not encrypted.
- **Copied texts and pictures** in the directions you choose for each device, and a list of what you copied in the last 8 hours.
- **Notifications, music, battery, volume, lock and sleep** of another device, each only after you allow it.
- **Automations**, such as locking the PC when a device leaves.

**Not there yet:** the terminal, the screen of another PC, shared folders and the photos of a phone have parts in the code but do not work in the apps. [The documents of both apps](docs/windows-android/README.md) describe each feature and what was tried.

## How it works

- Each device has its own key and certificate. Pairing stores the fingerprint of the other one, and later connections accept only that one, over TLS.
- The computer whose mouse you move sends movements and keys. The other one checks the permission to control and plays them.
- When a device falls silent for a second, control ends: all keys are released and the mouse is free again.
- The Mac, Ubuntu and iPhone apps share one core in Rust. The Windows app in C# and the Android app in Kotlin have code of their own. The samples in `protocol` test all of them.

<details>
<summary><b>Parts of the code</b></summary>

| Folder | Content |
|---|---|
| `crates/link` | Messages, pairing, TLS, sessions |
| `crates/desk` | Screens, edges, keys, control |
| `crates/app` | What the Mac, Ubuntu and iPhone apps share, with bindings for Swift |
| `macos`, `ios`, `apple/Shared` | Mac and iPhone apps in SwiftUI |
| `ubuntu` | Ubuntu app in GTK 4 |
| `windows` | Windows app in C# with .NET 10, WPF and WebView2 |
| `android` | Android app in Kotlin with Jetpack Compose |
| [`protocol`](protocol/pc-link.md) | The protocol between the devices, with samples to test against |
| `trials` | Small programs that answered one question; not part of the apps |

</details>

## Build

The Mac, Ubuntu and iPhone apps need Rust with support for edition 2024.

<details>
<summary><b>Mac</b></summary>

macOS 14 or later on Apple silicon, with Xcode:

```sh
macos/build.sh
```

It prints the path of the app. The app asks for the permission to control the computer. Without `LAZY_SIGN`, the name of your signing identity, the app is signed for this computer only and macOS asks again after each build.

The build ignores the variables `LAZY_FOLDER` and `LAZY_LISTEN`, which move the data of the app and its address. For a trial with separate data, build with `LAZY_TRIAL=1`. The same holds for Ubuntu.

</details>

<details>
<summary><b>Ubuntu</b></summary>

x86-64 with GNOME on Wayland, GTK 4.12 and libadwaita 1.5 or later:

```sh
ubuntu/build.sh
```

The result is `target/release/lazy-control`. `ubuntu/pack.sh` then makes a Debian package and an archive in `target/package`. The package installs for everybody on the computer, and `install.sh` in the archive only for your account. GNOME accepts the shortcut that brings the mouse and keyboard home only from an installed app.

</details>

<details>
<summary><b>iPhone</b></summary>

iOS 17 or later, with Xcode and [XcodeGen](https://github.com/yonaskolb/XcodeGen):

```sh
rustup target add aarch64-apple-ios-sim
CARGO_TARGET_DIR="$PWD/target/m2-ios" ./apple-bindings.sh aarch64-apple-ios-sim
cd ios && xcodegen generate
```

Open `ios/LazyControlPhone.xcodeproj` and run it in the simulator. For a real iPhone, add the target `aarch64-apple-ios` and sign with your own profile and identity:

```sh
LAZY_PHONE_ID=your.bundle.id ios/sign.sh your.mobileprovision "Apple Development: you"
```

</details>

<details>
<summary><b>Windows</b></summary>

Windows 10 build 19041 or later, or Windows 11, with the .NET 10 SDK and the Microsoft Edge WebView2 Runtime:

```powershell
cd windows
dotnet run --project src\LazyControl.App
```

Closing the window keeps the app in the system tray. Control over Bluetooth needs an adapter that can act as a peripheral; the app checks this when it starts. `windows/installer` has a script for Inno Setup that has not been tried yet.

</details>

<details>
<summary><b>Android</b></summary>

Android 10 or later. To build, JDK 21 and the Android SDK with platform 37.0 and build tools 37.0.0, named by `ANDROID_HOME`:

```sh
cd android
./gradlew :app:assembleDebug
```

The result is `android/app/build/outputs/apk/debug/app-debug.apk`, signed with the debug key of your computer.

</details>

<details>
<summary><b>Test</b></summary>

```sh
cargo test --workspace
macos/Checks/run.sh
ios/Checks/run.sh
(cd android && ./gradlew :core:build :app:testDebugUnitTest)
```

On Windows:

```powershell
dotnet test windows\tests\LazyControl.Tests
dotnet test windows\tests\LazyControl.App.Tests
dotnet test windows\tests\LazyControl.Trial.Tests
```

`crates/link/tests/samples.rs` reads `protocol/pc-link-samples.json`. `PC_LINK_SAMPLES` names another file.

</details>

## Known limits

**Permission to control means everything.** A device that may control a computer can do all that a person in front of it can do. Give it only to your own devices, and take it back when you lose one.

<details>
<summary><b>All known limits</b></summary>

- **Permission to control means everything.** A device that may control a computer can do all that a person in front of it can do: open a terminal, read files, change the settings of this app. Give it only to your own devices, and take it back when you lose one.
- **Other programs of the same user are not kept out.** The key of a computer and its list of paired devices are files that only your account can read. A harmful program that runs under your account can read or change them, and so use the permissions this app has. The iPhone keeps its key in the keychain; the Mac app does not do that yet.
- **The apps listen on every network of the computer**, on port 48610, and answer only private addresses. A stranger on the same network cannot connect without pairing, but can see that Lazy Control runs and recognise the same computer elsewhere.
- **A stranger on the same network can be a nuisance:** hold all places for new connections, or spoil pairing while its page is open. That gives no access.
- **The iPhone takes copied text from every paired computer** while its app is open. There is no switch for it yet.
- **The Windows app announces its name and a fixed identity** on the local network every few seconds while its network switch is on, so that other devices find it. The Android app does the same while it runs. The Mac, Ubuntu and iPhone apps announce nothing.
- **Windows holds permissions back during control.** While a device controls a PC, and for a minute after, the Windows app pairs nothing and turns no permission on. A device in control can still open other programs, so this does not stop everything.

</details>

## Security

Please do not open a public issue for a security problem. [SECURITY.md](SECURITY.md) says how to report one.

## Contribute

See [CONTRIBUTING.md](CONTRIBUTING.md).

## Credits

- [@hlgaukll](https://github.com/hlgaukll) designed `pc-link`, the [protocol](protocol/pc-link.md) between the devices, and wrote the apps for Windows and Android, which came into this repository in December 2026.
- The layout of the logo follows the logo of these two apps, and so do the colours of the others.
- The icons in the Windows and Android apps come from [Lucide](https://github.com/lucide-icons/lucide), under the ISC and MIT [licences](windows/installer/licenses/Lucide-LICENSE.txt).
- The QR code of the Windows app is adapted from the [QR Code generator library](https://www.nayuki.io/page/qr-code-generator-library) of Project Nayuki, under the MIT [licence](windows/installer/licenses/QR-Code-generator-LICENSE.txt).

## Contributors

<table>
<tr>
<td align="center" width="50%">
  <a href="https://github.com/trongnguyenbinh"><img src="docs/images/avatar-trongnguyenbinh.png" alt="Edward Nguyen" width="96" /></a><br />
  <a href="https://github.com/trongnguyenbinh"><b>Edward Nguyen</b></a><br />
  <sub>Mac, Ubuntu, iPhone, core</sub>
</td>
<td align="center" width="50%">
  <a href="https://github.com/hlgaukll"><img src="docs/images/avatar-hlgaukll.png" alt="hlgaukll" width="96" /></a><br />
  <a href="https://github.com/hlgaukll"><b>@hlgaukll</b></a><br />
  <sub>Protocol, logo, Windows and Android apps</sub>
</td>
</tr>
</table>

## Licence

[Apache License, version 2.0](LICENSE), with a [notice](NOTICE). It comes with no warranty.

Until January 2027 this repository was published under the GNU General Public License, version 3. Everything published then stays available under that licence too.
