use crate::pages::Page;
use crate::start::Allowed;
use crate::window::{State, Window, dress};
use adw::prelude::*;
use gtk::{gio, glib, graphene};
use lazy_app::words::set_language;
use lazy_app::{ControlView, DeviceKind, DeviceView, JournalLine, LinkState, Options, PairingFault, PairingView, Permission, Rights, Side, Snapshot, say};
use std::path::{Path, PathBuf};
use std::time::Duration;

const SETTLE: Duration = Duration::from_millis(400);
const WIDE: (i32, i32) = (1000, 700);
const NARROW: (i32, i32) = (420, 700);

pub fn run(folder: PathBuf) {
    let app = adw::Application::builder().flags(gio::ApplicationFlags::NON_UNIQUE).build();
    app.connect_activate(move |app| {
        dress();
        if let Some(settings) = gtk::Settings::default() {
            settings.set_gtk_enable_animations(false);
        }
        let (app, folder, hold) = (app.clone(), folder.clone(), app.hold());
        glib::spawn_future_local(async move {
            for language in ["en", "vi"] {
                for (theme, scheme) in [("light", adw::ColorScheme::ForceLight), ("dark", adw::ColorScheme::ForceDark)] {
                    set_language(language.into());
                    adw::StyleManager::default().set_color_scheme(scheme);
                    for (size_name, size) in [("wide", WIDE), ("narrow", NARROW)] {
                        for (name, page, state) in cases() {
                            shoot(&app, page, state, size, &folder.join(format!("{name}-{size_name}-{theme}-{language}.png"))).await;
                        }
                    }
                }
            }
            drop(hold);
            app.quit();
        });
    });
    app.run_with_args::<&str>(&[]);
}

async fn shoot(app: &adw::Application, page: Page, state: State, (width, height): (i32, i32), place: &Path) {
    let own = Window::new(app, None, state);
    own.window.set_default_size(width, height);
    own.window.set_hide_on_close(false);
    own.go(page);
    own.window.present();
    glib::timeout_future(SETTLE).await;
    let content = own.window.content().expect("a window has content");
    let painted = gtk::WidgetPaintable::new(Some(&content));
    let snapshot = gtk::Snapshot::new();
    painted.snapshot(&snapshot, width as f64, height as f64);
    let frame = graphene::Rect::new(0.0, 0.0, width as f32, height as f32);
    if let (Some(node), Some(renderer)) = (snapshot.to_node(), own.window.renderer()) {
        renderer.render_texture(&node, Some(&frame)).save_to_png(place).expect("the picture is written");
    }
    own.window.close();
}

fn device(id: &str, kind: DeviceKind, link: LinkState, side: Option<Side>, permission: Permission) -> DeviceView {
    let rights = Rights { controls: true, gets_clipboard: kind == DeviceKind::Computer, sends_clipboard: false };
    DeviceView { id: id.into(), name: id.into(), kind, link, rights, side, permission, takes_clipboard: false, is_replaced: false }
}

fn state(devices: Vec<DeviceView>, control: ControlView, pairing: PairingView) -> State {
    let computer = say("event.computer", &["A"]);
    let line = |at, text, is_fault| JournalLine { at, text, is_fault };
    State {
        snapshot: Snapshot {
            name: "Ubuntu".into(),
            devices,
            pairing,
            control,
            trust_wait_seconds: 0,
            options: Options { swaps_command: false, speed_percent: 100, shortcut_modifiers: 5, shortcut_usage: 0x14 },
            is_saved: true,
            is_finishing: false,
        },
        allowed: Allowed { captures: true, plays: true, clipboard: true, failure: None },
        address: Some("192.0.2.10".into()),
        journal: vec![
            line(1_798_531_045.0, say("event.heard", &[&computer, "1.7"]), false),
            line(1_798_531_044.0, say("event.quiet", &["1.0"]), true),
            line(1_798_531_000.0, say("event.controls", &[&computer]), false),
            line(1_798_530_990.0, say("event.connected", &[&computer]), false),
        ],
        is_detailed: false,
    }
}

fn cases() -> Vec<(&'static str, Page, State)> {
    let mac = || device("MacBook", DeviceKind::Computer, LinkState::Connected, Some(Side::Left), Permission::Granted);
    let phone = || device("iPhone", DeviceKind::Phone, LinkState::Connected, None, Permission::Unknown);
    let other = || device("Ubuntu 2", DeviceKind::Computer, LinkState::Off, None, Permission::Unknown);
    let all = || vec![mac(), phone(), other()];
    let here = |pairing| state(all(), ControlView::Here, pairing);
    let compare = PairingView::Compare { name: "MacBook".into(), digits: "482915".into(), is_confirmed: false, can_confirm: true, seconds_left: 48 };
    let mut empty = state(Vec::new(), ControlView::Here, PairingView::Closed);
    empty.allowed = Allowed::default();
    let mut waiting = here(PairingView::Closed);
    waiting.snapshot.trust_wait_seconds = 42;
    vec![
        ("home", Page::Home, here(PairingView::Closed)),
        ("home-empty", Page::Home, empty),
        ("home-there", Page::Home, state(all(), ControlView::There { id: "MacBook".into(), name: "MacBook".into() }, PairingView::Closed)),
        ("devices", Page::Devices, here(PairingView::Closed)),
        ("add", Page::Add, here(PairingView::Waiting)),
        ("add-compare", Page::Add, here(compare)),
        ("add-fault", Page::Add, here(PairingView::Failed { fault: PairingFault::LeftByPeer })),
        ("permissions-wait", Page::Permissions, waiting),
        ("activity", Page::Journal, here(PairingView::Closed)),
        ("settings", Page::Settings, here(PairingView::Closed)),
    ]
}
