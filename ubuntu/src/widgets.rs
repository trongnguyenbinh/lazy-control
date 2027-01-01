use adw::prelude::*;
use gtk::accessible::Property;
use gtk::glib;
use lazy_app::{DeviceKind, DeviceView, LinkState};

pub const GAP: i32 = 12;
pub const TOUCH: i32 = 44;

pub fn column(spacing: i32) -> gtk::Box {
    gtk::Box::new(gtk::Orientation::Vertical, spacing)
}

pub fn name_button(button: &impl IsA<gtk::Widget>, label: &str) {
    button.set_tooltip_text(Some(label));
    button.upcast_ref::<gtk::Widget>().update_property(&[Property::Label(label)]);
}

pub fn button(name: &str, label: &str, class: &str, act: impl Fn() + 'static) -> gtk::Button {
    let button = gtk::Button::builder().name(name).label(label).valign(gtk::Align::Center).height_request(TOUCH).build();
    if !class.is_empty() {
        button.add_css_class(class);
    }
    button.connect_clicked(move |_| act());
    button
}

pub fn text(words: &str, class: &str) -> gtk::Label {
    let label = gtk::Label::builder().label(words).wrap(true).wrap_mode(gtk::pango::WrapMode::WordChar).xalign(0.0).build();
    if !class.is_empty() {
        label.add_css_class(class);
    }
    label
}

pub fn heading(words: &str, class: &str, level: i32) -> gtk::Label {
    let label = gtk::Label::builder().label(words).xalign(0.0).accessible_role(gtk::AccessibleRole::Heading).css_classes([class]).build();
    label.update_property(&[Property::Level(level)]);
    label
}

pub fn note(words: &str, class: &str) -> gtk::Label {
    let label = text(words, "note");
    label.add_css_class(class);
    label
}

pub fn row(icon: &str, title: &str, hint: &str) -> adw::ActionRow {
    let row = adw::ActionRow::builder().title(glib::markup_escape_text(title)).subtitle(glib::markup_escape_text(hint)).build();
    if !icon.is_empty() {
        row.add_prefix(&gtk::Image::from_icon_name(icon));
    }
    row
}

pub fn card(icon: &str, title: &str, action: Option<gtk::Button>) -> gtk::Box {
    let card = column(8);
    card.add_css_class("panel");
    if !title.is_empty() {
        let top = gtk::Box::new(gtk::Orientation::Horizontal, 10);
        top.append(&gtk::Image::builder().icon_name(icon).css_classes(["sign"]).build());
        let title = heading(title, "heading", 2);
        title.set_hexpand(true);
        title.set_wrap(true);
        top.append(&title);
        if let Some(action) = action {
            top.append(&action);
        }
        card.append(&top);
    }
    card
}

pub fn rows(title: &str, all: impl IntoIterator<Item = gtk::Widget>) -> gtk::ListBox {
    let list = gtk::ListBox::builder().selection_mode(gtk::SelectionMode::None).css_classes(["rows"]).build();
    list.update_property(&[Property::Label(title)]);
    for row in all {
        list.append(&row);
    }
    list
}

pub fn keys(words: &str) -> gtk::Label {
    gtk::Label::builder().label(words).valign(gtk::Align::Center).css_classes(["keys"]).build()
}

pub fn symbol(device: &DeviceView) -> &'static str {
    if device.kind == DeviceKind::Phone { "phone-symbolic" } else { "computer-symbolic" }
}

pub fn portrait(device: &DeviceView) -> gtk::Image {
    let picture = gtk::Image::builder().icon_name(symbol(device)).valign(gtk::Align::Center).css_classes(["portrait"]).build();
    if device.link != LinkState::Connected {
        picture.add_css_class("away");
    }
    picture
}
