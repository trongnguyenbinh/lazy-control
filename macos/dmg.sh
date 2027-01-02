#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
root="$PWD"
version=$(plutil -extract CFBundleShortVersionString raw macos/Info.plist)
sign="${LAZY_SIGN:-}"
notary="${LAZY_NOTARY:-}"

case "$sign" in
"") label="-NOT-SIGNED" ;;
"Developer ID Application: "*)
    label=""
    security find-identity -v -p codesigning | grep -qF "\"$sign\"" || { echo "no such certificate in the keychain: $sign" >&2; exit 1; }
    [ -n "$notary" ] || { echo "LAZY_NOTARY has to name the notarytool profile in the keychain" >&2; exit 1; }
    xcrun notarytool history --keychain-profile "$notary" > /dev/null || { echo "notarytool cannot use the profile $notary" >&2; exit 1; }
    changes=$(git status --porcelain)
    [ -z "$changes" ] || { echo "the folder has changes that are not committed" >&2; exit 1; }
    ;;
*) echo "LAZY_SIGN has to start with \"Developer ID Application: \"" >&2; exit 1 ;;
esac

notarize() {
    xcrun notarytool submit "$1" --keychain-profile "$notary" --wait --output-format json > "$work/answer.json" || true
    [ "$(plutil -extract status raw "$work/answer.json")" = "Accepted" ] && return
    cat "$work/answer.json" >&2
    xcrun notarytool log "$(plutil -extract id raw "$work/answer.json")" --keychain-profile "$notary" >&2 || true
    exit 1
}

image() {
    for try in 1 2 3 4 5; do
        hdiutil "$@" > /dev/null && return
        sleep 2
    done
    echo "hdiutil $1 failed 5 times" >&2
    exit 1
}

built=$(LAZY_ID="${LAZY_ID:-vn.veasy.lazycontrol.mac}" LAZY_SIGN="" LAZY_TRIAL="" macos/build.sh | tail -1)
work=$(mktemp -d)
trap 'hdiutil detach -quiet -force "$work/volume" 2> /dev/null || true; rm -rf "$work"' EXIT
mkdir "$work/disk"
app="$work/disk/Lazy Control.app"
ditto "$built" "$app"
if strings -a "$app/Contents/MacOS/Lazy Control" | grep -qF "$HOME"; then
    echo "the app contains paths of this computer" >&2
    exit 1
fi

if [ -n "$sign" ]; then
    codesign --force --options runtime --timestamp --sign "$sign" "$app"
    ditto -c -k --keepParent "$app" "$work/app.zip"
    notarize "$work/app.zip"
    xcrun stapler staple -q "$app"
else
    codesign --force --options runtime --sign - "$app"
fi
codesign --verify --deep --strict "$app"

ln -s /Applications "$work/disk/Applications"
name="lazy-control-$version-mac-arm64$label.dmg"
disk="$work/$name"
mkdir "$work/disk/.background" "$work/volume"
cp macos/disk.tiff "$work/disk/.background/"
cp macos/Resources/AppIcon.icns "$work/disk/.VolumeIcon.icns"
head -c 8196 /dev/zero > "$work/disk/.DS_Store"
image create -ov -fs HFS+ -format UDRW -volname "Lazy Control" -srcfolder "$work/disk" "$work/open.dmg"
image attach -nobrowse -noautoopen -mountpoint "$work/volume" "$work/open.dmg"
(cd "$work/volume" && "$root/macos/disk-window.py" > .DS_Store)
xcrun SetFile -a C "$work/volume"
rm -rf "$work/volume/.fseventsd" "$work/volume/.Trashes"
image detach "$work/volume"
image convert -ov "$work/open.dmg" -format UDZO -o "$disk"

if [ -n "$sign" ]; then
    codesign --force --timestamp --sign "$sign" "$disk"
    notarize "$disk"
    xcrun stapler staple -q "$disk"
    xcrun stapler validate -q "$disk"
    spctl --assess --type open --context context:primary-signature "$disk"
    spctl --assess --type execute "$app"
else
    echo "not signed with a Developer ID: macOS will refuse to open it on other computers" >&2
fi
mkdir -p "$root/target/dist"
mv -f "$disk" "$root/target/dist/$name"
echo "$root/target/dist/$name"
