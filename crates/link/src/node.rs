use crate::Broken;
use crate::guard::Guard;
use crate::hello::{Device, Hello, Purpose, VERSION};
use crate::identity::Identity;
use crate::known::{Known, KnownDevices, Right, Rights};
use crate::message::{Connection, ControlState, Enter, Kind, Message, Readiness, is_clipboard};
use crate::pairing::{Exchange, Gate, hex, random};
use crate::session::{Session, Told};
use crate::session_end::EndReason;
use crate::times::Times;
use crate::tls::{Channel, Transport};
use crate::turn::{Cuts, Load, Turn};
use std::collections::{HashMap, HashSet};
use std::io;
use std::net::{IpAddr, SocketAddr};
use std::sync::{Arc, Mutex, MutexGuard};
use std::time::{Duration, Instant};
use tokio::net::TcpListener;
use tokio::sync::{Notify, mpsc, oneshot};
use tokio::time::timeout;

const MAX_WAITING: usize = 16;
const MAX_WAITING_PER_ADDRESS: usize = 4;
const DIAL_TICK: Duration = Duration::from_millis(100);
const CROSSING_WAIT: Duration = Duration::from_secs(2);

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum PairingResult {
    Paired,
    Cancelled,
    Crossed,
    Busy,
    TimedOut,
    LeftByPeer,
    Broken,
    Failed,
}

impl From<io::Error> for PairingResult {
    fn from(error: io::Error) -> Self {
        match error.kind() {
            io::ErrorKind::TimedOut => PairingResult::TimedOut,
            io::ErrorKind::UnexpectedEof | io::ErrorKind::BrokenPipe | io::ErrorKind::ConnectionReset => PairingResult::LeftByPeer,
            io::ErrorKind::InvalidData => PairingResult::Broken,
            _ => PairingResult::Failed,
        }
    }
}

#[derive(Debug)]
pub enum Event {
    Digits { name: String, digits: String },
    PairingEnded(PairingResult),
    Connected { id: String, name: String, device: Device },
    Disconnected { id: String, end: EndReason, reason: String },
    Quiet { id: String, lasted: Duration, is_over: bool },
    WrongCertificate { id: String },
    Controlled { id: String, by: Option<Enter>, turn: Turn },
    TakenBack { id: String },
    Input { id: String, message: Message },
    Answer { id: String, message: Message },
    Clipboard { id: String, message: Message },
    Place { id: String, edge: u8 },
    Readiness { id: String, readiness: Readiness },
    TakesClipboard { id: String },
    Flood { id: String },
}

struct Pairing {
    is_own: bool,
    peer: Option<String>,
    confirm: mpsc::Sender<String>,
    cancel: Arc<Notify>,
    gives_way: Arc<Notify>,
}

struct State {
    known: KnownDevices,
    gate: Gate,
    guard: Guard,
    sessions: HashMap<String, Arc<Session>>,
    pairing: Option<Pairing>,
    controller: Option<String>,
    controlling: Option<String>,
    is_waiting_for_reply: bool,
    waiting: HashMap<IpAddr, usize>,
    dialing: HashSet<String>,
    next_dial: HashMap<String, Instant>,
    mismatched: HashSet<String>,
    paused: HashSet<String>,
    cuts: HashMap<String, Cuts>,
    readiness: Readiness,
}

impl State {
    fn cut(&self, id: &str) {
        if let Some(cuts) = self.cuts.get(id) {
            cuts.cut();
        }
    }

    fn cut_all(&self) {
        self.cuts.values().for_each(Cuts::cut);
    }

    fn end_turn(&mut self, id: &str, is_cut: bool) -> Option<Event> {
        self.controller.take_if(|controller| controller == id)?;
        self.guard.control(false, Instant::now());
        if is_cut {
            self.cut(id);
        }
        Some(Event::Controlled { id: id.to_owned(), by: None, turn: Turn::default() })
    }
}

#[must_use]
pub struct Change {
    saved: io::Result<()>,
    ended: Option<Event>,
    session: Option<Arc<Session>>,
}

pub(crate) struct Shared {
    pub device: Device,
    pub times: Times,
    id: String,
    name: String,
    transport: Transport,
    events: mpsc::Sender<Event>,
    state: Mutex<State>,
}

pub struct Node {
    shared: Arc<Shared>,
    tasks: Vec<tokio::task::JoinHandle<()>>,
}

impl Drop for Node {
    fn drop(&mut self) {
        for task in &self.tasks {
            task.abort();
        }
        for session in self.shared.state().sessions.values() {
            session.stop.notify_one();
        }
    }
}

impl Node {
    pub fn start(
        identity: Arc<Identity>,
        name: &str,
        device: Device,
        known: KnownDevices,
        listener: TcpListener,
        times: Times,
    ) -> io::Result<(Node, mpsc::Receiver<Event>)> {
        let (events, inbox) = mpsc::channel(1024);
        let state = State {
            known,
            gate: Gate::default(),
            guard: Guard::default(),
            sessions: HashMap::new(),
            pairing: None,
            controller: None,
            controlling: None,
            is_waiting_for_reply: false,
            waiting: HashMap::new(),
            dialing: HashSet::new(),
            next_dial: HashMap::new(),
            mismatched: HashSet::new(),
            paused: HashSet::new(),
            cuts: HashMap::new(),
            readiness: Readiness::Off,
        };
        let shared = Arc::new(Shared {
            device,
            times,
            id: identity.id.clone(),
            name: crate::hello::clean_name(name),
            transport: Transport::new(identity)?,
            events,
            state: Mutex::new(state),
        });
        let tasks = vec![tokio::spawn(shared.clone().listen(listener)), tokio::spawn(shared.clone().keep_dialing())];
        Ok((Node { shared, tasks }, inbox))
    }

    pub fn id(&self) -> &str {
        &self.shared.id
    }

    pub fn is_connected(&self, id: &str) -> bool {
        self.shared.state().sessions.contains_key(id)
    }

    pub fn rights(&self, id: &str) -> Rights {
        self.shared.rights_of(id)
    }

    pub fn known(&self) -> Vec<Known> {
        self.shared.state().known.all().to_vec()
    }

    pub fn is_controlling(&self, id: &str) -> bool {
        self.shared.is_controlling(id)
    }

    pub fn is_paused(&self, id: &str) -> bool {
        self.shared.state().paused.contains(id)
    }

    pub fn is_mismatched(&self, id: &str) -> bool {
        self.shared.state().mismatched.contains(id)
    }

    pub fn is_saved(&self) -> bool {
        self.shared.state().known.is_saved()
    }

    pub fn cut(&self, id: &str) {
        self.shared.state().cut(id);
    }

    pub fn cut_all(&self) {
        self.shared.state().cut_all();
    }

    pub fn pause(&self, id: &str, is_paused: bool) {
        let mut state = self.shared.state();
        if is_paused {
            state.cut(id);
            state.paused.insert(id.to_owned());
            let is_controlling = state.controlling.as_deref() == Some(id);
            if let Some(session) = state.sessions.get(id) {
                if is_controlling {
                    session.sender.send_now(&Message::new(Kind::Leave, []));
                }
                session.stop.notify_one();
            }
        } else {
            state.paused.remove(id);
            state.next_dial.remove(id);
        }
    }

    pub fn takes_clipboard(&self, id: &str) -> bool {
        self.shared.session(id).is_ok_and(|session| session.told.lock().unwrap().takes_clipboard)
    }

    pub fn is_quiet(&self, id: &str) -> bool {
        self.shared.session(id).is_ok_and(|session| session.is_quiet())
    }

    pub fn load(&self) -> Arc<Load> {
        self.shared.state().guard.load()
    }

    pub fn trust_wait(&self) -> Duration {
        self.shared.state().guard.wait(Instant::now())
    }

    pub async fn set_readiness(&self, readiness: Readiness) -> io::Result<()> {
        let sessions: Vec<_> = {
            let mut state = self.shared.state();
            if std::mem::replace(&mut state.readiness, readiness) == readiness {
                return Ok(());
            }
            if readiness != Readiness::Ready {
                state.cut_all();
            }
            state.sessions.values().cloned().collect()
        };
        if readiness != Readiness::Ready {
            self.take_back().await?;
        }
        for session in sessions {
            self.shared.tell_rights(&session).await?;
        }
        Ok(())
    }

    pub async fn place(&self, id: &str, edge: u8) -> io::Result<()> {
        let session = self.shared.session(id)?;
        if edge > 3 || session.device != Device::Pc || self.shared.device != Device::Pc {
            return Ok(());
        }
        session.sender.send(&Message::new(Kind::Place, [edge])).await
    }

    pub fn is_known(&self, id: &str) -> bool {
        self.shared.state().known.find(id).is_some()
    }

    pub fn open_pairing(&self, is_open: bool) -> bool {
        let mut state = self.shared.state();
        if is_open && !state.guard.allows_trust(Instant::now()) {
            return false;
        }
        state.gate.is_open = is_open;
        true
    }

    pub async fn pair(&self, address: &str, expected: Option<&str>) -> PairingResult {
        let shared = &self.shared;
        let (confirm, confirmed) = mpsc::channel(1);
        let (cancel, gives_way) = (Arc::new(Notify::new()), Arc::new(Notify::new()));
        {
            let mut state = shared.state();
            if !state.guard.allows_trust(Instant::now()) || !state.gate.start() {
                return PairingResult::Busy;
            }
            state.pairing = Some(Pairing { is_own: true, peer: expected.map(str::to_owned), confirm, cancel: cancel.clone(), gives_way: gives_way.clone() });
        }
        let work = async {
            let mut channel = timeout(shared.times.hello, shared.transport.connect(address, expected)).await??;
            if let Some(pairing) = &mut shared.state().pairing {
                pairing.peer = Some(channel.peer.clone());
            }
            let hello = shared.introduce(&mut channel, Purpose::Pair, "").await?;
            shared.exchange(channel, hello, confirmed, Some(address.to_owned()), &mut false).await
        };
        let result = tokio::select! {
            result = work => result.unwrap_or_else(PairingResult::from),
            _ = cancel.notified() => PairingResult::Cancelled,
            _ = gives_way.notified() => PairingResult::Crossed,
        };
        let mut state = shared.state();
        state.pairing = None;
        state.gate.end();
        result
    }

    pub fn confirm(&self, digits: &str) -> bool {
        let state = self.shared.state();
        state.guard.allows_trust(Instant::now()) && state.pairing.as_ref().is_some_and(|pairing| pairing.confirm.try_send(digits.to_owned()).is_ok())
    }

    pub fn cancel_pairing(&self) {
        if let Some(pairing) = &self.shared.state().pairing {
            pairing.cancel.notify_one();
        }
    }

    pub async fn allow(&self, id: &str, rights: Rights) -> io::Result<bool> {
        let Some(change) = self.shared.change(id, |own| *own = rights) else { return Ok(false) };
        self.shared.tell_change(change).await?;
        Ok(true)
    }

    pub fn set_right(&self, id: &str, right: Right, is_on: bool) -> Option<Change> {
        self.shared.change(id, |own| own.set(right, is_on))
    }

    pub async fn tell_change(&self, change: Change) -> io::Result<()> {
        self.shared.tell_change(change).await
    }

    pub fn forget(&self, id: &str) -> io::Result<()> {
        let mut state = self.shared.state();
        state.cut(id);
        if let Some(session) = state.sessions.get(id) {
            session.stop.notify_one();
        }
        state.known.forget(id)
    }

    pub async fn enter(&self, id: &str, enter: Enter) -> io::Result<bool> {
        let shared = &self.shared;
        let (reply, answered) = oneshot::channel();
        let session = {
            let mut state = shared.state();
            let session = state.sessions.get(id).cloned().ok_or(io::ErrorKind::NotConnected)?;
            if state.controlling.is_some() || state.controller.is_some() || session.is_quiet() {
                return Ok(false);
            }
            let mut told = session.told.lock().unwrap();
            if session.device != shared.device && told.readiness != Some(Readiness::Ready) {
                return Ok(false);
            }
            told.reply = Some(reply);
            drop(told);
            state.controlling = Some(id.to_owned());
            state.is_waiting_for_reply = true;
            session
        };
        session.shorten(true);
        session.sender.send(&enter.message()).await?;
        session.sender.send(&Message::new(Kind::Alive, [])).await?;
        let is_accepted = matches!(timeout(shared.times.enter_reply, answered).await, Ok(Ok(true)));
        shared.state().is_waiting_for_reply = false;
        if !is_accepted {
            session.told.lock().unwrap().reply = None;
            if shared.stop_controlling(id) {
                session.shorten(false);
                session.sender.send(&Message::new(Kind::Leave, [])).await?;
            }
        }
        Ok(is_accepted)
    }

    pub async fn input(&self, id: &str, message: &Message) -> io::Result<bool> {
        if !matches!(message.kind, Kind::Report | Kind::Write) || !self.shared.is_controlling(id) {
            return Ok(false);
        }
        self.shared.session(id)?.sender.send(message).await?;
        Ok(true)
    }

    pub async fn answer(&self, id: &str, message: &Message) -> io::Result<bool> {
        if !matches!(message.kind, Kind::Edge | Kind::Blocked) || self.shared.state().controller.as_deref() != Some(id) {
            return Ok(false);
        }
        self.shared.session(id)?.sender.send(message).await?;
        Ok(true)
    }

    pub async fn leave(&self, id: &str) -> io::Result<()> {
        if self.shared.stop_controlling(id) {
            let session = self.shared.session(id)?;
            session.shorten(false);
            session.sender.send(&Message::new(Kind::Leave, [])).await?;
        }
        Ok(())
    }

    pub async fn take_back(&self) -> io::Result<()> {
        let Some(id) = self.shared.state().controller.clone() else { return Ok(()) };
        if self.shared.release(&id, true).await {
            let session = self.shared.session(&id)?;
            session.shorten(false);
            session.sender.send(&Message::new(Kind::TakeBack, [])).await?;
        }
        Ok(())
    }

    pub async fn send_clipboard(&self, id: &str, text: &str) -> io::Result<bool> {
        let message = Message::new(Kind::Text, text);
        if !is_clipboard(Kind::Text, &message.content) || !self.shared.rights_of(id).gets_clipboard {
            return Ok(false);
        }
        let session = self.shared.session(id)?;
        let data = {
            let told = session.told.lock().unwrap();
            if session.device != self.shared.device && !told.takes_clipboard {
                return Ok(false);
            }
            told.data.clone()
        };
        let Some(data) = data else { return Ok(false) };
        data.send(&message).await?;
        Ok(true)
    }
}

impl Shared {
    fn state(&self) -> MutexGuard<'_, State> {
        self.state.lock().unwrap()
    }

    fn session(&self, id: &str) -> io::Result<Arc<Session>> {
        self.state().sessions.get(id).cloned().ok_or(io::ErrorKind::NotConnected.into())
    }

    pub async fn tell(&self, event: Event) {
        let _ = self.events.send(event).await;
    }

    pub fn rights_of(&self, id: &str) -> Rights {
        self.state().known.find(id).map(|known| known.rights).unwrap_or_default()
    }

    pub fn is_controlling(&self, id: &str) -> bool {
        self.state().controlling.as_deref() == Some(id)
    }

    pub fn stop_controlling(&self, id: &str) -> bool {
        self.state().controlling.take_if(|target| target == id).is_some()
    }

    pub async fn release(&self, id: &str, is_cut: bool) -> bool {
        let ended = self.state().end_turn(id, is_cut);
        let is_released = ended.is_some();
        if let Some(event) = ended {
            self.tell(event).await;
        }
        is_released
    }

    fn change(&self, id: &str, edit: impl FnOnce(&mut Rights)) -> Option<Change> {
        let mut state = self.state();
        let old = state.known.find(id).map(|known| known.rights).unwrap_or_default();
        let mut rights = old;
        edit(&mut rights);
        if rights.has_more_than(old) && !state.guard.allows_trust(Instant::now()) {
            return None;
        }
        let mut ended = None;
        if !rights.controls {
            state.cut(id);
            ended = state.end_turn(id, true);
        }
        Some(Change { saved: state.known.allow(id, rights), ended, session: state.sessions.get(id).cloned() })
    }

    async fn tell_change(&self, change: Change) -> io::Result<()> {
        let is_ended = change.ended.is_some();
        if let Some(event) = change.ended {
            self.tell(event).await;
        }
        if let Some(session) = change.session {
            if is_ended {
                session.shorten(false);
                session.sender.send(&Message::new(Kind::TakeBack, [])).await?;
            }
            self.tell_rights(&session).await?;
        }
        change.saved
    }

    pub fn enter_asked(&self, session: &Session) -> Option<Turn> {
        let turn = {
            let mut state = self.state();
            let may =
                self.device == Device::Pc && state.readiness == Readiness::Ready && state.known.find(&session.id).is_some_and(|known| known.rights.controls);
            let is_free = state.controller.as_ref().is_none_or(|controller| *controller == session.id);
            let gives_way = state
                .controlling
                .as_ref()
                .is_none_or(|target| session.device == Device::Pc && *target == session.id && state.is_waiting_for_reply && self.id > session.id);
            if may && is_free && gives_way {
                state.controlling = None;
                state.controller = Some(session.id.clone());
                state.guard.control(true, Instant::now());
            }
            (may && is_free && gives_way).then(|| state.cuts.entry(session.id.clone()).or_default().turn())
        };
        if turn.is_some() {
            session.reply(false);
            session.shorten(true);
        }
        turn
    }

    pub async fn input(&self, session: &Session, message: Message) -> io::Result<()> {
        let is_too_much = session.told.lock().unwrap().inputs.is_too_much(Instant::now());
        if is_too_much && self.rights_of(&session.id).controls {
            self.tell(Event::Flood { id: session.id.clone() }).await;
            if let Some(change) = self.change(&session.id, |own| own.controls = false) {
                self.tell_change(change).await?;
            }
        }
        let is_controller = self.state().controller.as_deref() == Some(&session.id);
        if is_controller {
            self.tell(Event::Input { id: session.id.clone(), message }).await;
        }
        Ok(())
    }

    pub async fn greet(&self, session: &Session) -> io::Result<()> {
        if session.version >= 2 {
            session.sender.send(&Message::flag(Kind::FilesOn, false)).await?;
        }
        if session.version >= 3 {
            session.sender.send(&Message::json(Kind::ManageState, serde_json::json!({ "allowed": false }))).await?;
        }
        self.tell_rights(session).await
    }

    async fn tell_rights(&self, session: &Session) -> io::Result<()> {
        if session.version < 4 || session.device == self.device {
            return Ok(());
        }
        let _telling = session.telling.lock().await;
        let rights = self.rights_of(&session.id);
        let readiness = if rights.controls && self.device == Device::Pc { self.state().readiness } else { Readiness::Off };
        session.sender.send(&ControlState { readiness, typing: readiness == Readiness::Ready }.message()).await?;
        session.sender.send(&Message::flag(Kind::ClipboardOn, rights.sends_clipboard)).await
    }

    pub async fn ended(&self, session: &Arc<Session>, end: EndReason, reason: String) {
        let is_current = {
            let mut state = self.state();
            let is_current = state.sessions.get(&session.id).is_some_and(|current| Arc::ptr_eq(current, session));
            if is_current {
                state.sessions.remove(&session.id);
            }
            is_current
        };
        if !is_current {
            return;
        }
        self.release(&session.id, true).await;
        if self.stop_controlling(&session.id) {
            self.tell(Event::TakenBack { id: session.id.clone() }).await;
        }
        self.tell(Event::Disconnected { id: session.id.clone(), end, reason }).await;
    }

    fn hello(&self, purpose: Purpose, session: &str) -> Message {
        Hello { version: VERSION, name: self.name.clone(), purpose, session: session.into(), device: self.device }.message()
    }

    async fn introduce(&self, channel: &mut Channel, purpose: Purpose, session: &str) -> io::Result<Hello> {
        channel.sender.send(&self.hello(purpose, session)).await?;
        let hello = timeout(self.times.hello, channel.receiver.next(Connection::Hello)).await??;
        let hello = Hello::read(&hello.content)?;
        if hello.purpose != purpose || hello.session != session {
            return Err(Broken("the answer belongs to another connection").into());
        }
        Ok(hello)
    }

    async fn listen(self: Arc<Self>, listener: TcpListener) {
        loop {
            let Ok((tcp, remote)) = listener.accept().await else {
                tokio::time::sleep(DIAL_TICK).await;
                continue;
            };
            if is_near(remote.ip()) && self.enter_waiting(remote) {
                tokio::spawn(self.clone().serve(tcp, remote));
            }
        }
    }

    fn enter_waiting(&self, remote: SocketAddr) -> bool {
        let mut state = self.state();
        let here = state.waiting.get(&remote.ip()).copied().unwrap_or(0);
        let is_free = here < MAX_WAITING_PER_ADDRESS && state.waiting.values().sum::<usize>() < MAX_WAITING;
        if is_free {
            state.waiting.insert(remote.ip(), here + 1);
        }
        is_free
    }

    fn leave_waiting(&self, remote: SocketAddr) {
        let mut state = self.state();
        if let Some(count) = state.waiting.get_mut(&remote.ip()) {
            *count -= 1;
            if *count == 0 {
                state.waiting.remove(&remote.ip());
            }
        }
    }

    async fn serve(self: Arc<Self>, tcp: tokio::net::TcpStream, remote: SocketAddr) {
        let opened = timeout(self.times.hello, async {
            let mut channel = self.transport.accept(tcp).await?;
            let hello = Hello::read(&channel.receiver.next(Connection::Hello).await?.content)?;
            io::Result::Ok((channel, hello))
        })
        .await;
        self.leave_waiting(remote);
        let Ok(Ok((channel, hello))) = opened else { return };
        match hello.purpose {
            Purpose::Pair => self.accept_pairing(channel, hello).await,
            Purpose::Session => self.accept_session(channel, hello).await,
            Purpose::Data => self.accept_data(channel, hello).await,
            Purpose::Files => {}
        }
    }

    async fn give_way(&self, peer: &str) {
        let cancel = {
            let state = self.state();
            let crossing = state.pairing.as_ref().filter(|own| own.is_own && own.peer.as_deref() == Some(peer) && *self.id > *peer);
            if !state.gate.is_open { None } else { crossing.map(|own| own.gives_way.clone()) }
        };
        let Some(cancel) = cancel else { return };
        cancel.notify_one();
        let ended = async {
            while self.state().pairing.is_some() {
                tokio::time::sleep(Duration::from_millis(10)).await;
            }
        };
        let _ = timeout(CROSSING_WAIT, ended).await;
    }

    async fn accept_pairing(&self, channel: Channel, hello: Hello) {
        self.give_way(&channel.peer).await;
        let (confirm, confirmed) = mpsc::channel(1);
        let (cancel, gives_way) = (Arc::new(Notify::new()), Arc::new(Notify::new()));
        {
            let mut state = self.state();
            if !state.gate.accept(Instant::now()) {
                return;
            }
            state.pairing = Some(Pairing { is_own: false, peer: Some(channel.peer.clone()), confirm, cancel: cancel.clone(), gives_way: gives_way.clone() });
        }
        let mut has_hash = false;
        let work = async {
            channel.sender.send(&self.hello(Purpose::Pair, "")).await?;
            self.exchange(channel, hello, confirmed, None, &mut has_hash).await
        };
        let result = tokio::select! {
            result = work => result.unwrap_or_else(PairingResult::from),
            _ = cancel.notified() => PairingResult::Cancelled,
            _ = gives_way.notified() => PairingResult::Crossed,
        };
        {
            let mut state = self.state();
            state.pairing = None;
            if has_hash {
                state.gate.count(result == PairingResult::Paired, Instant::now());
            }
            state.gate.end();
        }
        if has_hash {
            self.tell(Event::PairingEnded(result)).await;
        }
    }

    async fn exchange(
        &self,
        mut channel: Channel,
        hello: Hello,
        mut confirmed: mpsc::Receiver<String>,
        address: Option<String>,
        has_hash: &mut bool,
    ) -> io::Result<PairingResult> {
        let work = async {
            let mut exchange = Exchange::new(&self.id, &channel.peer)?;
            channel.sender.send(&exchange.start()).await?;
            let hash = timeout(self.times.hash, channel.receiver.next(Connection::Pair)).await??;
            let number = exchange.receive(&hash)?;
            *has_hash = true;
            if let Some(number) = number {
                channel.sender.send(&number).await?;
            }
            exchange.receive(&channel.receiver.next(Connection::Pair).await?)?;
            let digits = exchange.digits().unwrap_or_default().to_owned();
            let name = if hello.name.is_empty() { channel.peer.clone() } else { hello.name.clone() };
            self.tell(Event::Digits { name: name.clone(), digits }).await;
            while !exchange.is_complete() {
                tokio::select! {
                    message = channel.receiver.next(Connection::Pair) => { exchange.receive(&message?)?; }
                    Some(seen) = confirmed.recv() => {
                        if let Some(confirm) = exchange.confirm(&seen) {
                            channel.sender.send(&confirm).await?;
                        }
                    }
                }
            }
            let session = {
                let mut state = self.state();
                state.known.paired(&channel.peer, &name, hello.device, address)?;
                state.next_dial.remove(&channel.peer);
                state.mismatched.remove(&channel.peer);
                state.sessions.get(&channel.peer).cloned()
            };
            if let Some(session) = session {
                let _ = self.tell_rights(&session).await;
            }
            Ok(PairingResult::Paired)
        };
        timeout(self.times.pairing, work).await?
    }

    fn is_opened_by_lower(&self, is_own: bool, peer: &str) -> bool {
        is_own == (*self.id < *peer)
    }

    fn keep(&self, session: &Arc<Session>) -> bool {
        let mut state = self.state();
        if state.known.find(&session.id).is_none() || state.paused.contains(&session.id) {
            return false;
        }
        if let Some(old) = state.sessions.get(&session.id) {
            if self.is_opened_by_lower(old.is_own, &old.id) && !self.is_opened_by_lower(session.is_own, &session.id) {
                return false;
            }
            old.stop.notify_one();
        }
        state.sessions.insert(session.id.clone(), session.clone());
        state.mismatched.remove(&session.id);
        drop(state);
        let ended = self.state().end_turn(&session.id, true);
        if let Some(event) = ended {
            let _ = self.events.try_send(event);
        }
        if self.stop_controlling(&session.id) {
            let _ = self.events.try_send(Event::TakenBack { id: session.id.clone() });
        }
        true
    }

    fn session_with(&self, channel: &Channel, hello: &Hello, is_own: bool) -> (Arc<Session>, mpsc::Receiver<Channel>) {
        let (attach, attached) = mpsc::channel(1);
        let session = Session {
            id: channel.peer.clone(),
            name: if hello.name.is_empty() { channel.peer.clone() } else { hello.name.clone() },
            device: hello.device,
            version: hello.version.min(VERSION),
            token: hello.session.clone(),
            is_own,
            sender: channel.sender.clone(),
            attach,
            stop: Notify::new(),
            changed: Notify::new(),
            told: Mutex::new(Told::default()),
            telling: tokio::sync::Mutex::default(),
        };
        (Arc::new(session), attached)
    }

    async fn begin(
        self: Arc<Self>,
        session: Arc<Session>,
        channel: Channel,
        data: Option<Channel>,
        attached: mpsc::Receiver<Channel>,
        address: Option<String>,
    ) {
        let _ = self.state().known.met(&session.id, &session.name, session.device, address);
        if let Some(data) = &data {
            session.told.lock().unwrap().data = Some(data.sender.clone());
        }
        self.tell(Event::Connected { id: session.id.clone(), name: session.name.clone(), device: session.device }).await;
        session.run(self.clone(), channel.receiver, data.map(|data| data.receiver), attached).await;
    }

    async fn accept_session(self: Arc<Self>, channel: Channel, hello: Hello) {
        let (session, attached) = self.session_with(&channel, &hello, false);
        if !self.keep(&session) {
            return;
        }
        if channel.sender.send(&self.hello(Purpose::Session, &hello.session)).await.is_err() {
            self.ended(&session, EndReason::Network, "the greeting was not sent".into()).await;
            return;
        }
        self.begin(session, channel, None, attached, None).await;
    }

    async fn accept_data(&self, channel: Channel, hello: Hello) {
        let Ok(session) = self.session(&channel.peer) else { return };
        if session.is_own || session.token != hello.session || session.told.lock().unwrap().data.is_some() {
            return;
        }
        if channel.sender.send(&self.hello(Purpose::Data, &hello.session)).await.is_ok() {
            let _ = session.attach.try_send(channel);
            session.changed.notify_one();
        }
    }

    async fn keep_dialing(self: Arc<Self>) {
        loop {
            for (id, address) in self.due() {
                tokio::spawn(self.clone().dial(id, address));
            }
            tokio::time::sleep(DIAL_TICK).await;
        }
    }

    fn due(&self) -> Vec<(String, String)> {
        let now = Instant::now();
        let mut state = self.state();
        let targets: Vec<_> = state.known.all().iter().filter_map(|known| Some((known.id.clone(), known.address.clone()?))).collect();
        targets
            .into_iter()
            .filter(|(id, _)| {
                if state.sessions.contains_key(id) || state.paused.contains(id) {
                    state.next_dial.remove(id);
                    return false;
                }
                let first = if self.id < *id { now } else { now + self.times.second_dial };
                let at = *state.next_dial.entry(id.clone()).or_insert(first);
                if now < at || !state.dialing.insert(id.clone()) {
                    return false;
                }
                state.next_dial.insert(id.clone(), now + self.times.retry);
                true
            })
            .collect()
    }

    async fn dial(self: Arc<Self>, id: String, address: String) {
        let opened = timeout(self.times.hello, self.open_session(&id, &address)).await;
        self.state().dialing.remove(&id);
        match opened {
            Ok(Ok((session, channel, data, attached))) => self.begin(session, channel, Some(data), attached, Some(address)).await,
            Ok(Err(error)) if is_wrong_certificate(&error) => {
                let is_new = self.state().mismatched.insert(id.clone());
                if is_new {
                    self.tell(Event::WrongCertificate { id }).await;
                }
            }
            _ => {}
        }
    }

    async fn open_session(&self, id: &str, address: &str) -> io::Result<(Arc<Session>, Channel, Channel, mpsc::Receiver<Channel>)> {
        let mut channel = self.transport.connect(address, Some(id)).await?;
        let token = hex(&random::<16>());
        let hello = self.introduce(&mut channel, Purpose::Session, &token).await?;
        let (session, attached) = self.session_with(&channel, &hello, true);
        if !self.keep(&session) {
            return Err(io::ErrorKind::AlreadyExists.into());
        }
        let data = async {
            let mut data = self.transport.connect(address, Some(id)).await?;
            self.introduce(&mut data, Purpose::Data, &token).await?;
            io::Result::Ok(data)
        };
        let waiting = Unkept { shared: self, session: Some(session.clone()) };
        let data = data.await?;
        waiting.keep();
        Ok((session, channel, data, attached))
    }
}

struct Unkept<'a> {
    shared: &'a Shared,
    session: Option<Arc<Session>>,
}

impl Unkept<'_> {
    fn keep(mut self) {
        self.session = None;
    }
}

impl Drop for Unkept<'_> {
    fn drop(&mut self) {
        if let Some(session) = &self.session {
            let mut state = self.shared.state();
            if state.sessions.get(&session.id).is_some_and(|current| Arc::ptr_eq(current, session)) {
                state.sessions.remove(&session.id);
            }
        }
    }
}

fn is_wrong_certificate(error: &io::Error) -> bool {
    let inner = error.get_ref().and_then(|inner| inner.downcast_ref::<rustls::Error>());
    matches!(inner, Some(rustls::Error::InvalidCertificate(rustls::CertificateError::ApplicationVerificationFailure)))
}

pub fn is_near(address: IpAddr) -> bool {
    match address {
        IpAddr::V4(address) => {
            let [a, b, ..] = address.octets();
            address.is_loopback() || address.is_private() || address.is_link_local() || a == 100 && (64..128).contains(&b)
        }
        IpAddr::V6(address) => match address.to_ipv4_mapped() {
            Some(address) => is_near(address.into()),
            None => address.is_loopback() || address.is_unique_local() || address.is_unicast_link_local(),
        },
    }
}
