# Release the Mac app

`macos/dmg.sh` makes a disk image with the app and a link to the Applications folder. Without a Developer ID it still does everything else and names the file `NOT-SIGNED`. macOS refuses to open such a file on other computers, so do not publish it.

`macos/disk-window.py` writes the `.DS_Store` with the size of the window, the places of the icons and the background, so the script does not have to control Finder. The names of the icons are black or white, depending on the appearance of the Mac. The labels behind them are `#7a5cf0`, on which both can be read. Finder shows its path bar at the bottom of the window to people who switched it on, so the lowest 28 points of the background stay empty.

The app is for Apple silicon and macOS 14 or later.

## Once, by the owner of the Apple Developer account

### The certificate

Only the Account Holder can create it, in one of two ways.

- **In Xcode:** Settings, Accounts, choose the team, Manage Certificates, plus, **Developer ID Application**.
- **On the web:**
  1. On the Mac that will sign, open Keychain Access and choose Certificate Assistant, Request a Certificate From a Certificate Authority. Save the request to disk. This also creates the private key in the keychain.
  2. At [developer.apple.com](https://developer.apple.com/account/resources/certificates/add), choose **Developer ID Application**. Developer ID Installer is for `.pkg` files and cannot sign the app.
  3. Upload the request, download the certificate and open it, so that it joins its key in the keychain.

  Use each request for one certificate only. If you chose the wrong type, make a new request.

`security find-identity -v -p codesigning` has to show the certificate. Then export it with its key from Keychain Access as a `.p12` and keep that copy outside this repository.

### Access for notarization

Store it in the keychain under the name `lazy-control`, in one of two ways. notarytool checks it with Apple before it saves it.

- **With an App Store Connect key:** in App Store Connect, the Account Holder or an Admin opens Users and Access, Integrations, and creates a team key with the role Developer. notarytool does not accept individual keys. The page also shows the key ID and the issuer ID. Apple lets you download the `.p8` file only once. Keep it outside this repository.

  ```sh
  xcrun notarytool store-credentials lazy-control --key PATH_TO_KEY.p8 --key-id KEY_ID --issuer ISSUER_ID
  ```

- **With an app-specific password:** create it at [account.apple.com](https://account.apple.com), under Sign-In and Security. The command asks for the password, so it does not end up in the history of the shell.

  ```sh
  xcrun notarytool store-credentials lazy-control --apple-id YOUR_APPLE_ACCOUNT --team-id YOUR_TEAM_ID
  ```

The certificate, the keys and the password never go into the repository or into GitHub Actions.

## For each release

```sh
security find-identity -v -p codesigning
LAZY_SIGN="Developer ID Application: NAME (TEAM_ID)" LAZY_NOTARY=lazy-control macos/dmg.sh
```

The script stops when the certificate or the stored access is missing, when something is not committed, or when Apple does not accept the app. A disk image gets its name in `target/dist` only after every check has passed. The script signs the app with the hardened runtime, sends it to Apple, attaches the answer, and does the same with the disk image. At the end it asks Gatekeeper about both. The result is in `target/dist`.

Then try the file on a Mac that never had the app: download it with Safari, drag the app into Applications and open it from there.

- [ ] It opens without a warning that the developer is unknown.
- [ ] The app explains the permission to control before it opens System Settings. From macOS 27.3 on, allow it under System & App Protection Override with Override System Protections, before that under Accessibility. It and Input Monitoring then show On, if necessary after opening the app again, and the state follows when you take the permission back.
- [ ] macOS asks for the local network, and pairing with an Ubuntu computer and an iPhone works.
- [ ] After a restart the permissions and the paired devices are still there.
- [ ] After a second release over the first one they are too.

## From a trial build to a release

A build of `macos/build.sh` is `test.lazycontrol.mac`, the release is `vn.veasy.lazycontrol.mac`. For macOS these are two apps.

| | After the change |
|---|---|
| Permission to control, Input Monitoring, clipboard, local network | Allow them again. Remove the entry of the trial build in System Settings |
| Own key and paired devices | Stay, both builds use `~/Library/Application Support/Lazy Control` |
| Language | Choose it again |
| Listening address | The release always uses port 48610. A build with `LAZY_TRIAL=1` can use another |

Quit the trial build first. Both use the same folder and the same port.

The identifier must not change after the first release, or everybody has to allow the permissions again.
