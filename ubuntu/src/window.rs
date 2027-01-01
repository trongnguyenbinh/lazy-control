use crate::language::Language;
use crate::pages::{Folded, Item, Page};
use crate::sections::{Area, Place, Section, section};
use crate::sidebar::Sidebar;
use crate::start::{Allowed, Parts};
use crate::widgets::{GAP, column, heading, keys, name_button, note};
use crate::{devices, find, home, journal, pairing, settings, texts};
use adw::prelude::*;
use gtk::glib;
use lazy_app::{ControlView, Engine, HostState, JournalLine, ScreenRect, Snapshot, say, t};
use std::cell::{Cell, RefCell};
use std::rc::Rc;
use std::sync::Arc;
use std::time::{Duration, Instant};
use tokio::sync::mpsc::UnboundedReceiver;

const STYLE: &str = include_str!("style.css");
const DARK: &str = include_str!("dark.css");
const LIGHT: &str = include_str!("light.css");
const ONE_COLUMN: &str = "max-width: 930sp";
const NO_SIDEBAR: &str = "max-width: 720sp";
const JOURNAL_PAUSE: Duration = Duration::from_secs(2);

#[derive(Clone, PartialEq)]
pub struct State {
    pub snapshot: Snapshot,
    pub allowed: Allowed,
    pub address: Option<String>,
    pub journal: Vec<JournalLine>,
    pub is_detailed: bool,
}

pub struct Window {
    parts: Option<Parts>,
    state: RefCell<State>,
    shown: RefCell<Option<(State, Page)>>,
    journal_read: Cell<Option<Instant>>,
    pub window: adw::ApplicationWindow,
    split: adw::OverlaySplitView,
    sidebar: Sidebar,
    title: gtk::Label,
    status: gtk::Label,
    search: gtk::Button,
    search_words: gtk::Label,
    back: gtk::Button,
    back_words: gtk::Label,
    back_keys: gtk::Label,
    menu: gtk::ToggleButton,
    scroll: gtk::ScrolledWindow,
    body: gtk::Box,
    areas: [Area; 3],
    page: Cell<Page>,
    pub folded: RefCell<Folded>,
    pub language: Cell<Language>,
    is_kept: Cell<bool>,
    pub chosen: RefCell<Option<String>>,
    pub typed: RefCell<String>,
}

pub fn open(app: &adw::Application, parts: Parts, mut changes: UnboundedReceiver<()>) {
    if let Some(display) = gtk::gdk::Display::default() {
        follow_screens(&display, &parts);
    }
    let state = State {
        snapshot: parts.engine.snapshot(),
        allowed: parts.access.now(),
        address: parts.address.clone(),
        journal: Vec::new(),
        is_detailed: parts.engine.is_detailed(),
    };
    let own = Window::new(app, Some(parts), state);
    let tell = own.later(|own| own.tell_host());
    app.connect_screensaver_active_notify(move |_| tell());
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

pub fn dress() {
    let Some(display) = gtk::gdk::Display::default() else { return };
    let provider = gtk::CssProvider::new();
    gtk::style_context_add_provider_for_display(&display, &provider, gtk::STYLE_PROVIDER_PRIORITY_APPLICATION);
    let paint = move |manager: &adw::StyleManager| provider.load_from_string(&[if manager.is_dark() { DARK } else { LIGHT }, STYLE].concat());
    let manager = adw::StyleManager::default();
    paint(&manager);
    manager.connect_dark_notify(paint);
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

fn header_button(icon: &str) -> (gtk::Button, gtk::Label, gtk::Label) {
    let (words, shortcut) = (gtk::Label::new(None), keys(""));
    let content = gtk::Box::new(gtk::Orientation::Horizontal, 8);
    content.append(&gtk::Image::from_icon_name(icon));
    content.append(&words);
    content.append(&shortcut);
    let button = gtk::Button::builder().child(&content).valign(gtk::Align::Center).css_classes(["tool"]).build();
    (button, words, shortcut)
}

fn own_name(widget: &gtk::Widget) -> Option<glib::GString> {
    let mut place = Some(widget.clone());
    while let Some(widget) = place {
        if widget.widget_name() != widget.type_().name() {
            return Some(widget.widget_name());
        }
        place = widget.parent();
    }
    None
}

fn named(root: &gtk::Widget, name: &str) -> Option<gtk::Widget> {
    if root.widget_name() == name {
        return Some(root.clone());
    }
    let mut child = root.first_child();
    while let Some(widget) = child {
        if let Some(found) = named(&widget, name) {
            return Some(found);
        }
        child = widget.next_sibling();
    }
    None
}

impl Window {
    pub fn new(app: &adw::Application, parts: Option<Parts>, state: State) -> Rc<Window> {
        let folder = parts.as_ref().map(|parts| parts.folder.clone());
        let sidebar = Sidebar::new();
        let (title, status) = (heading("", "page-title", 1), gtk::Label::builder().xalign(0.0).accessible_role(gtk::AccessibleRole::Status).build());
        status.add_css_class("status");
        let names = column(0);
        names.set_valign(gtk::Align::Center);
        names.set_margin_start(GAP);
        for label in [&title, &status] {
            label.set_ellipsize(gtk::pango::EllipsizeMode::End);
            names.append(label);
        }
        let (search, search_words, search_keys) = header_button("edit-find-symbolic");
        search_keys.set_label("Ctrl+K");
        search.set_action_name(Some("win.find"));
        let (back, back_words, back_keys) = header_button("edit-undo-symbolic");
        let menu = gtk::ToggleButton::builder().icon_name("sidebar-show-symbolic").valign(gtk::Align::Center).visible(false).build();
        let bar = adw::HeaderBar::builder().title_widget(&gtk::Box::default()).build();
        bar.pack_start(&menu);
        bar.pack_start(&names);
        bar.pack_end(&back);
        bar.pack_end(&search);
        let areas = [Area::new(Place::Top), Area::new(Place::Left), Area::new(Place::Right)];
        let columns = gtk::Box::builder().spacing(GAP).homogeneous(true).vexpand(false).build();
        columns.append(&areas[1].content);
        columns.append(&areas[2].content);
        let body = gtk::Box::builder().orientation(gtk::Orientation::Vertical).spacing(GAP).css_classes(["body"]).build();
        body.append(&areas[0].content);
        body.append(&columns);
        let clamp = adw::Clamp::builder().maximum_size(1040).tightening_threshold(1040).child(&body).build();
        let scroll = gtk::ScrolledWindow::builder().hscrollbar_policy(gtk::PolicyType::Never).vexpand(true).child(&clamp).build();
        let content = adw::ToolbarView::builder().content(&scroll).build();
        content.add_top_bar(&bar);
        let split = adw::OverlaySplitView::builder()
            .sidebar(&sidebar.view)
            .content(&content)
            .min_sidebar_width(232.0)
            .max_sidebar_width(232.0)
            .css_classes(["page"])
            .build();
        split.bind_property("show-sidebar", &menu, "active").sync_create().bidirectional().build();
        split.bind_property("collapsed", &menu, "visible").sync_create().build();
        let window = adw::ApplicationWindow::builder()
            .application(app)
            .title("Lazy Control")
            .default_width(1000)
            .default_height(700)
            .width_request(360)
            .height_request(320)
            .content(&split)
            .hide_on_close(true)
            .build();
        for (limit, is_collapsed) in [(ONE_COLUMN, false), (NO_SIDEBAR, true)] {
            let Ok(condition) = adw::BreakpointCondition::parse(limit) else { continue };
            let narrow = adw::Breakpoint::new(condition);
            narrow.add_setter(&columns, "orientation", Some(&gtk::Orientation::Vertical.to_value()));
            narrow.add_setter(&columns, "homogeneous", Some(&false.to_value()));
            if is_collapsed {
                narrow.add_setter(&split, "collapsed", Some(&true.to_value()));
                narrow.add_setter(&names, "margin-start", Some(&0.to_value()));
                narrow.add_setter(&title, "css-classes", Some(&["page-title", "small"].to_value()));
                for label in [&search_words, &search_keys, &back_words, &back_keys] {
                    narrow.add_setter(label, "visible", Some(&false.to_value()));
                }
            }
            window.add_breakpoint(narrow);
        }
        let own = Rc::new(Window {
            state: RefCell::new(state),
            shown: RefCell::default(),
            journal_read: Cell::default(),
            window,
            split,
            sidebar,
            title,
            status,
            search,
            search_words,
            back,
            back_words,
            back_keys,
            menu,
            scroll,
            body,
            areas,
            page: Cell::new(Page::Home),
            folded: RefCell::new(folder.as_deref().map(Folded::saved).unwrap_or_default()),
            language: Cell::new(folder.as_deref().map_or(Language::System, Language::saved)),
            is_kept: Cell::new(true),
            chosen: RefCell::default(),
            typed: RefCell::default(),
            parts,
        });
        let act = own.later(|own| own.come_home());
        own.back.connect_clicked(move |_| act());
        let finding = gtk::gio::SimpleAction::new("find", None);
        let find = own.later(find::open);
        finding.connect_activate(move |_, _| find());
        own.window.add_action(&finding);
        app.set_accels_for_action("win.find", &["<Control>k"]);
        own.sidebar.follow(&own);
        own.draw();
        own
    }

    pub fn later(self: &Rc<Self>, act: impl Fn(&Rc<Window>) + 'static) -> impl Fn() + 'static {
        let weak = Rc::downgrade(self);
        move || {
            if let Some(own) = weak.upgrade() {
                act(&own);
            }
        }
    }

    pub fn state(&self) -> State {
        self.state.borrow().clone()
    }

    pub fn parts(&self, act: impl FnOnce(&Parts)) {
        if let Some(parts) = &self.parts {
            act(parts);
        }
    }

    pub fn engine(&self, act: impl FnOnce(&Arc<Engine>)) {
        self.parts(|parts| act(&parts.engine));
    }

    pub fn come_home(&self) {
        self.engine(|engine| engine.come_home());
    }

    pub fn quit(&self) {
        self.engine(|engine| engine.close());
        if let Some(app) = self.window.application() {
            app.quit();
        }
    }

    pub fn go(self: &Rc<Self>, page: Page) {
        let before = self.page.replace(page);
        if (before == Page::Add) != (page == Page::Add) {
            self.engine(|engine| engine.open_pairing(page == Page::Add));
        }
        self.journal_read.set(None);
        let is_revealed = self.folded.borrow_mut().reveal(page);
        if is_revealed {
            self.keep_folded();
        }
        if self.split.is_collapsed() {
            self.split.set_show_sidebar(false);
        }
        self.draw();
        if before != page {
            self.scroll.vadjustment().set_value(0.0);
        }
    }

    pub fn go_to_rights(self: &Rc<Self>, id: &str) {
        *self.chosen.borrow_mut() = Some(id.to_owned());
        self.shown.take();
        self.go(Page::Permissions);
    }

    pub fn item_of(&self, row: &gtk::ListBoxRow) -> Option<Item> {
        self.sidebar.item_of(row)
    }

    pub fn focus_page(&self) {
        gtk::prelude::GtkWindowExt::set_focus(&self.window, None::<&gtk::Widget>);
        if self.page.get() == Page::Permissions {
            self.sidebar.focus(Page::Permissions);
        } else {
            self.body.child_focus(gtk::DirectionType::TabForward);
        }
    }

    pub fn keep_folded(&self) {
        self.parts(|parts| self.is_kept.set(self.folded.borrow().save(&parts.folder)));
        self.sidebar.mark(self.page.get(), &self.folded.borrow());
    }

    pub fn speak(self: &Rc<Self>, language: Language) {
        self.language.set(language);
        language.apply();
        self.parts(|parts| self.is_kept.set(language.save(&parts.folder)));
        self.redraw();
    }

    pub fn redraw(self: &Rc<Self>) {
        self.areas.iter().for_each(Area::forget);
        self.shown.take();
        self.draw();
    }

    fn read(&self) {
        let Some(parts) = &self.parts else { return };
        let mut state = self.state.borrow_mut();
        state.snapshot = parts.engine.snapshot();
        state.allowed = parts.access.now();
        if self.page.get() == Page::Journal && self.journal_read.get().is_none_or(|at| at.elapsed() >= JOURNAL_PAUSE) {
            self.journal_read.set(Some(Instant::now()));
            state.journal = parts.engine.journal();
            state.is_detailed = parts.engine.is_detailed();
        }
    }

    pub fn draw(self: &Rc<Self>) {
        self.read();
        let (state, page) = (self.state(), self.page.get());
        if self.shown.borrow().as_ref().is_some_and(|(shown, at)| *shown == state && *at == page) {
            return;
        }
        self.tell_host();
        self.draw_frame(&state.snapshot, page);
        let focused = gtk::prelude::RootExt::focus(&self.window).filter(|widget| widget.is_ancestor(&self.body));
        let name = focused.as_ref().and_then(own_name);
        let mut sections = self.sections(&state, page);
        for area in &self.areas {
            area.show(sections.extract_if(.., |section| section.place == area.place));
        }
        drop(sections);
        if focused.is_some_and(|widget| widget.root().is_none()) {
            match name.and_then(|name| named(self.body.upcast_ref(), &name)) {
                Some(widget) => drop(widget.grab_focus()),
                None => self.focus_page(),
            }
        }
        self.shown.replace(Some((state, page)));
    }

    fn sections<'a>(self: &'a Rc<Self>, state: &'a State, page: Page) -> Vec<Section<'a>> {
        let mut all = Vec::new();
        if !state.snapshot.is_saved || !self.is_kept.get() {
            all.push(section(Place::Top, "unsaved", || note(t("saved.not"), "warning")));
        }
        all.extend(match page {
            Page::Home => home::sections(self, state),
            Page::Devices => devices::sections(self, state),
            Page::Add => pairing::sections(self, state),
            Page::Permissions => devices::rights(self, state),
            Page::Journal => journal::sections(self, state),
            Page::Settings => settings::sections(self, state),
        });
        all
    }

    fn draw_frame(&self, snapshot: &Snapshot, page: Page) {
        self.sidebar.mark(page, &self.folded.borrow());
        self.title.set_label(page.title());
        let status = texts::control(snapshot);
        self.status.set_label(&status);
        self.status.set_tooltip_text(Some(&status));
        name_button(&self.menu, t("do.menu"));
        self.search_words.set_label(t("find.short"));
        name_button(&self.search, t("find.title"));
        let shortcut = texts::shortcut(&snapshot.options);
        self.back_words.set_label(t("control.back"));
        self.back_keys.set_label(&shortcut);
        name_button(&self.back, &say("control.takeBackKeys", &[&shortcut]));
        let is_away = texts::is_away(snapshot);
        self.back.set_sensitive(is_away);
        if is_away {
            self.back.add_css_class("suggested-action");
        } else {
            self.back.remove_css_class("suggested-action");
        }
    }

    fn tell_host(&self) {
        let is_locked = self.window.application().is_some_and(|app| app.is_screensaver_active());
        self.engine(|engine| {
            if is_locked {
                engine.come_home();
            }
            engine.set_host(match (is_locked, self.state.borrow().allowed.plays) {
                (true, _) => HostState::Locked,
                (false, true) => HostState::Ready,
                (false, false) => HostState::NotAllowed,
            });
        });
    }
}

pub fn wait(snapshot: &Snapshot) -> Option<Section<'static>> {
    let (words, class) = match &snapshot.control {
        ControlView::Guest { name, .. } => (say("trust.guest", &[name]), "warning"),
        _ if snapshot.trust_wait_seconds > 0 => (say("trust.wait", &[&snapshot.trust_wait_seconds.to_string()]), "plain"),
        _ => return None,
    };
    Some(section(Place::Top, ("wait", words.clone()), move || note(&words, class)))
}
