#!/usr/bin/env python3
"""Print the licences of everything an app in Rust contains.

usage: tools/licences.py mac|iphone|ubuntu
"""
import json
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
HOME = "https://github.com/trongnguyenbinh/lazy-control"
APPS = {
    "mac": ("lazy-app", "aarch64-apple-darwin"),
    "iphone": ("lazy-app", "aarch64-apple-ios"),
    "ubuntu": ("lazy-control", "x86_64-unknown-linux-gnu"),
}
NAMED = re.compile(r"^(licen[cs]e|copying|copyright|notice|unlicense)", re.IGNORECASE)


def run(command):
    return subprocess.run(command, cwd=ROOT, check=True, stdout=subprocess.PIPE, text=True).stdout


def linked(package, target):
    tree = run(["cargo", "tree", "--locked", "-p", package, "-e", "normal", "--target", target, "--prefix", "none", "-f", "{p}"])
    wanted = {tuple(line.split()[:2]) for line in tree.splitlines() if line}
    metadata = json.loads(run(["cargo", "metadata", "--locked", "--format-version", "1", "--filter-platform", target]))
    found = [entry for entry in metadata["packages"] if (entry["name"], f"v{entry['version']}") in wanted]
    if len(found) != len(wanted):
        sys.exit("some libraries have no entry in the metadata of cargo")
    found.sort(key=lambda entry: (entry["name"], entry["version"]))
    return [entry for entry in found if entry["source"] is None], [entry for entry in found if entry["source"]]


def texts(package):
    folder = pathlib.Path(package["manifest_path"]).parent
    files = sorted(path for path in folder.iterdir() if path.is_file() and NAMED.match(path.name))
    if not files:
        files = [path for path in [ROOT / "tools/licences" / f"{package['license']}.txt"] if path.is_file()]
    if not files or not package["license"]:
        sys.exit(f"{package['name']} {package['version']} has no licence or no text of it: {package['license']}")
    return [path.read_text(encoding="utf-8", errors="replace").strip() for path in files]


def report(name, target):
    own, libraries = linked(name, target)
    lines = [
        "Lazy Control",
        f"Licence: {own[0]['license']}, without any warranty.",
        f"Source code: {HOME}",
        "",
        "It contains the following libraries. The source code of each is at the address next to it.",
        "",
    ]
    shared = {}
    for package in libraries:
        label = f"{package['name']} {package['version']}"
        source = package["repository"] or f"https://crates.io/crates/{package['name']}/{package['version']}"
        lines.append(f"{label}: {package['license']}, {source}")
        for text in texts(package):
            shared.setdefault(text, []).append(label)
    lines.append("Rust standard library: MIT OR Apache-2.0, https://github.com/rust-lang/rust")
    for text, labels in shared.items():
        lines += ["", "=" * 60, ", ".join(labels), "=" * 60, "", text]
    for file in ("NOTICE", "LICENSE"):
        if (ROOT / file).is_file():
            lines += ["", "=" * 60, f"Lazy Control: {file}", "=" * 60, "", (ROOT / file).read_text(encoding="utf-8").strip()]
    return "\n".join(lines + [""])


if __name__ == "__main__":
    app = APPS.get(sys.argv[1]) if len(sys.argv) == 2 else None
    if app is None:
        sys.exit(__doc__.strip())
    sys.stdout.write(report(*app))
