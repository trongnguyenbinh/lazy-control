use crate::pages::Page;
use crate::search::{matches, step};
use crate::texts;
use crate::widgets::{column, row, symbol, text};
use crate::window::Window;
use adw::prelude::*;
use gtk::accessible::{Property, Relation};
use gtk::{gdk, glib};
use lazy_app::{DeviceKind, LinkState, t};
use std::cell::RefCell;
use std::rc::Rc;

type Act = Rc<dyn Fn(&Rc<Window>)>;

struct Found {
    icon: &'static str,
    title: String,
    kind: &'static str,
    act: Act,
}

fn everything(own: &Window) -> Vec<Found> {
    let snapshot = own.state().snapshot;
    let mut all = Vec::new();
    let mut add = |icon, title: String, kind, act: Act| all.push(Found { icon, title, kind, act });
    if texts::is_away(&snapshot) {
        add("edit-undo-symbolic", t("control.takeBack").into(), t("find.command"), Rc::new(|own| own.come_home()));
    }
    for device in &snapshot.devices {
        let id = device.id.clone();
        add(symbol(device), device.name.clone(), t("page.devices"), Rc::new(move |own| own.go_to_rights(&id)));
    }
    for page in Page::ALL {
        add(page.icon(), page.title().into(), t("find.page"), Rc::new(move |own| own.go(page)));
    }
    for device in snapshot.devices.iter().filter(|device| device.kind == DeviceKind::Computer) {
        let (id, is_wanted) = (device.id.clone(), device.link == LinkState::Off);
        let title = format!("{}: {}", if is_wanted { t("do.connect") } else { t("do.disconnect") }, device.name);
        add(symbol(device), title, t("find.command"), Rc::new(move |own| own.engine(|engine| engine.connect(id.clone(), is_wanted))));
    }
    add("application-exit-symbolic", t("do.quit").into(), t("find.command"), Rc::new(|own| own.quit()));
    all
}

struct Search {
    dialog: adw::Dialog,
    entry: gtk::SearchEntry,
    list: gtk::ListBox,
    scroll: gtk::ScrolledWindow,
    none: gtk::Label,
    all: Vec<Found>,
    shown: RefCell<Vec<usize>>,
}

impl Search {
    fn fill(&self) {
        self.list.remove_all();
        let typed = self.entry.text();
        let shown: Vec<usize> = (0..self.all.len()).filter(|at| matches(&self.all[*at].title, &typed)).collect();
        for at in &shown {
            let found = &self.all[*at];
            let row = row(found.icon, &found.title, found.kind);
            row.set_activatable(true);
            row.set_focusable(false);
            self.list.append(&row);
        }
        self.scroll.set_visible(!shown.is_empty());
        self.none.set_visible(shown.is_empty());
        self.shown.replace(shown);
        self.select(0);
    }

    fn select(&self, at: usize) {
        let Some(row) = self.list.row_at_index(at as i32) else { return };
        self.list.select_row(Some(&row));
        self.entry.update_relation(&[Relation::ActiveDescendant(row.upcast_ref())]);
        if let Some(place) = row.compute_bounds(&self.list) {
            self.scroll.vadjustment().clamp_page(place.y() as f64, (place.y() + place.height()) as f64);
        }
    }

    fn run(&self, own: &Rc<Window>, at: i32) {
        let act = self.shown.borrow().get(at as usize).map(|at| self.all[*at].act.clone());
        if let Some(act) = act {
            self.dialog.close();
            act(own);
            own.focus_page();
        }
    }

    fn selected(&self) -> i32 {
        self.list.selected_row().map_or(0, |row| row.index())
    }
}

pub fn open(own: &Rc<Window>) {
    if own.window.visible_dialog().is_some() {
        return;
    }
    let entry = gtk::SearchEntry::builder().placeholder_text(t("find.hint")).search_delay(0).hexpand(true).build();
    entry.update_property(&[Property::Label(t("find.title"))]);
    let list = gtk::ListBox::builder().selection_mode(gtk::SelectionMode::Browse).css_classes(["found"]).build();
    list.update_property(&[Property::Label(t("find.title"))]);
    let scroll = gtk::ScrolledWindow::builder().hscrollbar_policy(gtk::PolicyType::Never).vexpand(true).child(&list).build();
    let none = text(t("find.none"), "dim-label");
    none.set_vexpand(true);
    none.set_xalign(0.5);
    let bar = adw::HeaderBar::builder().title_widget(&entry).build();
    let content = column(0);
    content.append(&scroll);
    content.append(&none);
    let view = adw::ToolbarView::builder().content(&content).build();
    view.add_top_bar(&bar);
    let dialog = adw::Dialog::builder().title(t("find.title")).content_width(520).content_height(460).child(&view).focus_widget(&entry).build();
    let search = Rc::new(Search { dialog, entry, list, scroll, none, all: everything(own), shown: RefCell::default() });
    search.fill();
    let filling = Rc::downgrade(&search);
    search.entry.connect_search_changed(move |_| {
        if let Some(search) = filling.upgrade() {
            search.fill();
        }
    });
    let run = own.later({
        let search = Rc::downgrade(&search);
        move |own| {
            if let Some(search) = search.upgrade() {
                search.run(own, search.selected());
            }
        }
    });
    search.entry.connect_activate(move |_| run());
    let closing = search.dialog.downgrade();
    search.entry.connect_stop_search(move |_| {
        if let Some(dialog) = closing.upgrade() {
            dialog.close();
        }
    });
    let (weak, clicked) = (Rc::downgrade(&search), Rc::downgrade(own));
    search.list.connect_row_activated(move |_, row| {
        if let (Some(search), Some(own)) = (weak.upgrade(), clicked.upgrade()) {
            search.run(&own, row.index());
        }
    });
    let arrows = gtk::EventControllerKey::builder().propagation_phase(gtk::PropagationPhase::Capture).build();
    let moving = Rc::downgrade(&search);
    arrows.connect_key_pressed(move |_, key, _, _| {
        let by = match key {
            gdk::Key::Up => -1,
            gdk::Key::Down => 1,
            _ => return glib::Propagation::Proceed,
        };
        if let Some(search) = moving.upgrade() {
            search.select(step(search.selected() as usize, by, search.shown.borrow().len()));
        }
        glib::Propagation::Stop
    });
    search.entry.add_controller(arrows);
    search.dialog.present(Some(&own.window));
    let kept = RefCell::new(Some(search.clone()));
    search.dialog.connect_closed(move |_| drop(kept.take()));
}
