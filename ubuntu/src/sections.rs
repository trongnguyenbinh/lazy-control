use crate::widgets::{GAP, column};
use gtk::prelude::*;
use std::cell::RefCell;
use std::fmt::Debug;

#[derive(Clone, Copy, PartialEq, Eq)]
pub enum Place {
    Top,
    Left,
    Right,
}

pub struct Section<'a> {
    pub place: Place,
    key: String,
    build: Box<dyn FnOnce() -> gtk::Widget + 'a>,
}

pub fn section<'a, W: IsA<gtk::Widget>>(place: Place, key: impl Debug, build: impl FnOnce() -> W + 'a) -> Section<'a> {
    Section { place, key: format!("{key:?}"), build: Box::new(move || build().upcast()) }
}

pub struct Area {
    pub place: Place,
    pub content: gtk::Box,
    shown: RefCell<Vec<(String, gtk::Widget)>>,
}

impl Area {
    pub fn new(place: Place) -> Area {
        Area { place, content: column(GAP), shown: RefCell::default() }
    }

    pub fn show<'a>(&self, sections: impl Iterator<Item = Section<'a>>) {
        let mut old = self.shown.take();
        let mut new: Vec<(String, gtk::Widget)> = Vec::new();
        for section in sections {
            let widget = match old.iter().position(|(key, _)| *key == section.key) {
                Some(at) => old.remove(at).1,
                None => {
                    let widget = (section.build)();
                    widget.set_vexpand(self.place != Place::Top);
                    self.content.append(&widget);
                    widget
                }
            };
            self.content.reorder_child_after(&widget, new.last().map(|(_, before)| before));
            new.push((section.key, widget));
        }
        for (_, widget) in old {
            self.content.remove(&widget);
        }
        self.content.set_visible(!new.is_empty());
        self.shown.replace(new);
    }

    pub fn forget(&self) {
        for (key, _) in self.shown.borrow_mut().iter_mut() {
            key.clear();
        }
    }
}
