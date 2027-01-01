# Changelog

The versions follow [Semantic Versioning](https://semver.org). Before 1.0.0, settings and messages can change in any version.

## [Unreleased]

- On the Mac and on Ubuntu, the layout of the Windows app: a sidebar with groups and a home page, search with Cmd+K or Ctrl+K, and a button that always brings the mouse and keyboard back. Ubuntu can now choose the side of each computer.
- The iPhone app can unpair a computer, and all apps use the same names for the same pages.

## [0.1.0]

The first release, with the apps for Mac and Ubuntu. It is an experiment: settings and messages can change in any version, and there has been no professional security audit. [What it can do, what it needs and how to install it](docs/releases/0.1.0.md).

- Sharing the mouse, the keyboard and copied text between a Mac and an Ubuntu computer.
- Control of both from the iPhone app, as a trackpad and keyboard. That app is not in the App Store yet.
- Pairing by six digits, and separate permissions for each device.
- On the Mac, a page that says what the permission to control means before macOS asks for it.
- For the Mac a signed and notarized disk image, for Ubuntu a Debian package and an archive.

Not part of this release: the Windows and Android apps of [@hlgaukll](https://github.com/hlgaukll). Their source code is in this repository. They follow the same protocol but have not been tried with the other apps yet.

Lazy Control changed from the GNU General Public License, version 3, to the Apache License, version 2.0. Everything published before the change stays available under the GPL too.
