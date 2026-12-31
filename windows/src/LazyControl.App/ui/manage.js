"use strict";

const FULL_VOLUME = 100;
const VOLUME_KEYS = { ArrowLeft: -2, ArrowDown: -2, ArrowRight: 2, ArrowUp: 2 };
const VOLUME_SEND_MS = 100;
const HOLD_MS = 1000;
const SETTLE_MS = 500;

let sliding = null;
let asking = null;
let isStale = false;
const managedPcs = new Map();

const shown = (row, name) => row.held[name]?.value ?? row.data[name];
const manageButton = (address, name, onClick) => onceButton(`${address}-${name}`, "", onClick);

function drawManaged() {
  if (!state || !managed) return;
  syncSwitches();
  const addresses = new Set(managed.pcs.map(pc => pc.address));
  for (const [address, row] of managedPcs) {
    if (addresses.has(address)) continue;
    leave(row.node, address);
    row.node.remove();
    managedPcs.delete(address);
  }
  for (const pc of managed.pcs) {
    const tile = [...byId("devices").children].find(node => node.dataset.address === pc.address);
    const place = isDetailShown(pc.address) ? byId("detail-tile") : tile;
    if (!place) continue;
    if (!managedPcs.has(pc.address)) managedPcs.set(pc.address, buildManaged(pc));
    const row = managedPcs.get(pc.address);
    if (row.node.parentNode !== place) place.insertBefore(row.node, place.querySelector(":scope > .tile-actions"));
    updateManaged(row, pc);
  }
  closeStale();
  drawCountdowns();
  drawHome();
}

function focusNear(address, opener = "") {
  [opener, `${address}-place`, `${address}-open`, `detail-${address}-place`, `pick-${address}`, "title"].map(byId).find(isVisible).focus({ preventScroll: true });
}

function leave(node, address) {
  if (node.contains(document.activeElement)) focusNear(address);
}

function buildManaged({ address }) {
  const row = {
    data: {},
    held: {},
    sentAt: -Infinity,
    battery: element("p", { className: "hint" }),
    hint: element("p", { className: "hint" }),
    label: element("span"),
    level: element("span"),
    slider: element("input", { id: `${address}-volume`, type: "range", min: 0, max: FULL_VOLUME, step: 1 }),
    mute: button(`${address}-mute`, "", "", () => {
      const isMuted = !shown(row, "muted");
      hold(row, "muted", isMuted);
      send(isMuted ? "mute" : "unmute", { address });
    })
  };
  const change = () => {
    hold(row, "volume", row.slider.valueAsNumber);
    sendVolume(row);
  };
  row.slider.addEventListener("input", change);
  row.slider.addEventListener("pointerdown", event => {
    if (event.button !== 0) return;
    sliding = row;
    hold(row, "volume", row.slider.valueAsNumber);
  });
  row.slider.addEventListener("keydown", event => {
    const step = VOLUME_KEYS[event.key];
    if (!step || event.ctrlKey || event.altKey || event.shiftKey || event.metaKey) return;
    event.preventDefault();
    row.slider.valueAsNumber = Math.min(FULL_VOLUME, Math.max(0, row.slider.valueAsNumber + step));
    change();
  });
  row.lock = manageButton(address, "lock", () => !row.data.locked && send("lock", { address }));
  row.sleep = manageButton(address, "sleep", () => send("sleep", { address }));
  row.ring = manageButton(address, "ring", () => send(row.data.ringing ? "stopRing" : "ring", { address }));
  row.mute.addEventListener("keydown", event => event.repeat && event.preventDefault());
  row.sound = element("div", {},
    element("div", { className: "row" }, element("span", { className: "label" }, icon("volume"), row.label), row.level),
    element("div", { className: "volume" }, row.slider, row.mute));
  row.actions = element("div", { className: "choices fill" }, row.lock, row.sleep, row.ring);
  row.restart = manageButton(address, "restart", () => askPower(row, "restart"));
  row.shutDown = manageButton(address, "shutDown", () => askPower(row, "shutDown"));
  row.restart.classList.add("danger");
  row.shutDown.classList.add("danger");
  row.powerTitle = element("h3");
  row.power = element("div", { className: "stack" }, row.powerTitle, element("div", { className: "choices fill" }, row.restart, row.shutDown));
  row.countdown = element("p", { className: "hint", ariaLive: "polite" });
  row.cancel = manageButton(address, "cancel", () => send("cancel", { address }));
  row.wake = manageButton(address, "wake", () => !row.data.waking && send("wake", { address }));
  row.wakeHint = element("p", { className: "hint", ariaLive: "polite" });
  row.node = element("div", { className: "manage stack" }, row.wake, row.wakeHint, row.battery, row.hint, row.sound, row.actions, row.countdown, row.cancel, row.power);
  return row;
}

function showIf(node, isShown, address) {
  if (!isShown) leave(node, address);
  node.hidden = !isShown;
}

function updateManaged(row, data) {
  const news = ["volume", "muted"].filter(name => data[name] !== row.data[name]);
  row.data = data;
  for (const name of news.filter(name => row.held[name])) {
    row.held[name].isNews = true;
    if (row.held[name].until <= performance.now()) release(row, name);
  }
  row.battery.hidden = data.battery === null;
  row.battery.textContent = text(data.charging ? "manage.charging" : "manage.battery", data.battery);
  row.hint.hidden = data.hint === null;
  row.hint.textContent = data.hint === null ? "" : text(data.hint);
  row.label.textContent = text("manage.volume");
  row.slider.ariaLabel = `${text("manage.volume")}: ${data.name}`;
  showIf(row.sound, data.volume !== null, data.address);
  drawSound(row);
  showIf(row.actions, data.allowed, data.address);
  showIf(row.lock, data.canLock, data.address);
  showIf(row.sleep, data.canSleep, data.address);
  showIf(row.ring, data.canRing, data.address);
  drawButton(row.lock, "lock", text(data.locked ? "manage.locked" : "manage.lock"), data.name);
  row.lock.ariaDisabled = data.locked;
  drawButton(row.sleep, "sleep", text("manage.sleep"), data.name);
  drawButton(row.ring, data.ringing ? "stopRing" : "ring", text(data.ringing ? "manage.stopRing" : "manage.ring"), data.name);
  row.powerTitle.textContent = text("manage.power");
  drawButton(row.restart, "restart", text("manage.restart"), data.name);
  drawButton(row.shutDown, "shutDown", text("manage.shutDown"), data.name);
  drawButton(row.cancel, "cancel", text("manage.cancel"), data.name);
  drawCountdown(row, data);
  drawWake(row, data);
}

function drawWake(row, { address, name, canWake, waking }) {
  showIf(row.wake, canWake || waking, address);
  drawButton(row.wake, "wake", text(waking ? "manage.waking" : "manage.wake"), name);
  row.wake.ariaDisabled = waking;
  row.wakeHint.hidden = row.wake.hidden;
  const line = text(waking ? "manage.wakingHint" : "manage.wakeHint");
  if (row.wakeHint.textContent !== line) row.wakeHint.textContent = line;
}

function drawCountdown(row, { address, canPower, countdown, ownCountdown }) {
  const kind = ownCountdown ?? countdown;
  row.isOwn = ownCountdown !== null || (row.isOwn && countdown !== null);
  const line = kind === null ? "" : [text(`manage.countdown.${kind}`), row.isOwn ? "" : text("manage.countdown.other")].filter(Boolean).join(" ");
  if (row.countdown.textContent !== line) row.countdown.textContent = line;
  const focused = document.activeElement;
  row.mayPower = canPower && kind === null;
  const isPowerShown = row.mayPower && isDetailShown(address);
  const next = !isPowerShown && row.power.contains(focused) ? row.cancel : ownCountdown === null && focused === row.cancel ? byId("title") : null;
  row.cancel.hidden = ownCountdown === null;
  row.power.hidden = !isPowerShown;
  if (next) isVisible(next) ? next.focus({ preventScroll: true }) : focusNear(address);
}

function askPower(row, action) {
  const { address, name } = row.data;
  ask({
    title: text(`power.${action}`, name), about: text(`power.${action}Text`), confirm: text(`manage.${action}`),
    action, details: { address }, isCurrent: () => managedPcs.get(address)?.mayPower === true
  });
}

function ask(question) {
  asking = { ...question, opener: document.activeElement?.id };
  byId("ask-title").textContent = question.title;
  byId("ask-text").textContent = question.about;
  byId("ask-confirm").textContent = question.confirm;
  byId("ask").showModal();
  byId("ask-cancel").focus();
}

function closeStale() {
  if (asking && !asking.isCurrent()) byId("ask").close();
}

function drawCountdowns() {
  const rows = [...managedPcs.values()].filter(row => row.countdown.textContent && !isVisible(row.node));
  const line = rows.map(row => `${row.data.name}: ${row.countdown.textContent}`).join(" ");
  byId("countdowns").classList.toggle("spoken", !line || page === "home");
  if (byId("countdowns").textContent !== line) byId("countdowns").textContent = line;
}

function drawSound(row) {
  if (row.data.volume === null) return;
  const level = text("manage.level", shown(row, "volume"));
  if (row.slider.valueAsNumber !== shown(row, "volume")) row.slider.valueAsNumber = shown(row, "volume");
  row.slider.ariaValueText = level;
  row.level.textContent = level;
  const isMuted = shown(row, "muted");
  drawButton(row.mute, isMuted ? "muted" : "volume", text(isMuted ? "manage.unmute" : "manage.mute"), row.data.name);
}

function hold(row, name, value, isNews = false) {
  clearTimeout(row.held[name]?.timer);
  const held = { value, isNews, until: performance.now() + HOLD_MS };
  held.timer = setTimeout(() => {
    if (held.isNews) release(row, name);
    else held.timer = setTimeout(release, SETTLE_MS, row, name);
  }, HOLD_MS);
  row.held[name] = held;
  drawSound(row);
}

function release(row, name) {
  if (sliding === row && name === "volume") return;
  clearTimeout(row.held[name]?.timer);
  delete row.held[name];
  drawSound(row);
}

function sendVolume(row) {
  row.wanted = row.slider.valueAsNumber;
  if (row.sending) return;
  row.sending = setTimeout(() => {
    row.sending = 0;
    row.sentAt = performance.now();
    send("volume", { address: row.data.address, value: row.wanted });
  }, Math.max(0, row.sentAt + VOLUME_SEND_MS - performance.now()));
}

function endSliding() {
  if (!sliding) return;
  const row = sliding;
  sliding = null;
  if (row.held.volume) hold(row, "volume", row.held.volume.value, row.held.volume.isNews);
  if (isStale) setTimeout(render);
}
