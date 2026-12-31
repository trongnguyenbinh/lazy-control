use crate::language::Language;
use crate::start::{Allowed, Failure, Parts};
use crate::{capture, play, texts};
use adw::prelude::*;
use gtk::glib;
use lazy_app::{ControlView, DeviceKind, DeviceView, HostState, LinkState, PairingView, Rights, ScreenRect, Snapshot, say, t};
use std::cell::{Cell, RefCell};
use std::rc::{Rc, Weak};
use std::time::Duration;
use tokio::sync::mpsc::UnboundedReceiver;

const LOGO: &[u8] = include_bytes!("../logo.png");
const STYLE: &str = include_str!("style.css");
const SPACING: i32 = 12;
const TOUCH: i32 = 44;

struct Window {
    parts: Parts,
    window: adw::ApplicationWindow,
    title: adw::WindowTitle,
    body: gtk::Box,
    language_place: gtk::Box,
    language: Cell<Language>,
    add: gtk::Button,
    back: gtk::Button,
    is_pairing: Cell<bool>,
    typed: RefCell<String>,
    shown: RefCell<Option<(Snapshot, Allowed, bool)>>,
}

type Own = Weak<Window>;

pub fn open(app: &adw::Application, parts: Parts, mut changes: UnboundedReceiver<()>) {
    let provider = gtk::CssProvider::new();
    provider.load_from_string(STYLE);
    let display = gtk::gdk::Display::default();
    if let Some(display) = &display {
        gtk::style_context_add_provider_for_display(display, &provider, gtk::STYLE_PROVIDER_PRIORITY_APPLICATION);
        follow_screens(display, &parts);
    }
    let title = adw::WindowTitle::new("Lazy Control", "");
    let (add, back) = (icon_button("list-add-symbolic"), icon_button("go-previous-symbolic"));
    let bar = adw::HeaderBar::builder().title_widget(&title).build();
    bar.pack_start(&back);
    if let Ok(logo) = gtk::gdk::Texture::from_bytes(&glib::Bytes::from_static(LOGO)) {
        let picture = gtk::Image::builder().paintable(&logo).pixel_size(24).accessible_role(gtk::AccessibleRole::Presentation).build();
        bar.pack_end(&picture);
    }
    bar.pack_start(&add);
    let body = gtk::Box::builder().orientation(gtk::Orientation::Vertical).spacing(SPACING).build();
    let language_place = gtk::Box::new(gtk::Orientation::Vertical, SPACING);
    let column = gtk::Box::builder()
        .orientation(gtk::Orientation::Vertical)
        .spacing(SPACING)
        .margin_top(SPACING)
        .margin_bottom(2 * SPACING)
        .margin_start(SPACING)
        .margin_end(SPACING)
        .build();
    column.append(&body);
    column.append(&language_place);
    let clamp = adw::Clamp::builder().maximum_size(560).child(&column).build();
    let scroll = gtk::ScrolledWindow::builder().hscrollbar_policy(gtk::PolicyType::Never).vexpand(true).child(&clamp).build();
    let all = gtk::Box::new(gtk::Orientation::Vertical, 0);
    all.append(&bar);
    all.append(&scroll);
    let window = adw::ApplicationWindow::builder().application(app).title("Lazy Control").default_width(520).default_height(680).content(&all).build();
    window.set_hide_on_close(true);
    let language = Cell::new(Language::saved(&parts.folder));
    let own = Rc::new(Window {
        parts,
        window,
        title,
        body,
        language_place,
        language,
        add,
        back,
        is_pairing: Cell::new(false),
        typed: RefCell::default(),
        shown: RefCell::default(),
    });
    for (button, is_pairing) in [(&own.add, true), (&own.back, false)] {
        let weak = Rc::downgrade(&own);
        button.connect_clicked(move |_| with(&weak, |own| own.go(is_pairing)));
    }
    let weak = Rc::downgrade(&own);
    app.connect_screensaver_active_notify(move |_| with(&weak, |own| own.tell_host(own.parts.access.now())));
    own.draw_language(true);
    own.draw();
    own.window.present();
    let following = own.clone();
    glib::spawn_future_local(async move {
        while changes.recv().await.is_some() {
            while changes.try_recv().is_ok() {}
            following.draw();
        }
    });
    glib::timeout_add_local(Duration::from_millis(500), move || {
        own.draw();
        glib::ControlFlow::Continue
    });
}

fn follow_screens(display: &gtk::gdk::Display, parts: &Parts) {
    let (engine, screens, monitors) = (parts.engine.clone(), parts.screens.clone(), display.monitors());
    let read = move |monitors: &gtk::gio::ListModel| {
        let all: Vec<ScreenRect> = monitors
            .iter::<gtk::gdk::Monitor>()
            .flatten()
            .map(|monitor| monitor.geometry())
            .map(|rect| ScreenRect { x: rect.x() as f64, y: rect.y() as f64, width: rect.width() as f64, height: rect.height() as f64 })
            .collect();
        *screens.lock().unwrap() = all.clone();
        engine.set_screens(all);
    };
    read(&monitors);
    monitors.connect_items_changed(move |monitors, _, _, _| read(monitors));
}

fn with(own: &Own, act: impl FnOnce(&Rc<Window>)) {
    if let Some(own) = own.upgrade() {
        act(&own);
    }
}

fn icon_button(icon: &str) -> gtk::Button {
    gtk::Button::builder().icon_name(icon).build()
}

fn name_button(button: &gtk::Button, label: &str) {
    button.set_tooltip_text(Some(label));
    button.update_property(&[gtk::accessible::Property::Label(label)]);
}

fn button(name: &str, label: &str, class: &str, act: impl Fn() + 'static) -> gtk::Button {
    let button = gtk::Button::builder().name(name).label(label).valign(gtk::Align::Center).height_request(TOUCH).build();
    if !class.is_empty() {
        button.add_css_class(class);
    }
    button.connect_clicked(move |_| act());
    button
}

fn text(words: &str, class: &str) -> gtk::Label {
    let label = gtk::Label::builder().label(words).wrap(true).xalign(0.0).build();
    if !class.is_empty() {
        label.add_css_class(class);
    }
    label
}

fn note(words: &str, class: &str) -> gtk::Label {
    let label = text(words, "note");
    label.add_css_class(class);
    label
}

fn row(icon: &str, title: &str, hint: &str) -> adw::ActionRow {
    let row = adw::ActionRow::builder().title(glib::markup_escape_text(title)).subtitle(glib::markup_escape_text(hint)).build();
    row.add_prefix(&gtk::Image::from_icon_name(icon));
    row
}

fn find(root: &gtk::Widget, name: &str) -> Option<gtk::Widget> {
    if root.widget_name() == name {
        return Some(root.clone());
    }
    let mut child = root.first_child();
    while let Some(widget) = child {
        if let Some(found) = find(&widget, name) {
            return Some(found);
        }
        child = widget.next_sibling();
    }
    None
}

impl Window {
    fn go(self: &Rc<Self>, is_pairing: bool) {
        self.is_pairing.set(is_pairing);
        self.parts.engine.open_pairing(is_pairing);
        self.draw();
    }

    fn draw(self: &Rc<Self>) {
        let state = (self.parts.engine.snapshot(), self.parts.access.now(), self.is_pairing.get());
        if self.shown.borrow().as_ref() == Some(&state) {
            return;
        }
        let focused = gtk::prelude::RootExt::focus(&self.window).map(|widget| widget.widget_name());
        while let Some(child) = self.body.first_child() {
            self.body.remove(&child);
        }
        let (snapshot, allowed, is_pairing) = &state;
        self.tell_host(*allowed);
        name_button(&self.add, t("page.add"));
        name_button(&self.back, t("do.back"));
        self.add.set_visible(!is_pairing);
        self.back.set_visible(*is_pairing);
        self.language_place.set_visible(!is_pairing);
        self.title.set_subtitle(&texts::control(snapshot));
        if *is_pairing {
            self.draw_pairing(snapshot);
        } else {
            self.draw_devices(snapshot, *allowed);
        }
        if let Some(widget) = focused.and_then(|name| find(self.body.upcast_ref(), &name)) {
            widget.grab_focus();
        }
        *self.shown.borrow_mut() = Some(state);
    }

    fn tell_host(&self, allowed: Allowed) {
        let is_locked = self.window.application().is_some_and(|app| app.is_screensaver_active());
        if is_locked {
            self.parts.engine.come_home();
        }
        self.parts.engine.set_host(match (is_locked, allowed.plays) {
            (true, _) => HostState::Locked,
            (false, true) => HostState::Ready,
            (false, false) => HostState::NotAllowed,
        });
    }

    fn draw_devices(self: &Rc<Self>, snapshot: &Snapshot, allowed: Allowed) {
        if snapshot.control != ControlView::Here || snapshot.is_finishing {
            let engine = self.parts.engine.clone();
            let label = say("control.takeBackKeys", &[&texts::shortcut(&snapshot.options)]);
            self.body.append(&button("home", &label, "suggested-action", move || engine.come_home()));
        }
        if !snapshot.is_saved {
            self.body.append(&note(t("saved.not"), "warning"));
        }
        self.draw_wait(snapshot);
        self.draw_access(allowed);
        let group = adw::PreferencesGroup::builder().title(t("devices.connection")).build();
        if snapshot.devices.is_empty() {
            let row = row("computer-symbolic", t("devices.noneShort"), t("devices.noneHint"));
            let weak = Rc::downgrade(self);
            row.add_suffix(&button("pair", t("page.add"), "suggested-action", move || with(&weak, |own| own.go(true))));
            group.add(&row);
        }
        for device in &snapshot.devices {
            group.add(&self.device_row(snapshot, device));
        }
        self.body.append(&group);
        for device in &snapshot.devices {
            self.body.append(&self.rights(snapshot, device));
        }
        let weak = Rc::downgrade(self);
        self.body.append(&button("journal", t("page.journal"), "", move || with(&weak, |own| crate::journal::open(&own.window, &own.parts.engine))));
        let app = self.window.application();
        let engine = self.parts.engine.clone();
        self.body.append(&button("quit", t("do.quit"), "flat", move || {
            engine.close();
            if let Some(app) = &app {
                app.quit();
            }
        }));
    }

    fn draw_language(self: &Rc<Self>, is_saved: bool) {
        while let Some(child) = self.language_place.first_child() {
            self.language_place.remove(&child);
        }
        if !is_saved {
            self.language_place.append(&note(t("saved.not"), "warning"));
        }
        let names = gtk::StringList::new(&Language::ALL.map(Language::title));
        let place = Language::ALL.iter().position(|language| *language == self.language.get()).unwrap_or(0);
        let row = adw::ComboRow::builder().name("language").title(t("language.title")).model(&names).selected(place as u32).build();
        let weak = Rc::downgrade(self);
        row.connect_selected_notify(move |row| {
            let (weak, language) = (weak.clone(), Language::ALL[row.selected() as usize % Language::ALL.len()]);
            glib::idle_add_local_once(move || with(&weak, |own| own.speak(language)));
        });
        let group = adw::PreferencesGroup::new();
        group.add(&row);
        self.language_place.append(&group);
    }

    fn speak(self: &Rc<Self>, language: Language) {
        self.language.set(language);
        language.apply();
        self.draw_language(language.save(&self.parts.folder));
        *self.shown.borrow_mut() = None;
        self.draw();
    }

    fn draw_wait(&self, snapshot: &Snapshot) {
        let class = if matches!(snapshot.control, ControlView::Guest { .. }) { "warning" } else { "plain" };
        let words = match &snapshot.control {
            ControlView::Guest { name, .. } => say("trust.guest", &[name]),
            _ if snapshot.trust_wait_seconds > 0 => say("trust.wait", &[&snapshot.trust_wait_seconds.to_string()]),
            _ => return,
        };
        self.body.append(&note(&words, class));
    }

    fn draw_access(&self, allowed: Allowed) {
        if let Some(failure) = allowed.failure {
            self.body.append(&note(
                match failure {
                    Failure::Capture => t("gnome.captureFailed"),
                    Failure::Control => t("gnome.controlFailed"),
                },
                "warning",
            ));
        }
        if allowed.captures && allowed.plays && allowed.clipboard {
            return;
        }
        let group = adw::PreferencesGroup::builder().title(t("gnome.title")).build();
        if !allowed.captures {
            let row = row("input-mouse-symbolic", t("gnome.capture"), t("gnome.captureHint"));
            let captures = self.parts.captures.clone();
            row.add_suffix(&button("allow-capture", t("do.allow"), "suggested-action", move || drop(captures.send(capture::Wish::Allow))));
            group.add(&row);
        }
        if !allowed.plays {
            let row = row("computer-symbolic", t("gnome.control"), t("gnome.controlHint"));
            let plays = self.parts.plays.clone();
            row.add_suffix(&button("allow-play", t("do.allow"), "suggested-action", move || drop(plays.send(play::Wish::Allow))));
            group.add(&row);
        } else if !allowed.clipboard {
            group.add(&row("dialog-warning-symbolic", t("gnome.clipboard"), t("gnome.clipboardHint")));
        }
        self.body.append(&group);
    }

    fn device_row(&self, snapshot: &Snapshot, device: &DeviceView) -> adw::ActionRow {
        let place = device.side.map(|side| format!(". {}", say("devices.edge", &[texts::side(side), &device.name])));
        let is_phone = device.kind == DeviceKind::Phone;
        let hint = match (is_phone, device.link) {
            _ if device.is_replaced => t("link.replaced").into(),
            (true, LinkState::Connected) => t("link.connectedPhone").into(),
            (_, link) => format!("{}{}", texts::link(link), place.unwrap_or_default()),
        };
        let row = row(if is_phone { "phone-symbolic" } else { "computer-symbolic" }, &device.name, &hint);
        if !is_phone {
            let (engine, id, is_wanted) = (self.parts.engine.clone(), device.id.clone(), device.link == LinkState::Off);
            let label = if is_wanted { t("do.connect") } else { t("do.disconnect") };
            row.add_suffix(&button(&format!("link-{}", device.id), label, "", move || engine.connect(id.clone(), is_wanted)));
        }
        if device.permission == lazy_app::Permission::Denied {
            row.set_subtitle(&glib::markup_escape_text(&say("devices.denied", &[&device.name, &snapshot.name])));
        }
        row
    }

    fn rights(self: &Rc<Self>, snapshot: &Snapshot, device: &DeviceView) -> adw::PreferencesGroup {
        let is_phone = device.kind == DeviceKind::Phone;
        let group = adw::PreferencesGroup::builder().title(glib::markup_escape_text(&say("rights.of", &[&device.name]))).build();
        let rights = device.rights;
        let rows = [
            (
                t("rights.control"),
                if is_phone { t("rights.controlPhone") } else { t("rights.controlHint") },
                rights.controls,
                Rights { controls: !rights.controls, ..rights },
            ),
            (
                t("rights.gets"),
                if is_phone { t("rights.getsPhone") } else { t("rights.getsHint") },
                rights.gets_clipboard,
                Rights { gets_clipboard: !rights.gets_clipboard, ..rights },
            ),
            (
                t("rights.sends"),
                if is_phone { t("rights.sendsPhone") } else { t("rights.sendsHint") },
                rights.sends_clipboard,
                Rights { sends_clipboard: !rights.sends_clipboard, ..rights },
            ),
        ];
        for (number, (title, hint, is_on, wanted)) in rows.into_iter().enumerate() {
            let row = adw::SwitchRow::builder().name(format!("right-{number}-{}", device.id)).title(title).subtitle(hint).active(is_on).build();
            row.set_sensitive(is_on || snapshot.trust_wait_seconds == 0);
            let (engine, id) = (self.parts.engine.clone(), device.id.clone());
            row.connect_active_notify(move |_| engine.allow(id.clone(), wanted));
            group.add(&row);
        }
        let (weak, id, name) = (Rc::downgrade(self), device.id.clone(), device.name.clone());
        let forget = button(&format!("forget-{}", device.id), t("do.unpair"), "destructive-action", move || {
            with(&weak, |own| own.ask_forget(&id, &name));
        });
        let row = row("edit-delete-symbolic", t("do.unpair"), t("unpair.hint"));
        row.add_suffix(&forget);
        group.add(&row);
        group
    }

    fn ask_forget(&self, id: &str, name: &str) {
        let dialog = gtk::AlertDialog::builder()
            .modal(true)
            .message(say("unpair.ask", &[name]))
            .detail(t("unpair.hint"))
            .buttons([t("do.cancel"), t("do.unpair")])
            .cancel_button(0)
            .default_button(0)
            .build();
        let (engine, id) = (self.parts.engine.clone(), id.to_owned());
        dialog.choose(Some(&self.window), gtk::gio::Cancellable::NONE, move |answer| {
            if answer == Ok(1) {
                engine.forget(id);
            }
        });
    }

    fn draw_pairing(self: &Rc<Self>, snapshot: &Snapshot) {
        self.draw_wait(snapshot);
        let engine = self.parts.engine.clone();
        match &snapshot.pairing {
            PairingView::Closed | PairingView::Waiting => self.draw_form(snapshot, None),
            PairingView::Failed { fault } => self.draw_form(snapshot, Some(&texts::fault(*fault))),
            PairingView::Calling { address } => {
                self.body.append(&text(&say("pair.calling", &[address]), "title-3"));
                self.body.append(&text(t("pair.waiting"), "dim-label"));
                self.body.append(&button("cancel", t("do.cancel"), "", move || engine.cancel_pairing()));
            }
            PairingView::Compare { name, digits, is_confirmed, can_confirm, seconds_left } => {
                self.body.append(&text(&say("pair.with", &[name]), "title-3"));
                self.body.append(&text(&if *is_confirmed { say("pair.confirmed", &[name]) } else { t("pair.compare").into() }, ""));
                let number = text(&texts::spaced(digits), "digits");
                number.set_xalign(0.5);
                self.body.append(&number);
                let choices = gtk::Box::builder().spacing(8).homogeneous(true).build();
                let cancelling = engine.clone();
                let refuse = if *is_confirmed { t("pair.stop") } else { t("pair.differ") };
                choices.append(&button("cancel", refuse, "", move || cancelling.cancel_pairing()));
                let agree = if *is_confirmed { t("pair.isConfirmed").into() } else { say("pair.match", &[&texts::spaced(digits)]) };
                let shown = digits.clone();
                let same = button("same", &agree, "suggested-action", move || {
                    engine.confirm(shown.clone());
                });
                same.set_sensitive(*can_confirm);
                choices.append(&same);
                self.body.append(&choices);
                self.body.append(&gtk::ProgressBar::builder().fraction(*seconds_left as f64 / 60.0).build());
                let hint = say("pair.secondsLeft", &[&seconds_left.to_string()]);
                self.body.append(&text(&hint, "dim-label"));
            }
            PairingView::Paired { name, .. } => {
                self.body.append(&note(&say("pair.done", &[name]), "good"));
                self.body.append(&text(t("pair.doneHint"), ""));
                let weak = Rc::downgrade(self);
                self.body.append(&button("done", t("pair.openRights"), "suggested-action", move || with(&weak, |own| own.go(false))));
            }
        }
    }

    fn draw_form(self: &Rc<Self>, snapshot: &Snapshot, fault: Option<&str>) {
        let is_open = snapshot.trust_wait_seconds == 0;
        self.body.append(&text(t("pair.address"), "heading"));
        let entry = gtk::Entry::builder()
            .name("address")
            .text(self.typed.borrow().as_str())
            .placeholder_text(say("pair.example", &[texts::EXAMPLE]))
            .height_request(TOUCH)
            .sensitive(is_open)
            .build();
        entry.update_property(&[gtk::accessible::Property::Label(t("pair.address"))]);
        let weak = Rc::downgrade(self);
        entry.connect_changed(move |entry| with(&weak, |own| *own.typed.borrow_mut() = entry.text().into()));
        let weak = Rc::downgrade(self);
        entry.connect_activate(move |_| with(&weak, |own| own.call()));
        self.body.append(&entry);
        if let Some(fault) = fault {
            self.body.append(&note(fault, "bad"));
        }
        let hint = t("pair.how");
        self.body.append(&text(hint, "dim-label"));
        let weak = Rc::downgrade(self);
        let call = button("call", t("pair.go"), "suggested-action", move || with(&weak, |own| own.call()));
        call.set_sensitive(is_open);
        self.body.append(&call);
        if let Some(address) = &self.parts.address {
            let group = adw::PreferencesGroup::new();
            group.add(&row("network-wired-symbolic", &say("pair.own", &[address]), t("pair.ownHint")));
            self.body.append(&group);
        }
    }

    fn call(&self) {
        let typed = self.typed.borrow().clone();
        self.parts.engine.call(typed);
    }
}
