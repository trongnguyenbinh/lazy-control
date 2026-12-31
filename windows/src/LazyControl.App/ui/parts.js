"use strict";

const SVG = "http://www.w3.org/2000/svg";
const SIZE_UNITS = ["byte", "kilobyte", "megabyte", "gigabyte", "terabyte"];
const ARROWS = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 };

const byId = id => document.getElementById(id);
const send = (action, details = {}) => window.chrome.webview.postMessage({ action, ...details });

let state = null;
let files = null;
let managed = null;
let clipboard = null;

const text = (key, ...values) => state.texts[key].replace(/\{(\d)\}/g, (_, index) => values[index] ?? "");

function element(tag, properties = {}, ...children) {
  const node = Object.assign(document.createElement(tag), properties);
  node.append(...children);
  return node;
}

function icon(name) {
  const svg = document.createElementNS(SVG, "svg");
  svg.setAttribute("class", "line");
  svg.setAttribute("aria-hidden", "true");
  svg.append(document.createElementNS(SVG, "use"));
  svg.firstChild.setAttribute("href", `#icon-${name}`);
  return svg;
}

const labelled = (name, label) => element("span", { className: "label" }, icon(name), element("span", { textContent: label }));
const symbolOf = device => device.isPc && !device.isPhone ? "pc" : "phone";
const isVisible = node => Boolean(node?.isConnected && node.offsetParent);

function button(id, label, className, onClick, disabled) {
  const node = element("button", { id, type: "button", className: `button ${className}`.trim(), disabled: Boolean(disabled) }, label);
  node.addEventListener("click", onClick);
  return node;
}

function onceButton(id, className, onClick) {
  const node = button(id, "", className, event => event.detail > 1 || onClick());
  node.addEventListener("keydown", event => event.repeat && event.preventDefault());
  return node;
}

function toggle(id, label, checked, onChange) {
  const input = checkbox(id, checked, onChange);
  return element("label", { className: "row" }, label, input);
}

function checkbox(id, checked, onChange) {
  const input = element("input", { id, type: "checkbox", role: "switch", className: "switch", checked });
  input.addEventListener("change", () => onChange(input.checked));
  return input;
}

function choice(id, label, options, value, onChange) {
  const select = element("select", { id }, ...options.map(([key, name]) => new Option(name, key)));
  select.value = value;
  select.addEventListener("change", () => onChange(select.value));
  return element("label", { className: "row" }, label, select);
}

function relabel(node, symbol, label, name) {
  if (node.title === label && node.dataset.for === name) return;
  node.title = label;
  node.dataset.for = name;
  node.ariaLabel = `${label}: ${name}`;
  node.replaceChildren(icon(symbol));
}

function drawButton(node, symbol, label, name) {
  node.ariaLabel = `${label}: ${name}`;
  if (node.textContent !== label) node.replaceChildren(icon(symbol), element("span", { textContent: label }));
}

function moveByArrows(group, event) {
  const step = ARROWS[event.key];
  const items = [...group.children];
  const index = items.indexOf(document.activeElement);
  if (!step || index < 0 || event.ctrlKey || event.altKey || event.shiftKey || event.metaKey) return;
  event.preventDefault();
  const next = items[(index + step + items.length) % items.length];
  next.focus();
  next.click();
}

function markChosen(group, attribute, isChosen) {
  for (const node of group.children) {
    node[attribute] = String(isChosen(node));
    node.tabIndex = isChosen(node) ? 0 : -1;
  }
}

const keyOf = item => item.number ?? item.address;

function drawRows(container, rows, list, build, update, fallback) {
  const keys = new Set(list.map(keyOf));
  const active = document.activeElement;
  const focused = [...rows].find(([, row]) => row.node.contains(active))?.[0];
  for (const [key, row] of rows) {
    if (keys.has(key)) continue;
    row.node.remove();
    rows.delete(key);
  }
  list.forEach((item, index) => {
    const key = keyOf(item);
    if (!rows.has(key)) rows.set(key, build(item));
    const row = rows.get(key);
    if (container.children[index] !== row.node) container.insertBefore(row.node, container.children[index] ?? null);
    update(row, item);
  });
  if (focused === undefined || document.activeElement === active && isVisible(active)) return;
  if (keys.has(focused) && isVisible(active)) return active.focus({ preventScroll: true });
  const near = keys.has(focused) ? rows.get(focused).node : container;
  (near.querySelector("button:not([hidden])") ?? byId(fallback)).focus({ preventScroll: true });
}

function formatTime(time) {
  const at = new Date(time);
  const isToday = at.toDateString() === new Date().toDateString();
  return new Intl.DateTimeFormat(state.language, { ...isToday ? {} : { dateStyle: "short" }, timeStyle: "short" }).format(at);
}

function formatSize(bytes) {
  const unit = bytes < 1000 ? 0 : Math.min(SIZE_UNITS.length - 1, Math.floor(Math.log10(bytes) / 3));
  return new Intl.NumberFormat(state.language, { style: "unit", unit: SIZE_UNITS[unit], unitDisplay: "short", maximumFractionDigits: unit > 2 ? 2 : 0 })
    .format(bytes / 1000 ** unit);
}
