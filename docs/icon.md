# Icon

`branding/icon.svg` is version C (glass) of the 3D logo, chosen on 2026-12-29. The two screens and the pointer have the shapes of the flat logo of the Lazy Control apps for Windows and Android by [@hlgaukll](https://github.com/hlgaukll), 16 times as large. The colours, the glass and the light are new.

| File | Use |
|---|---|
| `icon.svg` | iPhone icon, Mac icon from size 128 up, Ubuntu, logo in the apps |
| `icon-dark.svg` | iPhone, dark icon |
| `icon-tinted.svg` | iPhone, tinted icon |
| `small.svg` | Mac icon at sizes 16 and 32: screen and pointer only |
| `menu.svg`, `menu-busy.svg` | Mac menu bar, template images; the filled one shows while control is shared |
| `disk.svg` | Background of the window of the Mac disk image |

`branding/icons.sh` makes every file the apps use. It needs `rsvg-convert` and `magick`. Run it after a change to a picture.
