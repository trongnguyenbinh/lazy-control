"use strict";

const PAGES = {
  home: { icon: "home" },
  devices: { icon: "devices" },
  pairing: { icon: "add" },
  browser: { icon: "browser", isPlanned: true },
  files: { icon: "files" },
  clipboard: { icon: "clipboard" },
  notifications: { icon: "notifications" },
  continue: { icon: "continue", isPlanned: true },
  screens: { icon: "screens", isPlanned: true },
  sound: { icon: "sound", isPlanned: true },
  camera: { icon: "camera", isPlanned: true },
  remote: { icon: "remote", isPlanned: true },
  terminal: { icon: "terminal", isPlanned: true },
  automations: { icon: "automations" },
  messages: { icon: "messages", isPlanned: true },
  photos: { icon: "photos" },
  activity: { icon: "activity" },
  shortcuts: { icon: "shortcuts" },
  plugins: { icon: "plugins", isPlanned: true },
  settings: { icon: "settings" }
};
const GROUPS = [
  [null, ["home"]],
  ["devices", ["devices", "pairing", "browser"]],
  ["share", ["files", "clipboard", "notifications", "continue"]],
  ["screens", ["screens", "sound", "camera"]],
  ["control", ["remote", "terminal", "automations"]],
  ["phone", ["messages", "photos"]],
  ["app", ["activity", "shortcuts", "plugins"]]
];
const TABS = {
  devices: [["map", "devices.tab.map"], ["permissions", "devices.permissions"], ["mouse", "devices.tab.mouse"], ["detail", "devices.tab.detail"]],
  files: [["send", "files.tab.send"], ["shared", "files.tab.shared", true], ["qr", "files.tab.qr"]],
  notifications: [["recent", "notices.tab.recent"], ["rules", "notices.tab.rules"]],
  settings: [["general", "settings.general"], ["features", "settings.features"], ["appearance", "settings.appearance"], ["network", "settings.network"], ["protected", "settings.protected", true], ["about", "settings.about"]]
};
const THEMES = [["System", "theme.system"], ["Light", "theme.light"], ["Dark", "theme.dark"]];
const SWITCHES = {
  startup: () => state?.startsWithWindows,
  otherPcs: () => state?.pcs.on,
  sharedClipboard: () => state?.pcs.sharesClipboard,
  keepClipboard: () => state?.pcs.keepsClipboard,
  files: () => files?.on,
  managePcs: () => managed?.on,
  sharedNotices: () => state?.pcs.notices.isShared,
  shownPlayers: () => state?.pcs.notices.showsPlayers,
  quietNotices: () => state?.pcs.notices.isQuiet,
  phonePhotos: () => state?.pcs.showsPhotos,
  pointerLock: () => state?.mouse.locked,
  findPointer: () => state?.mouse.findsPointer,
  automations: () => state?.automations.on
};
const LISTS_CLIPBOARD = ["home", "clipboard"];
const TOAST_MS = 4000;

let page = "home";
let toastTimer = 0;
const openTabs = {};
let folded = new Set();

function plannedDot() {
  return [element("span", { className: "dot", ariaHidden: "true" }), spokenText("mark.planned")];
}

function spokenText(key) {
  const node = element("span", { className: "spoken" });
  node.dataset.text = key;
  return node;
}

function textNode(key, className = "") {
  const node = element("span", { className });
  node.dataset.text = key;
  return node;
}

function menuItem(name) {
  const { icon: symbol, isPlanned } = PAGES[name];
  const node = element("button", { type: "button", className: "nav-item" }, icon(symbol), textNode(`nav.${name}`, "words"), ...isPlanned ? plannedDot() : []);
  node.dataset.page = name;
  if (name === "files") node.append(element("span", { id: "files-count", className: "count", ariaHidden: "true", hidden: true }), element("span", { id: "files-running", className: "spoken" }));
  node.addEventListener("click", () => showPage(name));
  return node;
}

function buildMenu() {
  byId("menu").append(...GROUPS.map(([title, pages]) => {
    const group = element("div", { className: "nav-group", role: "group" });
    const items = element("div", { className: "nav-items" }, ...pages.map(menuItem));
    if (!title) return group.appendChild(items), group;
    const head = element("button", { type: "button", className: "nav-title" }, textNode(`group.${title}`), icon("right"));
    head.addEventListener("click", () => foldGroup(title, !folded.has(title)));
    group.dataset.group = title;
    group.dataset.label = `group.${title}`;
    group.append(head, items);
    return group;
  }));
  byId("menu-foot").append(menuItem("settings"));
  drawFolds();
}

function foldGroup(group, enabled) {
  if (enabled) folded.add(group);
  else folded.delete(group);
  drawFolds();
  send("foldGroup", { group, enabled });
}

function drawFolds() {
  for (const group of document.querySelectorAll("[data-group]")) {
    const isOpen = !folded.has(group.dataset.group);
    group.classList.toggle("folded", !isOpen);
    group.firstChild.ariaExpanded = String(isOpen);
  }
}

function buildTabs() {
  for (const group of document.querySelectorAll("[data-tabs]")) {
    const name = group.dataset.tabs;
    group.role = "tablist";
    group.dataset.label = "ui.tabs";
    group.append(...TABS[name].map(([tab, title, isPlanned]) => {
      const node = element("button", { type: "button", role: "tab", id: `tab-${name}-${tab}` }, textNode(title), ...isPlanned ? plannedDot() : []);
      node.dataset.tab = tab;
      node.setAttribute("aria-controls", `${name}-${tab}`);
      node.addEventListener("click", () => showTab(name, tab));
      const panel = byId(`${name}-${tab}`);
      panel.role = "tabpanel";
      panel.setAttribute("aria-labelledby", node.id);
      return node;
    }));
    group.addEventListener("keydown", event => moveByArrows(group, event));
    showTab(name, TABS[name][0][0]);
  }
}

function showTab(name, tab) {
  openTabs[name] = tab;
  const group = document.querySelector(`[data-tabs=${name}]`);
  markChosen(group, "ariaSelected", node => node.dataset.tab === tab);
  for (const [other] of TABS[name]) byId(`${name}-${other}`).hidden = other !== tab;
  if (name !== "devices" || !state) return;
  drawManaged();
  drawMap();
}

function showPage(name, tab) {
  page = name;
  send("pairingPage", { enabled: name === "pairing" });
  forgetKept();
  forgetActivity();
  forgetNotices();
  forgetPhotos();
  closeStale();
  send("clipboardPage", { enabled: LISTS_CLIPBOARD.includes(name) });
  send("activityPage", { enabled: name === "activity" });
  send("noticesPage", { enabled: LISTS_NOTICES.includes(name) });
  send("photosPage", { enabled: name === "photos" });
  if (name === "notifications") send("seeNotices");
  if (tab) showTab(name, tab);
  document.querySelector("main").scrollTop = 0;
  const { icon: symbol, isPlanned } = PAGES[name];
  const section = isPlanned ? "page-planned" : `page-${name}`;
  for (const node of document.querySelectorAll("main > section")) node.hidden = node.id !== section;
  for (const node of document.querySelectorAll("[data-page]")) node.ariaCurrent = node.dataset.page === name ? "page" : null;
  if (isPlanned) byId("planned-icon").replaceChildren(icon(symbol));
  const item = document.querySelector(`[data-page=${name}]`);
  const group = item.closest("[data-group]");
  if (group && folded.has(group.dataset.group)) foldGroup(group.dataset.group, false);
  item.scrollIntoView({ block: "nearest" });
  if (!state) return;
  translatePage();
  drawManaged();
}

function go(name, tab) {
  showPage(name, tab);
  byId("title").focus({ preventScroll: true });
}

function buildThemes() {
  const group = byId("theme");
  group.append(...THEMES.map(([theme, title]) => {
    const node = element("button", { type: "button", role: "radio" }, textNode(title));
    node.dataset.theme = theme;
    node.addEventListener("click", () => send("theme", { theme }));
    return node;
  }));
  group.addEventListener("keydown", event => moveByArrows(group, event));
}

function syncSwitches() {
  for (const node of document.querySelectorAll("[data-switch]")) node.checked = Boolean(SWITCHES[node.dataset.switch]());
}

function toast(words) {
  clearTimeout(toastTimer);
  byId("toast").replaceChildren(icon("check"), element("span", { textContent: words }));
  byId("toast").hidden = false;
  toastTimer = setTimeout(() => { byId("toast").hidden = true; }, TOAST_MS);
}

function translatePage() {
  document.documentElement.lang = state.language;
  document.documentElement.dataset.theme = state.theme.toLowerCase();
  markChosen(byId("theme"), "ariaChecked", node => node.dataset.theme === state.theme);
  for (const node of document.querySelectorAll("[data-text]")) node.textContent = text(node.dataset.text);
  for (const node of document.querySelectorAll("[data-of]")) node.ariaLabel = `${text(node.dataset.text)}: ${text(node.dataset.of)}`;
  for (const node of document.querySelectorAll("[data-label]")) node.ariaLabel = text(node.dataset.label);
  for (const node of document.querySelectorAll("[data-action], header .button")) node.title = node.ariaLabel;
  for (const node of document.querySelectorAll("[data-page]"))
    node.title = text(`nav.${node.dataset.page}`) + (PAGES[node.dataset.page].isPlanned ? `: ${text("mark.planned")}` : "");
  for (const node of document.querySelectorAll(".dot")) node.title = text("mark.planned");
  byId("title").textContent = text(`nav.${page}`);
  if (PAGES[page].isPlanned) {
    byId("planned-title").textContent = text(`nav.${page}`);
    byId("planned-text").textContent = text(`planned.${page}`);
  }
  if (byId("language").options.length === 0)
    byId("language").append(...state.languages.map(language => new Option(text(`language.${language}`), language)));
  byId("language").value = state.language;
  byId("version").textContent = text("about.version", state.version);
  byId("palette-input").placeholder = text("palette.hint");
}
