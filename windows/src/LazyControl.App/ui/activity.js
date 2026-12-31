"use strict";

const TELL_AGAIN_MS = 50;

let activity = null;
let telling = 0;
let hasFiltered = false;
const activityRows = new Map();

function showActivity(data) {
  if (page !== "activity") return;
  if (data.type === "activityCleared") {
    toast(text("activity.cleared"));
    return tell(text("activity.cleared"));
  }
  activity = data;
  drawActivity();
  if (hasFiltered) tell(text("activity.shown", data.entries.length.toLocaleString(state.language)));
  hasFiltered = false;
}

function drawActivity() {
  if (!state || !activity) return;
  const { hasEntries, kind, device, devices, entries } = activity;
  closeStale();
  fillDevices(devices);
  byId("activity-device").value = device ?? "";
  byId("activity-kind").value = kind ?? "";
  byId("activity-clear").ariaDisabled = String(!hasEntries);
  byId("activity-empty").hidden = hasEntries;
  byId("activity-none").hidden = !hasEntries || entries.length > 0;
  byId("activity").hidden = entries.length === 0;
  drawRows(byId("activity"), activityRows, entries, buildActivity, updateActivity, "title");
}

function fillDevices(devices) {
  const select = byId("activity-device");
  const choices = [["", text("activity.allDevices")], ...devices.map(({ number, name, same }) => {
    const shown = name || capital(text("activity.unnamed"));
    return [String(number), same ? text("activity.sameName", shown, same) : shown];
  })];
  if (JSON.stringify([...select.options].map(option => [option.value, option.text])) === JSON.stringify(choices)) return;
  select.replaceChildren(...choices.map(([value, name]) => new Option(name, value)));
}

function buildActivity() {
  const row = { symbol: element("span", { className: "icon soft" }), words: element("p"), about: element("p", { className: "hint" }) };
  row.node = element("li", { className: "entry" }, row.symbol, element("div", { className: "about" }, row.words, row.about));
  return row;
}

function updateActivity(row, { kind, icon: symbol, text: key, name, files: count, bytes, permission, times, since, time }) {
  if (row.shown !== symbol) row.symbol.replaceChildren(icon(symbol));
  row.shown = symbol;
  const words = text(key, name || text("activity.unnamed"), permission ? text(permission) : (count ?? "").toLocaleString(state.language));
  announce(row.words, name ? words : capital(words));
  announce(row.about, [
    formatTime(time), text(`activity.kind.${kind}`), bytes === null ? "" : formatSize(bytes),
    times > 1 ? text("activity.times", times.toLocaleString(state.language), formatTime(since)) : ""
  ].filter(Boolean).join(" · "));
}

function capital(words) {
  return words.charAt(0).toLocaleUpperCase(state.language) + words.slice(1);
}

function tell(words) {
  clearTimeout(telling);
  byId("activity-said").textContent = "";
  telling = setTimeout(() => { byId("activity-said").textContent = words; }, TELL_AGAIN_MS);
}

function forgetActivity() {
  clearTimeout(telling);
  activity = null;
  hasFiltered = false;
  activityRows.clear();
  byId("activity").replaceChildren();
  byId("activity-said").textContent = "";
}

function filterActivity() {
  hasFiltered = true;
  const device = byId("activity-device").value;
  send("filterActivity", { kind: byId("activity-kind").value || null, device: device ? Number(device) : null });
}

byId("activity-device").addEventListener("change", filterActivity);
byId("activity-kind").addEventListener("change", filterActivity);
byId("activity-clear").addEventListener("click", () => {
  if (!activity?.hasEntries) return;
  ask({
    title: text("activity.clearAsk"), about: text("activity.clearText"), confirm: text("activity.clear"),
    action: "clearActivity", details: {}, isCurrent: () => activity?.hasEntries === true
  });
});
