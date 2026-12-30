# Lazy Control for Mac, Ubuntu and iPhone

Use one mouse and keyboard on a Mac and an Ubuntu computer, and use an iPhone as a trackpad and keyboard for both. Everything runs inside your own network. There is no account and no server.

**This is an experiment. Nothing is released yet.** There are no ready-made apps to download, settings and messages can change at any time, and there has been no professional security audit. Do not use it where a mistake would be costly.

## What works in the trial builds

- The pointer moves over the edge of the screen from the Mac to Ubuntu and back, with clicks, scrolling and keys.
- Copied text goes between the computers, and from the iPhone.
- The iPhone moves the pointer, types, sends shortcuts and has gestures for two to five fingers.
- Two devices pair by comparing six digits. Each permission is separate and can be taken back.

Not there: sending files, copying pictures, finding devices by itself, more than one screen layout tested. Typing letters with accents into a terminal on Ubuntu does not work, because text is pasted with Ctrl+V. The apps speak Vietnamese only.

## Known limits

- **The right to control means everything.** A device that may control a computer can do all that a person in front of it can do: open a terminal, read files, change the settings of this app. Give it only to your own devices, and take it back when you lose one.
- **Other programs of the same user are not kept out.** The key of a computer and its list of paired devices are files that only your account can read. A harmful program that runs under your account can read or change them, and so use the rights this app has. The iPhone keeps its key in the keychain; the Mac app does not do that yet.
- **The apps listen on every network of the computer**, on port 48610, and answer only private addresses. A stranger on the same network cannot connect without pairing, but can see that Lazy Control runs and recognise the same computer elsewhere.
- **A stranger on the same network can be a nuisance:** hold all places for new connections, or spoil pairing while its page is open. That gives no access.
- **The iPhone takes copied text from every paired computer** while its app is open. There is no switch for it yet.

## Parts

| Folder | Content |
|---|---|
| `crates/link` | Messages, pairing, TLS, sessions |
| `crates/desk` | Screens, edges, keys, control |
| `crates/app` | What the three apps share, with bindings for Swift |
| `macos`, `ios`, `apple/Shared` | Mac and iPhone apps in SwiftUI |
| `ubuntu` | Ubuntu app in GTK 4 |
| `trials` | Small programs that answered one question; not part of the apps |

## Build

All need Rust with support for edition 2024.

**Mac**, macOS 14 or later on Apple silicon, with Xcode:

```sh
macos/build.sh
```

It prints the path of the app. The app asks for the permission to control the computer. Without `LAZY_SIGN`, the name of your signing identity, the app is signed for this computer only and macOS asks again after each build.

The build ignores the variables `LAZY_FOLDER` and `LAZY_LISTEN`, which move the data of the app and its address. For a trial with separate data, build with `LAZY_TRIAL=1`. The same holds for Ubuntu.

**Ubuntu**, x86-64 with GNOME on Wayland, GTK 4.12 and libadwaita 1.5 or later:

```sh
ubuntu/build.sh
```

The result is `target/release/lazy-control`.

**iPhone**, iOS 17 or later, with Xcode and [XcodeGen](https://github.com/yonaskolb/XcodeGen):

```sh
rustup target add aarch64-apple-ios-sim
CARGO_TARGET_DIR="$PWD/target/m2-ios" ./apple-bindings.sh aarch64-apple-ios-sim
cd ios && xcodegen generate
```

Open `ios/LazyControlPhone.xcodeproj` and run it in the simulator. For a real iPhone, add the target `aarch64-apple-ios` and sign with your own profile and identity:

```sh
LAZY_PHONE_ID=your.bundle.id ios/sign.sh your.mobileprovision "Apple Development: you"
```

## Test

```sh
cargo test --workspace
macos/Checks/run.sh
ios/Checks/run.sh
```

The tests in `crates/link/tests/samples.rs` need sample messages that are not in this repository. They say `SKIPPED` and pass unless `PC_LINK_SAMPLES` names the file.

## Contribute

See [CONTRIBUTING.md](CONTRIBUTING.md).

## Report a security problem

Please do not open a public issue. [SECURITY.md](SECURITY.md) says how.

## Credits

- The protocol `pc-link` between the devices was designed by hlgaukll for the Lazy Control project, which has the apps for Windows and Android. [What differs here](docs/contract-differences.md) is listed.
- The layout of the logo follows the logo of that project, and so do the colours of the apps.

## Licence

[GNU General Public License, version 3](LICENSE). It comes with no warranty.
