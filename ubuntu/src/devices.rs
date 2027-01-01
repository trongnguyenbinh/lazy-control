use crate::pages::Page;
use crate::sections::{Place, Section, section};
use crate::widgets::{button, card, column, name_button, portrait, row, rows, text};
use crate::window::{State, Window, wait};
use crate::{settings, texts};
use adw::prelude::*;
use gtk::glib;
use lazy_app::{DeviceKind, DeviceView, LinkState, Permission, Right, Side, say, t};
use std::rc::Rc;

pub fn sections<'a>(own: &'a Rc<Window>, state: &'a State) -> Vec<Section<'a>> {
    let snapshot = &state.snapshot;
    let mut all: Vec<_> = settings::missing(own, state.allowed).into_iter().collect();
    if snapshot.devices.is_empty() {
        all.push(nobody(own));
    }
    for device in &snapshot.devices {
        all.push(section(Place::Top, ("device", &snapshot.name, device), || device_card(own, &snapshot.name, device)));
    }
    all
}

fn nobody(own: &Rc<Window>) -> Section<'_> {
    section(Place::Top, "nobody", || {
        let card = card("", "", None);
        let row = row("computer-symbolic", t("devices.noneShort"), t("devices.noneHint"));
        row.add_suffix(&button("pair", t("page.add"), "suggested-action", own.later(|own| own.go(Page::Add))));
        card.append(&rows(t("page.devices"), [row.upcast()]));
        card
    })
}

pub fn way(own: &str, device: &DeviceView) -> String {
    match device.side {
        Some(side) => say("devices.edges", &[texts::side(side), own, &device.name, texts::side(texts::opposite(side))]),
        None => say("devices.placeUnset", &[&device.name]),
    }
}

fn device_card(own: &Rc<Window>, name: &str, device: &DeviceView) -> gtk::Box {
    let card = card("", "", None);
    let top = gtk::Box::new(gtk::Orientation::Horizontal, 12);
    top.append(&portrait(device));
    let words = column(2);
    words.set_hexpand(true);
    words.set_valign(gtk::Align::Center);
    let title = crate::widgets::heading(&device.name, "heading", 2);
    title.set_wrap(true);
    words.append(&title);
    words.append(&text(texts::link(device), "dim-label"));
    top.append(&words);
    card.append(&top);
    if device.kind == DeviceKind::Computer {
        card.append(&place(own, name, device));
    }
    if device.permission == Permission::Denied {
        card.append(&text(&say("devices.denied", &[&device.name, name]), "dim-label"));
    }
    let actions = gtk::Box::new(gtk::Orientation::Horizontal, 8);
    if device.kind == DeviceKind::Computer {
        let (id, is_wanted) = (device.id.clone(), device.link == LinkState::Off);
        let label = if is_wanted { t("do.connect") } else { t("do.disconnect") };
        actions.append(&button(&format!("link-{id}"), label, "", own.later(move |own| own.engine(|engine| engine.connect(id.clone(), is_wanted)))));
    }
    let id = device.id.clone();
    let rights = button(&format!("rights-{id}"), t("page.permissions"), "", own.later(move |own| own.go_to_rights(&id)));
    name_button(&rights, &say("rights.of", &[&device.name]));
    actions.append(&rights);
    let (id, called) = (device.id.clone(), device.name.clone());
    let forget = button(&format!("forget-{id}"), t("do.unpair"), "remove", own.later(move |own| ask_forget(own, &id, &called)));
    name_button(&forget, &say("do.unpairName", &[&device.name]));
    actions.append(&forget);
    card.append(&actions);
    card
}

fn place(own: &Rc<Window>, name: &str, device: &DeviceView) -> gtk::Box {
    let all = column(8);
    let title = say("devices.place", &[&device.name]);
    all.append(&text(&title, "strong"));
    let choices = gtk::Box::builder().css_classes(["linked"]).halign(gtk::Align::Start).accessible_role(gtk::AccessibleRole::RadioGroup).build();
    choices.update_property(&[gtk::accessible::Property::Label(&title)]);
    let sides = [(Side::Left, t("side.left")), (Side::Top, t("side.top")), (Side::Right, t("side.right"))];
    let mut first: Option<gtk::ToggleButton> = None;
    for (side, label) in sides {
        let choice = gtk::ToggleButton::builder()
            .name(format!("place-{label}-{}", device.id))
            .label(label)
            .height_request(crate::widgets::TOUCH)
            .active(device.side == Some(side))
            .build();
        choice.set_group(first.as_ref());
        let id = device.id.clone();
        let put = own.later(move |own| own.engine(|engine| engine.put(id.clone(), side)));
        choice.connect_toggled(move |choice| {
            if choice.is_active() {
                put();
            }
        });
        choices.append(&choice);
        first.get_or_insert(choice);
    }
    all.append(&choices);
    all.append(&text(&way(name, device), "dim-label"));
    all
}

fn ask_forget(own: &Rc<Window>, id: &str, name: &str) {
    let dialog = gtk::AlertDialog::builder()
        .modal(true)
        .message(say("unpair.ask", &[name]))
        .detail(t("unpair.hint"))
        .buttons([t("do.cancel"), t("do.unpair")])
        .cancel_button(0)
        .default_button(0)
        .build();
    let (weak, id) = (Rc::downgrade(own), id.to_owned());
    dialog.choose(Some(&own.window), gtk::gio::Cancellable::NONE, move |answer| {
        if let (Ok(1), Some(own)) = (answer, weak.upgrade()) {
            own.engine(|engine| engine.forget(id));
        }
    });
}

pub fn rights<'a>(own: &'a Rc<Window>, state: &'a State) -> Vec<Section<'a>> {
    let snapshot = &state.snapshot;
    let mut all: Vec<_> = wait(snapshot).into_iter().collect();
    let chosen = own.chosen.borrow();
    let at = snapshot.devices.iter().position(|device| Some(&device.id) == chosen.as_ref()).unwrap_or(0);
    let Some(device) = snapshot.devices.get(at) else {
        all.push(nobody(own));
        return all;
    };
    let names: Vec<(&str, &str)> = snapshot.devices.iter().map(|device| (device.id.as_str(), device.name.as_str())).collect();
    if names.len() > 1 {
        all.push(section(Place::Top, ("which", at, &names), {
            let names = names.clone();
            move || which(own, at, &names)
        }));
    }
    let is_open = snapshot.trust_wait_seconds == 0;
    all.push(section(Place::Top, ("rights", &device.id, &device.name, device.kind, device.rights, is_open), move || switches(own, device, is_open)));
    all
}

fn which(own: &Rc<Window>, at: usize, devices: &[(&str, &str)]) -> gtk::Box {
    let names: Vec<&str> = devices.iter().map(|(_, name)| *name).collect();
    let ids: Vec<String> = devices.iter().map(|(id, _)| id.to_string()).collect();
    let row = adw::ComboRow::builder().name("which").title(t("page.devices")).model(&gtk::StringList::new(&names)).selected(at as u32).build();
    let weak = Rc::downgrade(own);
    row.connect_selected_notify(move |row| {
        let (weak, id) = (weak.clone(), ids.get(row.selected() as usize).cloned());
        glib::idle_add_local_once(move || {
            if let (Some(own), Some(id)) = (weak.upgrade(), id) {
                own.go_to_rights(&id);
            }
        });
    });
    let card = card("", "", None);
    card.append(&rows(t("page.devices"), [row.upcast()]));
    card
}

fn switches(own: &Rc<Window>, device: &DeviceView, is_open: bool) -> gtk::Box {
    let is_phone = device.kind == DeviceKind::Phone;
    let rights = device.rights;
    let title = say("rights.of", &[&device.name]);
    let card = card("security-high-symbolic", &title, None);
    let all = [
        (t("rights.control"), if is_phone { t("rights.controlPhone") } else { t("rights.controlHint") }, rights.controls, Right::Controls),
        (t("rights.gets"), if is_phone { t("rights.getsPhone") } else { t("rights.getsHint") }, rights.gets_clipboard, Right::GetsClipboard),
        (t("rights.sends"), if is_phone { t("rights.sendsPhone") } else { t("rights.sendsHint") }, rights.sends_clipboard, Right::SendsClipboard),
    ];
    card.append(&rows(
        &title,
        all.into_iter().enumerate().map(|(number, (title, hint, is_on, right))| {
            let row = adw::SwitchRow::builder().name(format!("right-{number}-{}", device.id)).title(title).subtitle(hint).active(is_on).build();
            row.set_sensitive(is_on || is_open);
            let (weak, id) = (Rc::downgrade(own), device.id.clone());
            row.connect_active_notify(move |row| {
                if let Some(own) = weak.upgrade() {
                    own.engine(|engine| engine.allow(id.clone(), right, row.is_active()));
                }
            });
            row.upcast()
        }),
    ));
    card
}
