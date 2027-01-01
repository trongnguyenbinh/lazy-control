use crate::pages::Page;
use crate::sections::{Place, Section, section};
use crate::widgets::{TOUCH, button, card, column, keys, portrait, row, rows, text};
use crate::window::{State, Window, wait};
use crate::{devices, settings, texts};
use adw::prelude::*;
use lazy_app::{DeviceKind, DeviceView, LinkState, Options, Permission, say, t};
use std::rc::Rc;

const MOST: usize = 5;

pub fn sections<'a>(own: &'a Rc<Window>, state: &'a State) -> Vec<Section<'a>> {
    let snapshot = &state.snapshot;
    let mut all: Vec<_> = wait(snapshot).into_iter().collect();
    if snapshot.devices.is_empty() {
        all.push(section(Place::Top, "start", || start(own)));
    } else {
        all.push(section(Place::Left, ("devices", &snapshot.devices), || your_devices(own, &snapshot.devices)));
    }
    all.extend(settings::missing(own, state.allowed));
    all.push(section(Place::Right, ("input", &snapshot.name, &snapshot.devices, &snapshot.control, snapshot.is_finishing, snapshot.options), || {
        input(own, state)
    }));
    all
}

fn start(own: &Rc<Window>) -> gtk::Box {
    let card = card("list-add-symbolic", t("home.start"), None);
    card.append(&text(t("home.startHint"), "dim-label"));
    for (number, words) in [t("home.step1"), t("home.step2"), t("home.step3")].into_iter().enumerate() {
        let line = gtk::Box::new(gtk::Orientation::Horizontal, 12);
        line.append(&gtk::Label::builder().label((number + 1).to_string()).valign(gtk::Align::Start).css_classes(["number"]).build());
        let words = text(words, "");
        words.set_hexpand(true);
        line.append(&words);
        card.append(&line);
    }
    let add = button("add", t("page.add"), "suggested-action", own.later(|own| own.go(Page::Add)));
    add.set_halign(gtk::Align::Start);
    card.append(&add);
    card
}

fn your_devices(own: &Rc<Window>, devices: &[DeviceView]) -> gtk::Box {
    let all = button("all", t("home.all"), "flat", own.later(|own| own.go(Page::Devices)));
    let card = card("computer-symbolic", t("home.devices"), Some(all));
    card.append(&rows(
        t("home.devices"),
        devices.iter().take(MOST).map(|device| {
            let row = row("", &device.name, texts::link(device));
            row.add_prefix(&portrait(device));
            let id = device.id.clone();
            let open = gtk::Button::builder()
                .name(format!("open-{}", device.id))
                .icon_name("go-next-symbolic")
                .valign(gtk::Align::Center)
                .width_request(TOUCH)
                .height_request(TOUCH)
                .build();
            crate::widgets::name_button(&open, &say("rights.of", &[&device.name]));
            let act = own.later(move |own| own.go_to_rights(&id));
            open.connect_clicked(move |_| act());
            row.add_suffix(&open);
            row.set_activatable_widget(Some(&open));
            row.upcast()
        }),
    ));
    card
}

fn input(own: &Rc<Window>, state: &State) -> gtk::Box {
    let snapshot = &state.snapshot;
    let card = card("input-mouse-symbolic", t("home.input"), None);
    card.append(&text(&texts::control(snapshot), "strong"));
    let ways = column(6);
    let computers = snapshot.devices.iter().filter(|device| device.kind == DeviceKind::Computer && device.link == LinkState::Connected);
    let mut is_placed = true;
    for device in computers {
        is_placed &= device.side.is_some();
        ways.append(&text(&devices::way(&snapshot.name, device), "dim-label"));
        if device.permission == Permission::Denied {
            ways.append(&text(&say("devices.denied", &[&device.name, &snapshot.name]), "dim-label"));
        }
    }
    ways.set_visible(ways.first_child().is_some());
    card.append(&ways);
    if !is_placed {
        let place = button("place", t("system.toDevices"), "", own.later(|own| own.go(Page::Devices)));
        place.set_halign(gtk::Align::Start);
        card.append(&place);
    }
    card.append(&rows(t("home.input"), [take_back(&snapshot.options)]));
    card
}

pub fn take_back(options: &Options) -> gtk::Widget {
    let row = row("", t("control.takeBack"), t("keys.takeBackHint"));
    row.add_suffix(&keys(&texts::shortcut(options)));
    row.upcast()
}
