use crate::pages::{FOOT, Folded, Group, Item, MENU, Page};
use crate::widgets::{GAP, TOUCH};
use crate::window::Window;
use adw::prelude::*;
use gtk::accessible::{Property, State};
use gtk::glib;
use std::rc::Rc;

const LOGO: &[u8] = include_bytes!("../logo.png");

struct Line {
    item: Item,
    row: gtk::ListBoxRow,
    icon: gtk::Image,
    label: gtk::Label,
}

pub struct Sidebar {
    pub view: adw::ToolbarView,
    lists: [gtk::ListBox; 2],
    lines: Vec<Line>,
}

fn line(item: Item) -> Line {
    let content = gtk::Box::new(gtk::Orientation::Horizontal, 12);
    let (icon, label) = (gtk::Image::new(), gtk::Label::builder().xalign(0.0).hexpand(true).ellipsize(gtk::pango::EllipsizeMode::End).build());
    let row = gtk::ListBoxRow::builder().child(&content).build();
    match item {
        Item::Page(page) => {
            icon.set_icon_name(Some(page.icon()));
            content.append(&icon);
            content.append(&label);
        }
        Item::Group(_) => {
            row.add_css_class("group");
            content.append(&label);
            content.append(&icon);
        }
    }
    Line { item, row, icon, label }
}

impl Sidebar {
    pub fn new() -> Sidebar {
        let lists = [(); 2].map(|()| gtk::ListBox::builder().selection_mode(gtk::SelectionMode::None).css_classes(["menu"]).build());
        let mut lines = Vec::new();
        for (list, items) in lists.iter().zip([&MENU[..], &FOOT[..]]) {
            for item in items {
                let line = line(*item);
                list.append(&line.row);
                lines.push(line);
            }
        }
        let name = gtk::Box::new(gtk::Orientation::Horizontal, 10);
        name.set_height_request(TOUCH);
        name.set_margin_start(GAP);
        if let Ok(logo) = gtk::gdk::Texture::from_bytes(&glib::Bytes::from_static(LOGO)) {
            name.append(&gtk::Image::builder().paintable(&logo).pixel_size(28).accessible_role(gtk::AccessibleRole::Presentation).build());
        }
        name.append(&gtk::Label::builder().label("Lazy Control").css_classes(["heading"]).build());
        let bar = adw::HeaderBar::builder().title_widget(&gtk::Box::default()).show_end_title_buttons(false).build();
        bar.pack_start(&name);
        let scroll = gtk::ScrolledWindow::builder().hscrollbar_policy(gtk::PolicyType::Never).vexpand(true).child(&lists[0]).build();
        let view = adw::ToolbarView::builder().content(&scroll).build();
        view.add_top_bar(&bar);
        lists[1].add_css_class("foot");
        view.add_bottom_bar(&lists[1]);
        Sidebar { view, lists, lines }
    }

    pub fn follow(&self, own: &Rc<Window>) {
        for list in &self.lists {
            let weak = Rc::downgrade(own);
            list.connect_row_activated(move |_, row| {
                let Some(own) = weak.upgrade() else { return };
                match own.item_of(row) {
                    Some(Item::Page(page)) => own.go(page),
                    Some(Item::Group(group)) => own.turn(group),
                    None => {}
                }
            });
        }
    }

    pub fn item_of(&self, row: &gtk::ListBoxRow) -> Option<Item> {
        self.lines.iter().find(|line| line.row == *row).map(|line| line.item)
    }

    pub fn focus(&self, page: Page) {
        if let Some(line) = self.lines.iter().find(|line| line.item == Item::Page(page)) {
            line.row.grab_focus();
        }
    }

    pub fn mark(&self, current: Page, folded: &Folded) {
        for Line { item, row, icon, label } in &self.lines {
            row.set_visible(folded.shows(*item));
            let title = match item {
                Item::Page(page) => page.title(),
                Item::Group(group) => group.title(),
            };
            label.set_label(title);
            row.update_property(&[Property::Label(title)]);
            match item {
                Item::Page(page) => {
                    let is_current = *page == current;
                    row.update_state(&[State::Selected(Some(is_current))]);
                    if is_current {
                        row.add_css_class("current");
                    } else {
                        row.remove_css_class("current");
                    }
                }
                Item::Group(group) => {
                    let is_folded = folded.has(*group);
                    icon.set_icon_name(Some(if is_folded { "pan-end-symbolic" } else { "pan-down-symbolic" }));
                    row.update_state(&[State::Expanded(Some(!is_folded))]);
                }
            }
        }
    }
}

impl Window {
    fn turn(&self, group: Group) {
        self.folded.borrow_mut().turn(group);
        self.keep_folded();
    }
}
