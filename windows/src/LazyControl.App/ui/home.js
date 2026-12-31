"use strict";

const HOME_DEVICES = 5;
const HOME_EXCHANGES = 3;

const homeDevices = new Map();
const homeExchanges = new Map();

function drawHome() {
  if (!state) return;
  byId("home-start").hidden = state.devices.length > 0;
  byId("home-devices-card").hidden = state.devices.length === 0;
  drawRows(byId("home-devices"), homeDevices, state.devices.slice(0, HOME_DEVICES), buildHomeDevice, updateHomeDevice, "title");
  if (!files) return;
  const { on, receivers } = files;
  if (receivers.length === 0 && byId("home-drop").contains(document.activeElement)) byId("title").focus({ preventScroll: true });
  byId("home-drop").hidden = receivers.length === 0;
  byId("home-files-off").hidden = receivers.length > 0;
  byId("home-files-hint").textContent = text(on ? "files.noReceiver" : "home.filesOff");
  byId("home-receiver-row").hidden = receivers.length < 2;
  fillReceivers(byId("home-receiver"), receivers);
  byId("home-transfers").hidden = files.exchanges.length === 0;
  drawRows(byId("home-exchanges"), homeExchanges, files.exchanges.slice(0, HOME_EXCHANGES), data => buildExchange(data, "home-exchange", ""), updateExchange, "title");
}

function buildHomeDevice(device) {
  const { address } = device;
  const action = (name, onClick) => onceButton(`home-${address}-${name}`, "icon-only", onClick);
  const row = {
    title: element("h3"),
    state: element("p", { className: "hint" }),
    lock: action("lock", () => !row.data.locked && send("lock", { address })),
    ring: action("ring", () => send(row.data.ringing ? "stopRing" : "ring", { address })),
    wake: action("wake", () => !row.data.waking && send("wake", { address })),
    open: action("open", () => openDetail(address))
  };
  row.node = element("div", { className: "entry" }, element("span", { className: "icon" }, icon(symbolOf(device))),
    element("div", { className: "about" }, row.title, row.state),
    element("div", { className: "choices" }, row.wake, row.lock, row.ring, row.open));
  return row;
}

function updateHomeDevice(row, device) {
  const { address, name } = device;
  const pc = managed?.pcs.find(other => other.address === address);
  row.data = pc ?? {};
  row.node.classList.toggle("away", !device.connected);
  row.title.textContent = name;
  const battery = pc && pc.battery !== null ? text(pc.charging ? "manage.charging" : "manage.battery", pc.battery) : "";
  row.state.textContent = [device.state, device.joined?.line, battery, managedPcs.get(address)?.countdown.textContent].filter(Boolean).join(" · ");
  row.wake.hidden = !(pc?.canWake || pc?.waking);
  row.wake.ariaDisabled = String(Boolean(pc?.waking));
  relabel(row.wake, "wake", text(pc?.waking ? "manage.waking" : "manage.wake"), name);
  row.lock.hidden = !pc?.canLock;
  row.lock.ariaDisabled = String(Boolean(pc?.locked));
  relabel(row.lock, "lock", text(pc?.locked ? "manage.locked" : "manage.lock"), name);
  row.ring.hidden = !pc?.canRing;
  relabel(row.ring, pc?.ringing ? "stopRing" : "ring", text(pc?.ringing ? "manage.stopRing" : "manage.ring"), name);
  relabel(row.open, "right", text("ui.open"), name);
}
