# Publish a release

| App | In the release | Made by |
|---|---|---|
| Ubuntu | Yes, a Debian package and an archive | `release.yml`, on Ubuntu 24.04 |
| Mac | Yes, a signed and notarized disk image | `macos/dmg.sh` on the Mac of the owner, see [Release the Mac app](release-mac.md) |
| iPhone | No, through the App Store | See [Release the iPhone app](release-iphone.md) |
| Windows, Android | No. `release.yml` does not build them, and they have not been released | |

A tag that starts with `v` runs `release.yml`. It checks the versions, tests and packs the Ubuntu app, and creates a **draft** with the files for Ubuntu and `SHA256SUMS`. Nobody else sees a draft until it is published.

`release.yml` also builds the Mac app without a signature, to prove that it builds. That file stays with the run for 14 days as `mac-not-signed` and never enters the release, because macOS refuses to open it on other computers. The signing keys are not in GitHub, so the signed disk image is added by hand.

## Before the tag

1. `CHANGELOG.md` has a part for the version, now with its date, and `docs/releases/VERSION.md` has the text of the release. `tools/check-version.sh vVERSION` finds no fault.
2. `README.md`, `docs/readme/README.vi.md` and `SECURITY.md` no longer say that nothing is released. This has to be on `main` before the tag, because the archive for Ubuntu contains the README.
3. The signed disk image is in `target/dist` and was tried on a Mac. If it was made from an older commit than the tag, this has to print nothing. Otherwise make it again.

   ```sh
   git diff --stat COMMIT_OF_THE_DISK_IMAGE origin/main -- macos apple apple-bindings.sh branding crates Cargo.toml Cargo.lock tools/licences.py tools/licences
   ```

4. CI is green on the commit of the tag, which has to be on `main`.

## The release

```sh
git tag -a vVERSION -m vVERSION COMMIT && git push origin vVERSION
```

When `release.yml` has finished, add the disk image in an empty folder, so that the checksums cover all files. The first line tells `gh` which repository it is, because the folder is not one:

```sh
export GH_REPO=trongnguyenbinh/lazy-control
gh release download vVERSION
cp PATH_TO/lazy-control-VERSION-mac-arm64.dmg .
shasum -a 256 lazy-control-VERSION-mac-arm64.dmg >> SHA256SUMS
shasum -a 256 -c SHA256SUMS
gh release upload vVERSION lazy-control-VERSION-mac-arm64.dmg
gh release upload vVERSION SHA256SUMS --clobber
gh release edit vVERSION --notes-file PATH_TO/docs/releases/VERSION.md
```

Look at the draft on GitHub: three files for people, `SHA256SUMS`, and the text. The attestation of GitHub covers the two files for Ubuntu, not the disk image and not the changed `SHA256SUMS`.

Publishing cannot be taken back, because people may already have the files:

```sh
gh release edit vVERSION --draft=false
```

Then put the checksums on the download page, publish the [website](website.md), and download each file once from there.
