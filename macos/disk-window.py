#!/usr/bin/env python3
import os
import plistlib
import struct
import sys

VOLUME = "Lazy Control"
PICTURE = ".background/disk.tiff"
WIDTH, HEIGHT, TITLE_BAR = 660, 420, 32
ICONS = {"Lazy Control.app": (175, 200), "Applications": (485, 200)}
SECONDS_1904_TO_1970 = 2082844800


def pascal(text, size):
    data = text.encode("ascii")
    return bytes([len(data)]) + data.ljust(size - 1, b"\0")


def alias():
    folder, name = PICTURE.split("/")
    disk, parent, picture = (os.stat(path) for path in (".", folder, PICTURE))
    made = lambda found: int(found.st_birthtime) + SECONDS_1904_TO_1970
    wide = lambda text: struct.pack(">H", len(text)) + text.encode("utf-16-be")
    tags = {
        0: folder.encode(),
        1: struct.pack(">I", parent.st_ino),
        2: f"{VOLUME}:{folder}:{name}".encode(),
        14: wide(name),
        15: wide(VOLUME),
        16: struct.pack(">Q", made(disk) << 16),
        17: struct.pack(">Q", made(picture) << 16),
        18: f"/{PICTURE}".encode(),
        19: f"/Volumes/{VOLUME}".encode(),
    }
    body = struct.pack(">H", 0) + pascal(VOLUME, 28) + struct.pack(">I2sHI", made(disk), b"H+", 5, parent.st_ino) + pascal(name, 64)
    body += struct.pack(">II4s4shhI2s10x", picture.st_ino, made(picture), b"", b"", -1, -1, 0, b"")
    for tag, data in tags.items():
        body += struct.pack(">hH", tag, len(data)) + data + b"\0" * (len(data) % 2)
    body += struct.pack(">hH", -1, 0)
    return struct.pack(">4sHH", b"", len(body) + 8, 2) + body


def records():
    hidden = ["ShowSidebar", "ContainerShowSidebar", "ShowToolbar", "ShowStatusBar", "ShowPathbar", "ShowTabView"]
    window = {"WindowBounds": f"{{{{200, 200}}, {{{WIDTH}, {HEIGHT + TITLE_BAR}}}}}", **dict.fromkeys(hidden, False)}
    view = {
        "viewOptionsVersion": 1, "arrangeBy": "none", "iconSize": 128.0, "textSize": 13.0, "labelOnBottom": True,
        "gridSpacing": 100.0, "gridOffsetX": 0.0, "gridOffsetY": 0.0, "showIconPreview": True, "showItemInfo": False,
        "backgroundType": 2, "backgroundImageAlias": alias(),
        "backgroundColorRed": 1.0, "backgroundColorGreen": 1.0, "backgroundColorBlue": 1.0,
    }
    blob = lambda data: b"blob" + struct.pack(">I", len(data)) + data
    settings = lambda value: blob(plistlib.dumps(value, fmt=plistlib.FMT_BINARY))
    found = [(".", b"bwsp", settings(window)), (".", b"icvp", settings(view)), (".", b"vSrn", b"long" + struct.pack(">I", 1)), (".", b"icvl", b"typeicnv")]
    found += [(name, b"Iloc", blob(struct.pack(">IIIHH", x, y, 0xFFFFFFFF, 0xFFFF, 0))) for name, (x, y) in ICONS.items()]
    return sorted(found, key=lambda one: (one[0].lower(), one[1]))


def store():
    entries = records()
    leaf = struct.pack(">II", 0, len(entries))
    for name, code, value in entries:
        leaf += struct.pack(">I", len(name)) + name.encode("utf-16-be") + code + value
    assert len(leaf) <= 0x1000, "the records need a second page"
    tree = struct.pack(">5I", 2, 0, len(entries), 1, 0x1000)
    blocks = [0x800 | 11, 0x20 | 5, 0x1000 | 12]
    index = struct.pack(">II", len(blocks), 0) + struct.pack(">256I", *blocks, *[0] * (256 - len(blocks)))
    index += struct.pack(">I", 1) + b"\x04DSDB" + struct.pack(">I", 1)
    for power in range(32):
        free = 6 <= power <= 10 or 13 <= power <= 30
        index += struct.pack(">II", 1, 1 << power) if free else struct.pack(">I", 0)
    heap = bytearray(0x2000)
    for start, data in ((0, struct.pack(">4s3I", b"Bud1", 0x800, 0x800, 0x800)), (0x20, tree), (0x800, index), (0x1000, leaf)):
        heap[start:start + len(data)] = data
    return struct.pack(">I", 1) + bytes(heap)


if __name__ == "__main__":
    sys.stdout.buffer.write(store())
