use adw::prelude::*;
use gtk::{gio, glib};
use lazy_app::{Engine, t};
use std::sync::Arc;

pub fn open(parent: &adw::ApplicationWindow, engine: &Arc<Engine>) {
    let page = adw::PreferencesPage::new();
    let about = adw::PreferencesGroup::builder().description(t("journal.about")).build();
    let detail = adw::SwitchRow::builder().title(t("journal.detail")).subtitle(t("journal.detailHint")).active(engine.is_detailed()).build();
    let own = engine.clone();
    detail.connect_active_notify(move |row| own.set_detailed(row.is_active()));
    about.add(&detail);
    page.add(&about);
    let group = adw::PreferencesGroup::builder().title(t("journal.recent")).build();
    let lines = engine.journal();
    if lines.is_empty() {
        group.add(&adw::ActionRow::builder().title(t("journal.empty")).build());
    }
    for line in lines.iter().take(200) {
        let at = glib::DateTime::from_unix_local(line.at as i64).and_then(|at| at.format("%d/%m %H:%M:%S")).map(String::from).unwrap_or_default();
        let row = adw::ActionRow::builder().title(glib::markup_escape_text(&line.text)).subtitle(at).build();
        if line.is_fault {
            let sign = gtk::Image::from_icon_name("dialog-warning-symbolic");
            sign.update_property(&[gtk::accessible::Property::Label(t("journal.fault"))]);
            row.add_prefix(&sign);
        }
        group.add(&row);
    }
    page.add(&group);
    let save = gtk::Button::builder().label(t("journal.export")).css_classes(["suggested-action"]).build();
    let bar = adw::HeaderBar::new();
    bar.pack_start(&save);
    let all = adw::ToolbarView::builder().content(&page).build();
    all.add_top_bar(&bar);
    let dialog = adw::Dialog::builder().title(t("page.journal")).content_width(520).content_height(620).child(&all).build();
    let (own, window) = (engine.clone(), parent.clone());
    save.connect_clicked(move |_| {
        let text = own.journal_text();
        let chooser = gtk::FileDialog::builder().title(t("journal.exportTitle")).initial_name("lazy-control-journal-ubuntu.json").build();
        chooser.save(Some(&window), gio::Cancellable::NONE, move |place| {
            if let Ok(place) = place {
                let _ = place.replace_contents(text.as_bytes(), None, false, gio::FileCreateFlags::PRIVATE, gio::Cancellable::NONE);
            }
        });
    });
    dialog.present(Some(parent));
}
