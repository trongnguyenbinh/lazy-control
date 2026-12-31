"use strict";

const SLOT_SIZE = 34;
const SLOT_GAP = 4;
const PERMISSIONS = ["controlsThisPc", "receivesClipboard", "sendsClipboard", "receivesFiles", "sendsFiles", "managesThisPc",
  "sendsNotices", "receivesNotices", "repliesToNotices", "seesPlaying"];
const PERMISSION_GROUPS = [
  ["permission.control", ["controlsThisPc"]],
  ["permission.manage", ["managesThisPc"]],
  ["nav.clipboard", ["receivesClipboard", "sendsClipboard"]],
  ["nav.files", ["receivesFiles", "sendsFiles"]],
  ["nav.notifications", ["sendsNotices", "receivesNotices", "repliesToNotices"]],
  ["player.now", ["seesPlaying"]]
];
const NOTICE_PERMISSIONS = [[null, ["sendsNotices", "receivesNotices", "repliesToNotices", "seesPlaying"]]];
const READABLE = ["Allowed", "NotAsked"];
const CLIPBOARD_PERMISSIONS = [[null, ["receivesClipboard", "sendsClipboard"]]];

const WAYS = ["Automatic", "Bluetooth", "Network"];

let dragged = null;
let detailAddress = null;

const permissionsOf = device => device.approved && device.isPc ? PERMISSIONS : [];
const hasAddress = (device, address) => device.address === address || device.joined?.bluetooth.address === address;
const detailDevice = () => state.devices.find(device => hasAddress(device, detailAddress)) ?? state.devices[0];
const isDetailShown = address => page === "devices" && openTabs.devices === "detail" && detailDevice()?.address === address;

function openDetail(address) {
  detailAddress = address;
  drawDetail();
  go("devices", "detail");
}

function drawDevices() {
  byId("cable-disabled").hidden = !state.pcs.hasDisabledCable;
  const cable = state.pcs.hasDisabledCable ? `${text("cable.disabled")}. ${text("cable.disabledHint")}` : "";
  if (byId("cable-said").textContent !== cable) byId("cable-said").textContent = cable;
  byId("devices").replaceChildren(...state.devices.map(buildTile));
  drawDetail();
  const devices = state.devices.filter(device => permissionsOf(device).length > 0);
  byId("permissions").replaceChildren(buildPermissions("permission", PERMISSION_GROUPS, devices));
  byId("permissions").parentNode.hidden = devices.length === 0;
  byId("permissions-control").hidden = !devices.some(device => device.isPhone);
  byId("permissions-empty").hidden = devices.length > 0;
  byId("clipboard-permissions").replaceChildren(buildPermissions("clipboard", CLIPBOARD_PERMISSIONS, devices));
  byId("clipboard-permissions-card").hidden = devices.length === 0;
  byId("notices-permissions").replaceChildren(buildPermissions("notices", NOTICE_PERMISSIONS, devices));
  byId("notices-permissions-card").hidden = devices.length === 0;
}

function reasonAgainst(name) {
  const { access } = state.pcs.notices;
  if (name === "repliesToNotices") return text("tile.repliesToNoticesHint");
  return name === "receivesNotices" && !READABLE.includes(access) ? text(`notices.access.${access}`) : "";
}

function buildPermissions(prefix, groups, devices) {
  const head = element("tr", {}, element("th", { scope: "col" }, element("span", { className: "spoken", textContent: text("permission.what") })),
    ...devices.map(device => element("th", { scope: "col", textContent: device.name })));
  const rows = groups.flatMap(([title, names]) => [
    ...title ? [element("tr", {}, element("th", { className: "group-row", colSpan: devices.length + 1, scope: "colgroup", textContent: text(title) }))] : [],
    ...names.map(name => element("tr", {}, element("th", { scope: "row", textContent: text(`tile.${name}`) }),
      ...devices.map(device => element("td", {}, permissionCell(prefix, name, device)))))
  ]);
  return element("table", {}, element("thead", {}, head), element("tbody", {}, ...rows));
}

function permissionCell(prefix, name, device) {
  const input = checkbox(`${prefix}-${device.address}-${name}`, device[name], enabled => send(name, { address: device.address, enabled }));
  input.ariaLabel = `${text(`tile.${name}`)}: ${device.name}`;
  input.title = reasonAgainst(name);
  input.disabled = Boolean(input.title) && !device[name];
  return input;
}

function buildTile(device) {
  const { address, name } = device;
  const tile = element("article", { className: "tile", ariaLabel: name });
  tile.dataset.address = address;
  tile.classList.toggle("active", device.active || device.isControlling);
  tile.classList.toggle("away", !device.connected);
  tile.append(buildHead(device, device.approved));
  if (!device.approved) {
    tile.append(element("div", { className: "choices fill" }, approveButton(device, `${address}-approve`)));
    return tile;
  }
  tile.append(buildPlace(device, `${address}-place`));
  const actions = element("div", { className: "choices fill tile-actions" });
  if (bluetoothOf(device)) actions.append(calibrateButton(device, `${address}-calibrate`));
  if (device.isPhone) actions.append(controlButton(device, `${address}-control`), ...stopButtons(device, address));
  if (device.controlStopped) tile.append(stoppedHint());
  const open = button(`${address}-open`, "", "", () => openDetail(address));
  drawButton(open, "features", text("tile.more"), name);
  actions.append(open);
  tile.append(actions);
  return tile;
}

const bluetoothOf = device => device.joined?.bluetooth ?? (device.isPc ? null : device);
const calibrateButton = (device, id) => {
  const { address, connected } = bluetoothOf(device);
  return button(id, labelled("calibrate", text("tile.calibrate")), "", () => send("calibrate", { address }), !connected);
};
const controlButton = ({ address, name, connected, joined }, id) => {
  const node = button(id, "", "", () => send("control", { address }), !(joined?.isReachable ?? connected));
  drawButton(node, "mouse", text("tile.control"), name);
  return node;
};
const stoppedHint = () => element("p", { className: "hint", textContent: text("remote.stopped") });
const stopButtons = ({ address, name, mayBeStopped, controlStopped }, id) => {
  if (controlStopped) {
    const allow = button(`${id}-allow`, "", "primary", () => send("allowControl", { address }));
    drawButton(allow, "check", text("remote.allowAgain"), name);
    return [allow];
  }
  return mayBeStopped ? [button(`${id}-stop`, labelled("return", text("remote.stop", name)), "", () => send("stopControl", { address }))] : [];
};
const approveButton = ({ address, connected }, id) => button(id, text("tile.approve"), "primary", () => send("approve", { address }), !connected);

function buildHead(device, isMovable) {
  const head = element("div", { className: "head", draggable: isMovable },
    element("span", { className: "icon" }, icon(symbolOf(device))),
    element("div", { className: "about" }, element("h3", { textContent: device.name }),
      element("p", { className: "hint", textContent: device.state }),
      ...device.joined ? [element("p", { className: "hint", textContent: device.joined.line })] : []));
  if (!isMovable) return head;
  head.addEventListener("dragstart", event => {
    dragged = device.address;
    event.dataTransfer.effectAllowed = "move";
    event.dataTransfer.setData("text/plain", device.name);
  });
  head.addEventListener("dragend", () => {
    dragged = null;
    render();
  });
  return head;
}

function buildPlace(device, id) {
  const { address } = device;
  return choice(id, labelled("place", text("tile.place")), placeOptions(address), placeKey(device.monitor, device.edge), key => {
    if (!key) return send("unplace", { address });
    const [screen, edge] = key.split(":");
    send("place", { address, monitor: state.screens[Number(screen)].name, edge });
  });
}

function drawDetail() {
  const chosen = detailDevice();
  detailAddress = chosen?.address ?? null;
  byId("detail-picker").hidden = byId("detail").hidden = !chosen;
  byId("detail-empty").hidden = Boolean(chosen);
  byId("detail-picker").replaceChildren(...state.devices.map(device => {
    const node = element("button", { id: `pick-${device.address}`, type: "button", role: "radio" }, icon(symbolOf(device)), element("span", { textContent: device.name }));
    node.dataset.address = device.address;
    node.addEventListener("click", () => {
      detailAddress = device.address;
      drawDetail();
      drawManaged();
      byId(`pick-${device.address}`).focus();
    });
    return node;
  }));
  markChosen(byId("detail-picker"), "ariaChecked", node => node.dataset.address === chosen?.address);
  byId("detail").replaceChildren(...chosen ? buildDetail(chosen) : []);
}

function buildDetail(device) {
  const { address } = device;
  const about = element("article", { className: "tile", ariaLabel: device.name }, buildHead(device, false),
    element("p", { className: "hint", textContent: text(device.joined ? "joined.kind" : device.isPhone ? "devices.kind.phone" : device.isPc ? "devices.kind.pc" : "devices.kind.bluetooth") }));
  about.id = "detail-tile";
  about.classList.toggle("active", device.active || device.isControlling);
  about.classList.toggle("away", !device.connected);
  if (!device.approved) {
    about.append(element("div", { className: "choices fill" }, approveButton(device, "detail-approve")));
    return [about];
  }
  about.append(buildPlace(device, `detail-${address}-place`));
  if (bluetoothOf(device)) about.append(element("div", { className: "choices fill tile-actions" }, calibrateButton(device, `detail-${address}-calibrate`)));
  if (device.controlStopped) about.append(stoppedHint());
  if (device.isPhone) about.append(element("div", { className: "choices fill tile-actions" }, controlButton(device, `detail-${address}-control`), ...stopButtons(device, `detail-${address}`)));
  const names = permissionsOf(device);
  const remove = button(`${address}-revoke`, labelled("remove", text(device.isPhone ? "tile.unpairPhone" : device.isPc ? "tile.unpair" : "tile.revoke")), "danger", () => askRemove(device));
  return [
    element("div", { className: "stack" }, about, ...buildWays(device), ...device.isPhone ? [buildControlHint(device)] : []),
    element("div", { className: "stack" },
      ...names.length ? [listCard("devices.permissions", "permission.hint", names.map(name => permissionRow(device, name)))] : [],
      element("div", { className: "card" }, element("p", { className: "hint", textContent: removeText(device) }), element("div", { className: "choices" }, remove)))
  ];
}

function permissionRow(device, name) {
  const { address, isPhone } = device;
  const row = toggle(`${address}-${name}`, labelled(name, text(`tile.${name}`)), device[name], enabled => send(name, { address, enabled }));
  const reason = reasonAgainst(name);
  const words = reason || (name === "receivesNotices" ? text("tile.receivesNoticesHint") : isPhone && name === "controlsThisPc" ? text("remote.hint") : "");
  if (!words) return row;
  const hint = element("p", { id: `${address}-${name}-hint`, className: "hint", textContent: words });
  const input = row.querySelector("input");
  input.setAttribute("aria-describedby", hint.id);
  input.disabled = Boolean(reason) && !device[name];
  return element("div", { className: "noted" }, row, hint);
}

function buildWays(device) {
  const { address, joined, candidates } = device;
  if (!joined) return [...candidates.length ? [buildJoin(device)] : [], buildOptions(device, "tile.more", !device.isPc)];
  const way = choice(`${address}-way`, labelled("mouse", text("way.title")), WAYS.map(name => [name, text(`way.${name}`)]), joined.way,
    chosen => send("way", { address, way: chosen }));
  const separate = onceButton(`${address}-separate`, "", () => send("separate", { address }));
  drawButton(separate, "devices", text("joined.separate"), device.name);
  const hint = element("p", { id: `${address}-way-hint`, className: "hint", textContent: text("way.hint") });
  way.querySelector("select").setAttribute("aria-describedby", hint.id);
  return [
    element("div", { className: "card" }, element("h2", { textContent: text("joined.title") }), way, hint,
      element("p", { className: "hint", textContent: text("joined.hint", joined.bluetooth.name) }), element("div", { className: "choices" }, separate)),
    buildOptions(joined.bluetooth, "joined.bluetooth", true),
    buildOptions(device, "joined.network", false)
  ];
}

function buildJoin(device) {
  const { address, candidates } = device;
  const title = text("join.title");
  return element("div", { className: "card" }, element("h2", { textContent: title }), element("p", { className: "hint", textContent: text("join.hint") }),
    element("div", { className: "choices" }, ...candidates.map(other => {
      const node = button(`${address}-join-${other.address}`, "", "", () => askJoin(device, other));
      node.append(icon("phone"), element("span", { textContent: candidateName(other) }));
      node.ariaLabel = `${title} ${candidateName(other)}`;
      return node;
    })));
}

const candidateName = ({ name, detail }) => detail ? `${name} (${detail})` : name;

function askJoin({ address, name, isPhone }, other) {
  ask({
    title: text("join.ask", name, candidateName(other)), about: text("join.about", isPhone ? name : other.name), confirm: text("join.confirm"),
    action: "join", details: { address, with: other.address },
    isCurrent: () => state.devices.some(device => device.address === address && device.candidates.some(candidate => candidate.address === other.address))
  });
}

const removeText = ({ name, isPc, joined }) => [...joined ? [text("joined.removeHint", name, joined.bluetooth.name)] : [],
  text(isPc ? "devices.removeHint" : "devices.revokeHint")].join(" ");

function buildControlHint({ address, mouseOnly, joined }) {
  const pair = button(`${address}-bluetooth`, text("bluetooth.pair"), "", () => {
    showPage("pairing");
    byId("android-help").focus();
  });
  const hints = ["control.network", ...joined ? [] : [...mouseOnly ? ["message.PhoneMouseOnly"] : [], "bluetooth.hint"]];
  return element("div", { className: "card" }, element("h2", {}, labelled("mouse", text("permission.control"))),
    ...hints.map(name => element("p", { className: "hint", textContent: text(name) })), ...joined ? [] : [element("div", { className: "choices" }, pair)]);
}

function askRemove(device) {
  const { address, name, isPc, isPhone, joined } = device;
  ask({
    title: text(isPc ? "devices.removeAsk" : "devices.revokeAsk", name), about: removeText(device),
    confirm: text(isPhone ? "tile.unpairPhone" : isPc ? "tile.unpair" : "tile.revoke"),
    action: "revoke", details: { address }, isCurrent: () => state.devices.some(other => other.address === address && other.approved && other.joined?.bluetooth.address === joined?.bluetooth.address)
  });
}

const listCard = (title, description, rows) => element("div", { className: "card list" }, element("h2", { textContent: text(title) }),
  ...description ? [element("p", { className: "hint", textContent: text(description) })] : [], element("div", { className: "list-rows" }, ...rows));

function buildOptions(device, title, hasSwap) {
  const { address } = device;
  const card = listCard(title, null, [
    ...!hasSwap ? [] : [toggle(`${address}-swap`, labelled("swapCtrlCmd", text("tile.swapCtrlCmd")), device.swapCtrlCmd,
      enabled => send("swapCtrlCmd", { address, enabled }))],
    toggle(`${address}-reverse`, labelled("reverseScroll", text("tile.reverseScroll")), device.reverseScroll,
      enabled => send("reverseScroll", { address, enabled })),
    choice(`${address}-speed`, labelled("speed", text("tile.speed")),
      state.speeds.map(speed => [String(speed), speed.toLocaleString(state.language)]),
      String(device.speed), speed => send("speed", { address, speed: Number(speed) }))
  ]);
  card.firstChild.id = `${address}-options`;
  card.setAttribute("role", "group");
  card.setAttribute("aria-labelledby", card.firstChild.id);
  return card;
}

function placeKey(monitor, edge) {
  const index = state.screens.findIndex(screen => screen.name === monitor);
  return index < 0 || !edge ? "" : `${index}:${edge}`;
}

function placeOptions(address) {
  const isFree = (screen, edge) => !state.devices.some(device =>
    device.address !== address && device.monitor === screen.name && device.edge === edge);
  return [["", text("tile.unplaced")], ...state.screens.flatMap((screen, index) =>
    screen.edges.filter(edge => isFree(screen, edge)).map(edge => [`${index}:${edge}`, `${text("map.monitor", index + 1)}, ${text(`edge.${edge}`)}`]))];
}

function drawMap() {
  const map = byId("map");
  if (!isVisible(map)) return;
  const { screens, devices } = state;
  if (screens.length === 0) return map.replaceChildren();

  const left = Math.min(...screens.map(screen => screen.left));
  const top = Math.min(...screens.map(screen => screen.top));
  const width = Math.max(...screens.map(screen => screen.left + screen.width)) - left;
  const height = Math.max(...screens.map(screen => screen.top + screen.height)) - top;
  const margin = 2 * (SLOT_SIZE + 2 * SLOT_GAP);
  const scale = Math.min((map.clientWidth - margin) / width, (map.clientHeight - margin) / height);
  if (scale <= 0) return map.replaceChildren();
  const offsetX = (map.clientWidth - width * scale) / 2;
  const offsetY = (map.clientHeight - height * scale) / 2;

  map.replaceChildren(...screens.flatMap((screen, index) => {
    const area = {
      left: offsetX + (screen.left - left) * scale,
      top: offsetY + (screen.top - top) * scale,
      width: screen.width * scale,
      height: screen.height * scale
    };
    const monitor = element("div", { className: "monitor", textContent: text("map.monitor", index + 1) });
    return [placeAt(monitor, area), ...screen.edges.map(edge => placeAt(buildSlot(screen, edge,
      devices.find(device => device.monitor === screen.name && device.edge === edge)), slotArea(area, edge)))];
  }));
}

function slotArea(area, edge) {
  const step = SLOT_SIZE + SLOT_GAP;
  return {
    Left: { ...area, left: area.left - step, width: SLOT_SIZE },
    Right: { ...area, left: area.left + area.width + SLOT_GAP, width: SLOT_SIZE },
    Top: { ...area, top: area.top - step, height: SLOT_SIZE },
    Bottom: { ...area, top: area.top + area.height + SLOT_GAP, height: SLOT_SIZE }
  }[edge];
}

function buildSlot(screen, edge, device) {
  const slot = element("div", { className: "slot", textContent: device?.name ?? "" });
  slot.classList.toggle("side", edge === "Left" || edge === "Right");
  slot.classList.toggle("taken", Boolean(device));
  slot.addEventListener("dragover", event => {
    if (!dragged) return;
    event.preventDefault();
    slot.classList.add("over");
  });
  slot.addEventListener("dragleave", () => slot.classList.remove("over"));
  slot.addEventListener("drop", event => {
    event.preventDefault();
    if (dragged) send("place", { address: dragged, monitor: screen.name, edge });
  });
  return slot;
}

function placeAt(node, area) {
  for (const [side, value] of Object.entries(area)) node.style[side] = `${value}px`;
  return node;
}
