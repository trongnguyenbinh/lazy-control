"use strict";

const exchanges = new Map();
const shelved = new Map();

const nameOf = ({ name, count }) => count > 1 ? `${name} ${text("files.others", (count - 1).toLocaleString(state.language))}` : name;

function drawFiles() {
  if (!state || !files) return;
  const { on, folder, receivers } = files;
  syncSwitches();
  byId("files-hint").hidden = on && receivers.length > 0;
  byId("files-hint").textContent = text(on ? "files.noReceiver" : "files.off");
  byId("drop").hidden = receivers.length === 0;
  byId("receiver-row").hidden = receivers.length < 2;
  fillReceivers(byId("receiver"), receivers);
  const running = files.exchanges.filter(exchange => !exchange.isEnded).length;
  byId("files-count").hidden = running === 0;
  byId("files-count").textContent = running;
  byId("files-running").textContent = running ? text("nav.running", running.toLocaleString(state.language)) : "";
  fillReceivers(byId("waiting-receiver"), receivers);
  if (!files.waiting && byId("waiting").contains(document.activeElement)) byId("folder-open").focus({ preventScroll: true });
  byId("waiting").hidden = !files.waiting;
  if (files.waiting) byId("waiting-title").textContent = text("files.waiting", nameOf(files.waiting));
  byId("shelf").hidden = !on;
  drawRows(byId("shelved"), shelved, files.shelf, buildShelved, updateShelved, "folder-open");
  byId("folder").textContent = folder;
  byId("exchanges-empty").hidden = files.exchanges.length > 0;
  drawRows(byId("exchanges"), exchanges, files.exchanges, data => buildExchange(data, "exchange", "card"), updateExchange, "folder-open");
  drawHome();
}

function fillReceivers(select, receivers) {
  const chosen = select.value;
  if ([...select.options].map(option => option.value + option.text).join() !== receivers.map(pc => pc.address + pc.name).join())
    select.replaceChildren(...receivers.map(pc => new Option(pc.name, pc.address)));
  select.value = receivers.some(pc => pc.address === chosen) ? chosen : receivers[0]?.address ?? "";
}

function dropTarget(event) {
  if (!files?.on || byId("page-home").hidden && byId("files-send").offsetParent === null) return null;
  if (page === "home") return files.receivers.length ? byId("home-drop") : null;
  const card = event.target.closest?.(".drop") ?? (files.receivers.length ? byId("drop") : byId("shelf"));
  return card.hidden ? null : card;
}

function markDrop(target) {
  for (const card of document.querySelectorAll(".drop")) card.classList.toggle("over", card === target);
}

function buildShelved({ number, pcName }) {
  const row = {
    title: element("h3"),
    state: element("p", { className: "hint" }),
    get: button(`shelved-${number}-get`, "", "icon-only", () => send("fetchFiles", { number })),
    end: button(`shelved-${number}-end`, "", "icon-only", () => send("unshelveFiles", { number }))
  };
  row.node = element("article", { className: "entry" },
    element("span", { className: "icon soft" }, icon(pcName === null ? "outgoing" : "incoming")),
    element("div", { className: "about" }, row.title, row.state),
    element("div", { className: "choices" }, row.get, row.end));
  return row;
}

function updateShelved(row, data) {
  const name = nameOf(data);
  row.title.textContent = name;
  row.state.textContent = data.pcName === null ? text("files.shelvedHere") : text("files.from", data.pcName);
  relabel(row.get, "fetch", text("files.get"), name);
  relabel(row.end, "remove", text(data.pcName === null ? "files.unshelve" : "files.remove"), name);
  row.get.hidden = data.pcName === null;
  row.get.ariaDisabled = data.isFetching;
}

function buildExchange({ number, isIncoming }, prefix, className) {
  const row = {
    title: element("h3"),
    state: element("p", { className: "hint" }),
    problem: element("p", { className: "hint" }),
    bar: element("progress", { max: 1 }),
    pause: button(`${prefix}-${number}-pause`, "", "icon-only", () => send("pauseFiles", { number, enabled: !row.data.pausedHere })),
    end: button(`${prefix}-${number}-end`, "", "icon-only", () => send(row.data.isEnded ? "removeFiles" : "cancelFiles", { number })),
    open: button(`${prefix}-${number}-open`, "", "icon-only", () => send("openFolder", { number }))
  };
  row.node = element("article", { className: `entry ${className}` },
    element("span", { className: "icon" }, icon(isIncoming ? "incoming" : "outgoing")),
    element("div", { className: "about" }, row.title, row.state, row.bar, row.problem),
    element("div", { className: "choices" }, row.open, row.pause, row.end));
  return row;
}

function updateExchange(row, data) {
  row.data = data;
  const name = nameOf(data);
  const pc = text(data.isIncoming ? "files.from" : "files.to", data.pcName);
  const size = data.totalBytes === 0 ? "" : data.isEnded ? formatSize(data.totalBytes) : `${formatSize(data.doneBytes)} / ${formatSize(data.totalBytes)}`;
  row.title.textContent = name;
  row.state.textContent = [pc, text(`files.state.${data.state}`), size].filter(Boolean).join(" · ");
  row.problem.textContent = [
    data.problem ? text(`files.problem.${data.problem}`) : data.state === "Failed" ? text("files.seeOther") : "",
    data.missing.length ? text("files.missing", data.missing.join(", ") + (data.missingCount > data.missing.length ? ` ${text("files.others", data.missingCount - data.missing.length)}` : "")) : "",
    data.leftOut ? text("files.leftOut", data.leftOut.toLocaleString(state.language)) : ""
  ].filter(Boolean).join(" ");
  row.problem.hidden = !row.problem.textContent;
  row.bar.hidden = data.isEnded || data.totalBytes === 0;
  row.bar.value = data.totalBytes ? data.doneBytes / data.totalBytes : 0;
  row.bar.ariaLabel = name;
  row.node.classList.toggle("away", data.isEnded);
  relabel(row.open, "open", text("files.open"), name);
  relabel(row.pause, data.pausedHere ? "resume" : "pause", text(data.pausedHere ? "files.resume" : "files.pause"), name);
  relabel(row.end, data.isEnded ? "remove" : "cancel", text(data.isEnded ? "files.remove" : "files.cancel"), name);
  row.open.hidden = !data.hasFolder;
  if (data.isEnded && document.activeElement === row.pause) row.end.focus({ preventScroll: true });
  row.pause.hidden = data.isEnded || !data.canPause;
}
