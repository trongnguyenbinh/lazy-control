"use strict";

const SAY_AGAIN_MS = 50;
const NAME_LENGTH = 60;
const HOME_ENTRIES = 3;

let saying = 0;
const keptRows = new Map();
const previews = new Map();

function drawKept() {
  if (!state || !clipboard) return;
  closeStale();
  const { on, hasEntries } = clipboard;
  const isHome = page === "home";
  const entries = isHome ? clipboard.entries.slice(0, HOME_ENTRIES) : clipboard.entries;
  const list = byId(isHome ? "home-kept" : "kept");
  const active = document.activeElement;
  const index = [...list.children].findIndex(node => node.contains(active));
  const isCopy = [...keptRows.values()].some(row => row.copy === active);
  if (!on && byId("kept-list").contains(active)) byId("keep-clipboard").focus({ preventScroll: true });
  if (!on && byId("home-clipboard").contains(active)) byId("title").focus({ preventScroll: true });
  byId("kept-list").hidden = byId("home-clipboard").hidden = !on;
  byId("kept-clear").ariaDisabled = String(!hasEntries);
  byId("home-kept-empty").hidden = entries.length > 0;
  byId("kept-empty").hidden = entries.length > 0;
  byId("kept-empty").textContent = text(hasEntries ? "clipboard.noMatch" : "clipboard.empty");
  const known = new Set(clipboard.entries.map(entry => entry.id));
  for (const id of previews.keys()) if (!known.has(id)) previews.delete(id);
  const ids = new Set(entries.map(entry => entry.id));
  for (const [id, row] of keptRows) {
    if (ids.has(id)) continue;
    row.node.remove();
    keptRows.delete(id);
  }
  entries.forEach((entry, place) => {
    if (!keptRows.has(entry.id)) {
      keptRows.set(entry.id, buildKept(entry));
      drawPreview(entry.id);
    }
    const row = keptRows.get(entry.id);
    const other = list.children[place];
    if (other !== row.node) list.insertBefore(row.node, other ?? null);
    updateKept(row, entry);
  });
  if (index < 0 || document.activeElement === active) return;
  const next = keptRows.get(entries[Math.min(index, entries.length - 1)]?.id);
  const control = active.isConnected ? active : next ? isCopy ? next.copy : next.remove : byId(isHome ? "home-clipboard-all" : on ? "kept-search" : "keep-clipboard");
  control.focus({ preventScroll: active.isConnected });
}

function buildKept({ id }) {
  const row = {
    picture: element("img", { alt: "", draggable: false, hidden: true }),
    title: element("h3", { dir: "auto" }),
    about: element("p", { className: "hint" }),
    copy: onceButton(`kept-${id}-copy`, "icon-only", () => send("copyClipboard", { id })),
    remove: onceButton(`kept-${id}-remove`, "icon-only", () => send("removeClipboard", { id }))
  };
  row.node = element("article", { className: "entry kept" },
    element("div", { className: "about" }, row.picture, row.title, row.about),
    element("div", { className: "choices" }, row.copy, row.remove));
  return row;
}

function updateKept(row, { text: copied, isCut, time, source }) {
  const title = copied === null ? text("clipboard.picture") : copied === "" ? text("clipboard.blank") : isCut ? `${copied}…` : copied;
  const when = formatTime(time);
  row.title.textContent = title;
  row.about.textContent = [when, source === null ? "" : text("files.from", source)].filter(Boolean).join(" · ");
  const name = copied === null ? `${title}, ${when}` : title.slice(0, NAME_LENGTH);
  relabel(row.copy, "copy", text("clipboard.copy"), name);
  relabel(row.remove, "remove", text("clipboard.remove"), name);
}

function showPreview({ id, picture }) {
  previews.set(id, picture);
  drawPreview(id);
}

function drawPreview(id) {
  const row = keptRows.get(id);
  if (!row || !previews.has(id)) return;
  row.picture.src = `data:image/png;base64,${previews.get(id)}`;
  row.picture.hidden = false;
}

function sayDone(done) {
  clearTimeout(saying);
  byId("kept-done").textContent = "";
  toast(text(`clipboard.${done}`));
  saying = setTimeout(() => { byId("kept-done").textContent = text(`clipboard.${done}`); }, SAY_AGAIN_MS);
}

function forgetKept() {
  clipboard = null;
  keptRows.clear();
  previews.clear();
  byId("kept").replaceChildren();
  byId("home-kept").replaceChildren();
  byId("kept-list").hidden = byId("home-clipboard").hidden = true;
  byId("kept-search").value = "";
}
