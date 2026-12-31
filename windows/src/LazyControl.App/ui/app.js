"use strict";

const CALIBRATION_CLOSED = 0;
const SAME_LOCK_MS = 1000;
const ZOOM_ACTIONS = { "+": "zoomIn", "=": "zoomIn", "-": "zoomOut", "0": "zoomReset" };
let pairingDigits = null;
let isSameLocked = false;
let sameTimer = 0;

function render() {
  if (!state || dragged) return;
  isStale = sliding !== null;
  if (isStale) return;
  const focused = document.activeElement?.id;
  const focusedTile = document.activeElement?.closest("#devices .tile")?.dataset.address;
  const wasInDetail = byId("devices-detail").contains(document.activeElement);
  drawReturn();
  translatePage();
  syncSwitches();
  byId("crossing-key").value = state.mouse.crossingKey;
  folded = new Set(state.foldedGroups);
  drawFolds();
  byId("status").textContent = state.status;
  byId("status").classList.toggle("active", state.isBusy);
  byId("return").classList.toggle("primary", state.isBusy);
  byId("notice").textContent = state.notice ?? "";
  byId("notice").hidden = !state.notice;
  drawPcs(state.pcs);
  drawDevices();
  drawFiles();
  drawShare();
  drawKept();
  drawActivity();
  drawNotices();
  drawPhotos();
  drawManaged();
  drawAutomations();
  drawHome();
  drawMap();
  closeStale();
  if (!focused && focusedTile === undefined && !wasInDetail || document.activeElement !== document.body) return;
  const choices = [byId(focused), ...[...byId("devices").children].find(tile => tile.dataset.address === focusedTile)?.querySelectorAll("select, button") ?? [],
    ...wasInDetail ? [byId("detail-picker").querySelector("[tabindex='0']")] : [], byId("title")];
  choices.find(isVisible)?.focus({ preventScroll: true });
}

function drawReturn() {
  byId("return").ariaLabel = state.return.label;
  byId("return-text").textContent = state.return.short;
  byId("return-key").hidden = !state.return.hasKey;
}

function endControl() {
  const address = state.return.stopAddress;
  if (address) send("stopControl", { address });
  else send("returnLocal");
}

function drawPcs({ on, ownAddress, pairing, question, nearby }) {
  byId("pcs").hidden = !on;
  byId("nearby-empty").hidden = nearby.length > 0;
  byId("nearby").replaceChildren(...nearby.map(({ address, name, isPhone }) => element("div", { className: "row" },
    element("span", { className: "label" }, icon(isPhone ? "phone" : "pc"), name),
    button(`${address}-pair`, text(pairing ? "pcs.pairing" : "pcs.pair"), "", () => send("pair", { address }), pairing))));
  for (const node of byId("nearby").querySelectorAll("button")) node.ariaLabel = `${node.textContent}: ${node.parentNode.firstChild.textContent}`;
  byId("pair-start").disabled = pairing;
  byId("own-address").textContent = ownAddress ? text("pcs.ownAddress", ownAddress) : "";
  byId("network-address").textContent = ownAddress ?? "";
  byId("network-address-row").hidden = !on || !ownAddress;

  const dialog = byId("pairing");
  if (!question) {
    pairingDigits = null;
    return dialog.open && dialog.close();
  }
  const isNew = question.digits !== pairingDigits;
  if (isNew) lockSame(question.digits);
  byId("pairing-title").textContent = text("pairing.title", question.name);
  byId("pairing-digits").textContent = question.digits;
  byId("pairing-text").textContent = text(question.answered ? "pairing.waiting" : "pairing.check");
  byId("pairing-same").disabled = question.answered || isSameLocked;
  if (!dialog.open) dialog.showModal();
  else if (!question.answered && !isNew) return;
  byId("pairing-cancel").focus();
}

function lockSame(digits) {
  pairingDigits = digits;
  isSameLocked = true;
  clearTimeout(sameTimer);
  sameTimer = setTimeout(() => {
    isSameLocked = false;
    byId("pairing-same").disabled = state.pcs.question?.answered ?? true;
  }, SAME_LOCK_MS);
}

function showCalibration({ step, name }) {
  const dialog = byId("calibration");
  if (step === CALIBRATION_CLOSED) return dialog.close();
  byId("calibration-title").textContent = text("calibration.title", name);
  byId("calibration-text").textContent = text(`calibration.step${step}`);
  if (!dialog.open) dialog.showModal();
  byId("calibration-hit").focus();
}

window.chrome.webview.addEventListener("message", ({ data }) => {
  if (data.type === "calibration") return showCalibration(data);
  if (data.type === "showFiles") {
    if (byId("palette").open) byId("palette").close();
    showPage("files", "send");
    if (files.waiting) byId("waiting-send").focus();
    return;
  }
  if (data.type === "files") {
    files = data;
    return drawFiles();
  }
  if (data.type === "share") return showShare(data);
  if (data.type.startsWith("clipboard")) {
    if (!LISTS_CLIPBOARD.includes(page)) return;
    if (data.type === "clipboardPreview") return showPreview(data);
    if (data.type === "clipboardDone") return sayDone(data.done);
    clipboard = data;
    return drawKept();
  }
  if (data.type.startsWith("activity")) return showActivity(data);
  if (data.type.startsWith("notice") || data.type === "showNotice") return showNotices(data);
  if (data.type === "photos") return showPhotos(data);
  if (data.type === "automationAdded") return sayAdded(data.isAdded);
  if (data.type === "managed") {
    managed = data;
    return drawManaged();
  }
  const known = new Set(state?.devices.map(device => device.address));
  const waiting = new Set(state?.devices.filter(device => !device.approved).map(device => device.address));
  const added = page === "pairing" ? data.devices.find(device => (device.isPc || !device.approved) && !known.has(device.address)) : null;
  const allowed = page === "devices" ? data.devices.find(device => device.approved && waiting.has(device.address)) : null;
  const news = added ?? allowed;
  state = data;
  if (news && permissionsOf(news).length) openDetail(news.address);
  else if (added) go("devices", "map");
  render();
});
for (const node of document.querySelectorAll("[data-action]"))
  node.addEventListener("click", () => send(node.dataset.action));
for (const node of document.querySelectorAll("[data-send]"))
  node.addEventListener("click", () => send(node.dataset.send));
for (const node of document.querySelectorAll("[data-go]"))
  node.addEventListener("click", () => go(node.dataset.go, node.dataset.goTab));
for (const node of document.querySelectorAll("[data-switch]"))
  node.addEventListener("change", () => send(node.dataset.switch, { enabled: node.checked }));
byId("keep-clipboard").addEventListener("change", () => {
  byId("kept-search").value = "";
  send("searchClipboard", { search: "" });
});
byId("kept-search").addEventListener("input", event => send("searchClipboard", { search: event.target.value }));
byId("kept-clear").addEventListener("click", () => {
  if (!clipboard?.hasEntries) return;
  const id = clipboard.newest;
  ask({
    title: text("clipboard.clearAsk"), about: text("clipboard.clearText"), confirm: text("clipboard.clear"),
    action: "clearClipboard", details: { id }, isCurrent: () => clipboard?.newest === id
  });
});
for (const name of ["pointerup", "pointercancel", "lostpointercapture", "blur"]) window.addEventListener(name, endSliding);
window.addEventListener("pointermove", event => event.buttons & 1 || endSliding());
for (const prefix of ["", "home-"]) {
  byId(`${prefix}choose-files`).addEventListener("click", () => send("chooseFiles", { address: byId(`${prefix}receiver`).value }));
  byId(`${prefix}choose-folders`).addEventListener("click", () => send("chooseFolders", { address: byId(`${prefix}receiver`).value }));
}
byId("shelve-files").addEventListener("click", () => send("chooseFiles"));
byId("shelve-folders").addEventListener("click", () => send("chooseFolders"));
byId("waiting-send").addEventListener("click", () => send("sendWaiting", { address: byId("waiting-receiver").value }));
byId("waiting-cancel").addEventListener("click", () => send("dropWaiting"));
document.addEventListener("dragover", event => {
  if (!event.dataTransfer.types.includes("Files")) return;
  event.preventDefault();
  const target = dropTarget(event);
  event.dataTransfer.dropEffect = target ? "copy" : "none";
  markDrop(target);
});
document.addEventListener("dragleave", event => event.relatedTarget ?? markDrop(null));
document.addEventListener("drop", event => {
  markDrop(null);
  if (!event.dataTransfer.types.includes("Files")) return;
  event.preventDefault();
  const target = dropTarget(event);
  if (!target) return;
  const address = target.id === "drop" ? byId("receiver").value : target.id === "home-drop" ? byId("home-receiver").value : null;
  window.chrome.webview.postMessageWithAdditionalObjects({ action: "sendFiles", address }, event.dataTransfer.files);
});
byId("pair-form").addEventListener("submit", event => {
  event.preventDefault();
  send("pair", { host: byId("pair-host").value });
});
byId("pairing-same").addEventListener("keydown", event => event.repeat && event.preventDefault());
byId("pairing-same").addEventListener("click", () => send("pairSame", { digits: pairingDigits }));
byId("pairing-cancel").addEventListener("click", () => send("pairCancel"));
byId("pairing").addEventListener("cancel", event => {
  event.preventDefault();
  send("pairCancel");
});
for (const id of ["ask-cancel", "ask-confirm"]) byId(id).addEventListener("keydown", event => event.repeat && event.preventDefault());
byId("ask-cancel").addEventListener("click", event => event.detail > 1 || byId("ask").close());
byId("ask-confirm").addEventListener("click", event => {
  if (!asking || event.detail > 1) return;
  send(asking.action, asking.details);
  byId("ask").close();
});
byId("ask").addEventListener("close", () => {
  if (asking && !isVisible(document.activeElement)) focusNear(asking.details.address, asking.opener);
  asking = null;
});
byId("crossing-key").addEventListener("change", event => send("crossingKey", { key: event.target.value }));
byId("language").addEventListener("change", event => send("language", { language: event.target.value }));
byId("calibration-hit").addEventListener("keydown", event => event.repeat && event.preventDefault());
byId("calibration-hit").addEventListener("click", () => send("hit"));
byId("calibration-cancel").addEventListener("click", () => send("cancelCalibration"));
byId("calibration").addEventListener("cancel", event => {
  event.preventDefault();
  send("cancelCalibration");
});
byId("calibration").addEventListener("close", () => send("cancelCalibration"));
byId("return").addEventListener("click", endControl);
byId("search-open").addEventListener("click", openSearch);
byId("palette-input").addEventListener("input", findCommands);
byId("palette-input").addEventListener("keydown", searchByKey);
byId("detail-picker").addEventListener("keydown", event => moveByArrows(byId("detail-picker"), event));
document.addEventListener("keydown", event => {
  if (event.ctrlKey && !event.altKey && !event.shiftKey && event.key.toLowerCase() === "k") {
    event.preventDefault();
    openSearch();
  }
});
document.addEventListener("keydown", event => {
  const action = event.ctrlKey && !event.altKey && ZOOM_ACTIONS[event.key];
  if (!action) return;
  event.preventDefault();
  send(action);
});
new ResizeObserver(() => state && !dragged && drawMap()).observe(byId("map"));
buildMenu();
buildTabs();
buildThemes();
showPage(page);
send("ready");
