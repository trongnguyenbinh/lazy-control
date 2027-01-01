use crate::language::Language;
use crate::{capture, play, shortcut, window};
use adw::prelude::*;
use lazy_app::{DeviceKind, Engine, Platform, Played, ScreenRect, Setup, Ticket, say};
use std::net::UdpSocket;
use std::path::PathBuf;
use std::sync::{Arc, Mutex};
use tokio::sync::mpsc::{UnboundedReceiver, UnboundedSender, unbounded_channel};

pub type Outcome<T> = Result<T, Box<dyn std::error::Error>>;
pub type Screens = Arc<Mutex<Vec<ScreenRect>>>;

pub const NAME: &str = if cfg!(feature = "trial") { "vn.lazycontrol.Test" } else { "vn.veasy.lazycontrol.ubuntu" };
const LISTEN: &str = "0.0.0.0:48610";

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Failure {
    Capture,
    Control,
}

#[derive(Debug, Clone, Copy, Default, PartialEq)]
pub struct Allowed {
    pub captures: bool,
    pub plays: bool,
    pub clipboard: bool,
    pub failure: Option<Failure>,
}

pub struct Access {
    allowed: Mutex<Allowed>,
    changed: UnboundedSender<()>,
}

impl Access {
    fn change(&self, apply: impl FnOnce(&mut Allowed)) {
        apply(&mut self.allowed.lock().unwrap());
        let _ = self.changed.send(());
    }

    pub fn now(&self) -> Allowed {
        *self.allowed.lock().unwrap()
    }

    pub fn captures(&self, is_on: bool) {
        self.change(|allowed| (allowed.captures, allowed.failure) = (is_on, None));
    }

    pub fn plays(&self, is_on: bool, clipboard: bool) {
        self.change(|allowed| (allowed.plays, allowed.clipboard, allowed.failure) = (is_on, clipboard, None));
    }

    pub fn failed(&self, failure: Failure) {
        self.change(|allowed| allowed.failure = Some(failure));
    }
}

struct Desktop {
    changed: UnboundedSender<()>,
    captures: UnboundedSender<capture::Wish>,
    plays: UnboundedSender<play::Wish>,
}

impl Platform for Desktop {
    fn changed(&self) {
        let _ = self.changed.send(());
        let _ = self.captures.send(capture::Wish::Arrange);
    }

    fn capture(&self) {}

    fn free(&self, x: f64, y: f64) {
        let _ = self.captures.send(capture::Wish::Free { x, y });
    }

    fn play(&self, played: Played, ticket: Arc<Ticket>) {
        let _ = self.plays.send(play::Wish::Play(played, ticket));
    }

    fn set_clipboard(&self, text: String) {
        let _ = self.plays.send(play::Wish::Clipboard(text));
    }
}

pub struct Parts {
    pub engine: Arc<Engine>,
    pub access: Arc<Access>,
    pub screens: Screens,
    pub address: Option<String>,
    pub captures: UnboundedSender<capture::Wish>,
    pub plays: UnboundedSender<play::Wish>,
    pub folder: PathBuf,
}

fn own_address() -> Option<String> {
    let socket = UdpSocket::bind("0.0.0.0:0").ok()?;
    socket.connect("192.0.2.1:9").ok()?;
    Some(socket.local_addr().ok()?.ip().to_string())
}

fn given(name: &str) -> Option<String> {
    if cfg!(feature = "trial") { std::env::var(name).ok() } else { None }
}

fn parts() -> Outcome<(Parts, UnboundedReceiver<()>)> {
    let folder = given("LAZY_FOLDER").map_or_else(|| gtk::glib::user_data_dir().join("lazy-control"), PathBuf::from);
    Language::saved(&folder).apply();
    let own_folder = folder.clone();
    let (changed, changes) = unbounded_channel();
    let (captures, capture_wishes) = unbounded_channel();
    let (plays, play_wishes) = unbounded_channel();
    let platform = Desktop { changed: changed.clone(), captures: captures.clone(), plays: plays.clone() };
    let setup = Setup {
        folder: folder.to_string_lossy().into(),
        name: gtk::glib::host_name().to_string(),
        kind: DeviceKind::Computer,
        listen: given("LAZY_LISTEN").unwrap_or_else(|| LISTEN.into()),
        default_side: None,
        certificate: None,
        key: None,
    };
    let engine = Engine::new(setup, Arc::new(platform))?;
    let access = Arc::new(Access { allowed: Mutex::default(), changed });
    let screens = Screens::default();
    let (hands, its_access, its_screens) = (engine.clone(), access.clone(), screens.clone());
    let runtime = tokio::runtime::Builder::new_current_thread().enable_all().build()?;
    std::thread::spawn(move || {
        let local = tokio::task::LocalSet::new();
        local.spawn_local(capture::run(hands.clone(), capture_wishes, its_access.clone()));
        local.spawn_local(shortcut::run(hands.clone()));
        local.spawn_local(play::run(hands, play_wishes, its_access, its_screens, folder));
        runtime.block_on(local);
    });
    Ok((Parts { engine, access, screens, address: own_address(), captures, plays, folder: own_folder }, changes))
}

pub fn run() {
    #[cfg(feature = "trial")]
    if let Some(folder) = given("LAZY_SHOTS") {
        return crate::shots::run(folder.into());
    }
    let app = adw::Application::builder().application_id(NAME).register_session(true).build();
    app.connect_activate(|app| {
        if let Some(window) = app.active_window().or_else(|| app.windows().first().cloned()) {
            window.present();
            return;
        }
        match parts() {
            Ok((parts, changes)) => {
                window::dress();
                window::open(app, parts, changes);
            }
            Err(error) => {
                eprintln!("{}", say("open.failed", &[&error.to_string()]));
                app.quit();
            }
        }
    });
    app.run_with_args::<&str>(&[]);
}
