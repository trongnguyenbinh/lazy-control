#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
for name in icon icon-dark icon-tinted small; do rsvg-convert -w 1024 -h 1024 "branding/$name.svg" -o "$work/$name.png"; done
opaque() { magick "$1" -background '#6f50ea' -alpha remove -alpha off -depth 8 PNG24:"$2"; }

assets=ios/Assets.xcassets
mkdir -p "$assets/AppIcon.appiconset" "$assets/Logo.imageset"
for name in icon icon-dark icon-tinted; do opaque "$work/$name.png" "$assets/AppIcon.appiconset/$name.png"; done
printf '%s\n' '{ "info": { "author": "xcode", "version": 1 } }' > "$assets/Contents.json"
cat > "$assets/AppIcon.appiconset/Contents.json" <<'J'
{
  "images": [
    { "filename": "icon.png", "idiom": "universal", "platform": "ios", "size": "1024x1024" },
    { "appearances": [{ "appearance": "luminosity", "value": "dark" }], "filename": "icon-dark.png", "idiom": "universal", "platform": "ios", "size": "1024x1024" },
    { "appearances": [{ "appearance": "luminosity", "value": "tinted" }], "filename": "icon-tinted.png", "idiom": "universal", "platform": "ios", "size": "1024x1024" }
  ],
  "info": { "author": "xcode", "version": 1 }
}
J
cat > "$assets/Logo.imageset/Contents.json" <<'J'
{
  "images": [
    { "filename": "logo@2x.png", "idiom": "universal", "scale": "2x" },
    { "filename": "logo@3x.png", "idiom": "universal", "scale": "3x" }
  ],
  "info": { "author": "xcode", "version": 1 }
}
J

magick -size 824x824 xc:none -fill white -draw 'roundrectangle 0,0 823,823 185,185' "$work/mask.png"
for name in icon small; do
    magick "$work/$name.png" -resize 824x824 "$work/mask.png" -alpha off -compose CopyOpacity -composite "$work/$name-round.png"
    magick -size 1024x1024 xc:none "$work/$name-round.png" -geometry +100+100 -composite "$work/$name-mac.png"
done
magick "$work/icon-round.png" -resize 128x128 "$assets/Logo.imageset/logo@2x.png"
magick "$work/icon-round.png" -resize 192x192 "$assets/Logo.imageset/logo@3x.png"

mkdir -p macos/Resources "$work/AppIcon.iconset"
for size in 16 32 128 256 512; do
    for scale in 1 2; do
        pixels=$((size * scale))
        from=icon
        [ "$size" -le 32 ] && from=small
        suffix=
        [ "$scale" = 2 ] && suffix=@2x
        magick "$work/$from-mac.png" -resize "${pixels}x$pixels" "$work/AppIcon.iconset/icon_${size}x$size$suffix.png"
    done
done
iconutil -c icns "$work/AppIcon.iconset" -o macos/Resources/AppIcon.icns
magick "$work/icon-round.png" -resize 256x256 macos/Resources/Logo.png
for name in menu menu-busy; do rsvg-convert -f pdf "branding/$name.svg" -o "macos/Resources/$name.pdf"; done

magick "$work/icon-round.png" -resize 512x512 ubuntu/icon.png
magick "$work/icon-round.png" -resize 128x128 ubuntu/logo.png
sed 's#<rect width="1024" height="1024" fill="url(\#bg)"/>#<clipPath id="tile"><rect width="1024" height="1024" rx="230"/></clipPath><g clip-path="url(\#tile)"><rect width="1024" height="1024" fill="url(\#bg)"/>#; s#</svg>#</g></svg>#' branding/icon.svg > ubuntu/icon.svg

rsvg-convert -w 660 -h 440 branding/disk.svg -o "$work/disk.png"
rsvg-convert -w 1320 -h 880 branding/disk.svg -o "$work/disk@2x.png"
for scale in "" @2x; do
    dots=$([ -z "$scale" ] && echo 72 || echo 144)
    magick "$work/disk$scale.png" -alpha off -units PixelsPerInch -density "$dots" -compress LZW "$work/disk$scale.tiff"
done
tiffutil -cathidpicheck "$work/disk.tiff" "$work/disk@2x.tiff" -out macos/disk.tiff
