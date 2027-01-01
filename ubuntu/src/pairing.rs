use crate::sections::{Place, Section, section};
use crate::texts;
use crate::widgets::{TOUCH, button, card, column, heading, note, row, rows, text};
use crate::window::{State, Window, wait};
use adw::prelude::*;
use lazy_app::{PairingView, say, t};
use std::rc::Rc;

pub fn sections<'a>(own: &'a Rc<Window>, state: &'a State) -> Vec<Section<'a>> {
    let snapshot = &state.snapshot;
    let mut all: Vec<_> = wait(snapshot).into_iter().collect();
    let is_open = snapshot.trust_wait_seconds == 0;
    match &snapshot.pairing {
        PairingView::Closed | PairingView::Waiting | PairingView::Failed { .. } => {
            if let PairingView::Failed { fault } = &snapshot.pairing {
                all.push(section(Place::Top, ("fault", fault), || note(&texts::fault(*fault), "bad")));
            }
            all.push(section(Place::Top, ("form", is_open), move || form(own, is_open)));
            if let Some(address) = &state.address {
                all.push(section(Place::Top, ("address", address), || {
                    let card = card("", "", None);
                    let row = row("network-wired-symbolic", &say("pair.own", &[address]), t("pair.ownHint"));
                    row.set_title_selectable(true);
                    card.append(&rows(t("page.add"), [row.upcast()]));
                    card
                }));
            }
        }
        PairingView::Calling { address } => all.push(section(Place::Top, ("calling", address), || {
            let card = card("", "", None);
            card.append(&heading(&say("pair.calling", &[address]), "title-3", 2));
            card.append(&text(t("pair.waiting"), "dim-label"));
            card.append(&cancel(own, t("do.cancel")));
            card
        })),
        PairingView::Compare { name, digits, is_confirmed, can_confirm, seconds_left } => {
            all.push(section(Place::Top, ("compare", name, digits, is_confirmed, can_confirm), || compare(own, name, digits, *is_confirmed, *can_confirm)));
            all.push(section(Place::Top, ("left", seconds_left), || {
                let left = column(8);
                let bar = gtk::ProgressBar::builder().fraction(*seconds_left as f64 / 60.0).build();
                bar.update_property(&[gtk::accessible::Property::Label(t("pair.timeLeft"))]);
                left.append(&bar);
                left.append(&text(&say("pair.secondsLeft", &[&seconds_left.to_string()]), "dim-label"));
                left
            }));
        }
        PairingView::Paired { id, name } => all.push(section(Place::Top, ("paired", id, name), || {
            let card = card("", "", None);
            card.append(&note(&say("pair.done", &[name]), "good"));
            card.append(&text(t("pair.doneHint"), ""));
            let id = id.clone();
            let done = button("done", t("pair.openRights"), "suggested-action", own.later(move |own| own.go_to_rights(&id)));
            done.set_halign(gtk::Align::Start);
            card.append(&done);
            card
        })),
    }
    all
}

fn cancel(own: &Rc<Window>, label: &str) -> gtk::Button {
    button("cancel", label, "", own.later(|own| own.engine(|engine| engine.cancel_pairing())))
}

fn compare(own: &Rc<Window>, name: &str, digits: &str, is_confirmed: bool, can_confirm: bool) -> gtk::Box {
    let card = card("", "", None);
    card.append(&heading(&say("pair.with", &[name]), "title-3", 2));
    card.append(&text(&if is_confirmed { say("pair.confirmed", &[name]) } else { t("pair.compare").into() }, ""));
    let number = text(&texts::spaced(digits), "digits");
    number.set_xalign(0.5);
    card.append(&number);
    let choices = gtk::Box::builder().spacing(8).homogeneous(true).build();
    choices.append(&cancel(own, if is_confirmed { t("pair.stop") } else { t("pair.differ") }));
    let agree = if is_confirmed { t("pair.isConfirmed").into() } else { say("pair.match", &[&texts::spaced(digits)]) };
    let shown = digits.to_owned();
    let same = button(
        "same",
        &agree,
        "suggested-action",
        own.later(move |own| {
            own.engine(|engine| {
                engine.confirm(shown.clone());
            })
        }),
    );
    same.set_sensitive(can_confirm);
    choices.append(&same);
    card.append(&choices);
    card
}

fn form(own: &Rc<Window>, is_open: bool) -> gtk::Box {
    let card = card("network-wired-symbolic", t("pair.address"), None);
    let entry = gtk::Entry::builder()
        .name("address")
        .text(own.typed.borrow().as_str())
        .placeholder_text(say("pair.example", &[texts::EXAMPLE]))
        .height_request(TOUCH)
        .sensitive(is_open)
        .build();
    entry.update_property(&[gtk::accessible::Property::Label(t("pair.address"))]);
    let weak = Rc::downgrade(own);
    entry.connect_changed(move |entry| {
        if let Some(own) = weak.upgrade() {
            *own.typed.borrow_mut() = entry.text().into();
        }
    });
    let enter = own.later(call);
    entry.connect_activate(move |_| enter());
    card.append(&entry);
    card.append(&text(t("pair.how"), "dim-label"));
    let go = button("call", t("pair.go"), "suggested-action", own.later(call));
    go.set_halign(gtk::Align::Start);
    go.set_sensitive(is_open);
    card.append(&go);
    card
}

fn call(own: &Rc<Window>) {
    let typed = own.typed.borrow().clone();
    own.engine(|engine| engine.call(typed));
}
