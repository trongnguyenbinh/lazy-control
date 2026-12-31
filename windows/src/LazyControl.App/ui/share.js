"use strict";

const QUIET_ZONE = 4;

let share = null;
let wasShared = false;

function showShare(data) {
  const isNew = data.isActive && !share?.isActive;
  const hasStopped = !data.isActive && share?.isActive;
  const hadFocus = byId("files-qr").contains(document.activeElement);
  wasShared = hasStopped || wasShared && !data.isActive;
  if (isNew && data.textLength !== null) byId("share-text").value = "";
  share = data;
  drawShare();
  if (hadFocus && !isVisible(document.activeElement)) byId(data.isActive ? "share-title" : "share-files").focus({ preventScroll: true });
}

function announce(node, words) {
  if (node.textContent !== words) node.textContent = words;
}

function drawShare() {
  if (!state || !share) return;
  const { isActive, files: names, leftOut, textLength, link, code, address, networks, endsAt, running, finished, hasExpired, problem } = share;
  const count = number => number.toLocaleString(state.language);
  byId("share-make").hidden = isActive;
  byId("share-now").hidden = !isActive;
  byId("share-link").hidden = byId("share-firewall").hidden = !link;
  announce(byId("share-note"), isActive ? link ? "" : text("share.finishing") : hasExpired ? text("share.expired") : wasShared ? text("share.stopped") : "");
  announce(byId("share-problem"), problem ? text(problem.key, problem.limit === null ? "" : count(problem.limit)) : "");
  drawCode(byId("share-code"), code);
  byId("share-address").textContent = link ?? "";
  byId("share-network-row").hidden = networks.length < 2;
  const networkList = byId("share-network");
  if ([...networkList.options].map(option => option.value).join() !== networks.map(network => network.address).join())
    networkList.replaceChildren(...networks.map(network => new Option(`${network.name}: ${network.address}`, network.address)));
  networkList.value = address ?? "";
  byId("share-names").replaceChildren(...textLength === null
    ? names.map(({ name, size }) => element("li", {}, element("bdi", { textContent: name }), ` (${formatSize(size)})`))
    : [element("li", { textContent: text("share.textLength", count(textLength)) })]);
  byId("share-left-out").textContent = leftOut ? text("share.leftOut", count(leftOut)) : "";
  byId("share-ends").textContent = link ? text("share.endsAt", new Intl.DateTimeFormat(state.language, { timeStyle: "short" }).format(new Date(endsAt))) : "";
  byId("share-downloads").textContent = [running ? text("share.running", count(running)) : "", finished ? text("share.finished", count(finished)) : ""].filter(Boolean).join(" · ");
}

function drawCode(svg, rows) {
  const size = rows.length + 2 * QUIET_ZONE;
  svg.setAttribute("viewBox", `${-QUIET_ZONE} ${-QUIET_ZONE} ${size} ${size}`);
  svg.firstElementChild.setAttribute("d", rows.flatMap((row, y) => [...row].map((dark, x) => dark === "1" ? `M${x} ${y}h1v1h-1z` : "")).join(""));
}

byId("share-files").addEventListener("click", () => send("shareFiles"));
byId("share-form").addEventListener("submit", event => {
  event.preventDefault();
  if (share) send("shareText", { text: byId("share-text").value.slice(0, share.maxText + 1) });
});
byId("share-network").addEventListener("change", event => send("chooseNetwork", { address: event.target.value }));
byId("share-stop").addEventListener("click", () => send("stopSharing"));
