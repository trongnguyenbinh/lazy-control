#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
id=vn.veasy.lazycontrol.ubuntu
version=$(sed -n 's/^version = "\(.*\)"$/\1/p' Cargo.toml)
out="$PWD/target/package"
name="lazy-control-$version-ubuntu-x86_64"
rm -rf "$out"
mkdir -p "$out/$name"
tools/licences.py ubuntu > "$out/$name/Licences.txt"
cp target/release/lazy-control "ubuntu/$id.desktop" ubuntu/install.sh ubuntu/icon.svg LICENSE NOTICE README.md CHANGELOG.md "$out/$name/"
tar -C "$out" --owner=0 --group=0 -czf "$out/$name.tar.gz" "$name"

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
root="$work/root"
documents="$root/usr/share/doc/lazy-control"
install -D -m 755 target/release/lazy-control "$root/usr/bin/lazy-control"
install -D -m 644 "ubuntu/$id.desktop" "$root/usr/share/applications/$id.desktop"
install -D -m 644 ubuntu/icon.svg "$root/usr/share/icons/hicolor/scalable/apps/$id.svg"
install -D -m 644 "$out/$name/Licences.txt" "$documents/Licences.txt"
{
    cat NOTICE
    printf '\nThe full text of the Apache License, version 2.0, is in /usr/share/common-licenses/Apache-2.0.\n'
    printf 'The licences of the libraries in the app are in Licences.txt next to this file.\n'
} > "$documents/copyright"
gzip -9nc CHANGELOG.md > "$documents/changelog.gz"
chmod 644 "$documents/copyright" "$documents/changelog.gz"

mkdir "$work/debian" "$root/DEBIAN"
printf 'Source: lazy-control\n\nPackage: lazy-control\nArchitecture: amd64\n' > "$work/debian/control"
needs=$(cd "$work" && dpkg-shlibdeps -O root/usr/bin/lazy-control | sed -n 's/^shlibs:Depends=//p')
[ -n "$needs" ] || { echo "dpkg-shlibdeps found no libraries" >&2; exit 1; }
cat > "$root/DEBIAN/control" << END
Package: lazy-control
Version: $(echo "$version" | tr - '~')
Architecture: amd64
Maintainer: Edward Nguyen <trongnguyenbinh@users.noreply.github.com>
Installed-Size: $(du -sk "$root/usr" | cut -f1)
Depends: $needs
Recommends: xdg-desktop-portal-gnome
Section: utils
Priority: optional
Homepage: https://lazycontrol.veasy.vn
Description: one mouse and keyboard for your computers
 Shares the mouse, the keyboard and copied text between a Mac and an Ubuntu
 computer, and lets an iPhone act as their trackpad. Needs GNOME on Wayland.
 .
 This is an experiment without a professional security audit.
END
dpkg-deb --root-owner-group --build "$root" "$out/lazy-control_${version}_amd64.deb" > /dev/null
ls "$out"/*.tar.gz "$out"/*.deb
