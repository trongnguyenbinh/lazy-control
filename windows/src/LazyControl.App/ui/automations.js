"use strict";

const AUTOMATION_EVENTS = ["Connects", "Leaves", "TakesControl", "FilesArrive"];
const AUTOMATION_ACTIONS = ["Lock", "Mute", "Unmute", "Show"];
const ACTION_ICONS = { Lock: "lock", Mute: "muted", Unmute: "sound", Show: "notifications" };
const automationRows = new Map();

function drawAutomations() {
  const { rules } = state.automations;
  fillChoices(byId("auto-when"), AUTOMATION_EVENTS.map(name => [name, text(`auto.when.${name}`)]));
  fillChoices(byId("auto-device"), [["", text("auto.any")], ...state.devices.filter(device => device.approved).map(({ address, name }) => [address, name])]);
  fillChoices(byId("auto-do"), AUTOMATION_ACTIONS.map(name => [name, text(`auto.do.${name}`)]));
  byId("auto-empty").hidden = rules.length > 0;
  byId("auto-rules").hidden = rules.length === 0;
  drawRows(byId("auto-rules"), automationRows, rules, buildAutomation, updateAutomation, "auto-add");
}

function fillChoices(select, choices) {
  if (JSON.stringify([...select.options].map(option => [option.value, option.text])) === JSON.stringify(choices)) return;
  const isFirst = select.options.length === 0;
  const chosen = select.selectedIndex < 0 ? null : select.value;
  select.replaceChildren(...choices.map(([value, name]) => new Option(name, value)));
  if (!isFirst) select.value = chosen;
}

function buildAutomation({ number }) {
  const row = { symbol: element("span", { className: "icon soft" }), words: element("h3"), about: element("p", { className: "hint" }) };
  row.remove = button(`auto-remove-${number}`, "", "icon-only", () => send("removeAutomation", { number }));
  row.turn = checkbox(`auto-turn-${number}`, false, enabled => send("turnAutomation", { number, enabled }));
  row.node = element("li", { className: "entry" }, row.symbol, element("div", { className: "about" }, row.words, row.about),
    element("div", { className: "choices" }, row.remove, row.turn));
  return row;
}

function updateAutomation(row, { when, isForAll, name, do: action, isOn, ran }) {
  if (row.shown !== action) row.symbol.replaceChildren(icon(ACTION_ICONS[action]));
  row.shown = action;
  const words = text("auto.sentence", text(`auto.rule.${when}`, isForAll ? text("auto.anyOne") : name ?? text("auto.gone")), text(`auto.do.${action}`));
  row.words.textContent = words;
  row.about.textContent = !isForAll && !name ? text("auto.goneHint") : ran ? text("auto.ran", formatTime(ran)) : text("auto.neverRan");
  relabel(row.remove, "remove", text("auto.remove"), words);
  row.turn.checked = isOn;
  row.turn.ariaLabel = words;
}

function sayAdded(isAdded) {
  const words = text(isAdded ? "auto.added" : "auto.refused");
  toast(words);
  byId("auto-said").textContent = "";
  setTimeout(() => { byId("auto-said").textContent = words; }, TELL_AGAIN_MS);
}

byId("auto-form").addEventListener("submit", event => {
  event.preventDefault();
  if (byId("auto-device").selectedIndex < 0) return byId("auto-device").focus();
  send("addAutomation", { when: byId("auto-when").value, address: byId("auto-device").value || null, do: byId("auto-do").value });
});
