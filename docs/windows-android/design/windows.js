"use strict";

const DEVICES = [
  { id: "office", name: "sample.office", kind: "pc", icon: "pc", state: "device.active", active: true, volume: 45, connected: true },
  { id: "laptop", name: "sample.laptop", kind: "pc", icon: "laptop", state: "device.ready", battery: 82, volume: 60, connected: true },
  { id: "phone", name: "sample.phone", kind: "phone", icon: "phone", state: "device.ready", battery: 64, connected: true },
  { id: "tablet", name: "sample.tablet", kind: "bluetooth", icon: "tablet", state: "device.ready", connected: true }
];
const PLACES = [["0:left", "place.0left"], ["0:top", "place.0top"], ["0:bottom", "place.0bottom"], ["1:top", "place.1top"], ["1:right", "place.1right"], ["1:bottom", "place.1bottom"]];
const PHONE_PARTS = { "tile.managesThisPc": "A2", "tile.receivesClipboard": "A3", "tile.sendsClipboard": "A3" };
const START_PLACES = { office: "1:right", laptop: "1:top", tablet: "0:left" };
const PERMISSIONS = [
  ["permission.control", [["tile.controlsThisPc"], ["permission.deck", "5"]]],
  ["permission.manage", [["tile.managesThisPc"], ["permission.terminal", "3"]]],
  ["permission.clipboard", [["tile.receivesClipboard"], ["tile.sendsClipboard"]]],
  ["permission.files", [["tile.receivesFiles"], ["tile.sendsFiles"], ["permission.sharedFolder", "2"], ["permission.sync", "2"]]],
  ["permission.notices", [["permission.getsNotices", "3"], ["permission.sendsNotices", "3"]]],
  ["nav.continue", [["permission.getsOpen", "6"], ["permission.offersOpen", "6"]]],
  ["permission.watch", [["permission.seesScreen", "4"], ["permission.controlsSeen", "4"], ["permission.playing", "3"], ["permission.hearsSound", "4"], ["permission.usesMicrophone", "4"], ["permission.usesCamera", "4"]]]
];
const BROWSERS = [{ id: "browser1", name: "browser.sample1" }, { id: "browser2", name: "browser.sample2" }];
const BROWSER_RIGHTS = [["screens", "browser.screen"], ["files", "nav.files"], ["clipboard", "nav.clipboard"], ["notifications", "nav.notifications"], ["touchpad", "browser.remote"], ["camera", "browser.camera"]];
const FEATURES = [
  ["pairing", "nearby", "pcs.title", null, true],
  ["clipboard", "sharedClipboard", "settings.sharedClipboard", null, true],
  ["clipboard", "clipboard", "clipboard.keep", null, true],
  ["files", "files", "settings.files", null, true],
  ["devices", "managesThisPc", "settings.managePcs", null, true],
  ["notifications", "notifications", "notices.switch", "3"],
  ["continue", "continue", "continue.switch", "6"],
  ["screens", "screens", "screens.switch", "4"],
  ["sound", "sound", "sound.switch", "4"],
  ["camera", "camera", "camera.switch", "4"],
  ["remote", "remote", "remote.switch", "5"],
  ["terminal", "terminal", "terminal.switch", "3"],
  ["automations", "automations", "auto.switch", "6"],
  ["browser", "browser", "browser.switch", "5"],
  ["messages", "messages", "messages.switch", "A7"],
  ["photos", "photos", "photos.switch", "A5"]
];
const hiddenPages = new Set();
let homeCards = ["devices", "send", "playing", "transfers", "clipboard", "notices"];
let arranging = false;

const deviceName = id => DEVICES.find(device => device.id === id).name;
const deviceKey = kinds => `device.${kinds.join("-")}`;
const chosen = (kinds = ["pc"]) => recall(deviceKey(kinds), DEVICES.find(device => kinds.includes(device.kind)).id);

function picker(kinds = ["pc"], label = "ui.device") {
  const options = DEVICES.filter(device => kinds.includes(device.kind)).map(device => [device.id, device.name, device.icon]);
  return box("picker", line(label, "hint"), segmented(label, options, chosen(kinds), id => { memory.set(deviceKey(kinds), id); refresh(); }));
}

function matrix(groups, devices = DEVICES) {
  const scroll = element("div", { className: "table-scroll", tabIndex: 0, role: "region", "aria-label": say("devices.permissions") });
  const head = element("thead", {}, element("tr", {}, element("th", { scope: "col" }, line("permission.what", "spoken")), devices.map(device => element("th", { scope: "col", textContent: say(device.name) }))));
  const body = element("tbody", {}, groups.map(([title, rows]) => [
    title ? element("tr", {}, element("th", { className: "group-row", colSpan: devices.length + 1, scope: "colgroup", textContent: say(title) })) : null,
    rows.map(([key, part]) => element("tr", {}, element("th", { scope: "row" }, element("span", { className: "title" }, line(key), mark(part))),
      devices.map(device => element("td", {}, permits(device, key) ? permissionSwitch(device, key, part) : element("span", { className: "hint", title: say("permission.notPossible"), textContent: "–" })))))
  ]));
  scroll.append(element("table", {}, head, body));
  return scroll;
}

function permissionSwitch(device, key, part) {
  const later = device.kind === "phone" && !part ? PHONE_PARTS[key] : null;
  return [toggle(`permission.${device.id}.${key}`, !part && !later && device.id !== "laptop", { label: ["permission.for", key, device.name] }),
    later ? [element("span", { className: "dot", title: partText(later) }), line("mark.planned", "spoken")] : null];
}

function permits(device, key) {
  if (device.kind === "bluetooth") return false;
  if (device.kind === "phone") return !["tile.controlsThisPc", "permission.sharedFolder", "permission.sync"].includes(key);
  return key !== "permission.deck";
}

const permissionCard = (rows, part, devices) => card("devices.permissions", { icon: "firewall", part, description: "permission.hint" }, matrix([[null, rows]], devices ?? DEVICES.filter(device => device.kind !== "bluetooth")));

function feature(page, { kinds, action, ...options }, content) {
  return featurePage(page, {
    ...options,
    device: kinds ? deviceName(chosen(kinds)) : "sample.office",
    before: kinds && ["offline", "permission", "error"].includes(view.state) ? picker(kinds) : null,
    actions: { offline: goButton("state.openDevices", "devices"), permission: goButton("state.openPermissions", "devices", "permissions"), empty: action }
  }, content);
}

function home() {
  if (view.state === "empty") return [card("home.start", { icon: "add", description: "home.startHint" },
    element("ol", { className: "steps" }, ["home.step1", "home.step2", "home.step3"].map(key => element("li", {}, line(key)))),
    box("choices", goButton("nav.pairing", "pairing", null, { primary: true, icon: "add" }), button("setup.open", { onclick: () => openSetup(0) })))];
  const away = view.state === "offline";
  const cards = {
    devices: () => listCard("home.devices", { icon: "devices", tools: goButton("nav.devices", "devices", "map", { quiet: true }) }, ...DEVICES.slice(0, 3).map(device => element("div", { className: `row ${away ? "away" : ""}` },
      box("head", box("icon", icon(device.icon)), box("about", heading(device.name, "h3"), hint(away ? "device.offline" : device.state))),
      away ? (device.kind === "pc" ? button("manage.wake", { icon: "wake" }) : null) : box("choices", device.battery ? meter(device.battery, "manage.level") : null,
        device.kind === "pc" ? button(["home.lock", device.name], { icon: "lock", iconOnly: true }) : null, element("span", { className: "title" }, button(["home.ring", device.name], { icon: "ring", iconOnly: true }), device.kind === "phone" ? mark("A2") : null))))),
    send: () => sendCard("home.send"),
    playing: () => playingCard(true),
    transfers: () => listCard("home.transfers", { icon: "files", tools: goButton("home.all", "files", "send", { quiet: true }) }, ...EXCHANGES.slice(0, 2).map(exchange => exchangeRow(exchange, true))),
    clipboard: () => listCard("nav.clipboard", { icon: "clipboard", tools: goButton("home.all", "clipboard", null, { quiet: true }) }, ...CLIPS.slice(0, 2).map(clip => clipRow(clip))),
    notices: () => listCard("nav.notifications", { icon: "notifications", part: "3", tools: goButton("home.all", "notifications", "recent", { quiet: true }) }, ...NOTICES.slice(0, 2).map(noticeRow))
  };
  const arrange = (id, index) => box("choices",
    button(["home.earlier", `home.card.${id}`], { icon: "up", iconOnly: true, disabled: index === 0, onclick: () => moveCard(index, -1) }),
    button(["home.later", `home.card.${id}`], { icon: "down", iconOnly: true, disabled: index === homeCards.length - 1, onclick: () => moveCard(index, 1) }),
    button(["home.hide", `home.card.${id}`], { icon: "hide", iconOnly: true, onclick: () => { homeCards = homeCards.filter(card => card !== id); refresh(); } }));
  const absent = Object.keys(cards).filter(id => !homeCards.includes(id));
  return [
    view.state === "error" ? banner("error", ["message.LinkFailed", "0x274C"], button("state.retry", { icon: "refresh" })) : null,
    away ? banner("info", "home.away", goButton("state.openDevices", "devices")) : null,
    box("row", hint("home.hint"), box("choices", mark("6"), button(arranging ? "home.done" : "home.arrange", { icon: "features", pressed: arranging, onclick: () => { arranging = !arranging; refresh(); } }))),
    arranging && absent.length ? card("home.hidden", {}, box("choices", ...absent.map(id => button(`home.card.${id}`, { icon: "add", onclick: () => { homeCards.push(id); refresh(); } })))) : null,
    box("grid", ...homeCards.map((id, index) => box("stack", arranging ? box("row", line(`home.card.${id}`), arrange(id, index)) : null, cards[id]())))
  ];
}

function moveCard(index, step) {
  const [id] = homeCards.splice(index, 1);
  homeCards.splice(index + step, 0, id);
  refresh();
}

function deviceMap() {
  const map = box("map");
  const left = 40;
  const width = 28;
  const slots = { "0:left": [14, 44, 7, 142], "0:top": [22, 4, width, 34], "0:bottom": [22, 192, width, 34], "1:top": [50.5, 4, width, 34], "1:right": [79.5, 44, 7, 142], "1:bottom": [50.5, 192, width, 34] };
  [[22, 1], [50.5, 2]].forEach(([start, number]) => {
    const monitor = element("div", { className: "monitor", textContent: say(["map.monitor", String(number)]) });
    monitor.style.cssText = `left:${start}%;top:44px;width:${width}%;height:142px`;
    map.append(monitor);
  });
  for (const [place, [x, y, wide, high]] of Object.entries(slots)) {
    const taken = DEVICES.find(device => placeOf(device) === place);
    const slot = element("div", { className: `slot ${taken ? "taken" : ""} ${/left|right/.test(place) ? "side" : ""}`, textContent: taken ? say(taken.name) : "" });
    slot.style.cssText = `left:${x}%;top:${y}px;width:${wide}%;height:${high}px`;
    slot.ondragover = event => { event.preventDefault(); slot.classList.add("over"); };
    slot.ondragleave = () => slot.classList.remove("over");
    slot.ondrop = event => { event.preventDefault(); setPlace(event.dataTransfer.getData("text/plain"), place); };
    map.append(slot);
  }
  return map;
}

const placeOf = device => recall(`place.${device.id}`, START_PLACES[device.id] ?? "");

function setPlace(id, place) {
  if (!DEVICES.some(device => device.id === id)) return;
  DEVICES.filter(device => place && placeOf(device) === place).forEach(device => memory.set(`place.${device.id}`, ""));
  memory.set(`place.${id}`, place);
  refresh();
}

function manageControls(device) {
  if (device.kind !== "pc") return null;
  return box("stack", box("row", line("manage.volume"), slider(["devices.volumeOf", device.name], device.volume, { key: `volume.${device.id}` })),
    box("choices fill", button("manage.lock", { icon: "lock" }), button("manage.sleep", { icon: "sleep" }), button("manage.ring", { icon: "ring" })));
}

function powerControls(device) {
  const ask = action => confirmFirst([`power.${action}`, device.name], `power.${action}Text`, `manage.${action}`);
  return box("choices fill", button("manage.restart", { icon: "restart", danger: true, onclick: () => ask("restart") }), button("manage.shutDown", { icon: "shutDown", danger: true, onclick: () => ask("shutDown") }));
}

function deviceTile(device) {
  const away = view.state === "offline";
  const error = view.state === "error" && device.id === "laptop";
  const refused = view.state === "permission" && device.kind === "pc";
  const state = error ? ["message.PcMismatch", device.name] : away ? (device.kind === "phone" ? "device.phoneOffline" : device.kind === "pc" ? "device.unreachable" : "device.offline") : device.state;
  const movable = device.kind !== "phone";
  const head = element("div", { className: "head", draggable: movable, ondragstart: event => event.dataTransfer.setData("text/plain", device.id) },
    box("icon", icon(device.icon)), box("about", heading(device.name, "h3"), hint(state)), device.battery && !away ? meter(device.battery, "manage.level") : null);
  const place = movable ? element("label", { className: "row" }, labelled("place", "tile.place"), element("select", { "aria-label": say(["devices.placeOf", device.name]), onchange: event => setPlace(device.id, event.target.value) },
    [["", "tile.unplaced"], ...PLACES].map(([value, words]) => element("option", { value, textContent: say(words), selected: value === placeOf(device) })))) : null;
  return element("article", { className: `tile ${device.active && !away ? "active" : ""} ${away || error ? "away" : ""}` }, head, place,
    error ? goButton("devices.pairAgain", "pairing", null, { icon: "add" }) : null,
    refused ? hint("manage.notAllowed") : away || error ? (device.kind === "pc" ? box("stack", button("manage.wake", { icon: "wake" }), hint("manage.wakeHint")) : null) : manageControls(device),
    box("choices fill", button(["devices.detailsOf", device.name], { icon: "features", onclick: () => { memory.set("detail", device.id); go("devices", "detail"); } })));
}

const DEVICE_TABS = [["map", "devices.tab.map"], ["permissions", "devices.permissions"], ["mouse", "devices.tab.mouse"], ["detail", "devices.tab.detail"]];

function devices() {
  if (view.state === "empty") return [stateCard("empty", "devices", { action: goButton("nav.pairing", "pairing", null, { primary: true, icon: "add" }) })];
  const tab = tabOf("devices", DEVICE_TABS);
  const content = {
    map: () => [card("map.title", { description: "map.hint" }, deviceMap()), box("grid", ...DEVICES.map(deviceTile)),
      card("devices.all", { icon: "managesThisPc", part: "3", description: "devices.allHint" }, box("choices", button("devices.lockAll", { icon: "lock" }), button("devices.sleepAll", { icon: "sleep" }), button("devices.shutDownAll", { icon: "shutDown", danger: true, onclick: () => confirmFirst("devices.shutDownAllTitle", "power.shutDownText", "manage.shutDown") })))],
    permissions: () => [card(null, {}, hint("permission.hint"), matrix(PERMISSIONS)), listCard(null, {}, row("browser", "browser.paired", { hint: "permission.browsers", part: "5" }, goButton("ui.open", "browser", "access")))],
    mouse: () => [
      listCard("devices.crossing", {}, switchRow("lock", "devices.pointerLock", { hint: "devices.pointerLockHint" }),
        choiceRow("keyboard", "devices.holdKey", [["none", "devices.holdNone"], ["ctrl", "Ctrl"], ["alt", "Alt"], ["shift", "Shift"]], { hint: "devices.holdKeyHint", part: "1" }),
        switchRow("search", "devices.shake", { hint: "devices.shakeHint", part: "6" }), choiceRow("animation", "devices.animation", [["none", "ui.none"], ["fade", "devices.animation.fade"], ["wave", "devices.animation.wave"]], { part: "6" })),
      listCard("devices.keys", { description: "devices.keysHint" }, row("volume", "devices.mediaKeys"), row("keyboard", "devices.lockKeys")),
      listCard("devices.more", {}, switchRow("touchpad", "devices.gestures", { part: "4" }), switchRow("pen", "devices.pen", { part: "4" }), switchRow("bluetooth", "devices.bluetoothInput", { hint: "devices.bluetoothInputHint", part: "6" }), switchRow("remote", "devices.controller", { hint: "devices.controllerHint", part: "7" }))],
    detail: deviceDetail
  };
  return [view.state === "error" ? banner("error", ["message.PcMismatch", "sample.laptop"]) : null, view.state === "offline" ? banner("info", "home.away") : null, tabs("devices", DEVICE_TABS), ...content[tab]()];
}

function deviceDetail() {
  const id = recall("detail", "office");
  const device = DEVICES.find(item => item.id === id);
  const kind = { pc: "devices.kind.pc", phone: "devices.kind.phone", bluetooth: "devices.kind.bluetooth" }[device.kind];
  const about = [["devices.connection", device.kind === "bluetooth" ? "Bluetooth" : "devices.encrypted"], ["devices.address", device.kind === "bluetooth" ? "ui.none" : "192.0.2.10"], ["devices.version", device.kind === "bluetooth" ? "ui.none" : "sample.version"]];
  return [
    segmented("ui.device", DEVICES.map(item => [item.id, item.name, item.icon]), id, next => { memory.set("detail", next); refresh(); }),
    box("grid",
      box("stack",
        element("article", { className: "tile" }, box("head", box("icon", icon(device.icon)), box("about", heading(device.name), hint(kind)), device.battery ? meter(device.battery, "manage.level") : null), manageControls(device)),
        listCard("devices.about", {}, ...about.map(([key, value]) => box("row", line(key, "hint"), line(value)))),
        device.kind === "pc" ? card("manage.power", { icon: "shutDown", description: "devices.powerHint" }, powerControls(device)) : null),
      box("stack",
        device.kind === "bluetooth" ? listCard("tile.more", {}, switchRow("swapCtrlCmd", "tile.swapCtrlCmd", { on: true }), switchRow("reverseScroll", "tile.reverseScroll"), choiceRow("speed", "tile.speed", [["1", "1"], ["0.5", "0.5"], ["1.5", "1.5"], ["2", "2"]]), row("calibrate", "tile.calibrate", {}, button("devices.calibrate", { onclick: () => openCalibration(device) }))) : null,
        device.kind === "phone" ? listCard("devices.phoneTools", {}, row("ring", "devices.findPhone", { part: "A2" }, button("manage.ring")), switchRow("fingerprint", "devices.unlockPhone", { hint: "devices.unlockPhoneHint", part: "A8" }), row("apps", "devices.phoneApps", { hint: "devices.phoneAppsHint", part: "A8" }, goButton("ui.open", "screens", "apps")), switchRow("internet", "devices.phoneInternet", { hint: "devices.phoneInternetHint", part: "A8" })) : null,
        device.kind === "pc" ? listCard("devices.quick", {}, row("screens", "nav.screens", { part: "4" }, goButton("ui.open", "screens", "view")), row("terminal", "nav.terminal", { part: "3" }, goButton("ui.open", "terminal")), row("quiet", "notices.quiet", { part: "3" }, toggle("quiet", false, { label: "notices.quiet" }))) : null,
        listCard("devices.remove", {}, row("remove", device.kind === "bluetooth" ? "tile.revoke" : device.kind === "phone" ? "tile.unpairPhone" : "tile.unpair", { hint: "devices.removeHint" }, button("clipboard.remove", { danger: true, onclick: () => confirmFirst(["devices.removeTitle", device.name], "devices.removeHint", "clipboard.remove") })))))
  ];
}

function openCalibration(device) {
  const second = () => openDialog(["calibration.title", device.name], { text: "calibration.step2", actions: [button("ui.cancel", { onclick: closeDialog }), button("calibration.hit", { primary: true, "data-first": "", onclick: closeDialog })] });
  openDialog(["calibration.title", device.name], { text: "calibration.step1", actions: [button("ui.cancel", { onclick: closeDialog }), button("calibration.hit", { primary: true, "data-first": "", onclick: second })] });
}

function openPairing(name = "sample.laptop") {
  openDialog(["pairing.title", name], { body: [element("p", { className: "digits", textContent: "482 915" }), hint("pairing.check")], actions: [button("ui.cancel", { onclick: closeDialog }), button("pairing.same", { primary: true, "data-first": "", onclick: () => openAllowed(name) })] });
}

function openAllowed(name) {
  const names = { "tile.controlsThisPc": "controlsThisPc", "tile.receivesClipboard": "receivesClipboard", "tile.sendsClipboard": "sendsClipboard", "tile.receivesFiles": "receivesFiles", "tile.sendsFiles": "sendsFiles", "tile.managesThisPc": "managesThisPc" };
  const keys = name === "sample.phone" ? ["tile.receivesFiles", "tile.sendsFiles"] : Object.keys(names);
  openDialog(["pairing.allowTitle", name], { text: "pairing.allowHint", body: box("list-rows", ...keys.map(key => switchRow(names[key], key, { key: `allow.${key}` }))), actions: [button("home.done", { primary: true, onclick: () => { closeDialog(); go("devices", "map"); } })] });
}

function pairing() {
  const off = view.state === "off";
  const nearby = view.state === "empty" ? [hint("pcs.empty")] : [["laptop", "sample.laptop"], ["phone", "sample.phone"]].map(([name, words]) => row(name, words, {}, button("pcs.pair", { primary: true, onclick: () => openPairing(words) })));
  return [
    view.state === "error" ? banner("error", ["message.PcPairFailed", "sample.laptop"], button("pcs.firewall", { icon: "firewall" })) : null,
    card(null, {}, element("label", { className: "row" }, labelled("nearby", "pcs.title", "pcs.hint"), element("input", { type: "checkbox", role: "switch", className: "switch", checked: !off, onchange: event => { view.state = event.target.checked ? "normal" : "off"; refresh(); } })),
      off ? null : box("list-rows", box("entry", box("about", heading("pcs.nearby", "h3"), ...nearby)),
        element("form", { className: "row", onsubmit: event => { event.preventDefault(); openPairing("sample.office"); } }, labelled("address", "pcs.address", ["pcs.ownAddress", "192.0.2.10"]), box("join", field("pcs.address", { placeholder: "192.0.2.20" }), element("button", { type: "submit", className: "button", textContent: say("pcs.pair") }))),
        row("firewall", "pcs.firewall", { hint: "pcs.firewallHint" }, button("pcs.firewallAllow")))),
    box("grid stretch",
      card("pairing.qr", { icon: "qr", part: "5" }, box("with-qr", sampleQr(), hint("pairing.qrHint"))),
      card("iPhone, iPad", { icon: "phone" }, hint("help.bluetooth"), hint("help.iphone")),
      card("Android", { icon: "phone" }, hint("pairing.androidFiles"), hint("help.bluetooth"), hint("help.android")),
      card("pairing.other", { icon: "browser", part: "5" }, hint("pairing.otherHint"), goButton("nav.browser", "browser", "access"))),
    listCard("pairing.ways", {}, switchRow("nearby", "pairing.wifiDirect", { hint: "pairing.wifiDirectHint", part: "6" }), switchRow("bluetooth", "pairing.bluetoothLink", { hint: "pairing.bluetoothLinkHint", part: "6" }), switchRow("devices", "pairing.joinAll", { hint: "pairing.joinAllHint", part: "6" }))
  ];
}

const BROWSER_TABS = [["access", "browser.access"], ["drop", "browser.drop"]];

function browser() {
  return feature("browser", { icon: "browser", title: "browser.switch", hint: "browser.hint", part: "5" }, () => [tabs("browser", BROWSER_TABS), ...tabOf("browser", BROWSER_TABS) === "access" ? [
    box("grid stretch", card("browser.join", { icon: "link" }, box("with-qr", sampleQr(), box("stack", hint("browser.joinHint"), line("https://lazycontrol.local"), hint(["browser.orAddress", "https://192.0.2.10"]), box("row", line("browser.code"), element("kbd", { textContent: "318 604" }))))),
      listCard("browser.paired", { icon: "devices" }, ...BROWSERS.map(({ name }) => row("browser", name, { hint: "browser.lastSeen" }, button("clipboard.remove", { danger: true, onclick: () => confirmFirst(["devices.removeTitle", name], "browser.removeText", "clipboard.remove") }))))),
    card("browser.each", { icon: "firewall", description: "browser.eachHint" }, matrix([[null, BROWSER_RIGHTS.map(([, words]) => [words])]], BROWSERS)),
    listCard("browser.may", { description: "browser.mayHint" }, ...BROWSER_RIGHTS.map(([name, words]) => switchRow(name, words, { key: `browser.${name}` })))
  ] : [card("browser.drop", { icon: "drop", description: "browser.dropHint" }, box("talk", bubble("browser.message1"), bubble("browser.message2", true), box("bubble", box("thumb", icon("picture")), line("browser.message3", "hint"))), box("join", field("browser.write", { placeholder: "browser.write" }), button("photos.add", { icon: "picture" }), button("files.sendNow", { icon: "send", primary: true })))]]);
}

const bubble = (words, own) => element("div", { className: `bubble ${own ? "own" : ""}` }, line(words), element("span", { className: "hint", textContent: own ? "10:26" : "10:24" }));

const EXCHANGES = [
  { name: "Video 2026.mp4", from: ["files.from", "sample.office"], incoming: true, state: "files.state.Running", done: 62, size: "3.1 / 5 GB, 84 MB/s" },
  { name: "sample.photos", from: ["files.to", "sample.phone"], state: "files.state.Paused", done: 35, size: "140 / 400 MB" },
  { name: "Report 2026.pdf", from: ["files.from", "sample.laptop"], incoming: true, state: "files.state.Done", ended: true, size: "2.4 MB" },
  { name: "Archive 1.zip", from: ["files.to", "sample.laptop"], state: "files.state.Failed", ended: true, problem: "files.problem.FilesMissing", size: "820 MB" }
];

function exchangeRow(exchange, brief) {
  const paused = exchange.state === "files.state.Paused";
  return element("div", { className: `entry ${brief ? "" : "card"} ${exchange.ended ? "away" : ""}` }, box("icon", icon(exchange.incoming ? "incoming" : "outgoing")),
    box("about", heading(exchange.name, "h3"), hint(["files.summary", exchange.from, exchange.state, exchange.size]), exchange.problem ? hint(exchange.problem) : null, exchange.ended ? null : progress(exchange.done, exchange.name)),
    brief ? null : box("choices",
      exchange.ended ? null : button(paused ? "files.resume" : "files.pause", { icon: paused ? "resume" : "pause", iconOnly: true }),
      exchange.state === "files.state.Done" && exchange.incoming ? button("files.open", { icon: "open", iconOnly: true }) : null,
      button(exchange.ended ? "files.remove" : "files.cancel", { icon: "cancel", iconOnly: true })));
}

function sendCard(title = "files.send") {
  const nobody = ["offline", "permission"].includes(view.state);
  return card(title, { icon: "send", className: "drop" }, nobody ? banner("warning", "files.noReceiver", goButton("state.openPermissions", "devices", "permissions")) : row(null, "files.receiver", {}, choice("files.receiver", DEVICES.slice(0, 3).map(device => [device.id, device.name]))),
    nobody ? null : dropArea(), box("choices", button("files.chooseFiles", { primary: true, disabled: nobody }), button("files.chooseFolders", { disabled: nobody })));
}

const dropArea = () => box("drop-area", icon("upload"), hint("files.drop"));

function markDrop(event) {
  const target = event.type === "dragover" ? event.target.closest(".drop") : null;
  if (event.type !== "dragleave") event.preventDefault();
  document.querySelectorAll(".drop").forEach(card => card.classList.toggle("over", card === target));
}

["dragover", "dragleave", "drop"].forEach(name => document.addEventListener(name, event => event.dataTransfer?.types.includes("Files") && markDrop(event)));

const FILE_TABS = [["send", "files.tab.send"], ["shared", "files.tab.shared", "2"], ["qr", "files.tab.qr", "2"]];

function files() {
  const tab = tabOf("files", FILE_TABS);
  const onchange = on => { view.state = on ? "normal" : "off"; refresh(); };
  const top = [element("label", { className: "card row" }, labelled("files", "settings.files", "settings.filesHint"), element("input", { type: "checkbox", role: "switch", className: "switch", checked: view.state !== "off", onchange: event => onchange(event.target.checked) }))];
  if (view.state === "off") return [...top, stateCard("off", "files", { action: button("state.turnOn", { primary: true, onclick: () => onchange(true) }) })];
  const empty = view.state === "empty";
  const content = {
    send: () => [
      view.state === "error" ? banner("error", "message.FilesDiskFull", button("files.open", { icon: "open" })) : null,
      box("grid stretch", sendCard(), card("files.shelf", { icon: "shelf", className: "drop", description: "files.shelfHint" }, dropArea(), box("choices", button("files.chooseFiles"), button("files.chooseFolders")),
        empty ? null : box("list-rows", row("folder", "sample.folder", { hint: "files.shelvedHere" }, button("files.unshelve", { icon: "cancel", iconOnly: true })), row("document", "Plan 2026.docx", { hint: "sample.office" }, button("files.get", { icon: "fetch" }))))),
      box("card row", labelled("folder", "files.folder", "C:\\Users\\Sample\\Downloads\\Lazy Control"), box("choices", button("files.open"), button("files.change"))),
      box("row", heading("files.transfers"), empty ? null : box("choices", button("files.pauseAll", { icon: "pause", quiet: true }), button("files.order", { icon: "reverseScroll", quiet: true }), mark("6"))),
      empty ? hint("files.none") : box("rows", ...EXCHANGES.map(exchange => exchangeRow(view.state === "offline" && !exchange.ended ? { ...exchange, state: "files.state.Waiting" } : view.state === "error" && exchange.incoming && !exchange.ended ? { ...exchange, state: "files.state.Paused", problem: "files.problem.DiskFull" } : exchange))),
      listCard(null, {}, switchRow("shelf", "files.shakeShelf", { hint: "files.shakeShelfHint", part: "6" })),
      hint("files.sendTo")],
    shared: () => [
      listCard("files.network", { icon: "sharedFolder", description: "files.networkHint" }, switchRow("sharedFolder", "files.networkSwitch"), row("folder", "files.sharedOne", { hint: "D:\\Shared" }, button("files.change")), row("link", "files.networkAddress", { hint: "\\\\192.0.2.10\\LazyControl" }, button("clipboard.copy", { icon: "copy" })), row("password", "files.networkUser", { hint: "files.networkUserHint" }, button("files.newPassword", { onclick: () => confirmFirst("files.newPassword", "files.newPasswordText", "files.newPassword", null, false) }))),
      listCard("files.sync", { icon: "syncFolder", description: "files.syncHint" }, switchRow("syncFolder", "files.syncSwitch"), row("folder", "files.syncFolder", { hint: "D:\\Synced" }, button("files.open"), button("files.change")), row("pc", "sample.office", { hint: "files.synced" }), row("laptop", "sample.laptop", { hint: "files.syncWaiting" }), row("warning", "files.conflict", { hint: "files.conflictHint" }, button("files.showBoth"))),
      permissionCard([["permission.sharedFolder"], ["permission.sync"]], null, DEVICES.filter(device => device.kind === "pc"))],
    qr: () => [card("files.qr", { icon: "qr", description: "files.qrHint" }, box("choices", button("files.chooseFiles", { primary: true }), button("files.chooseFolders"), button("files.qrText", { onclick: () => openDialog("files.qrText", { body: element("textarea", { "aria-label": say("files.qrText") }), actions: [button("ui.cancel", { onclick: closeDialog }), button("files.qrMake", { primary: true, onclick: closeDialog })] }) }))),
      empty ? null : card("files.qrOpen", {}, box("with-qr", sampleQr(), box("stack", line("Report 2026.pdf"), hint(["files.qrLeft", "8:42"]), hint("files.qrTaken"), box("choices", button("files.qrStop", { danger: true })))))]
  };
  return [...top, tabs("files", FILE_TABS), ...content[tab]()];
}

const CLIPS = [
  { words: "sample.clip1", from: "sample.thisPc", time: "10:42" },
  { picture: true, words: "clipboard.picture", from: "sample.office", time: "10:31" },
  { words: "https://example.com/guide", from: "sample.thisPc", time: "10:05" },
  { words: "sample.clip2", from: "sample.laptop", time: "09:47" }
];

function clipRow(clip) {
  return element("div", { className: "entry" }, clip.picture ? box("thumb", icon("picture")) : null, box("about", line(clip.words, "clip"), hint(["ui.pair", clip.from, clip.time])),
    box("choices", button("clipboard.copy", { icon: "copy", iconOnly: true, onclick: () => toast("clipboard.copied") }), button("clipboard.remove", { icon: "remove", iconOnly: true, onclick: () => toast("clipboard.removed") })));
}

function clipboard() {
  const off = view.state === "off";
  const search = value => {
    const shown = CLIPS.filter(clip => !clip.picture && say(clip.words).toLowerCase().includes(value.toLowerCase()));
    byId("clips").replaceChildren(...(value ? shown : CLIPS).map(clipRow), ...value && !shown.length ? [hint("clipboard.noMatch")] : []);
  };
  return [
    view.state === "error" ? banner("error", "message.ClipboardFailed") : null,
    listCard(null, {}, element("label", { className: "row" }, labelled("clipboard", "clipboard.keep", "clipboard.keepHint"), element("input", { type: "checkbox", role: "switch", className: "switch", checked: !off, onchange: event => { view.state = event.target.checked ? "normal" : "off"; refresh(); } })),
      switchRow("sharedClipboard", "settings.sharedClipboard", { hint: "settings.sharedClipboardHint", on: true, key: off ? "clipboard-shared-off" : "settings.sharedClipboard" })),
    view.state === "offline" ? banner("info", "clipboard.offline") : null,
    view.state === "permission" ? banner("warning", "clipboard.permission", goButton("state.openPermissions", "devices", "permissions")) : null,
    off ? stateCard("off", "clipboard") : view.state === "empty" ? stateCard("empty", "clipboard") : card("clipboard.list", { icon: "clipboard", tools: button("clipboard.clear", { danger: true, onclick: () => confirmFirst("clipboard.clearTitle", "clipboard.clearText", "clipboard.clear", () => toast("clipboard.cleared")) }) },
      field("clipboard.search", { type: "search", placeholder: "clipboard.search", oninput: event => search(event.target.value) }), element("div", { className: "list-rows list", id: "clips" }, ...CLIPS.map(clipRow))),
    listCard("clipboard.more", {}, row("qr", "clipboard.qr", { hint: "clipboard.qrHint", part: "2" }, goButton("ui.open", "files", "qr"))),
    permissionCard([["tile.receivesClipboard"], ["tile.sendsClipboard"]], null, DEVICES.filter(device => device.kind === "pc"))
  ];
}

const NOTICES = [
  { app: "notices.app.mail", icon: "document", words: "notices.sample1", from: "sample.phone", time: "10:40" },
  { app: "notices.app.chat", icon: "messages", words: "notices.sample2", from: "sample.phone", time: "10:22", reply: true },
  { app: "notices.app.backup", icon: "sharedFolder", words: "notices.sample3", from: "sample.office", time: "09:15" }
];

const noticeRow = notice => element("div", { className: "entry" }, box("icon soft", icon(notice.icon)), box("about", heading(notice.app, "h3"), element("p", { textContent: say(notice.words) }), hint(["ui.pair", notice.from, notice.time])),
  box("choices", notice.reply ? button("notices.reply", { icon: "reply", iconOnly: true, onclick: () => openReply(notice) }) : null, button("notices.dismiss", { icon: "cancel", iconOnly: true })));

const openReply = notice => openDialog("notices.reply", { text: notice.words, body: element("textarea", { "aria-label": say("notices.reply"), "data-first": "" }), actions: [button("ui.cancel", { onclick: closeDialog }), button("files.sendNow", { primary: true, icon: "send", onclick: closeDialog })] });

const NOTICE_TABS = [["recent", "notices.recent"], ["rules", "notices.rules"]];

function notifications() {
  return feature("notifications", { icon: "notifications", title: "notices.switch", hint: "notices.hint", part: "3" }, () => [tabs("notifications", NOTICE_TABS), ...tabOf("notifications", NOTICE_TABS) === "recent" ? [
    listCard("notices.recent", { icon: "notifications", tools: button("clipboard.clear", { danger: true, onclick: () => confirmFirst("notices.clearTitle", "notices.clearText", "clipboard.clear") }) }, ...NOTICES.map(noticeRow)),
    permissionCard([["permission.getsNotices"], ["permission.sendsNotices"]])
  ] : [
    listCard("notices.when", {}, switchRow("quiet", "notices.quiet", { hint: "notices.quietHint" }), switchRow("phone", "notices.follow", { hint: "notices.followHint" }), choiceRow("time", "notices.pause", [["never", "notices.never"], ["night", "notices.night"], ["work", "notices.work"]]), switchRow("copy", "notices.codes", { hint: "notices.codesHint" }), switchRow("hide", "notices.private", { hint: "notices.privateHint", on: true })),
    listCard("notices.perApp", { description: "notices.perAppHint" }, ...["notices.app.mail", "notices.app.chat", "notices.app.backup", "notices.app.calendar"].map(app => row(null, app, {}, segmented(app, [["show", "notices.show"], ["silent", "notices.silent"], ["hide", "notices.hide"]], recall(`rule.${app}`, app === "notices.app.backup" ? "silent" : "show"), id => { memory.set(`rule.${app}`, id); refresh(); }))))
  ]]);
}

function continueHere() {
  const entries = [["browser", "continue.sample1", ["ui.pair", "continue.page", "sample.office"], ["continue.here"]], ["video", "continue.sample2", ["ui.pair", "continue.video", "sample.phone"], ["continue.here"]], ["document", "Report 2026.docx", ["ui.pair", "continue.document", "sample.office"], ["continue.preview", "continue.edit", "continue.window"]]];
  return feature("continue", { icon: "continue", title: "continue.switch", hint: "continue.hint", part: "6", kinds: ["pc", "phone"] }, () => [
    listCard("continue.open", { icon: "continue" }, ...entries.map(([name, title, from, actions]) => element("div", { className: "entry" }, box("icon soft", icon(name)), box("about", heading(title, "h3"), hint(from)), box("choices", ...actions.map((action, index) => button(action, { primary: index === 0 })))))),
    listCard("continue.what", { description: "continue.whatHint" }, switchRow("browser", "continue.page"), switchRow("video", "continue.video"), switchRow("document", "continue.document")),
    listCard("continue.leftOut", {}, row("firewall", "continue.private", { hint: "continue.privateHint" })),
    permissionCard([["permission.getsOpen"], ["permission.offersOpen"]])
  ]);
}

const SCREEN_TABS = [["view", "screens.view"], ["share", "screens.share"], ["apps", "screens.apps"], ["extend", "screens.extend", "7"]];

function screens() {
  const quality = [["auto", "screens.auto"], ["fast", "screens.fast"], ["sharp", "screens.sharp"]];
  const content = {
    view: () => {
      const id = chosen(["pc", "phone"]);
      const isPhone = id === "phone";
      return [picker(["pc", "phone"]),
        card(["screens.of", deviceName(id)], { icon: isPhone ? "phone" : "screens", part: isPhone ? "A6" : null, tools: [button("screens.full", { icon: "fullScreen" }), button("screens.stop", { danger: true })] }, screenPicture(["screens.picture", deviceName(id)], isPhone ? "phone" : "pc"),
          box("choices", isPhone ? null : choice("screens.which", [["1", ["map.monitor", "1"]], ["2", ["map.monitor", "2"]]]), choice("screens.quality", quality), button("sound.hear", { icon: "volume" }), button("Ctrl+Alt+Del", { icon: "keyboard" }), mark("8"))),
        listCard(null, {}, switchRow("mouse", "screens.controlToo", { hint: "screens.controlTooHint" }), switchRow("pen", "screens.touch"), row("extend", "screens.airplay", { hint: "screens.airplayHint", part: "9" }, toggle("airplay", false, { label: "screens.airplay" })))];
    },
    share: () => [
      banner("warning", ["screens.watching", "sample.office"], button("screens.stopSharing", { danger: true })),
      card("screens.shareWhat", { icon: "extend" }, segmented("screens.shareWhat", [["one", ["map.monitor", "1"], "pc"], ["two", ["map.monitor", "2"], "pc"], ["window", "screens.oneWindow", "apps"]], recall("share-what", "one"), id => { memory.set("share-what", id); refresh(); }), row(null, "screens.shareWith", {}, choice("screens.shareWith", DEVICES.slice(0, 3).map(device => [device.id, device.name]))), box("choices", button("screens.start", { primary: true, onclick: () => confirmFirst("screens.startTitle", "screens.startText", "screens.start", null, false) }))),
      permissionCard([["permission.seesScreen"], ["permission.controlsSeen"]])],
    apps: () => {
      const id = chosen(["pc", "phone"]);
      const list = id === "phone" ? ["notices.app.chat", "notices.app.mail", "notices.app.calendar", "nav.photos"] : ["apps.editor", "apps.sheet", "apps.browser", "apps.paint"];
      return [picker(["pc", "phone"]), card("screens.appsOpen", { icon: "apps", part: id === "phone" ? "A8" : null, description: "screens.appsHint" }, box("deck", ...list.map(name => button(name, { icon: "apps" })))),
        id === "phone" ? listCard("apps.manage", { part: "A8", description: "apps.manageHint" }, ...list.slice(0, 2).map(name => row("apps", name, {}, button("apps.stop"), button("apps.remove", { danger: true, onclick: () => confirmFirst(["devices.removeTitle", name], "apps.removeText", "apps.remove") }))), row("receivesFiles", "apps.install", { hint: "apps.installHint" }, button("files.chooseFiles"))) : null,
        listCard("screens.move", {}, switchRow("place", "screens.moveSwitch", { hint: "screens.moveHint" }), switchRow("startup", "screens.pin", { hint: "screens.pinHint" }))];
    },
    extend: () => [banner("info", "screens.driver", button("screens.driverGet", { onclick: () => confirmFirst("screens.driverGet", "screens.driverText", "screens.driverGet", null, false) })),
      card("screens.extend", { icon: "extend", description: "screens.extendHint" }, row(null, "screens.shareWith", {}, choice("screens.extendTo", DEVICES.slice(0, 3).map(device => [device.id, device.name]))), row(null, "screens.size", {}, choice("screens.size", [["fit", "screens.fit"], ["fhd", "1920 × 1080"], ["qhd", "2560 × 1440"]])), row(null, "screens.mode", {}, choice("screens.mode", [["extend", "screens.extendMode"], ["mirror", "screens.mirrorMode"]])), box("choices", button("screens.start", { primary: true, disabled: true })))]
  };
  return feature("screens", { icon: "screens", title: "screens.switch", hint: "screens.hint", part: "4", kinds: ["pc", "phone"] }, () => [tabs("screens", SCREEN_TABS), ...content[tabOf("screens", SCREEN_TABS)]()]);
}

function playingCard(brief) {
  const playing = recall("playing", true);
  return card("sound.playing", { icon: "media", part: "3" }, box("entry", element("span", { className: "cover" }), box("about", heading("sound.song", "h3"), hint(["ui.pair", "sound.artist", "sample.office"]))),
    brief ? null : slider("sound.position", 42, { unit: "%" }),
    box("choices", button("sound.previous", { icon: "previous", iconOnly: true }), button(playing ? "files.pause" : "sound.play", { icon: playing ? "pause" : "play", iconOnly: true, primary: true, onclick: () => { memory.set("playing", !playing); refresh(); } }), button("sound.next", { icon: "skip", iconOnly: true })));
}

const inUse = (words, action = "screens.stop") => banner("warning", [words, "sample.office"], button(action, { danger: true }));

function sound() {
  return feature("sound", { icon: "sound", title: "sound.switch", hint: "sound.hint", part: "4", kinds: ["pc", "phone"] }, () => {
    const name = deviceName(chosen(["pc", "phone"]));
    return [inUse("sound.hearing"), inUse("sound.microphoneUsed"), picker(["pc", "phone"]), box("grid", playingCard(), listCard("sound.volumes", { icon: "volume" }, ...["sample.thisPc", "sample.office", "sample.laptop"].map((device, index) => box("row", line(device), slider(["devices.volumeOf", device], [70, 45, 60][index], { key: `sound.volume.${index}` }))))),
      listCard("sound.routes", { icon: "sound" }, switchRow("volume", ["sound.here", name], { hint: "sound.hereHint", key: "sound.here" }), switchRow("volume", ["sound.there", name], { key: "sound.there" }), switchRow("microphone", ["sound.microphoneHere", name], { hint: "sound.microphoneHint", key: "sound.microphoneHere" }), switchRow("microphone", ["sound.microphoneThere", name], { key: "sound.microphoneThere" }), switchRow("calls", "sound.pauseForCall", { part: "A7" }), switchRow("webcam", "sound.selectable", { hint: "sound.selectableHint", part: "7" })),
      permissionCard([["permission.playing"], ["permission.hearsSound"], ["permission.usesMicrophone"]])];
  });
}

function camera() {
  return feature("camera", { icon: "camera", title: "camera.switch", hint: "camera.hint", part: "4", kinds: ["pc", "phone"] }, () => {
    const id = chosen(["pc", "phone"]);
    const isPhone = id === "phone";
    return [inUse("camera.used"), picker(["pc", "phone"]), card(["camera.of", deviceName(id)], { icon: "camera", part: isPhone ? "A6" : null, tools: [button("camera.window", { icon: "apps" }), button("screens.stop", { danger: true })] }, screenPicture(["camera.picture", deviceName(id)], "room"),
      box("choices", button("camera.snapshot", { icon: "camera", primary: true }), isPhone ? button("camera.flip", { icon: "switchCamera" }) : null, isPhone ? button("camera.light", { icon: "light" }) : null, choice("screens.quality", [["hd", "720p"], ["fhd", "1080p"], ["uhd", "4K"]], { key: "camera-quality" })), isPhone ? box("row", line("camera.zoom"), slider("camera.zoom", 1, { min: 1, max: 5, unit: "×" })) : null),
      listCard(null, {}, switchRow("swapCtrlCmd", "camera.mirror"), switchRow("webcam", "camera.selectable", { hint: "camera.selectableHint", part: "7" })),
      permissionCard([["permission.usesCamera"]])];
  });
}

const REMOTE_TABS = [["deck", "remote.deck"], ["remote", "remote.remote"], ["layouts", "remote.layouts"]];
const DECK = [["lock", "manage.lock"], ["muted", "manage.mute"], ["screens", "deck.screenshot"], ["apps", "apps.browser"], ["folder", "files.folder"], ["play", "sound.play"], ["presentation", "remote.presentation"], ["code", "deck.script"]];

function removeDeckButton(words) {
  closeDialog();
  memory.set("deck.removed", words);
  refresh();
  byId("deck-undo").focus();
}

function restoreDeckButton() {
  const words = recall("deck.removed", null);
  memory.set("deck.removed", null);
  refresh();
  [...document.querySelectorAll(".deck .button")].find(item => item.textContent === say(words))?.focus();
}

const openDeckButton = words => openDialog("deck.edit", { body: box("list-rows", row(null, "deck.name", {}, field("deck.name", { value: words ? say(words) : "" })), row(null, "deck.does", {}, choice("deck.does", [["pc", "deck.does.pc"], ["app", "deck.does.app"], ["keys", "deck.does.keys"], ["file", "deck.does.file"], ["slider", "deck.does.slider"], ["layout", "deck.does.layout"]]))), actions: [words ? button("clipboard.remove", { danger: true, onclick: () => removeDeckButton(words) }) : null, button("ui.cancel", { onclick: closeDialog, "data-first": "" }), button("ui.save", { primary: true, onclick: closeDialog })].filter(Boolean) });

function remote() {
  const space = recall("deck.space", "desk");
  const removed = recall("deck.removed", null);
  const content = {
    deck: () => [removed ? banner("info", ["deck.removed", removed], button("ui.undo", { id: "deck-undo", onclick: restoreDeckButton })) : null, card("remote.deck", { icon: "deck", description: "deck.hint", tools: segmented("deck.space", [["desk", "deck.desk"], ["slides", "remote.presentation"]], space, id => { memory.set("deck.space", id); refresh(); }) },
      box("deck", ...(space === "desk" ? DECK : DECK.slice(5, 7)).filter(([, words]) => words !== removed).map(([name, words]) => button(words, { icon: name, onclick: () => openDeckButton(words) })), button("deck.add", { icon: "add", className: "add", onclick: () => openDeckButton() })), box("grid", box("row", line("manage.volume"), slider("manage.volume", 45)), box("row", line("deck.brightness"), slider("deck.brightness", 70)))), permissionCard([["permission.deck"]], null, [DEVICES[2]])],
    remote: () => [listCard("remote.may", { icon: "phone", description: "remote.mayHint" }, switchRow("touchpad", "remote.touchpad"), switchRow("keyboard", "remote.keyboard"), switchRow("voice", "remote.voice"), switchRow("presentation", "remote.presentation"), switchRow("airMouse", "remote.airMouse"), switchRow("remote", "remote.gamepad", { hint: "remote.gamepadHint" }), switchRow("remote", "remote.realGamepad", { hint: "remote.realGamepadHint", part: "7" })), permissionCard([["permission.deck"]], null, [DEVICES[2]])],
    layouts: () => [card("remote.layouts", { icon: "layout", description: "remote.layoutsHint" }, box("grid small", ...[["layout.half", 2], ["layout.three", 3], ["layout.four", 4]].map(([name, parts]) => box("stack", box("layout-picture", ...Array.from({ length: parts }, () => element("i"))), button(name))))), listCard("layout.saved", {}, row("layout", "layout.sample", { hint: "layout.sampleHint" }, button("layout.arrange", { primary: true }), button("clipboard.remove", { danger: true, onclick: () => confirmFirst(["devices.removeTitle", "layout.sample"], "layout.removeText", "clipboard.remove") })), row("add", "layout.save", { hint: "layout.saveHint" }, button("ui.save")))]
  };
  return feature("remote", { icon: "remote", title: "remote.switch", hint: "remote.hint", part: "5" }, () => [tabs("remote", REMOTE_TABS), ...content[tabOf("remote", REMOTE_TABS)]()]);
}

function terminal() {
  return feature("terminal", { icon: "terminal", title: "terminal.switch", hint: "terminal.hint", part: "3", kinds: ["pc"] }, () => {
    const name = deviceName(chosen(["pc"]));
    const open = recall("terminal-open", false);
    const openIt = () => confirmFirst(["terminal.openTitle", name], ["terminal.openText", name], "ui.open", () => { memory.set("terminal-open", true); refresh(); }, false);
    const text = "PS C:\\Users\\Sample> Get-Date -Format yyyy-MM-dd\n2026-12-28\n\nPS C:\\Users\\Sample> Get-ChildItem -Name\nDocuments\nDownloads\nPictures\n\nPS C:\\Users\\Sample> _";
    return [inUse("terminal.openHere", "terminal.close"), picker(["pc"]), open ? card(["terminal.on", name], { icon: "terminal", tools: [button("terminal.new", { icon: "add" }), button("terminal.close", { danger: true, onclick: () => { memory.set("terminal-open", false); refresh(); } })] }, element("pre", { className: "console", tabIndex: 0, "aria-label": say(["terminal.on", name]), textContent: text }), hint("terminal.keys"))
      : element("section", { className: "card state" }, box("state-icon", icon("terminal")), heading("terminal.closed"), hint("terminal.closedHint"), box("choices", button("terminal.openButton", { primary: true, onclick: openIt }))),
      permissionCard([["permission.terminal"]], null, DEVICES.filter(device => device.kind === "pc"))];
  });
}

function automations() {
  const edit = () => openDialog("auto.edit", { wide: true, body: box("list-rows",
    row("time", "auto.whenLabel", {}, choice("auto.whenLabel", [["leave", "auto.when.leave"], ["call", "auto.when.call"], ["time", "auto.when.time"], ["file", "auto.when.file"], ["battery", "auto.when.battery"], ["connect", "auto.when.connect"]])),
    row("devices", "ui.device", {}, choice("auto.device", DEVICES.slice(0, 3).map(device => [device.id, device.name]))),
    row("automations", "auto.doLabel", {}, choice("auto.doLabel", [["lock", "auto.do.lock"], ["mute", "auto.do.mute"], ["send", "auto.do.send"], ["show", "auto.do.show"]]))), actions: [button("ui.cancel", { onclick: closeDialog }), button("ui.save", { primary: true, onclick: closeDialog })] });
  return feature("automations", { icon: "automations", title: "auto.switch", hint: "auto.hint", part: "6", action: button("auto.new", { primary: true, icon: "add", onclick: edit }) }, () => [
    listCard("auto.own", { icon: "automations", tools: button("auto.new", { icon: "add", primary: true, onclick: edit }) }, ...[["lock", "auto.when.leave", "auto.do.lock", true], ["muted", "auto.when.call", "auto.do.mute", true], ["files", "auto.when.file", "auto.do.show", false]].map(([name, when, action, on], index) => box("entry", box("icon soft", icon(name)), box("about", heading(["auto.sentence", when, action], "h3"), hint(on ? "auto.lastRun" : "auto.neverRun")), box("choices", button("ui.edit", { icon: "edit", iconOnly: true, onclick: edit }), toggle(`auto.rule${index}`, on, { label: ["auto.sentence", when, action] }))))),
    card("auto.ready", { description: "auto.readyHint" }, box("grid small", ...["auto.ready1", "auto.ready2", "auto.ready3", "auto.ready4"].map(name => button(name, { icon: "add", onclick: edit }))))
  ]);
}

const TALK_TABS = [["messages", "messages.messages"], ["calls", "messages.calls"]];

function messages() {
  const content = {
    messages: () => [box("sides",
      card(null, {}, field("messages.search", { type: "search", placeholder: "messages.search" }), box("stack", ...[["messages.person1", "messages.text2", true], ["messages.person2", "messages.text3"], ["messages.person3", "messages.text4"]].map(([name, words, current]) => element("button", { type: "button", className: "person entry", "aria-current": current ? "true" : null, onclick: () => sampleOnly(say(name)) }, box("icon soft", icon("person")), element("span", { className: "about" }, line(name, "block"), line(words, "hint block"))))), button("messages.new", { icon: "add" })),
      card("messages.person1", { icon: "person", tools: button("messages.call", { icon: "calls", iconOnly: true }) }, box("talk", bubble("messages.text1"), bubble("messages.text2", true)), box("join", field("messages.write", { placeholder: "messages.write" }), button("photos.add", { icon: "picture", iconOnly: true }), button("files.sendNow", { icon: "send", primary: true })))),
      listCard(null, {}, switchRow("messages", "messages.chatApps", { hint: "messages.chatAppsHint" }))],
    calls: () => [box("grid", card("messages.dial", { icon: "calls" }, box("join", field("messages.number", { placeholder: "messages.number" }), button("messages.call", { icon: "calls", primary: true }))),
      listCard("messages.recentCalls", {}, ...[["messages.person1", "messages.missed", "incoming"], ["messages.person2", "messages.outgoing", "outgoing"], ["messages.person3", "messages.incoming", "incoming"]].map(([name, words, symbol]) => row(symbol, name, { hint: words }, button(["messages.callPerson", name], { icon: "calls", iconOnly: true }))))),
      listCard("messages.callSettings", {}, switchRow("sound", "messages.headset", { hint: "messages.headsetHint" }), switchRow("pause", "sound.pauseForCall"), switchRow("phone", "messages.iphone", { hint: "messages.iphoneHint", part: "9" }))]
  };
  return feature("messages", { icon: "messages", title: "messages.switch", hint: "messages.hint", part: "A7", kinds: ["phone"] }, () => [tabs("messages", TALK_TABS), ...content[tabOf("messages", TALK_TABS)]()]);
}

const PHOTO_TABS = [["photos", "photos.photos"], ["files", "photos.files"]];

function photos() {
  const content = {
    photos: () => [card("photos.photos", { icon: "photos", tools: [choice("photos.album", [["all", "photos.all"], ["camera", "nav.camera"], ["shots", "photos.screenshots"]]), button("photos.save", { icon: "fetch", primary: true })] }, box("photo-grid", ...Array.from({ length: 12 }, (_, index) => element("button", { type: "button", className: "photo", "aria-pressed": "false", "aria-label": say(["photos.photo", String(index + 1)]), onclick: event => event.currentTarget.setAttribute("aria-pressed", String(event.currentTarget.getAttribute("aria-pressed") !== "true")) }, icon(index % 5 === 3 ? "video" : "picture"))))),
      listCard("photos.backup", { icon: "syncFolder" }, switchRow("photos", "photos.backupSwitch", { hint: "photos.backupHint" }), row("folder", "photos.backupFolder", { hint: "D:\\Photos" }, button("files.change")), row("picture", "photos.albums", { hint: "photos.albumsHint" }, button("ui.choose")))],
    files: () => [card("photos.files", { icon: "phone", tools: [button("photos.upload", { icon: "upload", primary: true }), button("photos.newFolder", { icon: "add" })], description: "photos.path" }, box("list-rows", ...[["folder", "DCIM", "photos.items"], ["folder", "Download", "photos.items"], ["folder", "Music", "photos.items"], ["document", "Notes 1.txt", "4 kB"]].map(([name, words, size]) => row(name, words, { hint: size }, button(["photos.get", words], { icon: "fetch", iconOnly: true }), button(["photos.rename", words], { icon: "edit", iconOnly: true }), button(["photos.delete", words], { icon: "remove", iconOnly: true, danger: true, onclick: () => confirmFirst(["photos.delete", words], "photos.deleteText", "clipboard.remove") })))))]
  };
  return feature("photos", { icon: "photos", title: "photos.switch", hint: "photos.hint", part: "A5", kinds: ["phone"] }, () => [tabs("photos", PHOTO_TABS), ...content[tabOf("photos", PHOTO_TABS)]()]);
}

const EVENTS = [["activity.connections", "nearby", "activity.connected", "sample.office", "10:44"], ["activity.files", "files", "activity.received", "sample.office", "10:41"], ["activity.control", "mouse", "activity.controlled", "sample.office", "10:12"], ["activity.permissions", "firewall", "activity.allowed", "sample.phone", "09:58"], ["activity.connections", "nearby", "activity.refused", "sample.unknown", "09:30"], ["activity.control", "restart", "activity.restarted", "sample.laptop", "08:15"]];

function activity() {
  if (view.state === "empty") return [plannedNote("3"), stateCard("empty", "activity")];
  const filter = recall("activity.filter", "all");
  const kinds = ["activity.connections", "activity.files", "activity.control", "activity.permissions"];
  return [plannedNote("3"), box("row", segmented("activity.filter", [["all", "activity.all"], ...kinds.map(kind => [kind, kind])], filter, id => { memory.set("activity.filter", id); refresh(); })),
    listCard("activity.today", { icon: "activity", tools: button("clipboard.clear", { danger: true, onclick: () => confirmFirst("activity.clearTitle", "activity.clearText", "clipboard.clear") }) }, ...EVENTS.filter(([kind]) => filter === "all" || kind === filter).map(([, name, words, device, time]) => box("entry", box("icon soft", icon(name)), box("about", element("p", { textContent: say([words, device]) }), hint(time))))),
    hint("activity.privacy")];
}

function shortcuts() {
  return [
    view.state === "error" ? banner("warning", "help.admin") : null,
    element("section", { className: "card return-card" }, labelled("return", "help.return", "shortcuts.returnHint"), element("kbd", { textContent: "Ctrl+Alt+Q" })),
    listCard("shortcuts.control", {}, ...[["next", "help.next", "Ctrl+Alt+CapsLock"], ["lock", "help.lock", "Ctrl+Alt+ScrollLock"], ["rotate", "help.rotate", "Ctrl+Alt+R"], ["paste", "help.paste", "Ctrl+Alt+V"]].map(([name, words, keys]) => box("row", labelled(name, words), element("kbd", { textContent: keys })))),
    listCard("shortcuts.jump", { part: "1", description: "shortcuts.jumpHint" }, ...DEVICES.map(device => row(device.icon, device.name, {}, button("shortcuts.set", { onclick: () => openDialog(["shortcuts.setTitle", device.name], { text: "shortcuts.setText", actions: [button("ui.cancel", { onclick: closeDialog })] }) })))),
    listCard("shortcuts.app", {}, box("row", labelled("search", "palette.title", null, "6"), element("kbd", { textContent: "Ctrl+K" })), box("row", labelled("zoom", "shortcuts.zoom"), element("kbd", { textContent: "Ctrl +  −  0" }))),
    hint("help.admin")
  ];
}

const PLUGINS = [["send", "plugins.localsend"], ["mapping", "plugins.mapping"], ["animation", "plugins.animations"], ["note", "plugins.notepad"], ["pen", "plugins.canvas"], ["code", "plugins.command"], ["ai", "plugins.agents"], ["appearance", "plugins.themes"]];
const PLUGIN_TABS = [["installed", "plugins.installed"], ["browse", "plugins.browse"]];

function plugins() {
  const browse = tabOf("plugins", PLUGIN_TABS) === "browse";
  const install = name => openDialog(["plugins.installTitle", name], { text: `${name}.hint`, body: listCard("plugins.mayUse", {}, row("nearby", "plugins.use.network"), row("files", "plugins.use.files")), actions: [button("ui.cancel", { onclick: closeDialog, "data-first": "" }), button("plugins.install", { primary: true, onclick: closeDialog })] });
  const shown = browse ? PLUGINS.slice(2) : PLUGINS.slice(0, 2);
  const empty = view.state === "empty" && !browse;
  return [plannedNote("6"), view.state === "error" ? banner("error", "plugins.error", button("state.retry", { icon: "refresh" })) : null, tabs("plugins", PLUGIN_TABS), hint("plugins.hint"), empty ? stateCard("empty", "plugins", { action: goButton("plugins.browse", "plugins", "browse", { primary: true }) }) : box("grid stretch", ...shown.map(([name, words]) => card(words, { icon: name, tools: browse ? button("plugins.install", { onclick: () => install(words) }) : toggle(words, false, { label: words }) }, hint(`${words}.hint`))))];
}

const SETTING_TABS = [["general", "settings.general"], ["features", "settings.features"], ["appearance", "settings.appearance"], ["network", "settings.network"], ["protected", "settings.protected", "8"], ["about", "settings.about"]];

function settings() {
  const languages = Object.keys(TEXTS).map(id => [id, `language.${id}`]);
  const content = {
    general: () => [listCard(null, {}, switchRow("startup", "settings.startup"), row("language", "settings.language", {}, element("select", { "aria-label": say("settings.language"), onchange: event => { view.language = event.target.value; refresh(); } }, languages.map(([value, words]) => element("option", { value, textContent: say(words), selected: value === view.language })))), row("folder", "files.folder", { hint: "C:\\Users\\Sample\\Downloads\\Lazy Control" }, button("files.change"))),
      listCard("settings.check", { icon: "firewall", part: "6", description: "settings.checkHint" }, row("bluetooth", "Bluetooth", { hint: "message.NoBluetooth" }, line("settings.notReady", "hint")), row("firewall", "settings.checkFirewall", { hint: "settings.checkFirewallHint" }, button("pcs.firewallAllow")), row("nearby", "settings.checkNetwork", { hint: "settings.checkNetworkHint" }, line("message.Ready", "hint"))),
      listCard("settings.start", {}, row("info", "setup.open", { hint: "setup.openHint", part: "6" }, button("ui.open", { onclick: () => openSetup(0) })))],
    features: () => [hint("settings.featuresHint"), listCard("settings.switches", { icon: "features" }, ...FEATURES.map(([page, name, title, part, on]) => element("div", { className: "row" }, labelled(name, title, null, part), box("choices", goButton("ui.open", page, null, { quiet: true }), toggle(title, Boolean(on), { label: title }))))),
      listCard("settings.menu", { part: "6", description: "settings.menuHint" }, ...GROUPS.slice(1).flatMap(([, pages]) => pages.map((page, index) => menuRow(pages, page, index))))],
    appearance: () => [listCard(null, {}, row("appearance", "settings.theme", { part: "6" }, segmented("settings.theme", THEMES.map(id => [id, `theme.${id}`]), view.theme, id => { view.theme = id; refresh(); })),
      row("animation", "settings.accent", { part: "6" }, accents()), row("textSize", "settings.zoom", { hint: "settings.zoomHint" }, element("kbd", { textContent: "Ctrl +  −" })), row("pause", "settings.motion", { hint: "settings.motionHint" })), listCard("home.arrange", { part: "6" }, row("home", "nav.home", { hint: "settings.homeHint" }, goButton("ui.open", "home")))],
    network: () => [listCard(null, {}, switchRow("nearby", "pcs.title", { hint: "pcs.hint", on: true }), row("address", ["pcs.ownAddress", "192.0.2.10"], { hint: "settings.vpn" }, button("clipboard.copy", { icon: "copy" })), row("firewall", "pcs.firewall", { hint: "pcs.firewallHint" }, button("pcs.firewallAllow"))), listCard("pairing.ways", {}, switchRow("nearby", "pairing.wifiDirect", { hint: "pairing.wifiDirectHint", part: "6" }), switchRow("bluetooth", "pairing.bluetoothLink", { hint: "pairing.bluetoothLinkHint", part: "6" }), switchRow("devices", "pairing.joinAll", { hint: "pairing.joinAllHint", part: "6" })), card("settings.noServer", { icon: "firewall" }, hint("settings.noServerHint"))],
    protected: () => [banner("warning", "protected.warning"), listCard("protected.title", { icon: "protected", description: "protected.hint" }, row("protected", "protected.service", { hint: "protected.serviceHint" }, button("protected.install", { onclick: () => confirmFirst("protected.install", "protected.installText", "protected.install", null, false) })), switchRow("apps", "protected.admin", { disabled: true }), switchRow("lock", "protected.lock", { disabled: true })), listCard("protected.unlock", { icon: "fingerprint" }, switchRow("fingerprint", "protected.hello", { hint: "protected.helloHint", disabled: true }), switchRow("phone", "protected.phone", { hint: "protected.phoneHint", part: "A8", disabled: true }))],
    about: () => [box("card entry", box("brand-mark", logo()), box("about", heading("Lazy Control"), hint("sample.version"))), listCard(null, {}, row("refresh", "about.updates", { hint: "about.updatesHint", part: "6" }, button("about.check")), switchRow("fetch", "about.auto", { part: "6" }), row("document", "about.licence", { hint: "about.licenceHint" }, button("ui.open")), row("code", "about.command", { hint: "about.commandHint", part: "6" }), row("folder", "about.portable", { hint: "about.portableHint", part: "6" }))]
  };
  return [view.state === "error" ? banner("error", ["message.PreferenceFailed", "0x5"]) : null, tabs("settings", SETTING_TABS), ...content[tabOf("settings", SETTING_TABS)]()];
}

function menuRow(pages, page, index) {
  const { icon: name, title } = PAGES[page];
  const swap = step => { [pages[index], pages[index + step]] = [pages[index + step], pages[index]]; refresh(); };
  const setShown = event => { event.target.checked ? hiddenPages.delete(page) : hiddenPages.add(page); refresh(); };
  return box("row", labelled(name, title), box("choices",
    button(["home.earlier", title], { icon: "up", iconOnly: true, quiet: true, disabled: index === 0, onclick: () => swap(-1) }),
    button(["home.later", title], { icon: "down", iconOnly: true, quiet: true, disabled: index === pages.length - 1, onclick: () => swap(1) }),
    element("input", { type: "checkbox", role: "switch", className: "switch", "aria-label": say(title), disabled: ["devices", "shortcuts"].includes(page), checked: !hiddenPages.has(page), onchange: setShown })));
}

function accents() {
  const colours = [["#7a5cf0", "accent.violet"], ["#2368c4", "accent.blue"], ["#1d7a4d", "accent.green"], ["#b3364f", "accent.red"]];
  const current = recall("accent", colours[0][0]);
  const group = element("div", { className: "swatches", role: "radiogroup", "aria-label": say("settings.accent") });
  colours.forEach(([colour, name], index) => {
    const swatch = element("button", { type: "button", className: "swatch", role: "radio", "aria-checked": String(colour === current), "aria-label": say(name), title: say(name), tabIndex: colour === current ? 0 : -1, onclick: () => { memory.set("accent", colour); frame.style.setProperty("--accent", colour); refresh(); }, onkeydown: event => arrows(event, group, index, target => target.click()) });
    swatch.style.backgroundColor = colour;
    group.append(swatch);
  });
  return group;
}

const PAGES = {
  home: { title: "nav.home", icon: "home", render: home, states: ["normal", "empty", "offline", "error"] },
  devices: { title: "nav.devices", icon: "devices", render: devices, states: ["normal", "empty", "offline", "permission", "error"] },
  pairing: { title: "nav.pairing", icon: "add", render: pairing, states: ["normal", "empty", "off", "error"] },
  browser: { title: "nav.browser", icon: "browser", part: "5", render: browser, states: ["normal", "empty", "off", "error"] },
  files: { title: "nav.files", icon: "files", render: files, states: STATES, count: 2 },
  clipboard: { title: "nav.clipboard", icon: "clipboard", render: clipboard, states: STATES },
  notifications: { title: "nav.notifications", icon: "notifications", part: "3", render: notifications, states: STATES },
  continue: { title: "nav.continue", icon: "continue", part: "6", render: continueHere, states: STATES },
  screens: { title: "nav.screens", icon: "screens", part: "4", render: screens, states: STATES },
  sound: { title: "nav.sound", icon: "sound", part: "4", render: sound, states: STATES },
  camera: { title: "nav.camera", icon: "camera", part: "4", render: camera, states: STATES },
  remote: { title: "nav.remote", icon: "remote", part: "5", render: remote, states: STATES },
  terminal: { title: "nav.terminal", icon: "terminal", part: "3", render: terminal, states: ["normal", "offline", "off", "permission", "error"] },
  automations: { title: "nav.automations", icon: "automations", part: "6", render: automations, states: ["normal", "empty", "off", "error"] },
  messages: { title: "nav.messages", icon: "messages", part: "A7", render: messages, states: STATES },
  photos: { title: "nav.photos", icon: "photos", part: "A5", render: photos, states: STATES },
  activity: { title: "nav.activity", icon: "activity", part: "3", render: activity, states: ["normal", "empty"] },
  shortcuts: { title: "nav.shortcuts", icon: "shortcuts", render: shortcuts, states: ["normal", "error"] },
  plugins: { title: "nav.plugins", icon: "plugins", part: "6", render: plugins, states: ["normal", "empty", "error"] },
  settings: { title: "nav.settings", icon: "settings", render: settings, states: ["normal", "error"] }
};

const GROUPS = [
  [null, ["home"]],
  ["group.devices", ["devices", "pairing", "browser"]],
  ["group.share", ["files", "clipboard", "notifications", "continue"]],
  ["group.screens", ["screens", "sound", "camera"]],
  ["group.control", ["remote", "terminal", "automations"]],
  ["group.phone", ["messages", "photos"]],
  ["group.app", ["activity", "shortcuts", "plugins"]]
];

function menuItem(id) {
  const { title, icon: name, part, count } = PAGES[id];
  return element("button", { type: "button", className: "nav-item", title: say(title), "aria-current": view.page === id ? "page" : null, onclick: () => go(id) }, icon(name), line(title, "words"),
    part ? [element("span", { className: `dot ${isBuilding(part) ? "building" : ""}`, title: partText(part) }), line(isBuilding(part) ? "mark.building" : "mark.planned", "spoken")] : null,
    count && view.state === "normal" ? element("span", { className: "count", textContent: count, title: say(["nav.running", String(count)]) }) : null);
}

function returnToPc() {
  DEVICES[0].active = false;
  DEVICES[0].state = "device.ready";
  refresh();
  toast("pill.local");
}

function windowTools() {
  const active = DEVICES[0].active;
  return box("header-tools",
    element("button", { type: "button", className: "button", "aria-label": say("palette.title"), title: say("palette.title"), "aria-keyshortcuts": "Control+K", onclick: openPalette }, icon("search"), line("palette.short", "long"), element("kbd", { textContent: "Ctrl+K" }), element("span", { className: "dot", title: partText("6") })),
    element("button", { type: "button", className: `button ${active ? "primary" : ""}`, title: say("tray.return"), "aria-label": say(["header.return", "Ctrl+Alt+Q"]), onclick: returnToPc }, icon("return"), line("header.returnShort", "long"), element("kbd", { textContent: "Ctrl+Alt+Q", style: active ? "color: var(--text)" : "" })),
    box("window", ...[["minimize", "minimize"], ["maximize", "maximize"], ["close", "cancel"]].map(([name, symbol]) => button(`window.${name}`, { icon: symbol, iconOnly: true }))));
}

function renderApp() {
  if (view.place === "small") return smallWindows();
  const page = PAGES[view.page];
  const active = DEVICES[0].active && !["empty", "offline"].includes(view.state);
  const status = active ? ["pill.device", "sample.office"] : ["empty", "offline"].includes(view.state) ? "message.NoDevice" : "message.Ready";
  return element("div", { className: "app windows" },
    element("aside", {}, element("div", { className: "brand" }, logo(), line("Lazy Control")), element("nav", { "aria-label": say("nav.label") }, GROUPS.map(([title, pages]) => {
      const shown = pages.filter(id => !hiddenPages.has(id));
      const isOpen = !title || shown.includes(view.page) || recall(`group.${title}`, true);
      return shown.length ? element("div", { className: "nav-group", role: "group", "aria-label": title ? say(title) : null },
        title ? element("button", { type: "button", className: "nav-title", "aria-expanded": String(isOpen), onclick: () => { memory.set(`group.${title}`, !isOpen); refresh(); } }, line(title), icon("right")) : null, ...isOpen ? shown.map(menuItem) : []) : null;
    })), element("div", { className: "foot" }, menuItem("settings"))),
    element("header", {}, element("div", {}, element("h1", { textContent: say(page.title) }), element("p", { className: `status ${active ? "active" : ""}`, textContent: say(status) })), windowTools()),
    element("main", {}, element("section", {}, ...page.render().flat(Infinity).filter(Boolean))));
}

function smallWindows() {
  const figure = (caption, part, node, addition) => element("figure", {}, node, element("figcaption", { className: "title" }, line(caption), mark(part)), addition);
  const used = (caption, part, name, words, action) => figure(caption, part, box("pill", icon(name), line([words, "sample.office"]), button(action, { quiet: true })));
  const popup = (...children) => box("popup", ...children);
  const top = (name, title, words) => box("head", box("icon", icon(name)), box("about", heading(title, "h3"), hint(words)));
  return element("main", { className: "app desktop" },
    figure("small.pill", null, box("pill", icon("mouse"), line(["pill.device", "sample.office"]), element("kbd", { textContent: "Ctrl+Alt+Q", style: "color: var(--text)" }))),
    figure("small.controlled", null, box("pill", icon("controlsThisPc"), line(["pill.controlled", "sample.office"]), button("screens.stop", { quiet: true })), element("figcaption", { className: "title" }, line("small.stopButton"), mark("1"))),
    figure("small.drop", null, box("pill", icon("send"), line(["files.flick", "sample.office"]))),
    figure("small.waiting", null, popup(top("send", ["files.waiting", "Report 2026.pdf"], "files.receiver"), choice("files.receiver", DEVICES.slice(0, 3).map(device => [device.id, device.name])), box("actions", button("files.cancel"), button("files.sendNow", { primary: true })))),
    figure("small.ringing", null, popup(top("ring", "manage.ring", ["ringing.text", "sample.office"]), box("actions", button("ringing.stop", { primary: true })))),
    figure("small.countdown", null, popup(top("restart", ["power.restart", "sample.thisPc"], ["countdown.Restart", "sample.office"]), element("p", { className: "digits", textContent: say(["countdown.left", "24"]), style: "font-size: 22px; letter-spacing: 0" }), box("actions", button("countdown.cancel", { primary: true })))),
    figure("small.call", "A7", popup(top("calls", "messages.person1", "small.callText"), box("choices fill", button("small.decline", { icon: "endCall", danger: true }), button("small.answer", { icon: "calls", primary: true })))),
    figure("small.notice", "3", popup(top("messages", "notices.app.chat", "notices.sample2"), box("choices fill", button("notices.reply", { icon: "reply" }), button("notices.dismiss")))),
    figure("small.watched", "4", box("pill", icon("show"), line(["screens.watching", "sample.office"]), button("screens.stopSharing", { quiet: true }))),
    used("small.hearing", "4", "sound", "sound.hearing", "screens.stop"),
    used("small.microphone", "4", "microphone", "sound.microphoneUsed", "screens.stop"),
    used("small.camera", "4", "camera", "camera.used", "screens.stop"),
    used("small.terminal", "3", "terminal", "terminal.openHere", "terminal.close"),
    figure("small.continue", "6", box("pill", icon("continue"), line(["small.continueText", "sample.office"]), button("continue.here", { quiet: true }))),
    figure("small.tray", null, popup(box("list-rows", ...["tray.open", "tray.return", "tray.exit"].map(key => box("row", line(key)))))));
}

function commands() {
  const pages = Object.entries(PAGES).map(([id, page]) => ({ name: page.icon, words: say(page.title), kind: "palette.page", run: () => go(id) }));
  const tabLists = { devices: DEVICE_TABS, files: FILE_TABS, screens: SCREEN_TABS, remote: REMOTE_TABS, messages: TALK_TABS, photos: PHOTO_TABS, notifications: NOTICE_TABS, settings: SETTING_TABS, plugins: PLUGIN_TABS, browser: BROWSER_TABS };
  const inner = Object.entries(tabLists).flatMap(([id, list]) => list.map(([tab, words]) => ({ name: PAGES[id].icon, words: `${say(PAGES[id].title)}: ${say(words)}`, kind: "palette.page", run: () => go(id, tab) })));
  const switches = FEATURES.map(([page, name, title]) => ({ name, words: say(title), kind: "palette.setting", run: () => go(page) }));
  const actions = [
    { name: "return", words: say("tray.return"), kind: "palette.command", run: returnToPc },
    ...DEVICES.slice(0, 2).flatMap(device => [
      { name: "lock", words: say(["home.lock", device.name]), kind: "palette.command", run: () => sampleOnly(say(["home.lock", device.name])) },
      { name: "restart", words: say(["power.restart", device.name]), kind: "palette.command", run: () => confirmFirst(["power.restart", device.name], "power.restartText", "manage.restart") }
    ]),
    { name: "send", words: say("files.send"), kind: "palette.command", run: () => go("files", "send") }
  ];
  return [...actions, ...pages, ...inner, ...switches];
}

const plain = words => words.toLowerCase().normalize("NFD").replace(/\p{M}/gu, "").replace(/\u0111/g, "d");

function openPalette() {
  if (view.place !== "app") return;
  const all = commands();
  let shown = all;
  let index = 0;
  const list = element("ul", { className: "results", id: "results", role: "listbox", "aria-label": say("palette.results") });
  const input = element("input", { type: "text", role: "combobox", "aria-expanded": "true", "aria-controls": "results", "aria-label": say("palette.title"), placeholder: say("palette.hint"), autocomplete: "off", spellcheck: false, "data-first": "" });
  const run = item => { closeDialog(); item.run(); };
  const draw = () => {
    list.replaceChildren(...shown.length ? shown.map((item, place) => element("li", { role: "option", id: `result-${place}`, "aria-selected": String(place === index), onclick: () => run(item) }, icon(item.name), element("span", { textContent: item.words }), line(item.kind, "hint"))) : [element("li", {}, element("span", { textContent: say("palette.none") }))]);
    input.setAttribute("aria-activedescendant", shown.length ? `result-${index}` : "");
    list.children[index]?.scrollIntoView({ block: "nearest" });
  };
  input.addEventListener("input", () => { shown = all.filter(item => plain(item.words).includes(plain(input.value))); index = 0; draw(); });
  input.addEventListener("keydown", event => {
    const step = { ArrowDown: 1, ArrowUp: -1 }[event.key];
    if (step && shown.length) { event.preventDefault(); index = (index + step + shown.length) % shown.length; draw(); }
    if (event.key === "Enter" && shown[index]) { event.preventDefault(); run(shown[index]); }
  });
  openDialog("palette.title", { wide: true, body: [input, plannedNote("6"), list], actions: [] });
  const dialog = overlay.node.firstChild;
  dialog.classList.add("palette");
  byId("dialog-title").classList.add("spoken");
  draw();
}

function openSetup(step) {
  const steps = [
    ["setup.welcome", "setup.welcomeText", () => [row("language", "settings.language", {}, element("select", { "aria-label": say("settings.language"), onchange: event => { view.language = event.target.value; refresh(); openSetup(0); } }, Object.keys(TEXTS).map(id => element("option", { value: id, textContent: say(`language.${id}`), selected: id === view.language }))))]],
    ["setup.network", "setup.networkText", () => [switchRow("nearby", "pcs.title", { key: "setup-pcs" }), row("firewall", "pcs.firewall", {}, button("pcs.firewallAllow"))]],
    ["setup.features", "setup.featuresText", () => FEATURES.filter(([, , , part]) => !part).slice(1).map(([, name, title]) => switchRow(name, title, { key: `setup.${title}` }))],
    ["setup.return", "setup.returnText", () => [element("p", { className: "digits", textContent: "Ctrl+Alt+Q", style: "font-size: 30px; letter-spacing: 0" })]]
  ];
  const [title, words, body] = steps[step];
  const last = step === steps.length - 1;
  openDialog(title, { text: words, wide: true, body: [box("list-rows", ...body()), hint(["setup.step", String(step + 1), String(steps.length)])], actions: [
    step ? button("ui.back", { onclick: () => openSetup(step - 1) }) : button("setup.skip", { onclick: closeDialog }),
    button(last ? "nav.pairing" : "ui.next", { primary: true, "data-first": "", onclick: () => { if (last) { closeDialog(); go("pairing"); } else openSetup(step + 1); } })
  ] });
}

document.addEventListener("keydown", event => {
  if (event.ctrlKey && !event.altKey && event.key.toLowerCase() === "k") {
    event.preventDefault();
    openPalette();
  }
  if (event.ctrlKey && event.altKey && event.code === "KeyQ") returnToPc();
});

start({
  name: "windows",
  pages: PAGES,
  places: [["app", "bar.place.app"], ["setup", "bar.place.setup"], ["pairing", "bar.place.pairing"], ["small", "bar.place.small"]],
  sizes: [["fill", "bar.size.fill"], ["large", "1300 × 820"], ["medium", "900 × 640"], ["small", "480 × 640"]],
  other: { file: "android.html", icon: "phone", label: "bar.toAndroid" },
  render: renderApp,
  onplace: place => { if (place === "setup") openSetup(0); if (place === "pairing") openPairing(); }
});
