# Release the Mac app

`macos/dmg.sh` makes a disk image with the app and a link to the Applications folder. Without a Developer ID it still does everything else and names the file `NOT-SIGNED`. macOS refuses to open such a file on other computers, so do not publish it.

The app is for Apple silicon and macOS 14 or later.

## Once, by the owner of the Apple Developer account

1. Create the certificate. In Xcode: Settings, Accounts, choose the team, Manage Certificates, plus, **Developer ID Application**. Only the Account Holder can do this. Export it with its key as a `.p12` and keep that copy outside this repository.
2. Create an app-specific password at [account.apple.com](https://account.apple.com), under Sign-In and Security.
3. Store it in the keychain. The command asks for the password, so it does not end up in the history of the shell:

   ```sh
   xcrun notarytool store-credentials lazy-control --apple-id YOUR_APPLE_ACCOUNT --team-id YOUR_TEAM_ID
   ```

The certificate, its key and the password never go into the repository or into GitHub Actions.

## For each release

```sh
security find-identity -v -p codesigning
LAZY_SIGN="Developer ID Application: NAME (TEAM_ID)" LAZY_NOTARY=lazy-control macos/dmg.sh
```

The script stops when the certificate or the stored password is missing, when something is not committed, or when Apple does not accept the app. A disk image gets its name in `target/dist` only after every check has passed. The script signs the app with the hardened runtime, sends it to Apple, attaches the answer, and does the same with the disk image. At the end it asks Gatekeeper about both. The result is in `target/dist`.

Then try the file on a Mac that never had the app: download it with Safari, drag the app into Applications and open it from there.

- [ ] It opens without a warning that the developer is unknown.
- [ ] System Settings asks for Accessibility and Input Monitoring, and both work after they are switched on.
- [ ] macOS asks for the local network, and pairing with an Ubuntu computer and an iPhone works.
- [ ] After a restart the permissions and the paired devices are still there.
- [ ] After a second release over the first one they are too.

## From a trial build to a release

A build of `macos/build.sh` is `test.lazycontrol.mac`, the release is `vn.veasy.lazycontrol.mac`. For macOS these are two apps.

| | After the change |
|---|---|
| Accessibility, Input Monitoring, clipboard, local network | Allow them again. Remove the entry of the trial build in System Settings |
| Own key and paired devices | Stay, both builds use `~/Library/Application Support/Lazy Control` |
| Language | Choose it again |
| Listening address | The release always uses port 48610. A build with `LAZY_TRIAL=1` can use another |

Quit the trial build first. Both use the same folder and the same port.

The identifier must not change after the first release, or everybody has to allow the permissions again.
