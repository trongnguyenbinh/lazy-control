"use strict";

const LISTS_NOTICES = ["home", "notifications"];
const VIEW_RULES = ["Show", "ListOnly", "Hide"];
const OWN_RULES = ["Send", "Hide"];
const SEEK_HOLD_MS = 5000;
const SEEK_SEND_MS = 300;
const TICK_MS = 1000;
const NORMAL_SPEED = 100;

let notices = null;
let replying = null;
const pictures = new Map();
const noticeRows = new Map();
const appRows = new Map();
const ownAppRows = new Map();
const playerRows = new Map();

const pictureKey = (address, name) => `${address}/${name}`;
const noticeOf = (address, id) => notices?.entries.find(entry => entry.address === address && entry.id === id);

function forgetNotices() {
  notices = null;
  pictures.clear();
  for (const rows of [noticeRows, appRows, ownAppRows, playerRows]) {
    for (const row of rows.values()) clearTimeout(row.sending);
    rows.clear();
  }
  for (const id of ["notices", "notices-apps", "notices-own", "home-players"]) byId(id).replaceChildren();
}

function showNotices(data) {
  if (data.type === "noticeReplied") return finishReply(data);
  if (data.type === "showNotice") return showNotice(data);
  if (!LISTS_NOTICES.includes(page)) return;
  if (data.type === "noticePicture") pictures.set(pictureKey(data.address, data.name), data.data);
  else {
    notices = data;
    for (const player of notices.players) player.arrivedAt = performance.now();
  }
  drawNotices();
}

function showNotice({ address, id }) {
  if (byId("palette").open) byId("palette").close();
  go("notifications", "recent");
  if (!document.querySelector("dialog[open]")) replying = { address, id, isWanted: true };
  openWantedReply();
}

function openWantedReply() {
  if (!replying?.isWanted || !notices || document.querySelector("dialog[open]")) return;
  const entry = noticeOf(replying.address, replying.id);
  replying = null;
  if (entry?.reply && entry.isCurrent) openReply(entry);
}

function drawNotices() {
  if (!state) return;
  drawAccess();
  if (!notices) return;
  const { entries, players, ownApps, apps, isDamaged } = notices;
  closeStale();
  byId("notices-clear").ariaDisabled = String(entries.length === 0);
  byId("notices-empty").hidden = entries.length > 0;
  byId("notices").hidden = entries.length === 0;
  drawRows(byId("notices"), noticeRows, entries, buildNotice, updateNotice, "title");
  drawApps("notices-apps", appRows, apps, VIEW_RULES, app => app.rule, (app, rule) => send("ruleApp", { app, rule }));
  drawApps("notices-own", ownAppRows, ownApps, OWN_RULES, app => app.isHidden ? "Hide" : "Send", (app, rule) => send("hideApp", { app, enabled: rule === "Hide" }));
  byId("notices-damaged").hidden = !isDamaged;
  if (page === "home") drawRows(byId("home-players"), playerRows, players, buildPlayer, updatePlayer, "title");
  openWantedReply();
  checkReply();
}

function drawAccess() {
  const { isShared, access } = state.pcs.notices;
  const isMissing = isShared && access !== "Allowed";
  if (!isMissing && byId("notices-access").contains(document.activeElement)) byId("title").focus({ preventScroll: true });
  byId("notices-access").hidden = !isMissing;
  byId("notices-access-text").textContent = isMissing ? text(`notices.access.${access}`) : "";
  byId("notices-ask").hidden = access !== "NotAsked";
}

function drawPicture(row, address, name, fallback) {
  const data = name ? pictures.get(pictureKey(address, name)) : null;
  const key = data ? name : fallback.key;
  if (row.pictured === key) return;
  row.pictured = key;
  row.picture.classList.toggle("pictured", Boolean(data));
  row.picture.replaceChildren(data ? element("img", { src: data, alt: "" }) : fallback.build());
}

const firstLetter = words => [...words][0]?.toLocaleUpperCase(state.language) ?? "?";

function buildNotice({ address, id, number }) {
  const row = {
    picture: element("span", { className: "icon soft", ariaHidden: "true" }),
    app: element("h3"),
    title: element("p", { className: "notice-title" }),
    words: element("p", { className: "notice-text" }),
    about: element("p", { className: "hint" }),
    problem: element("p", { className: "hint notice-state" }),
    reply: onceButton(`notice-${number}-reply`, "icon-only", () => openReply(noticeOf(address, id))),
    dismiss: onceButton(`notice-${number}-dismiss`, "icon-only", () => send("dismissNotice", { address, number: id }))
  };
  row.problem.role = "status";
  row.node = element("li", { className: "entry" }, row.picture, element("div", { className: "about" }, row.app, row.title, row.words, row.about, row.problem),
    element("div", { className: "choices" }, row.reply, row.dismiss));
  return row;
}

function updateNotice(row, { address, device, isCurrent, app, title, text: words, time, reply, icon: name, state: status }) {
  drawPicture(row, address, name, { key: `letter ${firstLetter(app)}`, build: () => document.createTextNode(firstLetter(app)) });
  row.node.classList.toggle("away", !isCurrent);
  announce(row.app, app);
  announce(row.title, title ?? "");
  announce(row.words, words ?? "");
  row.title.hidden = !title;
  row.words.hidden = !words;
  row.about.replaceChildren(element("bdi", { textContent: device }), ` · ${[formatTime(time), isCurrent ? "" : text("notices.old")].filter(Boolean).join(" · ")}`);
  announce(row.problem, status === "Shown" ? "" : text(`notices.state.${status}`));
  row.reply.hidden = !isCurrent || !reply;
  row.reply.ariaDisabled = String(status === "Replying");
  row.dismiss.hidden = !isCurrent;
  relabel(row.reply, "reply", text("notices.reply"), title ?? app);
  relabel(row.dismiss, "cancel", text("notices.dismiss"), title ?? app);
}

function drawApps(id, rows, apps, rules, ruleOf, choose) {
  byId(`${id}-empty`).hidden = apps.length > 0;
  drawRows(byId(id), rows, apps, app => buildApp(app, rules, choose), (row, app) => updateApp(row, app, ruleOf(app)), "title");
}

function buildApp({ number }, rules, choose) {
  const row = { name: element("span"), group: element("div", { className: "segmented", role: "radiogroup" }) };
  row.group.append(...rules.map(rule => {
    const node = element("button", { type: "button", role: "radio" });
    node.dataset.rule = rule;
    node.addEventListener("click", () => node.ariaChecked === "true" || choose(number, rule));
    return node;
  }));
  row.group.addEventListener("keydown", event => moveByArrows(row.group, event));
  row.node = element("div", { className: "row" }, row.name, row.group);
  return row;
}

function updateApp(row, { name }, chosen) {
  announce(row.name, name);
  row.group.ariaLabel = name;
  for (const node of row.group.children) announce(node, text(`notices.rule.${node.dataset.rule}`));
  markChosen(row.group, "ariaChecked", node => node.dataset.rule === chosen);
}

function openReply(entry) {
  if (!entry || entry.state === "Replying" || document.querySelector("dialog[open]")) return;
  replying = { address: entry.address, id: entry.id, isSending: false };
  byId("reply-title").textContent = text("notices.replyTitle", entry.app, entry.device);
  byId("reply-about").textContent = [entry.title, entry.text].filter(Boolean).join("\n");
  byId("reply-text").value = "";
  byId("reply-state").textContent = "";
  byId("reply-send").ariaDisabled = "false";
  byId("reply").showModal();
  byId("reply-text").focus();
}

function checkReply() {
  if (!replying || replying.isWanted || replying.isSending) return;
  const entry = noticeOf(replying.address, replying.id);
  const isPossible = Boolean(entry?.isCurrent && entry.reply);
  byId("reply-send").ariaDisabled = String(!isPossible);
  if (!isPossible && !byId("reply-state").textContent) byId("reply-state").textContent = text("notices.state.NotPossible");
}

function sendReply(event) {
  event.preventDefault();
  const words = byId("reply-text").value;
  if (!replying || replying.isSending || byId("reply-send").ariaDisabled === "true" || !words.trim()) return;
  replying.isSending = true;
  byId("reply-send").ariaDisabled = "true";
  byId("reply-state").textContent = text("notices.state.Replying");
  send("replyNotice", { address: replying.address, number: replying.id, text: words });
}

function finishReply({ address, id, state: result }) {
  if (!replying?.isSending || replying.address !== address || replying.id !== id) return;
  replying.isSending = false;
  if (result === "Replied") {
    byId("reply").close();
    toast(text("notices.state.Replied"));
    byId("notices-said").textContent = text("notices.state.Replied");
    return;
  }
  byId("reply-state").textContent = text(result === "NotConfirmed" ? "notices.replyMaybe" : `notices.state.${result}`);
  byId("reply-send").ariaDisabled = "false";
  checkReply();
}

function buildPlayer({ address }) {
  const act = (name, onClick) => onceButton(`player-${address}-${name}`, "icon-only", onClick);
  const row = {
    data: {},
    held: null,
    sending: 0,
    picture: element("span", { className: "icon soft", ariaHidden: "true" }),
    title: element("h3"),
    about: element("p", { className: "hint" }),
    note: element("p", { className: "hint" }),
    at: element("span", { className: "hint" }),
    slider: element("input", { id: `player-${address}-position`, type: "range", min: 0, step: 1 }),
    previous: act("previous", () => control(row, "Previous")),
    toggle: act("toggle", () => control(row, row.data.isPlaying ? "Pause" : "Play")),
    next: act("next", () => control(row, "Next")),
    again: button(`player-${address}-again`, "", "", () => send("showPlayer", { address }))
  };
  row.toggle.classList.add("primary");
  row.slider.addEventListener("input", () => {
    row.held = { value: row.slider.valueAsNumber, track: row.data.track, until: performance.now() + SEEK_HOLD_MS };
    drawPosition(row);
    clearTimeout(row.sending);
    row.sending = setTimeout(() => seek(row), SEEK_SEND_MS);
  });
  row.place = element("div", { className: "volume" }, row.slider, row.at);
  row.buttons = element("div", { className: "choices" }, row.previous, row.toggle, row.next);
  row.node = element("article", { className: "player" }, element("div", { className: "entry" }, row.picture, element("div", { className: "about" }, row.title, row.about, row.note), row.buttons, row.again), row.place);
  return row;
}

const canDo = (row, action) => Boolean(row.data.isCurrent && row.data.can.includes(action));

function control(row, name) {
  if (canDo(row, name)) send("player", { address: row.data.address, name });
}

function seek(row) {
  if (row.held && row.held.track === row.data.track && canDo(row, "Seek"))
    send("player", { address: row.data.address, name: "Seek", track: row.held.track, position: row.held.value * TICK_MS });
}

function updatePlayer(row, data) {
  if (row.held && (row.held.track !== data.track || Math.abs((data.position ?? 0) / TICK_MS - row.held.value) < 3)) row.held = null;
  row.data = data;
  const { address, device, isCurrent, isStopped, isPlaying, app, title, artist, cover } = data;
  drawPicture(row, address, cover, { key: "media", build: () => icon("media") });
  row.node.classList.toggle("away", !isCurrent);
  row.node.ariaLabel = `${text("player.now")}: ${device}`;
  announce(row.title, isStopped ? device : title ?? app);
  row.about.replaceChildren(...isStopped ? [] : [artist ? `${artist} · ` : "", element("bdi", { textContent: device })]);
  announce(row.note, isStopped ? text("player.stopped", device) : isCurrent ? "" : text("player.old"));
  leavePlayer(row.buttons, !isCurrent || isStopped);
  leavePlayer(row.again, !isStopped);
  announce(row.again, text("player.again"));
  relabel(row.previous, "previousTrack", text("player.previous"), device);
  relabel(row.toggle, isPlaying ? "pause" : "play", text(isPlaying ? "player.pause" : "player.play"), device);
  relabel(row.next, "nextTrack", text("player.next"), device);
  row.previous.ariaDisabled = String(!canDo(row, "Previous"));
  row.toggle.ariaDisabled = String(!canDo(row, isPlaying ? "Pause" : "Play"));
  row.next.ariaDisabled = String(!canDo(row, "Next"));
  drawPosition(row);
}

function leavePlayer(node, isHidden) {
  if (isHidden && node.contains(document.activeElement)) byId("title").focus({ preventScroll: true });
  node.hidden = isHidden;
}

function positionOf({ position, length, speed, isPlaying, isCurrent, arrivedAt }) {
  if (position === null) return null;
  const passed = isPlaying && isCurrent ? (performance.now() - arrivedAt) * speed / NORMAL_SPEED : 0;
  return Math.min(position + passed, length ?? Infinity);
}

function drawPosition(row) {
  const { length, isStopped, device } = row.data;
  if (row.held && row.held.until < performance.now()) row.held = null;
  const position = positionOf(row.data);
  leavePlayer(row.place, isStopped || length === null || position === null);
  if (row.place.hidden) return;
  const seconds = row.held?.value ?? Math.floor(position / TICK_MS);
  const isFixed = !canDo(row, "Seek");
  if (isFixed && row.slider === document.activeElement) byId("title").focus({ preventScroll: true });
  row.slider.disabled = isFixed;
  row.slider.max = Math.floor(length / TICK_MS);
  if (row.slider.valueAsNumber !== seconds) row.slider.valueAsNumber = seconds;
  row.slider.ariaLabel = `${text("player.position")}: ${device}`;
  const words = text("player.at", formatSpan(seconds), formatSpan(Math.floor(length / TICK_MS)));
  row.slider.ariaValueText = words;
  announce(row.at, words);
}

function formatSpan(seconds) {
  const two = value => String(value).padStart(2, "0");
  const hours = Math.floor(seconds / 3600);
  const minutes = Math.floor(seconds / 60) % 60;
  return hours ? `${hours}:${two(minutes)}:${two(seconds % 60)}` : `${minutes}:${two(seconds % 60)}`;
}

setInterval(() => {
  if (state && page === "home") for (const row of playerRows.values()) drawPosition(row);
}, TICK_MS);
byId("notices-clear").addEventListener("click", () => {
  if (!notices?.entries.length) return;
  ask({
    title: text("notices.clearAsk"), about: text("notices.clearText"), confirm: text("notices.clear"),
    action: "clearNotices", details: {}, isCurrent: () => Boolean(notices?.entries.length)
  });
});
byId("reply-form").addEventListener("submit", sendReply);
byId("reply-close").addEventListener("click", () => byId("reply").close());
byId("reply").addEventListener("close", () => {
  byId("reply-text").value = "";
  byId("reply-about").textContent = "";
  replying = null;
  if (!isVisible(document.activeElement)) byId("title").focus({ preventScroll: true });
});
