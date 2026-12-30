import html
import json
import sys
from collections import defaultdict
from datetime import datetime
from pathlib import Path

NAMES = {"mac": "Mac", "ubuntu": "Ubuntu", "iphone": "iPhone"}


def events(folder):
    for path in sorted(folder.glob("????-??-??.jsonl")):
        for line in path.read_text(errors="replace").splitlines():
            try:
                event = json.loads(line)
                event["t"] = int(event["t"])
                event["k"], event["build"] = str(event["k"]), str(event.get("build", "?"))
                yield event
            except (ValueError, KeyError, TypeError):
                continue


def tally(machine, found):
    rows = defaultdict(lambda: {"drops": 0, "stalls": 0, "longest": 0, "crashes": 0, "ms": 0, "places": set()})
    since = last = None
    for event in sorted(found, key=lambda event: event["t"]):
        at, kind = event["t"], event["k"]
        row = rows[(datetime.fromtimestamp(at / 1000).strftime("%Y-%m-%d"), event["build"], machine)]
        if kind in ("controls", "guest") and since is None:
            since = at
        elif kind in ("controlEnds", "guestLeaves", "lost", "stopped") and since is not None:
            row["ms"] += at - since
            since = None
        elif kind in ("started", "unclean") and since is not None:
            row["ms"] += last - since
            since = None
        if kind == "lost" and event.get("why") in ("silent", "network"):
            row["drops"] += 1
        elif kind in ("quiet", "heard"):
            row["stalls"] += kind == "quiet"
            row["longest"] = max(row["longest"], int(event.get("ms", 0)))
        elif kind == "unclean":
            row["crashes"] += 1
        elif kind == "crash":
            row["places"].add(str(event.get("why", "")))
        last = at
    return rows


def number(value, digits=1):
    return f"{value:.{digits}f}".replace(".", ",")


def page(rows, reports):
    body = []
    for (day, build, machine), row in sorted(rows.items(), key=lambda item: item[0], reverse=True):
        hours = row["ms"] / 3_600_000
        rate = number(row["drops"] / hours) if hours >= 0.1 else "chưa đủ"
        cells = [day, build, NAMES[machine], row["drops"], row["stalls"], number(row["longest"] / 1000) + " giây", row["crashes"], number(hours, 2), rate, ", ".join(sorted(row["places"]))]
        body.append("<tr>" + "".join(f"<td>{html.escape(str(cell))}</td>" for cell in cells) + "</tr>")
    heads = ["Ngày", "Bản", "Máy", "Rớt", "Khựng", "Khựng dài nhất", "Dừng đột ngột", "Giờ điều khiển", "Rớt mỗi giờ", "Chỗ lỗi"]
    files = "".join(f"<li>{html.escape(name)}</li>" for name in reports) or "<li>Chưa có</li>"
    return f"""<!doctype html><html lang="vi"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Lazy Control: tổng hợp nhật ký</title>
<style>:root{{color-scheme:light dark}}body{{font:16px/1.5 -apple-system,sans-serif;max-width:1100px;margin:24px auto;padding:0 16px}}.wide{{overflow-x:auto}}table{{border-collapse:collapse;width:100%}}th,td{{padding:8px 10px;border-bottom:1px solid #8886;text-align:left;white-space:nowrap;font-variant-numeric:tabular-nums}}</style>
<h1>Tổng hợp nhật ký</h1><p>Lập lúc {datetime.now():%H:%M %d/%m/%Y}. Rớt: mất kết nối do mạng, không tính lúc tự ngắt. Khựng: máy kia im từ 1 giây. Hai máy cùng ghi một lần rớt, nên đừng cộng các máy với nhau.</p>
<div class="wide"><table><thead><tr>{"".join(f"<th>{head}</th>" for head in heads)}</tr></thead><tbody>{"".join(body) or '<tr><td colspan="10">Chưa có nhật ký</td></tr>'}</tbody></table></div>
<h2>Báo cáo sập của hệ điều hành</h2><ul>{files}</ul></html>"""


def main(folder):
    rows, reports = {}, []
    for machine in NAMES:
        rows.update(tally(machine, events(folder / machine)))
        reports += [f"{NAMES[machine]}: {path.name}" for path in sorted((folder / machine).glob("*")) if path.suffix in (".ips", ".txt")]
    (folder / "tong-hop.html").write_text(page(rows, reports))


def check():
    at = 1_798_500_000_000
    said = [("controls", 0, {}), ("quiet", 1_000, {"ms": 1001}), ("heard", 1_700, {"ms": 1700}), ("lost", 3_600_000, {"why": "silent"}),
            ("lost", 3_700_000, {"why": "here"}), ("controls", 3_800_000, {}), ("note", 3_900_000, {}), ("started", 4_000_000, {}), ("unclean", 4_000_000, {})]
    (row,) = tally("mac", [{"t": at + after, "k": kind, "build": "b", **more} for kind, after, more in said]).values()
    assert (row["drops"], row["stalls"], row["longest"], row["crashes"], row["ms"]) == (1, 1, 1700, 1, 3_700_000), row
    assert "<b>" not in page({("d", "<b>", "mac"): row}, ["<b>"])
    print("ok")


if __name__ == "__main__":
    check() if sys.argv[1:] == ["check"] else main(Path(sys.argv[1]))
