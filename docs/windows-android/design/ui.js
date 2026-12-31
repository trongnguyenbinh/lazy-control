"use strict";

const SVG = "http://www.w3.org/2000/svg";
const TEXTS = { vi: STRINGS_VI, en: STRINGS_EN };
const THEMES = ["system", "light", "dark"];
const STATES = ["normal", "empty", "offline", "off", "permission", "error"];
const KEY_SHAPE = /^[a-z][a-zA-Z0-9]*(\.[a-zA-Z0-9_-]+)+$/;
const FOCUSABLE = "button, input, select, textarea, summary, a[href], [tabindex='0']";
const QR_SIZE = 25;
const TOAST_MS = 4000;

const missingTexts = new Set();
const memory = new Map();
const view = { language: "vi", theme: "system", marks: true, state: "normal", size: "fill", place: "app", page: "home", tabs: {} };
let app = null;
let frame = null;
let overlay = null;
let toastTimer = 0;

const byId = id => document.getElementById(id);

function say(value) {
  if (Array.isArray(value)) {
    const [key, ...values] = value;
    return values.reduce((sentence, part, index) => sentence.replace(`{${index}}`, () => say(part)), say(key));
  }
  const words = String(value);
  if (Object.hasOwn(TEXTS[view.language], words)) return TEXTS[view.language][words];
  if (KEY_SHAPE.test(words)) missingTexts.add(words);
  return words;
}

function element(tag, properties = {}, ...children) {
  const node = document.createElement(tag);
  for (const [name, value] of Object.entries(properties)) {
    if (value === undefined || value === null) continue;
    if (name in node) node[name] = value;
    else if (value !== false) node.setAttribute(name, value);
  }
  node.append(...children.flat(Infinity).filter(child => child || child === 0));
  return node;
}

const box = (className, ...children) => element("div", { className }, ...children);
const line = (value, className = "") => element("span", { className, textContent: say(value) });
const hint = value => element("p", { className: "hint", textContent: say(value) });
const heading = (value, tag = "h2") => element(tag, { textContent: say(value) });

function icon(name) {
  const svg = document.createElementNS(SVG, "svg");
  svg.setAttribute("class", "line");
  svg.setAttribute("aria-hidden", "true");
  const use = document.createElementNS(SVG, "use");
  use.setAttribute("href", `#icon-${name}`);
  svg.append(use);
  return svg;
}

const isBuilding = part => part.startsWith("~");
const partName = part => part.replace("~", "");
const partText = part => say([/^A/.test(partName(part)) ? "mark.part" : "mark.phase", partName(part)]);

function mark(part) {
  if (!part) return null;
  return element("span", { className: `mark ${isBuilding(part) ? "building" : ""}`, title: partText(part), textContent: say(isBuilding(part) ? "mark.building" : "mark.planned") });
}

function plannedNote(part) {
  if (!part) return null;
  return box("planned-note", mark(part), line(["mark.page", partText(part)]));
}

function labelled(name, title, description, part) {
  return element("span", { className: "label" }, name ? icon(name) : null,
    element("span", {}, element("span", { className: "title" }, line(title), mark(part)),
      description ? element("span", { className: "hint block", textContent: say(description) }) : null));
}

function button(label, { icon: name, primary, quiet, danger, iconOnly, onclick, disabled, pressed, className = "", ...rest } = {}) {
  const words = say(label);
  return element("button", {
    type: "button",
    className: ["button", primary && "primary", quiet && "quiet", danger && "danger", iconOnly && "icon-only", className].filter(Boolean).join(" "),
    disabled: Boolean(disabled),
    "aria-pressed": pressed === undefined ? null : String(pressed),
    "aria-label": iconOnly ? words : null,
    title: iconOnly ? words : "",
    onclick: onclick ?? (() => sampleOnly(words)),
    ...rest
  }, name ? icon(name) : null, iconOnly ? null : element("span", { textContent: words }));
}

const recall = (key, value) => memory.has(key) ? memory.get(key) : value;

function toggle(key, on, { label, onchange, disabled } = {}) {
  return element("input", {
    type: "checkbox", className: "switch", role: "switch", checked: recall(key, on), disabled: Boolean(disabled),
    "aria-label": label ? say(label) : null,
    onchange: event => { memory.set(key, event.target.checked); onchange?.(event.target.checked); }
  });
}

function switchRow(name, title, { hint: description, on = false, part, onchange, key = title, disabled } = {}) {
  return element("label", { className: "row" }, labelled(name, title, description, part), toggle(key, on, { onchange, disabled }));
}

const row = (name, title, { hint: description, part } = {}, ...controls) =>
  box("row", labelled(name, title, description, part), controls.length ? box("choices", ...controls) : null);

function choice(label, options, { value = options[0]?.[0], key = `choice.${label}`, onchange } = {}) {
  const select = element("select", { "aria-label": say(label), onchange: event => { memory.set(key, event.target.value); onchange?.(event.target.value); } },
    options.map(([id, words]) => element("option", { value: id, textContent: say(words) })));
  select.value = recall(key, value);
  return select;
}

const choiceRow = (name, title, options, { hint: description, part, ...rest } = {}) =>
  row(name, title, { hint: description, part }, choice(title, options, rest));

function slider(label, value, { key = `slider.${label}`, unit = "%", min = 0, max = 100 } = {}) {
  const shown = element("output", { textContent: `${recall(key, value)}${unit}` });
  const input = element("input", { type: "range", min, max, value: recall(key, value), "aria-label": say(label), oninput: event => {
    memory.set(key, event.target.value);
    shown.textContent = `${event.target.value}${unit}`;
  } });
  return box("volume", input, shown);
}

function field(label, { value = "", placeholder = "", type = "text", oninput, id } = {}) {
  return element("input", { type, id, value: say(value), placeholder: placeholder && say(placeholder), "aria-label": say(label), autocomplete: "off", spellcheck: false, oninput });
}

const progress = (value, label) => element("progress", { max: 100, value, "aria-label": say(label) });

function card(title, { part, description, icon: name, className = "", tools } = {}, ...children) {
  return element("section", { className: `card ${className}`, role: title ? "group" : null, "aria-label": title ? say(title) : null },
    title ? box("card-head", element("h2", { className: "label" }, name ? icon(name) : null, element("span", { className: "title" }, line(title), mark(part))), tools ? box("choices", ...[tools].flat()) : null) : null,
    description ? hint(description) : null, ...children);
}

const listCard = (title, options, ...rows) => card(title, { ...options, className: "list" }, box("list-rows", ...rows));

function segmented(label, options, selected, onselect, className = "") {
  const group = element("div", { className: `segmented ${className}`, role: "radiogroup", "aria-label": say(label) });
  const pick = id => onselect(id);
  options.forEach(([id, words, name, part], index) => group.append(element("button", {
    type: "button", role: "radio", "aria-checked": String(id === selected), tabIndex: id === selected ? 0 : -1,
    onclick: () => pick(id),
    onkeydown: event => arrows(event, group, index, target => target.click())
  }, name ? icon(name) : null, line(words), mark(part))));
  return group;
}

function tabs(page, options) {
  const selected = tabOf(page, options);
  const group = element("div", { className: "tabs", role: "tablist", "aria-label": say("ui.tabs") });
  options.forEach(([id, words, part], index) => group.append(element("button", {
    type: "button", role: "tab", id: `tab-${id}`, "aria-selected": String(id === selected), tabIndex: id === selected ? 0 : -1,
    onclick: () => { view.tabs[page] = id; refresh(); },
    onkeydown: event => arrows(event, group, index, target => target.click())
  }, line(words), mark(part))));
  return group;
}

const tabOf = (page, options) => options.some(([id]) => id === view.tabs[page]) ? view.tabs[page] : options[0][0];

function arrows(event, group, index, choose) {
  const step = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 }[event.key];
  if (!step) return;
  event.preventDefault();
  const items = [...group.children];
  const next = items[(index + step + items.length) % items.length];
  next.focus();
  choose(next);
}

function banner(kind, words, ...actions) {
  const names = { info: "info", warning: "warning", error: "error", good: "check" };
  return element("div", { className: `banner ${kind}`, role: kind === "error" ? "alert" : "status" }, icon(names[kind]), line(words), actions.length ? box("choices", ...actions) : null);
}

function stateCard(kind, page, { device = "sample.office", action } = {}) {
  const own = `state.${page}.${kind}`;
  const words = Object.hasOwn(STRINGS_EN, own) ? own : `state.any.${kind}`;
  const names = { empty: "shelf", offline: "nearby", off: "startup", permission: "firewall", error: "error" };
  return element("section", { className: `card state ${kind}`, role: kind === "error" ? "alert" : null },
    box("state-icon", icon(names[kind])), heading([`state.title.${kind}`, device]), hint([words, device]), action ? box("choices", ...[action].flat()) : null);
}

const goButton = (label, page, tab, options) => button(label, { ...options, onclick: () => go(page, tab) });

function mainSwitch(name, title, description, part) {
  const onchange = event => { view.state = event.target.checked ? "normal" : "off"; refresh(); };
  return element("label", { className: "card row" }, labelled(name, title, description, part), element("input", { type: "checkbox", role: "switch", className: "switch", checked: view.state !== "off", onchange }));
}

function featurePage(page, { icon: name, title, hint: description, part, device, before, actions = {} }, content) {
  const shared = {
    off: button("state.turnOn", { primary: true, onclick: () => { view.state = "normal"; refresh(); } }),
    error: button("state.retry", { icon: "refresh" })
  };
  return [
    plannedNote(part),
    mainSwitch(name, title, description),
    before,
    view.state === "normal" ? content() : stateCard(view.state, page, { device, action: actions[view.state] ?? shared[view.state] })
  ];
}

function meter(value, label) {
  return element("span", { className: `battery ${value < 20 ? "low" : ""}` }, icon("battery"), line([label, String(value)]));
}

function sampleQr() {
  const svg = document.createElementNS(SVG, "svg");
  svg.setAttribute("viewBox", `0 0 ${QR_SIZE} ${QR_SIZE}`);
  svg.setAttribute("class", "qr");
  svg.setAttribute("role", "img");
  svg.setAttribute("aria-label", say("qr.sample"));
  const corner = (x, y) => [[0, 0], [QR_SIZE - 7, 0], [0, QR_SIZE - 7]].some(([left, top]) => {
    const inside = x >= left && x < left + 7 && y >= top && y < top + 7;
    return inside && (x === left || x === left + 6 || y === top || y === top + 6 || (x > left + 1 && x < left + 5 && y > top + 1 && y < top + 5));
  });
  const reserved = (x, y) => (x < 8 && y < 8) || (x >= QR_SIZE - 8 && y < 8) || (x < 8 && y >= QR_SIZE - 8);
  let shape = "";
  for (let y = 0; y < QR_SIZE; y++)
    for (let x = 0; x < QR_SIZE; x++)
      if (corner(x, y) || (!reserved(x, y) && (x * 7 + y * 13 + x * y * 3) % 5 < 2)) shape += `M${x} ${y}h1v1h-1z`;
  const path = document.createElementNS(SVG, "path");
  path.setAttribute("d", shape);
  svg.append(path);
  return svg;
}

function screenPicture(label, kind = "pc") {
  return element("div", { className: `screen ${kind}`, role: "img", "aria-label": say(label) },
    element("i", { className: "pane one" }), element("i", { className: "pane two" }), element("i", { className: "dock" }));
}

function logo() {
  const svg = document.createElementNS(SVG, "svg");
  svg.setAttribute("viewBox", "0 0 64 64");
  svg.setAttribute("aria-hidden", "true");
  const parts = [
    ["rect", { width: 64, height: 64, rx: 15, fill: "#7a5cf0" }],
    ["rect", { x: 8, y: 14, width: 34, height: 25, rx: 5, fill: "#fff" }],
    ["rect", { x: 18, y: 42, width: 14, height: 4, rx: 2, fill: "#fff" }],
    ["rect", { x: 37, y: 23, width: 19, height: 30, rx: 5, fill: "#c3b7ff", stroke: "#7a5cf0", "stroke-width": 3 }],
    ["path", { d: "M27 21v19l5-4.3 3.5 7.3 4-1.9-3.4-7.1 6.9-.6z", fill: "#2a1c6b", stroke: "#fff", "stroke-width": 2, "stroke-linejoin": "round" }]
  ];
  for (const [tag, attributes] of parts) {
    const part = document.createElementNS(SVG, tag);
    for (const [name, value] of Object.entries(attributes)) part.setAttribute(name, value);
    svg.append(part);
  }
  return svg;
}

function sampleOnly(words) {
  byId("bar-message").textContent = say(["bar.sampleOnly", words]);
}

function toast(value) {
  clearTimeout(toastTimer);
  const node = byId("toast");
  node.replaceChildren(icon("check"), line(value));
  node.hidden = false;
  toastTimer = setTimeout(() => { node.hidden = true; }, TOAST_MS);
}

function openDialog(title, { text: words, body = [], actions, wide } = {}) {
  closeDialog();
  const opener = document.activeElement;
  const buttons = actions ?? [button("ui.close", { primary: true, onclick: closeDialog })];
  const dialog = element("div", { className: `dialog ${wide ? "wide" : ""}`, role: "dialog", "aria-modal": "true", "aria-labelledby": "dialog-title" },
    element("h2", { id: "dialog-title", textContent: say(title) }), words ? element("p", { textContent: say(words) }) : null, ...[body].flat(), box("actions", ...buttons));
  overlay = { node: element("div", { className: "overlay" }, dialog), opener };
  overlay.node.addEventListener("keydown", event => {
    if (event.key === "Escape") closeDialog();
    if (event.key === "Tab") keepFocus(event, dialog);
  });
  frame.append(overlay.node);
  frame.querySelector(".app")?.toggleAttribute("inert", true);
  (dialog.querySelector("[data-first]") ?? dialog.querySelector(".body input, .actions button") ?? dialog.querySelector("button")).focus();
}

function keepFocus(event, dialog) {
  const items = [...dialog.querySelectorAll(FOCUSABLE)].filter(item => !item.disabled && item.tabIndex >= 0 && item.offsetParent);
  const edge = event.shiftKey ? items[0] : items.at(-1);
  if (document.activeElement !== edge) return;
  event.preventDefault();
  (event.shiftKey ? items.at(-1) : items[0]).focus();
}

function closeDialog() {
  if (!overlay) return;
  const { node, opener } = overlay;
  overlay = null;
  node.remove();
  frame.querySelector(".app")?.toggleAttribute("inert", false);
  if (opener?.isConnected) opener.focus();
}

const confirmFirst = (title, words, action, done, danger = true) => openDialog(title, { text: words, actions: [
  button("ui.cancel", { onclick: closeDialog, "data-first": "" }),
  button(action, { primary: !danger, danger, onclick: () => { closeDialog(); done ? done() : sampleOnly(say(action)); } })
] });

function saveAddress() {
  const parts = new URLSearchParams({ page: view.page, tab: view.tabs[view.page] ?? "", state: view.state, place: view.place, size: view.size, language: view.language, theme: view.theme, marks: view.marks ? "1" : "0" });
  history.replaceState(null, "", `#${parts}`);
}

function readAddress() {
  const parts = new URLSearchParams(location.hash.slice(1));
  const take = (name, allowed) => { if (allowed.includes(parts.get(name))) view[name] = parts.get(name); };
  take("page", Object.keys(app.pages));
  take("state", STATES);
  take("place", app.places.map(([id]) => id));
  take("size", app.sizes.map(([id]) => id));
  take("language", Object.keys(TEXTS));
  take("theme", THEMES);
  if (parts.has("marks")) view.marks = parts.get("marks") !== "0";
  if (parts.get("tab")) view.tabs[view.page] = parts.get("tab");
}

function barChoice(id, label, options, selected, onchange) {
  const select = element("select", { id, onchange: event => onchange(event.target.value) }, options.map(([value, words, disabled]) => element("option", { value, textContent: say(words), disabled: Boolean(disabled) })));
  select.value = selected;
  return element("label", { className: "bar-field" }, line(label), select);
}

function renderBar() {
  const allowed = app.pages[view.page].states ?? ["normal"];
  const change = name => value => { view[name] = value; refresh(); };
  const message = byId("bar-message")?.textContent ?? "";
  byId("bar").replaceChildren(
    element("a", { href: app.other.file, className: "bar-link" }, icon(app.other.icon), line(app.other.label)),
    barChoice("bar-place", "bar.place", app.places, view.place, value => { view.place = value; refresh(); app.onplace?.(value); }),
    barChoice("bar-state", "bar.state", STATES.map(id => [id, `bar.state.${id}`, !allowed.includes(id)]), view.state, change("state")),
    element("label", { className: "bar-field" }, element("input", { id: "bar-marks", type: "checkbox", className: "switch", role: "switch", checked: view.marks, onchange: event => { view.marks = event.target.checked; refresh(); } }), line("bar.marks")),
    barChoice("bar-size", "bar.size", app.sizes, view.size, change("size")),
    barChoice("bar-language", "bar.language", Object.keys(TEXTS).map(id => [id, `language.${id}`]), view.language, change("language")),
    barChoice("bar-theme", "bar.theme", THEMES.map(id => [id, `theme.${id}`]), view.theme, change("theme")),
    element("span", { id: "bar-message", role: "status", textContent: message }));
}

function go(page, tab) {
  if (tab) view.tabs[page] = tab;
  const moved = view.page !== page;
  view.page = page;
  view.place = "app";
  view.state = "normal";
  closeDialog();
  refresh();
  if (moved) frame.querySelector("main")?.scrollTo(0, 0);
}

function refresh() {
  const allowed = app.pages[view.page].states ?? ["normal"];
  if (!allowed.includes(view.state)) view.state = "normal";
  const focused = document.activeElement;
  const area = focused?.closest("#bar") ?? focused?.closest(".app");
  const index = area ? [...area.querySelectorAll(FOCUSABLE)].indexOf(focused) : -1;
  const scroll = frame.querySelector("main")?.scrollTop ?? 0;
  const menuScroll = frame.querySelector("aside nav")?.scrollTop ?? 0;
  if (overlay) closeDialog();
  document.documentElement.lang = view.language;
  document.body.dataset.theme = view.theme;
  document.body.dataset.marks = view.marks ? "on" : "off";
  document.title = `Lazy Control: ${say(app.pages[view.page].title)}`;
  frame.dataset.size = view.size;
  renderBar();
  const old = [...frame.children].filter(child => child.id !== "toast");
  old.forEach(child => child.remove());
  frame.prepend(app.render());
  const main = frame.querySelector("main");
  if (main) main.scrollTop = scroll;
  const menu = frame.querySelector("aside nav");
  if (menu) menu.scrollTop = menuScroll;
  if (index >= 0) {
    const place = area.id === "bar" ? byId("bar") : frame.querySelector(".app");
    place?.querySelectorAll(FOCUSABLE)[index]?.focus({ preventScroll: true });
  }
  saveAddress();
}

function start(definition) {
  app = definition;
  const symbols = new DOMParser().parseFromString(ICON_SYMBOLS, "image/svg+xml").documentElement;
  symbols.setAttribute("hidden", "");
  document.body.prepend(document.importNode(symbols, true));
  frame = byId("frame");
  frame.dataset.app = app.name;
  view.size = app.sizes[0][0];
  readAddress();
  refresh();
  app.onplace?.(view.place);
}
