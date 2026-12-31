"use strict";

let commands = [];
let found = [];
let foundIndex = 0;

const plain = words => words.toLowerCase().normalize("NFD").replace(/\p{M}/gu, "").replace(/\u0111/g, "d");

function commandsNow() {
  const command = (symbol, words, run) => ({ symbol, words, kind: "palette.command", run });
  const place = (symbol, words, run) => ({ symbol, words, kind: "palette.page", run });
  const pages = Object.entries(PAGES).map(([name, { icon: symbol }]) => place(symbol, text(`nav.${name}`), () => go(name)));
  const tabs = Object.entries(TABS).flatMap(([name, list]) => list.map(([tab, title]) =>
    place(PAGES[name].icon, `${text(`nav.${name}`)}: ${text(title)}`, () => go(name, tab))));
  const devices = state.devices.map(device => ({ symbol: symbolOf(device), words: [device.name, device.joined?.bluetooth.name].filter((name, index, names) => name && names.indexOf(name) === index).join(" · "), kind: "ui.device", run: () => openDetail(device.address) }));
  const manage = [...managedPcs.values()].flatMap(row => {
    const { address, name, canLock, canRing, canSleep, locked, ringing, canWake, waking } = row.data;
    const act = (action, symbol = action) => command(symbol, `${text(`manage.${action}`)}: ${name}`, () => send(action, { address }));
    const ask = action => command(action, text(`power.${action}`, name), () => {
      if (!row.mayPower) return;
      openDetail(address);
      askPower(row, action);
    });
    return [
      ...canWake && !waking ? [act("wake")] : [],
      ...canLock && !locked ? [act("lock")] : [],
      ...canSleep ? [act("sleep")] : [],
      ...canRing ? [act(ringing ? "stopRing" : "ring")] : [],
      ...row.mayPower ? [ask("restart"), ask("shutDown")] : []
    ];
  });
  const receivers = (files?.receivers ?? []).map(({ address, name }) =>
    command("send", `${text("files.send")}: ${name}`, () => send("chooseFiles", { address })));
  return [
    command("return", state.return.label, endControl),
    ...devices, ...receivers, ...manage,
    ...files?.on ? [command("folder", text("files.open"), () => send("openFolder"))] : [],
    ...pages, ...tabs
  ];
}

function openSearch() {
  if (!state || document.querySelector("dialog[open]")) return;
  commands = commandsNow();
  byId("palette-input").value = "";
  byId("palette").showModal();
  byId("palette-input").focus();
  findCommands();
}

function findCommands() {
  const words = plain(byId("palette-input").value).split(/\s+/).filter(Boolean);
  found = commands.filter(command => words.every(word => plain(command.words).includes(word)));
  foundIndex = 0;
  byId("palette-results").replaceChildren(...found.map(({ symbol, words: name, kind }, index) => {
    const node = element("li", { id: `result-${index}`, role: "option" }, icon(symbol), element("span", { textContent: name }), element("span", { className: "hint", textContent: text(kind) }));
    node.addEventListener("click", () => runCommand(index));
    return node;
  }));
  byId("palette-results").hidden = found.length === 0;
  byId("palette-none").hidden = found.length > 0;
  byId("palette-none").textContent = found.length ? "" : text("palette.none");
  markFound();
}

function markFound() {
  [...byId("palette-results").children].forEach((node, index) => { node.ariaSelected = String(index === foundIndex); });
  const chosen = byId(`result-${foundIndex}`);
  if (!chosen) return byId("palette-input").removeAttribute("aria-activedescendant");
  byId("palette-input").setAttribute("aria-activedescendant", chosen.id);
  chosen.scrollIntoView({ block: "nearest" });
}

function runCommand(index) {
  byId("palette").close();
  found[index]?.run();
}

function searchByKey(event) {
  const step = { ArrowDown: 1, ArrowUp: -1 }[event.key];
  if (step && found.length) {
    event.preventDefault();
    foundIndex = (foundIndex + step + found.length) % found.length;
    markFound();
  }
  if (event.key !== "Enter" || event.repeat || event.isComposing) return;
  event.preventDefault();
  runCommand(foundIndex);
}
