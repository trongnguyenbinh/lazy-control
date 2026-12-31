mod journal;
pub use journal::JournalLine;
pub mod model;
mod pace;
mod settings;
mod ticket;
pub mod words;

pub use model::*;
pub use ticket::Ticket;
pub use words::{say, t};

use journal::{Happening, Journal, Tally};
use lazy_desk::desk::Way;
use lazy_desk::{Act, Combo, Desk, Do, Edge, Mode, Point, Rect, Screens, Steering, Touch};
use lazy_link::hello::Device;
use lazy_link::identity::Identity;
use lazy_link::known::{self, KnownDevices, write_private};
use lazy_link::message::{Enter, Kind, Readiness};
use lazy_link::node::{Event, Node, PairingResult};
use lazy_link::times::Times;
use pace::Pace;
use settings::{Place, Settings};
use std::collections::{HashMap, HashSet};
use std::io;
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex, MutexGuard};
use std::time::{Duration, Instant};
use ticket::{Guest, Playing};
use tokio::net::TcpListener;
use tokio::runtime::Runtime;
use tokio::sync::{Notify, mpsc, oneshot};

uniffi::setup_scaffolding!();

const DEPART_TIME: Duration = Duration::from_secs(2);
const TICK: Duration = Duration::from_millis(8);
const SETTLE_TIME: Duration = Duration::from_secs(1);
const PAIRING_TIME: Duration = Duration::from_secs(60);
const TOO_MUCH: &str = "too much input, so the right to control was taken";
const DEFAULT_PORT: u16 = 48_610;

struct Shown {
    name: String,
    digits: String,
    at: Instant,
    is_confirmed: bool,
}

#[derive(Default)]
struct Pairing {
    is_open: bool,
    calling: Option<String>,
    shown: Option<Shown>,
    ended: Option<Result<(String, String), PairingFault>>,
    known_before: HashSet<String>,
}

enum Far {
    Act(Act),
    Mark(oneshot::Sender<()>),
}

enum Near {
    Do(Played, Arc<Ticket>),
    Capture,
    Free { x: f64, y: f64 },
}

struct Shared {
    name: String,
    kind: DeviceKind,
    default_side: Option<Side>,
    node: Node,
    platform: Arc<dyn Platform>,
    desk: Mutex<Desk>,
    steering: Mutex<Option<Steering>>,
    settings: Mutex<Settings>,
    pairing: Mutex<Pairing>,
    permissions: Mutex<HashMap<String, Permission>>,
    received: Mutex<Option<String>>,
    acts: mpsc::UnboundedSender<Far>,
    near: mpsc::UnboundedSender<Near>,
    guest: Mutex<Guest>,
    playing: Arc<Playing>,
    departing: Mutex<HashSet<String>>,
    is_busy: Notify,
    journal: Journal,
    tally: Mutex<Tally>,
}

#[derive(uniffi::Object)]
pub struct Engine {
    shared: Arc<Shared>,
    runtime: Mutex<Option<Runtime>>,
    port: u16,
}

#[derive(uniffi::Record)]
pub struct Setup {
    pub folder: String,
    pub name: String,
    pub kind: DeviceKind,
    pub listen: String,
    pub default_side: Option<Side>,
    pub certificate: Option<Vec<u8>>,
    pub key: Option<Vec<u8>>,
}

#[derive(uniffi::Record)]
pub struct IdentityBytes {
    pub certificate: Vec<u8>,
    pub key: Vec<u8>,
}

#[uniffi::export]
pub fn create_identity() -> Result<IdentityBytes, AppError> {
    let identity = Identity::create().map_err(storage)?;
    Ok(IdentityBytes { certificate: identity.certificate.to_vec(), key: identity.secret_key().to_vec() })
}

#[uniffi::export]
pub fn usual_key_shortcuts() -> Vec<KeyShortcut> {
    lazy_desk::Remap::usual().into_iter().map(Into::into).collect()
}

#[uniffi::export]
pub fn usage_of_mac_key(code: u16) -> Option<u8> {
    lazy_desk::keys::from_mac(code)
}

#[uniffi::export]
pub fn mac_key_of_usage(usage: u8) -> Option<u16> {
    lazy_desk::keys::to_mac(usage)
}

#[uniffi::export]
pub fn mac_media_key_of_usage(usage: u16) -> Option<u16> {
    lazy_desk::keys::media_to_mac(usage)
}

fn storage(error: io::Error) -> AppError {
    AppError::Storage { reason: error.to_string() }
}

fn network(error: io::Error) -> AppError {
    AppError::Network { reason: error.to_string() }
}

fn identity_in(folder: &Path) -> io::Result<Identity> {
    let (certificate, key) = (folder.join("device.cer"), folder.join("device.key"));
    if key.exists() {
        return Ok(Identity::from_parts(std::fs::read(certificate)?, std::fs::read(key)?));
    }
    let identity = Identity::create()?;
    write_private(&certificate, &identity.certificate)?;
    write_private(&key, identity.secret_key())?;
    Ok(identity)
}

pub fn address_of(typed: &str) -> Option<String> {
    let typed = typed.trim();
    let (host, port) = match typed.rsplit_once(':') {
        Some((host, port)) => (host, port.parse::<u16>().ok().filter(|port| *port > 0)?),
        None => (typed, DEFAULT_PORT),
    };
    let is_number = !host.is_empty() && host.bytes().all(|b| b.is_ascii_digit() || b == b'.');
    let is_name = !host.is_empty()
        && host.len() <= 253
        && host
            .split('.')
            .all(|part| !part.is_empty() && part.bytes().all(|b| b.is_ascii_alphanumeric() || b == b'-') && !part.starts_with('-') && !part.ends_with('-'));
    let is_usable = if is_number { host.parse::<std::net::Ipv4Addr>().is_ok() } else { is_name };
    is_usable.then(|| format!("{host}:{port}"))
}

#[uniffi::export]
impl Engine {
    #[uniffi::constructor]
    pub fn new(setup: Setup, platform: Arc<dyn Platform>) -> Result<Arc<Engine>, AppError> {
        let folder = PathBuf::from(&setup.folder);
        std::fs::create_dir_all(&folder).map_err(storage)?;
        let identity = match (setup.certificate, setup.key) {
            (Some(certificate), Some(key)) => Identity::from_parts(certificate, key),
            _ => identity_in(&folder).map_err(storage)?,
        };
        let known = KnownDevices::open(&folder.join("known.json")).map_err(storage)?;
        let settings = Settings::open(&folder.join("settings.json"));
        let runtime = tokio::runtime::Builder::new_multi_thread().worker_threads(2).enable_all().build().map_err(network)?;
        let device = match setup.kind {
            DeviceKind::Computer => Device::Pc,
            DeviceKind::Phone => Device::Phone,
        };
        let listener = runtime.block_on(TcpListener::bind(&setup.listen)).map_err(network)?;
        let port = listener.local_addr().map_err(network)?.port();
        let entered = runtime.enter();
        let (node, events) = Node::start(Arc::new(identity), &setup.name, device, known, listener, Times::default()).map_err(network)?;
        drop(entered);
        let (acts, waiting) = mpsc::unbounded_channel();
        let (near, near_waiting) = mpsc::unbounded_channel();
        let shared = Arc::new(Shared {
            playing: Playing::new(node.load()),
            departing: Mutex::default(),
            name: setup.name,
            kind: setup.kind,
            default_side: setup.default_side,
            node,
            platform,
            desk: Mutex::new(Desk::new(Screens::new(Vec::new()))),
            steering: Mutex::default(),
            settings: Mutex::new(settings),
            pairing: Mutex::default(),
            permissions: Mutex::default(),
            received: Mutex::default(),
            acts,
            near,
            guest: Mutex::default(),
            is_busy: Notify::new(),
            journal: Journal::open(folder.join("journal")),
            tally: Mutex::default(),
        });
        shared.apply_settings();
        runtime.spawn(shared.clone().hear(events));
        runtime.spawn(shared.clone().act(waiting));
        runtime.spawn(shared.clone().act_near(near_waiting));
        runtime.spawn(shared.clone().tick());
        Ok(Arc::new(Engine { shared, runtime: Mutex::new(Some(runtime)), port }))
    }

    pub fn port(&self) -> u16 {
        self.port
    }

    pub fn snapshot(&self) -> Snapshot {
        self.shared.snapshot()
    }

    pub fn close(&self) {
        self.come_home();
        std::thread::sleep(Duration::from_millis(50));
        if let Some(runtime) = self.runtime.lock().unwrap().take() {
            runtime.shutdown_timeout(Duration::from_millis(500));
            self.shared.journal.stop();
        }
    }

    pub fn open_pairing(&self, is_open: bool) {
        let mut pairing = self.shared.pairing.lock().unwrap();
        pairing.is_open = is_open && self.shared.node.open_pairing(true);
        if !is_open {
            self.shared.node.open_pairing(false);
            self.shared.node.cancel_pairing();
            *pairing = Pairing::default();
        } else {
            pairing.ended = None;
            pairing.known_before = self.shared.known_ids();
        }
        drop(pairing);
        self.shared.platform.changed();
    }

    pub fn call(&self, typed: String) {
        let Some(address) = address_of(&typed) else {
            self.shared.pairing.lock().unwrap().ended = Some(Err(PairingFault::BadAddress));
            return self.shared.platform.changed();
        };
        {
            let mut pairing = self.shared.pairing.lock().unwrap();
            if pairing.calling.is_some() || pairing.shown.is_some() {
                return;
            }
            pairing.calling = Some(typed.trim().to_owned());
            pairing.ended = None;
            pairing.known_before = self.shared.known_ids();
        }
        self.shared.platform.changed();
        let shared = self.shared.clone();
        self.spawn(async move {
            let result = shared.node.pair(&address, None).await;
            shared.pairing_ended(result);
        });
    }

    pub fn confirm(&self, digits: String) -> bool {
        let mut pairing = self.shared.pairing.lock().unwrap();
        let Some(shown) = &mut pairing.shown else { return false };
        if shown.is_confirmed || shown.digits != digits || shown.at.elapsed() < SETTLE_TIME || !self.shared.node.confirm(&digits) {
            return false;
        }
        shown.is_confirmed = true;
        drop(pairing);
        self.shared.platform.changed();
        true
    }

    pub fn cancel_pairing(&self) {
        self.shared.node.cancel_pairing();
    }

    pub fn pairing_seen(&self) {
        self.shared.pairing.lock().unwrap().ended = None;
        self.shared.platform.changed();
    }

    pub fn allow(&self, id: String, rights: Rights) {
        let shared = self.shared.clone();
        self.spawn(async move {
            let rights = known::Rights { controls: rights.controls, gets_clipboard: rights.gets_clipboard, sends_clipboard: rights.sends_clipboard };
            let _ = shared.node.allow(&id, rights).await;
            shared.platform.changed();
        });
    }

    pub fn forget(&self, id: String) {
        let _ = self.shared.node.forget(&id);
        self.shared.settings.lock().unwrap().forget(&id);
        self.shared.save();
        self.shared.platform.changed();
    }

    pub fn connect(&self, id: String, is_wanted: bool) {
        if is_wanted || self.shared.kind == DeviceKind::Computer {
            self.shared.departing.lock().unwrap().remove(&id);
            self.shared.node.pause(&id, !is_wanted);
            return self.shared.platform.changed();
        }
        self.shared.departing.lock().unwrap().insert(id.clone());
        let shared = self.shared.clone();
        self.spawn(async move { shared.depart(&id).await });
    }

    pub fn put(&self, id: String, side: Side) {
        let is_new = self.shared.settings.lock().unwrap().put(&id, Place { edge: edge_of(side), is_told: false });
        if is_new {
            self.shared.save();
            let shared = self.shared.clone();
            self.spawn(async move { shared.tell_place(&id).await });
        }
        self.shared.platform.changed();
    }

    pub fn set_options(&self, options: Options) -> bool {
        let combo = Combo { modifiers: options.shortcut_modifiers, usage: options.shortcut_usage };
        if !combo.is_usable() || !(50..=200).contains(&options.speed_percent) {
            return false;
        }
        self.shared.settings.lock().unwrap().options = options;
        self.shared.save();
        self.shared.platform.changed();
        true
    }

    pub fn key_shortcuts(&self, id: String) -> Vec<KeyShortcut> {
        self.shared.settings.lock().unwrap().remaps(&id).into_iter().map(Into::into).collect()
    }

    pub fn set_key_shortcuts(&self, id: String, shortcuts: Vec<KeyShortcut>) -> bool {
        let is_kept = self.shared.settings.lock().unwrap().set_remaps(&id, shortcuts.into_iter().map(Into::into).collect());
        if is_kept {
            self.shared.save();
            self.shared.platform.changed();
        }
        is_kept
    }

    pub fn set_screens(&self, screens: Vec<ScreenRect>) {
        let all = screens.iter().map(|rect| Rect { x: rect.x, y: rect.y, width: rect.width, height: rect.height }).collect();
        self.shared.desk().set_screens(Screens::new(all));
    }

    pub fn set_host(&self, host: HostState) {
        let readiness = match host {
            HostState::Ready => Readiness::Ready,
            HostState::Locked => Readiness::Locked,
            HostState::NotAllowed => Readiness::Off,
        };
        let shared = self.shared.clone();
        self.spawn(async move {
            let _ = shared.node.set_readiness(readiness).await;
        });
    }

    pub fn note(&self, what: String) {
        self.shared.journal.write(Happening::Note(&what), None);
    }

    pub fn detail(&self, what: String) {
        self.shared.note(&what);
    }

    pub fn set_detailed(&self, is_on: bool) {
        self.shared.journal.set_detail(is_on);
    }

    pub fn is_detailed(&self) -> bool {
        self.shared.journal.is_detailed()
    }

    pub fn journal(&self) -> Vec<JournalLine> {
        self.shared.journal.lines()
    }

    pub fn journal_text(&self) -> String {
        self.shared.journal.text()
    }

    pub fn told_crash(&self, reason: String) {
        self.shared.journal.write(Happening::Crash(&reason), None);
    }

    pub fn set_in_use(&self, is_in_use: bool) {
        self.shared.journal.set_in_use(is_in_use);
    }

    pub fn come_home(&self) {
        if !matches!(self.shared.desk().mode(), Mode::Here) {
            self.shared.note("asked to come home");
        }
        self.shared.node.cut_all();
        let acts = self.shared.desk().come_home();
        self.shared.enqueue(acts);
        if let Some(steering) = &mut *self.shared.steering.lock().unwrap() {
            self.shared.enqueue(steering.leave());
        }
    }

    pub fn local_moved(&self, x: f64, y: f64, dx: f64, dy: f64) -> bool {
        let now = Instant::now();
        self.shared.local(|desk| {
            match desk.mode() {
                Mode::There { .. } => self.shared.count("sent", (dx, dy), now),
                Mode::Guest { .. } => self.shared.count("own mouse while the other side controls", (dx, dy), now),
                _ => {}
            }
            desk.moved(Point { x, y }, dx, dy, now)
        })
    }

    pub fn local_key(&self, usage: u8, down: bool) -> bool {
        self.shared.local(|desk| desk.key(usage, down))
    }

    pub fn local_media(&self, usage: u16) -> bool {
        self.shared.local(|desk| desk.media(usage))
    }

    pub fn local_button(&self, button: u8, down: bool) -> bool {
        self.shared.local(|desk| desk.button(button, down))
    }

    pub fn local_scrolled(&self, vertical: i32, horizontal: i32) -> bool {
        self.shared.local(|desk| desk.scrolled(vertical, horizontal, Instant::now()))
    }

    pub fn edge_touched(&self, side: Side, fraction: f64) {
        self.shared.local(|desk| (false, desk.touched(edge_of(side), fraction, Instant::now())));
    }

    pub fn copied(&self, text: String) {
        if text.is_empty() || self.shared.received.lock().unwrap().as_deref() == Some(&text) {
            return;
        }
        if self.shared.kind == DeviceKind::Phone {
            return;
        }
        let shared = self.shared.clone();
        self.spawn(async move {
            for device in shared.node.known() {
                let _ = shared.node.send_clipboard(&device.id, &text).await;
            }
        });
    }

    pub fn send_clipboard(&self, id: String, text: String) -> bool {
        let Some(handle) = self.runtime.lock().unwrap().as_ref().map(|runtime| runtime.handle().clone()) else { return false };
        handle.block_on(self.shared.node.send_clipboard(&id, &text)).unwrap_or(false)
    }

    pub fn steer(&self, id: String, touch: PhoneTouch) {
        let now = Instant::now();
        let mut steering = self.shared.steering.lock().unwrap();
        if steering.as_ref().is_none_or(|steering| steering.id() != id) {
            if let Some(old) = &mut *steering {
                self.shared.enqueue(old.leave());
            }
            *steering = Some(Steering::new(&id, now));
        }
        if let Some(steering) = &mut *steering {
            self.shared.enqueue(steering.touch(touch.into(), now));
        }
    }

    pub fn take_unsent(&self) -> Option<String> {
        self.shared.steering.lock().unwrap().as_mut()?.take_unsent()
    }

    pub fn stop_steering(&self) {
        if let Some(steering) = &mut *self.shared.steering.lock().unwrap() {
            self.shared.enqueue(steering.leave());
        }
    }
}

impl Engine {
    fn spawn(&self, work: impl Future<Output = ()> + Send + 'static) {
        if let Some(runtime) = &*self.runtime.lock().unwrap() {
            runtime.spawn(work);
        }
    }
}

impl Shared {
    fn desk(&self) -> MutexGuard<'_, Desk> {
        self.desk.lock().unwrap()
    }

    fn enqueue(&self, acts: Vec<Act>) {
        if !acts.is_empty() {
            if acts.contains(&Act::TakeBack) {
                self.node.cut_all();
            }
            let guest = self.guest.lock().unwrap().clone();
            for act in acts {
                match act {
                    Act::Do(done) => {
                        let played = Played::from(done);
                        let ticket = self.playing.ticket(&guest, &played);
                        drop(self.near.send(Near::Do(played, ticket)));
                    }
                    Act::Capture => drop(self.near.send(Near::Capture)),
                    Act::Free { x, y } => drop(self.near.send(Near::Free { x, y })),
                    act => drop(self.acts.send(Far::Act(act))),
                }
            }
            self.is_busy.notify_one();
        }
    }

    fn count(&self, kind: &'static str, by: (f64, f64), now: Instant) {
        if let Some(line) = self.tally.lock().unwrap().add(kind, by, now) {
            self.journal.detail(&line);
        }
    }

    fn tell(&self, happening: Happening, id: &str) {
        let device = self.node.known().into_iter().find(|known| known.id == id).map_or(Device::Pc, |known| known.device);
        self.journal.write(happening, Some((id, device)));
    }

    fn note(&self, what: &str) {
        if let Some(line) = self.tally.lock().unwrap().take() {
            self.journal.detail(&line);
        }
        self.journal.detail(what);
    }

    fn local(&self, tell: impl FnOnce(&mut Desk) -> (bool, Vec<Act>)) -> bool {
        let mut desk = self.desk();
        let (is_taken, acts) = tell(&mut desk);
        self.enqueue(acts);
        is_taken
    }

    fn known_ids(&self) -> HashSet<String> {
        self.node.known().into_iter().map(|known| known.id).collect()
    }

    fn save(&self) {
        self.settings.lock().unwrap().save();
        self.apply_settings();
    }

    fn apply_settings(&self) {
        let settings = self.settings.lock().unwrap();
        let options = settings.options;
        let way = |place: &Place| Way { edge: place.edge, swaps_command: options.swaps_command, speed: options.speed_percent as f64 / 100.0 };
        let ways = settings.places.iter().filter(|(id, _)| self.node.is_connected(id)).map(|(id, place)| (id.clone(), way(place))).collect();
        let remaps = settings.places.keys().map(|id| (id.clone(), settings.remaps(id))).collect();
        drop(settings);
        let mut desk = self.desk();
        desk.set_remaps(remaps);
        desk.set_ways(ways);
        desk.set_combo(Combo { modifiers: options.shortcut_modifiers, usage: options.shortcut_usage });
    }

    async fn tell_place(&self, id: &str) {
        let place = self.settings.lock().unwrap().places.get(id).copied();
        if let Some(place) = place.filter(|place| !place.is_told) {
            let _ = self.node.place(id, place.edge.opposite() as u8).await;
        }
    }

    fn snapshot(&self) -> Snapshot {
        let settings = self.settings.lock().unwrap();
        let permissions = self.permissions.lock().unwrap();
        let known = self.node.known();
        let name_of = |id: &str| known.iter().find(|known| known.id == id).map_or_else(String::new, |known| known.name.clone());
        let devices = known
            .iter()
            .map(|known| DeviceView {
                id: known.id.clone(),
                name: known.name.clone(),
                kind: if known.device == Device::Phone { DeviceKind::Phone } else { DeviceKind::Computer },
                link: match () {
                    _ if self.node.is_connected(&known.id) => LinkState::Connected,
                    _ if self.node.is_paused(&known.id) => LinkState::Off,
                    _ => LinkState::Lost,
                },
                rights: Rights { controls: known.rights.controls, gets_clipboard: known.rights.gets_clipboard, sends_clipboard: known.rights.sends_clipboard },
                side: settings.places.get(&known.id).map(|place| side_of(place.edge)),
                permission: permissions.get(&known.id).copied().unwrap_or(Permission::Unknown),
                takes_clipboard: self.node.takes_clipboard(&known.id),
                is_replaced: self.node.is_mismatched(&known.id),
            })
            .collect();
        let control = match self.desk().mode() {
            Mode::Here | Mode::Asking { .. } => ControlView::Here,
            Mode::There { id, .. } => ControlView::There { id: id.clone(), name: name_of(id) },
            Mode::Guest { id, .. } => ControlView::Guest { id: id.clone(), name: name_of(id) },
        };
        Snapshot {
            name: self.name.clone(),
            devices,
            pairing: self.pairing.lock().unwrap().view(),
            control,
            trust_wait_seconds: self.node.trust_wait().as_secs_f32().ceil() as u32,
            options: settings.options,
            is_saved: settings.is_saved && self.node.is_saved(),
            is_finishing: !self.playing.is_empty(),
        }
    }

    fn pairing_ended(&self, result: PairingResult) {
        let fault = match result {
            PairingResult::Paired => None,
            PairingResult::Cancelled => Some(PairingFault::Refused),
            PairingResult::Crossed => Some(PairingFault::Crossed),
            PairingResult::Busy => Some(PairingFault::Busy),
            PairingResult::TimedOut => Some(PairingFault::TimedOut),
            PairingResult::LeftByPeer => Some(PairingFault::LeftByPeer),
            PairingResult::Broken => Some(PairingFault::Broken),
            PairingResult::Failed => Some(PairingFault::Unreachable),
        };
        let known = self.node.known();
        {
            let mut pairing = self.pairing.lock().unwrap();
            let name = pairing.shown.take().map(|shown| shown.name).unwrap_or_default();
            pairing.calling = None;
            pairing.ended = Some(match fault {
                Some(fault) => Err(fault),
                None => {
                    let added = known.iter().find(|known| !pairing.known_before.contains(&known.id));
                    let found = added.or_else(|| known.iter().rev().find(|known| known.name == name));
                    Ok((found.map_or_else(String::new, |known| known.id.clone()), name))
                }
            });
        }
        if fault.is_none() {
            self.place_new_computers(&known);
        }
        self.platform.changed();
    }

    fn place_new_computers(&self, known: &[known::Known]) {
        let Some(side) = self.default_side else { return };
        let mut is_changed = false;
        {
            let mut settings = self.settings.lock().unwrap();
            for device in known.iter().filter(|known| known.device == Device::Pc) {
                let edge = edge_of(side);
                if !settings.places.contains_key(&device.id) && settings.places.values().all(|place| place.edge != edge) {
                    is_changed |= settings.put(&device.id, Place { edge, is_told: false });
                }
            }
        }
        if is_changed {
            self.save();
        }
    }

    async fn hear(self: Arc<Self>, mut events: mpsc::Receiver<Event>) {
        while let Some(event) = events.recv().await {
            let now = Instant::now();
            let mut is_visible = true;
            match event {
                Event::Digits { name, digits } => {
                    let mut pairing = self.pairing.lock().unwrap();
                    pairing.ended = None;
                    pairing.shown = Some(Shown { name, digits, at: now, is_confirmed: false });
                }
                Event::PairingEnded(result) => self.pairing_ended(result),
                Event::Connected { id, .. } => {
                    self.tell(Happening::Connected, &id);
                    self.apply_settings();
                    let shared = self.clone();
                    tokio::spawn(async move {
                        if shared.kind == DeviceKind::Phone {
                            let clipboard = known::Rights { controls: false, gets_clipboard: true, sends_clipboard: true };
                            let _ = shared.node.allow(&id, clipboard).await;
                            shared.platform.changed();
                        }
                        shared.tell_place(&id).await;
                    });
                }
                Event::Disconnected { id, end, reason } => {
                    self.tell(Happening::Lost(end), &id);
                    self.note(&format!("disconnected: {reason}"));
                    self.permissions.lock().unwrap().remove(&id);
                    let mut acts = self.desk().lost(&id);
                    acts.extend(self.desk().guest_leaves(&id));
                    self.enqueue(acts);
                    if let Some(steering) = self.steering.lock().unwrap().as_mut().filter(|steering| steering.id() == id) {
                        steering.taken_back();
                    }
                    self.apply_settings();
                }
                Event::Controlled { id, by: Some(enter), turn } => {
                    *self.guest.lock().unwrap() = self.playing.guest(&id, turn);
                    self.tell(Happening::Guest, &id);
                    let is_phone = self.node.known().iter().any(|known| known.id == id && known.device == Device::Phone);
                    let acts = self.desk().guest_enters(&id, is_phone, enter);
                    self.enqueue(acts);
                }
                Event::Controlled { id, by: None, .. } => {
                    self.tell(Happening::GuestLeaves, &id);
                    let acts = self.desk().guest_leaves(&id);
                    self.enqueue(acts);
                }
                Event::TakenBack { id } => {
                    self.tell(Happening::ControlEnds, &id);
                    let acts = self.desk().lost(&id);
                    self.enqueue(acts);
                    if let Some(steering) = self.steering.lock().unwrap().as_mut().filter(|steering| steering.id() == id) {
                        steering.taken_back();
                    }
                }
                Event::Input { id, message } => {
                    if let [2, _, x1, x2, y1, y2, ..] = message.content[..] {
                        let by = (i16::from_le_bytes([x1, x2]) as f64, i16::from_le_bytes([y1, y2]) as f64);
                        self.count("received", by, now);
                    }
                    is_visible = false;
                    let guest = self.guest.lock().unwrap().clone();
                    if guest.turn.is_cut() {
                        continue;
                    }
                    if guest.is_full() {
                        self.node.cut(&id);
                        let shared = self.clone();
                        tokio::spawn(async move { shared.stop_guest(&id).await });
                        continue;
                    }
                    let acts = self.desk().guest_input(&id, &message, now);
                    self.enqueue(acts);
                }
                Event::Answer { id, message } => {
                    let acts = self.desk().answer_from(&id, &message);
                    self.enqueue(acts);
                }
                Event::Clipboard { message, .. } => {
                    if let Ok(text) = String::from_utf8(message.content) {
                        *self.received.lock().unwrap() = Some(text.clone());
                        self.platform.set_clipboard(text);
                    }
                }
                Event::Place { id, edge } => {
                    let is_new = Edge::of(edge).is_some_and(|edge| self.settings.lock().unwrap().put(&id, Place { edge, is_told: true }));
                    if is_new {
                        self.save();
                    }
                }
                Event::Readiness { id, readiness } => {
                    let permission = match readiness {
                        Readiness::Ready => Permission::Granted,
                        Readiness::Locked => Permission::Locked,
                        Readiness::Off => Permission::Denied,
                    };
                    self.permissions.lock().unwrap().insert(id, permission);
                }
                Event::Quiet { id, lasted, is_over } => {
                    self.tell(Happening::Quiet { millis: lasted.as_millis() as u64, is_over }, &id);
                    let end = if is_over { "and is heard again" } else { "so control ends and the link stays" };
                    self.note(&format!("the other side was quiet for {} ms, {end}", lasted.as_millis()));
                    is_visible = false;
                }
                Event::Flood { .. } => self.journal.write(Happening::Note(TOO_MUCH), None),
                Event::TakesClipboard { .. } | Event::WrongCertificate { .. } => {}
            }
            if is_visible {
                self.platform.changed();
            }
        }
    }

    async fn depart(&self, id: &str) {
        let (mark, reached) = oneshot::channel();
        let _ = self.acts.send(Far::Mark(mark));
        let _ = tokio::time::timeout(DEPART_TIME, reached).await;
        if self.departing.lock().unwrap().remove(id) {
            self.node.pause(id, true);
        }
        self.platform.changed();
    }

    async fn act(self: Arc<Self>, mut waiting: mpsc::UnboundedReceiver<Far>) {
        let mut pace = Pace::default();
        while let Some(far) = waiting.recv().await {
            let act = match far {
                Far::Act(act) => act,
                Far::Mark(mark) => {
                    let _ = mark.send(());
                    continue;
                }
            };
            if let (DeviceKind::Phone, Act::Send { id, .. } | Act::Leave { id }) = (self.kind, &act) {
                if !self.node.is_controlling(id) {
                    continue;
                }
                let wait = pace.wait(Instant::now());
                if !wait.is_zero() {
                    tokio::time::sleep(wait).await;
                }
                pace.sent(Instant::now());
            }
            match act {
                Act::Ask { id, enter } => self.ask(id, enter).await,
                Act::Send { id, message } => drop(self.node.input(&id, &message).await),
                Act::Leave { id } => {
                    if self.node.is_controlling(&id) {
                        self.tell(Happening::ControlEnds, &id);
                    }
                    let _ = self.node.leave(&id).await;
                    self.platform.changed();
                }
                Act::Answer { id, message } => {
                    let at = self.desk().guest_at().unwrap_or_default();
                    self.note(&format!("the pointer reaches the edge it came from, at {:.0},{:.0}", at.x, at.y));
                    debug_assert!(message.kind == Kind::Edge);
                    let _ = self.node.answer(&id, &message).await;
                }
                Act::TakeBack => {
                    self.note("take back control");
                    let _ = self.node.take_back().await;
                    self.platform.changed();
                }
                Act::Capture | Act::Free { .. } | Act::Do(_) => {}
            }
        }
    }

    async fn act_near(self: Arc<Self>, mut waiting: mpsc::UnboundedReceiver<Near>) {
        while let Some(near) = waiting.recv().await {
            match near {
                Near::Do(played, ticket) => {
                    self.platform.play(played, ticket);
                    continue;
                }
                Near::Capture => self.platform.capture(),
                Near::Free { x, y } => self.platform.free(x, y),
            }
            self.platform.changed();
        }
    }

    async fn stop_guest(&self, id: &str) {
        self.journal.write(Happening::Note(TOO_MUCH), None);
        let rights = self.node.rights(id);
        let _ = self.node.allow(id, known::Rights { controls: false, ..rights }).await;
        self.platform.changed();
    }

    async fn ask(&self, id: String, enter: Enter) {
        let asked = Instant::now();
        let is_accepted = self.node.enter(&id, enter).await.unwrap_or(false);
        let now = Instant::now();
        self.note(&format!("ask to enter: accepted {is_accepted} after {} ms", (now - asked).as_millis()));
        self.tell(if is_accepted { Happening::Controls } else { Happening::Refused }, &id);
        if self.kind == DeviceKind::Phone {
            if let Some(steering) = self.steering.lock().unwrap().as_mut().filter(|steering| steering.id() == id) {
                self.enqueue(steering.answered(is_accepted, now));
            }
        } else {
            if is_accepted || !self.node.is_quiet(&id) {
                let permission = if is_accepted { Permission::Granted } else { Permission::Denied };
                self.permissions.lock().unwrap().insert(id.clone(), permission);
            }
            let acts = self.desk().answered(&id, is_accepted, now);
            self.enqueue(acts);
        }
        self.platform.changed();
    }

    async fn tick(self: Arc<Self>) {
        loop {
            let is_active = matches!(self.desk().mode(), Mode::There { .. }) || self.steering.lock().unwrap().is_some();
            if !is_active {
                self.is_busy.notified().await;
            }
            tokio::time::sleep(TICK).await;
            let now = Instant::now();
            let acts = self.desk().tick(now);
            self.enqueue(acts);
            if let Some(steering) = &mut *self.steering.lock().unwrap() {
                let acts = steering.tick(now);
                self.enqueue(acts);
            }
        }
    }
}

impl Pairing {
    fn view(&self) -> PairingView {
        if let Some(shown) = &self.shown {
            return PairingView::Compare {
                name: shown.name.clone(),
                digits: shown.digits.clone(),
                is_confirmed: shown.is_confirmed,
                can_confirm: !shown.is_confirmed && shown.at.elapsed() >= SETTLE_TIME,
                seconds_left: PAIRING_TIME.saturating_sub(shown.at.elapsed()).as_secs_f32().ceil() as u32,
            };
        }
        match (&self.calling, &self.ended) {
            (Some(address), _) => PairingView::Calling { address: address.clone() },
            (None, Some(Ok((id, name)))) => PairingView::Paired { id: id.clone(), name: name.clone() },
            (None, Some(Err(fault))) => PairingView::Failed { fault: *fault },
            (None, None) if self.is_open => PairingView::Waiting,
            (None, None) => PairingView::Closed,
        }
    }
}

fn edge_of(side: Side) -> Edge {
    match side {
        Side::Left => Edge::Left,
        Side::Top => Edge::Top,
        Side::Right => Edge::Right,
        Side::Bottom => Edge::Bottom,
    }
}

fn side_of(edge: Edge) -> Side {
    match edge {
        Edge::Left => Side::Left,
        Edge::Top => Side::Top,
        Edge::Right => Side::Right,
        Edge::Bottom => Side::Bottom,
    }
}

impl From<Do> for Played {
    fn from(done: Do) -> Self {
        match done {
            Do::Stay => Played::Stay,
            Do::Place { x, y } => Played::Place { x, y },
            Do::Move { x, y, dx, dy } => Played::Move { x, y, dx, dy },
            Do::Button { button, down, x, y } => Played::Button { button, down, x, y },
            Do::Scroll { vertical, horizontal } => Played::Scroll { vertical, horizontal },
            Do::Key { usage, down } => Played::Key { usage, down },
            Do::Media { usage, down } => Played::Media { usage, down },
            Do::Text(text) => Played::Text { text },
            Do::Gesture(gesture) => Played::Gesture { gesture: gesture.into() },
        }
    }
}

impl From<PhoneTouch> for Touch {
    fn from(touch: PhoneTouch) -> Self {
        match touch {
            PhoneTouch::Move { dx, dy } => Touch::Move { dx, dy },
            PhoneTouch::Scroll { vertical, horizontal } => Touch::Scroll { vertical, horizontal },
            PhoneTouch::Button { button, down } => Touch::Button { button, down },
            PhoneTouch::Tap { modifiers, usage } => Touch::Tap { modifiers, usage },
            PhoneTouch::Media { usage } => Touch::Media { usage },
            PhoneTouch::Text { text } => Touch::Text(text),
            PhoneTouch::Gesture { gesture } => Touch::Gesture(gesture.into()),
        }
    }
}
