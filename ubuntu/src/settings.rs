use crate::home::take_back;
use crate::language::Language;
use crate::sections::{Place, Section, section};
use crate::start::{Allowed, Failure};
use crate::widgets::{button, card, note, row, rows};
use crate::window::{State, Window};
use crate::{capture, play};
use adw::prelude::*;
use gtk::glib;
use lazy_app::t;
use std::path::Path;
use std::rc::Rc;

const LICENCES: &str = "/usr/share/doc/lazy-control/Licences.txt";

pub fn sections<'a>(own: &'a Rc<Window>, state: &'a State) -> Vec<Section<'a>> {
    let (allowed, options) = (state.allowed, state.snapshot.options);
    vec![
        section(Place::Top, ("language", own.language.get().title()), || language(own)),
        section(Place::Top, ("access", allowed), move || access(own, allowed, true)),
        section(Place::Top, ("keys", options), move || {
            let card = card("input-keyboard-symbolic", t("home.input"), None);
            card.append(&rows(t("home.input"), [take_back(&options)]));
            card
        }),
        section(Place::Top, "app", || app(own)),
    ]
}

pub fn missing(own: &Rc<Window>, allowed: Allowed) -> Option<Section<'_>> {
    let is_enough = allowed.captures && allowed.plays && allowed.clipboard && allowed.failure.is_none();
    (!is_enough).then(|| section(Place::Top, ("missing", allowed), move || access(own, allowed, false)))
}

fn language(own: &Rc<Window>) -> gtk::Box {
    let names = gtk::StringList::new(&Language::ALL.map(Language::title));
    let place = Language::ALL.iter().position(|language| *language == own.language.get()).unwrap_or(0);
    let row = adw::ComboRow::builder().name("language").title(t("language.title")).model(&names).selected(place as u32).build();
    row.add_prefix(&gtk::Image::from_icon_name("preferences-desktop-locale-symbolic"));
    let weak = Rc::downgrade(own);
    row.connect_selected_notify(move |row| {
        let (weak, language) = (weak.clone(), Language::ALL[row.selected() as usize % Language::ALL.len()]);
        glib::idle_add_local_once(move || {
            if let Some(own) = weak.upgrade() {
                own.speak(language);
            }
        });
    });
    let card = card("", "", None);
    card.append(&rows(t("language.title"), [row.upcast()]));
    card
}

fn access(own: &Rc<Window>, allowed: Allowed, is_whole: bool) -> gtk::Box {
    let card = card("security-high-symbolic", t("gnome.title"), None);
    if let Some(failure) = allowed.failure {
        let words = match failure {
            Failure::Capture => t("gnome.captureFailed"),
            Failure::Control => t("gnome.controlFailed"),
        };
        card.append(&note(words, "warning"));
    }
    let mut all: Vec<gtk::Widget> = Vec::new();
    if is_whole || !allowed.captures {
        let allow = own.later(|own| own.parts(|parts| drop(parts.captures.send(capture::Wish::Allow))));
        all.push(permission("allow-capture", "input-mouse-symbolic", t("gnome.capture"), t("gnome.captureHint"), allowed.captures, allow));
    }
    if is_whole || !allowed.plays {
        let allow = own.later(|own| own.parts(|parts| drop(parts.plays.send(play::Wish::Allow))));
        all.push(permission("allow-play", "computer-symbolic", t("gnome.control"), t("gnome.controlHint"), allowed.plays, allow));
    }
    if allowed.plays && !allowed.clipboard {
        all.push(row("dialog-warning-symbolic", t("gnome.clipboard"), t("gnome.clipboardHint")).upcast());
    }
    if !all.is_empty() {
        card.append(&rows(t("gnome.title"), all));
    }
    card
}

fn permission(name: &str, icon: &str, title: &str, hint: &str, is_on: bool, allow: impl Fn() + 'static) -> gtk::Widget {
    let row = row(icon, title, hint);
    if is_on {
        row.add_suffix(&gtk::Label::builder().label(t("system.on")).css_classes(["on"]).build());
    } else {
        let button = button(name, t("do.allow"), "suggested-action", allow);
        button.update_property(&[gtk::accessible::Property::Description(title)]);
        row.add_suffix(&button);
    }
    row.upcast()
}

fn app(own: &Rc<Window>) -> gtk::Box {
    let card = card("", "", None);
    if Path::new(LICENCES).exists() {
        let row = row("text-x-generic-symbolic", t("page.licences"), t("licences.hint"));
        let open = own.later(|own| {
            let file = gtk::gio::File::for_path(LICENCES);
            gtk::FileLauncher::new(Some(&file)).launch(Some(&own.window), gtk::gio::Cancellable::NONE, |_| {});
        });
        row.add_suffix(&button("licences", t("do.open"), "", open));
        card.append(&rows(t("page.licences"), [row.upcast()]));
    }
    let quit = button("quit", t("do.quit"), "", own.later(|own| own.quit()));
    quit.set_halign(gtk::Align::Start);
    card.append(&quit);
    card
}
