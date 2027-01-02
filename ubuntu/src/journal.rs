use crate::sections::{Place, Section, section};
use crate::widgets::{button, card, row, rows, text};
use crate::window::{State, Window};
use adw::prelude::*;
use gtk::{gio, glib};
use lazy_app::{JournalLine, t};
use std::rc::Rc;

const MOST: usize = 200;

pub fn sections<'a>(own: &'a Rc<Window>, state: &'a State) -> Vec<Section<'a>> {
    let lines = &state.journal[..state.journal.len().min(MOST)];
    vec![section(Place::Top, ("about", state.is_detailed), || about(own, state.is_detailed)), section(Place::Top, ("recent", lines), || recent(own, lines))]
}

fn about(own: &Rc<Window>, is_detailed: bool) -> gtk::Box {
    let card = card("", "", None);
    card.append(&text(t("journal.about"), "dim-label"));
    let detail = adw::SwitchRow::builder().name("detail").title(t("journal.detail")).subtitle(t("journal.detailHint")).active(is_detailed).build();
    let weak = Rc::downgrade(own);
    detail.connect_active_notify(move |row| {
        if let Some(own) = weak.upgrade() {
            own.engine(|engine| engine.set_detailed(row.is_active()));
        }
    });
    card.append(&rows(t("journal.detail"), [detail.upcast()]));
    card
}

fn recent(own: &Rc<Window>, lines: &[JournalLine]) -> gtk::Box {
    let export = button("export", t("journal.export"), "", own.later(export));
    let card = card("document-open-recent-symbolic", t("journal.recent"), Some(export));
    if lines.is_empty() {
        card.append(&text(t("journal.empty"), "dim-label"));
        return card;
    }
    card.append(&rows(
        t("journal.recent"),
        lines.iter().enumerate().map(|(number, line)| {
            let at = glib::DateTime::from_unix_local(line.at as i64).and_then(|at| at.format("%d/%m %H:%M:%S")).map(String::from).unwrap_or_default();
            let row = row("", &line.text, &at);
            row.set_widget_name(&format!("line-{}", lines.len() - number));
            if line.is_fault {
                let sign = gtk::Image::builder().icon_name("dialog-warning-symbolic").css_classes(["fault"]).build();
                sign.update_property(&[gtk::accessible::Property::Label(t("journal.fault"))]);
                row.add_prefix(&sign);
            }
            row.upcast()
        }),
    ));
    card
}

fn export(own: &Rc<Window>) {
    own.engine(|engine| {
        let text = engine.journal_text();
        let chooser = gtk::FileDialog::builder().title(t("journal.exportTitle")).initial_name("lazy-control-journal-ubuntu.json").build();
        chooser.save(Some(&own.window), gio::Cancellable::NONE, move |place| {
            if let Ok(place) = place {
                let _ = place.replace_contents(text.as_bytes(), None, false, gio::FileCreateFlags::PRIVATE, gio::Cancellable::NONE);
            }
        });
    });
}
