"use strict";

const PCS = [{ id: "office", name: "sample.office", icon: "pc", connected: true }, { id: "laptop", name: "sample.laptop", icon: "laptop", connected: false }];
const REMOTE = [["touchpad", "remote.touchpad", "touchpad"], ["keyboard", "remote.keyboard", "keyboard"], ["presentation", "remote.presentation", "presentation"], ["air", "remote.airMouse", "airMouse"], ["gamepad", "a.remote_gamepad", "remote"], ["deck", "remote.deck", "deck"]];
const SCREEN_TABS = [["pc", "a.screen_pc"], ["phone", "a.screen_phone"], ["display", "screens.extend"]];
const EXCHANGES = [
  { name: "Video 2026.mp4", from: ["a.files_from", "sample.office"], incoming: true, state: "a.state_running", done: 62, size: "3.1 / 5 GB" },
  { name: "sample.photos", from: ["a.files_to", "sample.office"], state: "a.state_paused", done: 35, size: "140 / 400 MB" },
  { name: "Report 2026.pdf", from: ["a.files_from", "sample.office"], incoming: true, state: "a.state_done", ended: true, size: "2.4 MB" }
];

const allowPc = (rows, part) => listCard("a.pcs_may", { icon: "firewall", part, description: "a.pcs_may_hint" }, ...PCS.flatMap(pc => rows.map(([name, words]) =>
  element("label", { className: "row" }, labelled(name, words, pc.name), toggle(`allow.${pc.id}.${words}`, pc.connected, { label: ["permission.for", words, pc.name] })))));

function feature(page, options, content) {
  return featurePage(page, { device: "sample.office", ...options, actions: { offline: goButton("a.home_open_connect", "connect"), permission: button("a.open_settings", { primary: true }), ...options.actions } }, content);
}

function exchangeRow(exchange) {
  const paused = exchange.state === "a.state_paused";
  const waiting = view.state === "offline" && !exchange.ended;
  return element("div", { className: `entry ${exchange.ended ? "away" : ""}` }, box("icon", icon(exchange.incoming ? "incoming" : "outgoing")),
    box("about", heading(exchange.name, "h3"), hint(["files.summary", exchange.from, waiting ? "a.state_waiting" : exchange.state, exchange.size]), exchange.ended ? null : progress(exchange.done, exchange.name)),
    box("choices", exchange.ended ? null : button(["a.files_action", paused ? "a.files_resume" : "a.files_pause", exchange.name], { icon: paused ? "resume" : "pause", iconOnly: true }),
      button(["a.files_action", exchange.ended ? "a.files_hide" : "a.cancel", exchange.name], { icon: "cancel", iconOnly: true })));
}

function pcCard() {
  const askPower = action => confirmFirst([`power.${action}`, "sample.office"], `power.${action}Text`, `manage.${action}`);
  return element("section", { className: "card tile active" }, box("head", box("icon", icon("pc")), box("about", heading("sample.office"), hint("a.status_connected")), box("choices", meter(82, "manage.level"), mark("A2"))),
    box("row", line("manage.volume"), slider("manage.volume", 45)),
    box("choices fill", button("manage.lock", { icon: "lock" }), button("manage.sleep", { icon: "sleep" }), button("manage.ring", { icon: "ring" })),
    box("choices fill", button("manage.restart", { icon: "restart", danger: true, onclick: () => askPower("restart") }), button("manage.shutDown", { icon: "shutDown", danger: true, onclick: () => askPower("shutDown") })));
}

function home() {
  if (view.state === "empty" || view.state === "offline") return [element("section", { className: "card state" }, box("state-icon", icon("nearby")), heading("a.home_none"), hint("a.home_none_hint"), box("choices", goButton("a.home_open_connect", "connect", null, { primary: true }), view.state === "offline" ? button("manage.wake", { icon: "wake" }) : null))];
  return [
    view.state === "error" ? banner("error", "a.status_pair_again", goButton("a.home_open_connect", "connect")) : null,
    box("grid", box("stack", pcCard(), box("row", button("a.files_send", { icon: "send", primary: true, className: "grow", onclick: () => go("files") }))),
      box("stack", listCard("a.home_latest", { icon: "files", part: "~A1", tools: goButton("home.all", "files", null, { quiet: true }) }, ...EXCHANGES.slice(0, 2).map(exchangeRow)),
        card("a.home_quick", { icon: "features", part: "A4" }, box("deck", ...[["touchpad", "remote.touchpad", "remote"], ["screens", "a.page_screen", "screen"], ["clipboard", "nav.clipboard", "clipboard"], ["sound", "nav.sound", "sound"]].map(([name, words, page]) => goButton(words, page, null, { icon: name }))))))
  ];
}

function openPairing() {
  openDialog(["a.pairing_title", "sample.laptop"], { body: [element("p", { className: "digits", textContent: "482 915" }), hint("a.pairing_check")], actions: [button("a.cancel", { onclick: closeDialog }), button("a.pairing_same", { primary: true, "data-first": "", onclick: () => openDialog(["a.connect_offer_title", "sample.laptop"], { text: "a.connect_offer_text", actions: [button("a.connect_offer_refuse", { onclick: closeDialog }), button("a.connect_offer_accept", { primary: true, "data-first": "", onclick: closeDialog })] }) })] });
}

function connect() {
  const paired = pc => {
    const status = view.state === "error" ? "a.status_pair_again" : pc.connected && view.state !== "offline" ? "a.status_connected" : "a.status_offline";
    return element("section", { className: `card tile ${status === "a.status_connected" ? "" : "away"}` }, box("head", box("icon", icon(pc.icon)), box("about", heading(pc.name, "h3"), hint(status))),
      box("list-rows", switchRow("receivesFiles", "a.connect_gets", { on: pc.connected, key: `gets.${pc.id}` }), switchRow("sendsFiles", "a.connect_sends", { on: pc.connected, key: `sends.${pc.id}` })),
      box("choices", button("a.connect_remove", { icon: "remove", danger: true, onclick: () => confirmFirst(["a.connect_remove_title", pc.name], "a.connect_remove_text", "a.connect_remove_confirm") })));
  };
  const nearby = ["empty", "permission"].includes(view.state);
  return [plannedNote("~A1"), view.state === "permission" ? banner("warning", "a.connect_no_network", button("a.open_settings")) : null,
    box("grid", box("stack", heading("a.connect_paired"), ...view.state === "empty" ? [hint("a.connect_no_paired")] : PCS.map(paired)),
      box("stack", listCard("a.connect_nearby", { icon: "nearby" }, nearby ? hint("a.connect_no_nearby") : row("laptop", "sample.laptop", {}, button("a.connect_pair", { primary: true, onclick: openPairing }))),
        card("a.connect_address", { icon: "address", description: "a.connect_address_hint" }, element("form", { className: "join", onsubmit: event => { event.preventDefault(); openPairing(); } }, field("a.connect_address_field", { placeholder: "192.0.2.10" }), element("button", { type: "submit", className: "button", textContent: say("a.connect_pair") }))),
        listCard(null, {}, switchRow("connect", "a.connect_stay", { hint: "a.connect_stay_hint" })),
        listCard("a.connect_other", {}, row("qr", "a.connect_scan", { hint: "a.connect_scan_hint", part: "5" }, button("ui.open")), switchRow("cable", "a.connect_cable", { hint: "a.connect_cable_hint", part: "A8" }), switchRow("phone", "a.connect_phone", { hint: "a.connect_phone_hint", part: "A8" }))))];
}

function screen() {
  return feature("screen", { icon: "screens", title: "a.screen_switch", hint: "a.screen_hint", part: "A6" }, () => {
    const tab = tabOf("screen", SCREEN_TABS);
    const content = {
      pc: () => [card(["screens.of", "sample.office"], { icon: "pc" }, screenPicture(["screens.picture", "sample.office"]), box("choices", button("screens.start", { primary: true }), choice("screens.which", [["1", ["map.monitor", "1"]], ["2", ["map.monitor", "2"]]]))),
        card("a.screen_touch", { icon: "touchpad" }, segmented("a.screen_touch", [["direct", "a.screen_direct"], ["pad", "remote.touchpad"]], recall("touch", "direct"), id => { memory.set("touch", id); refresh(); }), hint("a.screen_touch_hint")), listCard(null, {}, switchRow("sound", "sound.hear"), switchRow("rotate", "a.screen_turn", { on: true }))],
      phone: () => [banner("warning", ["screens.watching", "sample.office"], button("screens.stopSharing", { danger: true })), card("a.screen_phone_title", { icon: "phone", description: "a.screen_phone_hint" }, box("choices", button("screens.start", { primary: true, onclick: () => confirmFirst("screens.startTitle", "screens.startText", "screens.start", null, false) }))),
        listCard("a.screen_debug", { icon: "code", description: "a.screen_debug_hint" }, row("info", "a.screen_debug_state", {}, button("a.screen_debug_help"))), allowPc([["screens", "a.may_screen"], ["mouse", "a.may_control"]])],
      display: () => [card("screens.extend", { icon: "extend", part: "7", description: "a.screen_display_hint" }, box("choices", button("screens.start", { disabled: true })))]
    };
    return [tabs("screen", SCREEN_TABS), ...content[tab]()];
  });
}

function files() {
  const top = [plannedNote("~A1"), mainSwitch("files", "a.files_switch", "a.files_switch_hint")];
  if (view.state === "off") return [...top, stateCard("off", "files", { action: button("state.turnOn", { primary: true, onclick: () => { view.state = "normal"; refresh(); } }) })];
  const nobody = ["offline", "permission"].includes(view.state);
  const empty = view.state === "empty";
  return [...top, view.state === "error" ? banner("error", ["a.problem_no_space", "1.2 GB"]) : null,
    box("grid", box("stack",
      card("a.files_send", { icon: "send" }, nobody ? banner("warning", "a.files_no_receiver", goButton("a.home_open_connect", "connect")) : box("row", line("a.files_receiver"), line("sample.office", "hint")), box("choices fill", button("a.files_choose_files", { icon: "files", primary: true, disabled: nobody }), button("a.files_choose_folder", { icon: "folder", disabled: nobody }))),
      empty || nobody ? null : listCard("a.files_shelf", { icon: "shelf" }, row("document", "Plan 2026.docx", { hint: "sample.office" }, button("a.files_get", { icon: "fetch" }), button("a.files_take_off", { icon: "cancel", iconOnly: true }))),
      card("a.files_flick", { icon: "up", part: "A5", description: "a.files_flick_hint" })),
    box("stack", listCard("a.files_transfers", { icon: "receivesFiles", tools: button("a.files_open_folder", { icon: "open", quiet: true }) }, ...empty ? [hint("a.files_none")] : EXCHANGES.map(exchangeRow)), hint("a.files_folder")))];
}

function clipboard() {
  return feature("clipboard", { icon: "clipboard", title: "a.clipboard_switch", hint: "a.clipboard_hint", part: "A3" }, () => [
    box("choices fill", button("a.clipboard_send", { icon: "send", primary: true, onclick: () => toast("a.clipboard_sent") })),
    listCard("clipboard.list", { icon: "clipboard" }, ...[["sample.clip1", "sample.office", "10:42"], ["https://example.com/guide", "sample.phone", "10:05"]].map(([words, from, time]) => box("entry", box("about", line(words, "clip"), hint(["ui.pair", from, time])), box("choices", button("clipboard.copy", { icon: "copy", iconOnly: true, onclick: () => toast("clipboard.copied") }))))),
    hint("a.clipboard_android"), allowPc([["receivesClipboard", "a.may_get_clipboard"], ["sendsClipboard", "a.may_send_clipboard"]])]);
}

function notifications() {
  return feature("notifications", { icon: "notifications", title: "notices.switch", hint: "a.notices_hint", part: "A3" }, () => [
    listCard("a.notices_pc", { icon: "pc" }, box("entry", box("icon soft", icon("sharedFolder")), box("about", heading("notices.app.backup", "h3"), element("p", { textContent: say("notices.sample3") }), hint(["ui.pair", "sample.office", "09:15"])), box("choices", button("notices.dismiss", { icon: "cancel", iconOnly: true })))),
    listCard("notices.when", {}, switchRow("quiet", "a.notices_quiet", { hint: "a.notices_quiet_hint", on: true }), switchRow("hide", "a.notices_private", { on: true })),
    listCard("a.notices_apps", { description: "notices.perAppHint" }, ...["notices.app.mail", "notices.app.chat", "notices.app.calendar"].map((app, index) => switchRow(null, app, { on: index < 2, key: `send.${app}` }))),
    allowPc([["receivesFiles", "a.may_get_notices"], ["sendsFiles", "a.may_send_notices"]])]);
}

const hold = (label, name, className = "") => button(label, { icon: name, iconOnly: true, className: `key ${className}` });

function remote() {
  const tab = recall("remote", "touchpad");
  const pad = label => element("div", { className: "touchpad", role: "application", tabIndex: 0, "aria-label": say(label) }, icon("touchpad"), hint(label));
  const mouseButtons = () => box("choices fill", button("a.remote_left"), button("a.remote_middle"), button("a.remote_right"));
  const content = {
    touchpad: () => [pad("a.remote_pad"), mouseButtons(), listCard(null, {}, switchRow("reverseScroll", "tile.reverseScroll"), box("row", line("tile.speed"), slider("tile.speed", 50)))],
    keyboard: () => [card("a.remote_type", { icon: "keyboard" }, element("textarea", { "aria-label": say("a.remote_type"), placeholder: say("a.remote_type_hint") }), box("choices", button("a.remote_voice", { icon: "microphone" }), button("a.share_send", { icon: "send", primary: true }))),
      box("keys", ...["Esc", "Tab", "Ctrl", "Alt", "Win", "Del", "Home", "End"].map(key => button(key, { className: "key" })), hold("a.key_left", "back"), hold("a.key_up", "up"), hold("a.key_down", "down"), hold("a.key_right", "right"))],
    presentation: () => [card("sample.slides", { icon: "presentation" }, screenPicture("a.remote_slide")), box("choices fill tall", button("a.remote_previous", { icon: "back" }), button("ui.next", { icon: "right", primary: true })), box("choices fill", button("a.remote_laser", { icon: "airMouse" }), button("a.remote_black", { icon: "hide" })), listCard(null, {}, box("row", labelled("time", "a.remote_time"), line("12:40")))],
    air: () => [element("div", { className: "touchpad" }, icon("airMouse"), hint("a.remote_air_hint"), button("a.remote_air_hold", { primary: true })), mouseButtons(), button("a.remote_centre", { icon: "place" })],
    gamepad: () => [box("gamepad", box("cross", hold("a.key_up", "up", "up"), hold("a.key_left", "back", "left"), hold("a.key_right", "right", "right"), hold("a.key_down", "down", "down")), box("choices", button("Select", { className: "key" }), button("Start", { className: "key" })), box("cross", button("Y", { className: "key up" }), button("X", { className: "key left" }), button("B", { className: "key right" }), button("A", { className: "key down" }))),
      hint("a.remote_turn"), listCard(null, {}, row("mapping", "a.remote_map", { hint: "remote.gamepadHint" }, button("ui.edit")), switchRow("remote", "remote.realGamepad", { hint: "a.remote_real_hint", part: "7" }), switchRow("bluetooth", "a.remote_bluetooth", { hint: "a.remote_bluetooth_hint", part: "A8" }))],
    deck: () => [box("deck", ...[["lock", "manage.lock"], ["muted", "manage.mute"], ["screens", "deck.screenshot"], ["apps", "apps.browser"], ["folder", "deck.folder"], ["layout", "layout.half"]].map(([name, words]) => button(words, { icon: name }))), card(null, {}, box("row", line("manage.volume"), slider("manage.volume", 45)), box("row", line("deck.brightness"), slider("deck.brightness", 70))), hint("a.deck_edit")]
  };
  return feature("remote", { icon: "remote", title: "a.remote_switch", hint: "a.remote_hint", part: "A4", actions: { permission: null } }, () => [segmented("a.remote_kind", REMOTE.map(([id, words, name]) => [id, words, name]), tab, id => { memory.set("remote", id); refresh(); }, "wrap"), ...content[tab]()]);
}

function sound() {
  return feature("sound", { icon: "sound", title: "sound.switch", hint: "a.sound_hint", part: "A6" }, () => [
    banner("warning", ["a.sound_heard", "sample.office"], button("screens.stop", { danger: true })), banner("warning", ["a.sound_microphone_used", "sample.office"], button("screens.stop", { danger: true })),
    card("sound.playing", { icon: "media", part: "A3" }, box("entry", element("span", { className: "cover" }), box("about", heading("sound.song", "h3"), hint(["ui.pair", "sound.artist", "sample.office"]))), slider("sound.position", 42), box("choices", button("sound.previous", { icon: "previous", iconOnly: true }), button("files.pause", { icon: "pause", iconOnly: true, primary: true }), button("sound.next", { icon: "skip", iconOnly: true }))),
    listCard("sound.routes", { icon: "sound" }, switchRow("volume", ["a.sound_here", "sample.office"], { key: "sound-a" }), switchRow("volume", ["a.sound_there", "sample.office"], { key: "sound-b" }), switchRow("microphone", ["a.sound_microphone", "sample.office"], { key: "sound-c" }), switchRow("notifications", "a.media_shade", { hint: "a.media_shade_hint" })),
    allowPc([["media", "a.may_media"], ["volume", "a.may_hear"], ["microphone", "a.may_microphone"]])]);
}

function camera() {
  return feature("camera", { icon: "camera", title: "a.camera_switch", hint: "a.camera_hint", part: "A6" }, () => [
    banner("warning", ["a.camera_watching", "sample.office"], button("screens.stop", { danger: true })),
    card("a.camera_picture", { icon: "camera" }, screenPicture("a.camera_picture", "room"), box("choices", button("camera.flip", { icon: "switchCamera" }), button("camera.light", { icon: "light" }), choice("screens.quality", [["hd", "720p"], ["fhd", "1080p"], ["uhd", "4K"]], { key: "camera-quality" }))),
    allowPc([["camera", "a.may_camera"]])]);
}

function people() {
  return feature("people", { icon: "messages", title: "a.people_switch", hint: "a.people_hint", part: "A7" }, () => [
    listCard("a.people_android", { icon: "firewall", description: "a.people_android_hint" }, row("messages", "messages.messages", { hint: "a.not_allowed" }, button("a.allow")), row("calls", "messages.calls", { hint: "a.not_allowed" }, button("a.allow")), row("photos", "photos.photos", { hint: "a.not_allowed", part: "A5" }, button("a.allow")), row("files", "photos.files", { hint: "a.not_allowed", part: "A5" }, button("a.allow"))),
    allowPc([["messages", "a.may_messages"], ["calls", "a.may_calls"], ["photos", "a.may_photos"], ["folder", "a.may_files"]])]);
}

function continueHere() {
  return feature("continue", { icon: "continue", title: "continue.switch", hint: "continue.hint", part: "6" }, () => [
    listCard("continue.open", { icon: "pc" }, ...[["browser", "continue.sample1", "continue.page"], ["document", "Report 2026.docx", "continue.document"]].map(([name, title, kind]) => box("entry", box("icon soft", icon(name)), box("about", heading(title, "h3"), hint(["ui.pair", kind, "sample.office"])), box("choices", button("continue.here", { primary: true }))))),
    card("a.continue_send", { icon: "phone", description: "a.continue_send_hint" }), hint("continue.privateHint"), allowPc([["continue", "a.may_get_open"], ["pc", "a.may_offer_open"]])]);
}

function activity() {
  if (view.state === "empty") return [plannedNote("A3"), stateCard("empty", "activity")];
  return [plannedNote("A3"), listCard("activity.today", { icon: "activity" }, ...[["nearby", "activity.connected", "10:44"], ["files", "activity.received", "10:41"], ["firewall", "activity.allowed", "09:58"]].map(([name, words, time]) => box("entry", box("icon soft", icon(name)), box("about", element("p", { textContent: say([words, "sample.office"]) }), hint(time))))), hint("activity.privacy")];
}

function general() {
  return [
    view.state === "permission" ? banner("warning", "a.notice_refused", button("a.open_settings")) : null,
    view.state === "error" ? banner("error", "a.settings_not_saved") : null,
    listCard(null, {}, row("phone", "a.general_name", { hint: "a.general_name_hint", part: "~A1" }, line("sample.phone")), row("language", "settings.language", { hint: "a.general_language_hint" }), row("appearance", "settings.theme", { hint: "a.general_theme_hint" })),
    listCard("a.general_background", {}, switchRow("connect", "a.connect_stay", { hint: "a.connect_stay_hint", part: "~A1" }), row("battery", "a.general_battery", { hint: "a.general_battery_hint", part: "~A1" }, button("ui.open")), row("notifications", "a.general_notices", { hint: "a.general_notices_hint", part: "~A1" }, button("ui.open"))),
    listCard("a.general_outside", { description: "a.general_outside_hint" }, row("widgets", "a.general_widgets", { part: "A2" }, button("ui.open", { onclick: () => { view.place = "widgets"; refresh(); } })), row("features", "a.general_tiles", { hint: "a.general_tiles_hint", part: "A3" })),
    listCard("a.general_unlock", { icon: "fingerprint" }, switchRow("pc", "a.general_unlock_pc", { hint: "protected.phoneHint", part: "A8" }), switchRow("phone", "a.general_unlock_phone", { hint: "devices.unlockPhoneHint", part: "A8" })),
    listCard("settings.about", {}, row("about", "Lazy Control", { hint: "sample.version" }), row("document", "a.page_licences", { hint: "about.licenceHint" }, button("ui.open")), row("firewall", "settings.noServer", { hint: "settings.noServerHint" }))
  ];
}

function more() {
  return [listCard(null, {}, ...Object.entries(PAGES).filter(([, page]) => page.more).map(([id, page]) => element("button", { type: "button", className: "row link-row", onclick: () => go(id) }, labelled(page.icon, page.title, null, page.part), icon("right"))))];
}

const FULL = ["normal", "empty", "offline", "off", "permission", "error"];
const PAGES = {
  home: { title: "a.page_home", icon: "home", part: "~A1", render: home, states: ["normal", "empty", "offline", "error"] },
  connect: { title: "a.page_connect", icon: "connect", part: "~A1", render: connect, states: ["normal", "empty", "offline", "permission", "error"] },
  screen: { title: "a.page_screen", icon: "screens", part: "A6", render: screen, states: ["normal", "offline", "off", "permission", "error"] },
  files: { title: "a.page_files", icon: "files", part: "~A1", render: files, states: FULL },
  more: { title: "a.page_more", icon: "more", render: more },
  clipboard: { title: "nav.clipboard", icon: "clipboard", part: "A3", render: clipboard, states: FULL, more: true },
  notifications: { title: "nav.notifications", icon: "notifications", part: "A3", render: notifications, states: FULL, more: true },
  remote: { title: "nav.remote", icon: "remote", part: "A4", render: remote, states: ["normal", "offline", "off", "permission", "error"], more: true },
  sound: { title: "nav.sound", icon: "sound", part: "A6", render: sound, states: FULL, more: true },
  camera: { title: "nav.camera", icon: "camera", part: "A6", render: camera, states: ["normal", "offline", "off", "permission", "error"], more: true },
  people: { title: "a.page_people", icon: "messages", part: "A7", render: people, states: ["normal", "off", "permission", "error"], more: true },
  continue: { title: "nav.continue", icon: "continue", part: "6", render: continueHere, states: ["normal", "empty", "offline", "off", "error"], more: true },
  activity: { title: "nav.activity", icon: "activity", part: "A3", render: activity, states: ["normal", "empty"], more: true },
  general: { title: "settings.general", icon: "settings", render: general, states: ["normal", "permission", "error"], more: true }
};

function statusBar() {
  return element("div", { className: "phone-status", "aria-hidden": "true" }, line("10:45"), box("choices", icon("nearby"), icon("battery")));
}

function tabItem([id, page]) {
  const current = view.page === id;
  const inside = id === "more" && PAGES[view.page].more;
  return element("button", { type: "button", title: say(page.title), className: `nav-item ${page.more ? "only-wide" : ""} ${id === "more" ? "only-narrow" : ""} ${inside ? "inside" : ""}`, "aria-current": current ? "page" : inside ? "true" : null, onclick: () => go(id) }, box("tab-icon", icon(page.icon)), line(page.title, "words"));
}

function renderApp() {
  if (view.place === "share") return sharePage();
  if (view.place === "notice") return noticeShade();
  if (view.place === "widgets") return widgetScreen();
  const page = PAGES[view.page];
  const connected = !["empty", "offline"].includes(view.state);
  return element("div", { className: "app android" }, statusBar(),
    element("header", {}, page.more ? button("a.back", { icon: "back", iconOnly: true, quiet: true, className: "only-narrow", onclick: () => go("more") }) : null, element("div", {}, element("h1", { textContent: say(page.title) }), element("p", { className: `status ${connected ? "active" : ""}`, textContent: say(connected ? ["a.connected_to", "sample.office"] : "a.home_none") }))),
    element("main", {}, element("section", {}, ...page.render().flat(Infinity).filter(Boolean))),
    element("nav", { "aria-label": say("nav.label") }, element("div", { className: "brand only-wide" }, logo(), line("Lazy Control")), ...Object.entries(PAGES).map(tabItem)));
}

function sharePage() {
  const nobody = view.state === "offline";
  return element("div", { className: "app android sheet-page" }, statusBar(), element("main", {}, element("section", { className: "sheet", "aria-labelledby": "share-title" }, plannedNote("~A1"),
    element("h1", { id: "share-title", textContent: say("a.share_title") }), box("entry", box("thumb", icon("photos")), box("about", heading(["a.share_files", "3"], "h2"), hint("48 MB"))),
    nobody ? banner("warning", "a.share_no_pc") : box("stack", heading("a.files_receiver", "h2"), segmented("a.files_receiver", PCS.map(pc => [pc.id, pc.name, pc.icon]), recall("share", "office"), id => { memory.set("share", id); refresh(); }, "wide")),
    listCard(null, { }, element("button", { type: "button", className: "row link-row", onclick: () => sampleOnly(say("a.share_clipboard")) }, labelled("clipboard", "a.share_clipboard", null, "A3")), element("button", { type: "button", className: "row link-row", onclick: () => sampleOnly(say("a.share_open")) }, labelled("browser", "a.share_open", null, "6"))),
    box("choices fill", button("a.cancel", { onclick: () => { view.place = "app"; refresh(); } }), button("a.share_send", { icon: "send", primary: true, disabled: nobody, onclick: () => toast(["a.share_sent", recall("share", "office") === "office" ? "sample.office" : "sample.laptop"]) })))));
}

function noticeShade() {
  const notice = (name, title, words, part, ...children) => element("article", { className: "popup" }, box("head", box("icon", icon(name)), box("about", element("h2", { className: "title" }, line(title), mark(part)), hint(words))), ...children);
  return element("div", { className: "app android outside" }, statusBar(), element("main", {}, element("section", {}, heading("a.shade_title", "h1"),
    box("deck", ...[["clipboard", "a.clipboard_send"], ["touchpad", "remote.touchpad"]].map(([name, words]) => button(words, { icon: name })), box("choices", mark("A3"))),
    notice("incoming", "Video 2026.mp4", ["files.summary", ["a.files_from", "sample.office"], ["a.files_progress", "3.1 GB", "5 GB"], ["a.notice_speed", "84 MB"]], "~A1", progress(62, "Video 2026.mp4"), box("choices fill", button("a.files_pause", { icon: "pause" }), button("a.cancel", { icon: "cancel" }))),
    notice("connect", "a.notice_ready", "sample.office", "~A1"),
    notice("media", "sound.song", ["ui.pair", "sound.artist", "sample.office"], "A3", box("choices", button("sound.previous", { icon: "previous", iconOnly: true }), button("files.pause", { icon: "pause", iconOnly: true, primary: true }), button("sound.next", { icon: "skip", iconOnly: true }))),
    notice("sharedFolder", "notices.app.backup", "notices.sample3", "A3"),
    notice("screens", ["screens.watching", "sample.office"], "a.screen_hint", "A6", box("choices", button("screens.stopSharing", { danger: true }))),
    notice("sound", ["a.sound_heard", "sample.office"], "a.shade_running", "A6", box("choices", button("screens.stop", { danger: true }))),
    notice("microphone", ["a.sound_microphone_used", "sample.office"], "a.shade_running", "A6", box("choices", button("screens.stop", { danger: true }))),
    notice("camera", ["a.camera_watching", "sample.office"], "a.camera_hint", "A6", box("choices", button("screens.stop", { danger: true }))))));
}

function widgetScreen() {
  const widget = (title, ...children) => element("section", { className: "popup" }, element("h2", { textContent: say(title) }), ...children);
  const value = (label, amount) => box("figure", element("strong", { textContent: amount }), line(label, "hint"));
  return element("div", { className: "app android outside" }, statusBar(), element("main", {}, element("section", {}, box("row", heading("a.widgets_title", "h1"), mark("A2")),
    widget("sample.office", box("figures", value("a.widget_processor", "18%"), value("a.widget_memory", "46%"), value("a.widget_battery", "82%")), box("row", hint(["a.widget_read", "10:42"]), button("a.widget_refresh", { icon: "refresh", iconOnly: true }))),
    widget("sound.playing", box("entry", element("span", { className: "cover" }), box("about", heading("sound.song", "h3"), hint("sound.artist"))), box("choices", button("sound.previous", { icon: "previous", iconOnly: true }), button("a.widget_play", { icon: "play", iconOnly: true, primary: true }), button("sound.next", { icon: "skip", iconOnly: true }))),
    widget("a.widget_send", box("choices fill", button("a.page_files", { icon: "files" }), button("nav.clipboard", { icon: "clipboard" }), button("a.widget_photo", { icon: "camera" }))),
    widget("a.widget_quick", box("deck", ...[["lock", "manage.lock"], ["sleep", "manage.sleep"], ["wake", "manage.wake"], ["touchpad", "remote.touchpad"]].map(([name, words]) => button(words, { icon: name })))),
    hint("a.widgets_hint"))));
}

start({
  name: "android",
  pages: PAGES,
  places: [["app", "a.place_app"], ["share", "a.place_share"], ["notice", "a.place_notice"], ["widgets", "a.place_widgets"], ["pairing", "bar.place.pairing"]],
  sizes: [["phone", "a.size_phone"], ["wide", "a.size_wide"], ["tablet", "a.size_tablet"], ["fill", "bar.size.fill"]],
  other: { file: "windows.html", icon: "pc", label: "bar.toWindows" },
  render: renderApp,
  onplace: place => { if (place === "pairing") openPairing(); }
});
