use lazy_link::guard::Guard;
use lazy_link::hello::{Device, Hello, Purpose};
use lazy_link::identity::Identity;
use lazy_link::known::{KnownDevices, Rights};
use lazy_link::message::{Connection, Enter, Kind, Message, Readiness};
use lazy_link::node::{Event, Node, PairingResult};
use lazy_link::pairing::{Exchange, Gate, sha256};
use lazy_link::times::Times;
use lazy_link::tls::{Channel, Transport};
use std::path::PathBuf;
use std::sync::Arc;
use std::sync::atomic::{AtomicU32, Ordering};
use std::time::{Duration, Instant};
use tokio::io::AsyncReadExt;
use tokio::net::{TcpListener, TcpStream};
use tokio::sync::mpsc::Receiver;
use tokio::time::timeout;

const LIMIT: Duration = Duration::from_secs(5);
const TOKEN: &str = "00112233445566778899aabbccddeeff";

struct Peer {
    node: Node,
    events: Receiver<Event>,
    address: String,
    identity: Arc<Identity>,
    path: PathBuf,
}

fn times() -> Times {
    Times {
        hello: Duration::from_millis(1500),
        hash: Duration::from_millis(300),
        second_dial: Duration::from_millis(300),
        retry: Duration::from_millis(300),
        ..Times::default()
    }
}

fn new_path() -> PathBuf {
    static NEXT: AtomicU32 = AtomicU32::new(0);
    let folder = std::env::temp_dir().join(format!("lazy-link-{}-{}", std::process::id(), NEXT.fetch_add(1, Ordering::Relaxed)));
    std::fs::create_dir_all(&folder).unwrap();
    folder.join("known.json")
}

async fn start(name: &str, device: Device, identity: Arc<Identity>, path: PathBuf, address: &str, times: Times) -> Peer {
    let listener = TcpListener::bind(address).await.unwrap();
    let address = listener.local_addr().unwrap().to_string();
    let (node, events) = Node::start(identity.clone(), name, device, KnownDevices::open(&path).unwrap(), listener, times).unwrap();
    node.set_readiness(Readiness::Ready).await.unwrap();
    Peer { node, events, address, identity, path }
}

async fn peer(name: &str, device: Device) -> Peer {
    start(name, device, Arc::new(Identity::create().unwrap()), new_path(), "127.0.0.1:0", times()).await
}

impl Peer {
    async fn event<T>(&mut self, mut pick: impl FnMut(Event) -> Option<T>) -> T {
        timeout(LIMIT, async {
            loop {
                if let Some(found) = pick(self.events.recv().await.expect("the node runs")) {
                    return found;
                }
            }
        })
        .await
        .expect("the event comes in time")
    }

    async fn event_within(&mut self, limit: Duration, wanted: impl Fn(&Event) -> bool) -> bool {
        timeout(limit, async { while !wanted(&self.events.recv().await.expect("the node runs")) {} }).await.is_ok()
    }

    async fn digits(&mut self) -> String {
        self.event(|event| if let Event::Digits { digits, .. } = event { Some(digits) } else { None }).await
    }

    async fn connected(&mut self) {
        self.event(|event| matches!(event, Event::Connected { .. }).then_some(())).await
    }
}

async fn pair(a: &mut Peer, b: &mut Peer) {
    assert!(b.node.open_pairing(true));
    let address = b.address.clone();
    let id = b.node.id().to_owned();
    let Peer { node, events, .. } = a;
    let asked = node.pair(&address, Some(&id));
    let confirmed = async {
        let shown = loop {
            if let Event::Digits { digits, .. } = events.recv().await.unwrap() {
                break digits;
            }
        };
        assert_eq!(shown, b.digits().await);
        assert!(node.confirm(&shown));
        assert!(b.node.confirm(&shown));
    };
    let (result, ()) = timeout(LIMIT, async { tokio::join!(asked, confirmed) }).await.unwrap();
    assert_eq!(result, PairingResult::Paired);
    let ended = b.event(|event| if let Event::PairingEnded(result) = event { Some(result) } else { None }).await;
    assert_eq!(ended, PairingResult::Paired);
    b.node.open_pairing(false);
}

async fn pair_and_connect(a: &mut Peer, b: &mut Peer) {
    pair(a, b).await;
    a.connected().await;
    b.connected().await;
}

async fn stranger() -> Transport {
    Transport::new(Arc::new(Identity::create().unwrap())).unwrap()
}

fn hello(purpose: Purpose, session: &str) -> Message {
    Hello { version: 4, name: "Stranger".into(), purpose, session: session.into(), device: Device::Pc }.message()
}

async fn closes(channel: &mut Channel, connection: Connection) -> bool {
    timeout(LIMIT, async { while channel.receiver.next(connection).await.is_ok() {} }).await.is_ok()
}

const ALL: Rights = Rights { controls: true, gets_clipboard: true, sends_clipboard: true };
const AT_EDGE: Enter = Enter { edge: Some(0), fraction: 0.25 };

fn move_right() -> Message {
    Message::new(Kind::Report, [2, 0, 5, 0, 0, 0, 0, 0])
}

#[tokio::test(flavor = "multi_thread")]
async fn two_devices_pair_and_connect_without_rights() {
    let (mut mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    pair_and_connect(&mut mac, &mut ubuntu).await;
    assert_eq!(mac.node.rights(ubuntu.node.id()), Rights::default());
    assert_eq!(ubuntu.node.rights(mac.node.id()), Rights::default());
    assert!(!mac.node.enter(ubuntu.node.id(), AT_EDGE).await.unwrap());
    assert!(!mac.node.send_clipboard(ubuntu.node.id(), "secret").await.unwrap());
}

#[tokio::test(flavor = "multi_thread")]
async fn a_confirmation_counts_only_for_the_digits_that_were_seen() {
    let (mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    ubuntu.node.open_pairing(true);
    let address = ubuntu.address.clone();
    let asked = timeout(Duration::from_millis(800), mac.node.pair(&address, None));
    let checked = async {
        let shown = ubuntu.digits().await;
        let other = if shown == "000000" { "000001" } else { "000000" };
        ubuntu.node.confirm(other);
        mac.node.confirm(&shown);
    };
    let (result, ()) = tokio::join!(asked, checked);
    assert!(result.is_err());
    assert!(!ubuntu.node.is_known(mac.node.id()));
}

#[tokio::test(flavor = "multi_thread")]
async fn an_attacker_in_the_middle_makes_the_digits_differ() {
    let (mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    ubuntu.node.open_pairing(true);
    let middle = Arc::new(Identity::create().unwrap());
    let transport = Transport::new(middle.clone()).unwrap();
    let trap = TcpListener::bind("127.0.0.1:0").await.unwrap();
    let trap_address = trap.local_addr().unwrap().to_string();

    let attack = async {
        let mut to_mac = transport.accept(trap.accept().await.unwrap().0).await.unwrap();
        let mut to_ubuntu = transport.connect(&ubuntu.address, None).await.unwrap();
        to_mac.receiver.next(Connection::Hello).await.unwrap();
        to_ubuntu.sender.send(&hello(Purpose::Pair, "")).await.unwrap();
        to_ubuntu.receiver.next(Connection::Hello).await.unwrap();
        to_mac.sender.send(&hello(Purpose::Pair, "")).await.unwrap();
        let mut shown = Vec::new();
        for channel in [&mut to_mac, &mut to_ubuntu] {
            let mut exchange = Exchange::new(&middle.id, &channel.peer).unwrap();
            channel.sender.send(&exchange.start()).await.unwrap();
            let number = exchange.receive(&channel.receiver.next(Connection::Pair).await.unwrap()).unwrap().unwrap();
            channel.sender.send(&number).await.unwrap();
            exchange.receive(&channel.receiver.next(Connection::Pair).await.unwrap()).unwrap();
            shown.push(exchange.digits().unwrap().to_owned());
        }
        shown
    };
    let shown = tokio::select! {
        shown = timeout(LIMIT, attack) => shown.unwrap(),
        _ = mac.node.pair(&trap_address, None) => panic!("the pairing ended"),
    };
    assert_eq!(ubuntu.digits().await, shown[1]);
    assert_ne!(shown[0], shown[1]);
}

#[tokio::test(flavor = "multi_thread")]
async fn a_changed_number_a_repeated_hash_and_a_wrong_order_end_the_pairing() {
    for attack in 0..3 {
        let ubuntu = peer("Ubuntu", Device::Pc).await;
        ubuntu.node.open_pairing(true);
        let mut channel = stranger().await.connect(&ubuntu.address, None).await.unwrap();
        channel.sender.send(&hello(Purpose::Pair, "")).await.unwrap();
        channel.receiver.next(Connection::Hello).await.unwrap();
        let hash = channel.receiver.next(Connection::Pair).await.unwrap();
        let answer = match attack {
            0 => Message::new(Kind::PairHash, sha256(&[&[1; 32]])),
            1 => hash,
            _ => Message::new(Kind::PairConfirm, []),
        };
        channel.sender.send(&answer).await.unwrap();
        if attack == 0 {
            channel.receiver.next(Connection::Pair).await.unwrap();
            channel.sender.send(&Message::new(Kind::PairNumber, [2; 32])).await.unwrap();
        }
        assert!(closes(&mut channel, Connection::Pair).await, "attack {attack}");
        assert!(!ubuntu.node.is_known(&channel.peer));
    }
}

#[tokio::test(flavor = "multi_thread")]
async fn a_stranger_gets_no_session_and_no_pairing_while_it_is_closed() {
    let ubuntu = peer("Ubuntu", Device::Pc).await;
    for (purpose, token) in [(Purpose::Session, TOKEN), (Purpose::Data, TOKEN), (Purpose::Files, TOKEN), (Purpose::Pair, "")] {
        let mut channel = stranger().await.connect(&ubuntu.address, None).await.unwrap();
        channel.sender.send(&hello(purpose, token)).await.unwrap();
        let answer = timeout(LIMIT, channel.receiver.next(Connection::Hello)).await.unwrap();
        assert!(answer.is_err(), "{purpose:?}");
    }
}

#[tokio::test(flavor = "multi_thread")]
async fn a_false_device_at_the_known_address_learns_nothing() {
    let (mut mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    pair_and_connect(&mut mac, &mut ubuntu).await;
    let address = ubuntu.address.clone();
    drop(ubuntu);
    let listener = loop {
        match TcpListener::bind(&address).await {
            Ok(listener) => break listener,
            Err(_) => tokio::time::sleep(Duration::from_millis(20)).await,
        }
    };
    let impostor = stranger().await;
    let trap = async {
        let mut leaked = 0;
        while let Ok(Ok((tcp, _))) = timeout(Duration::from_millis(1500), listener.accept()).await {
            if let Ok(mut channel) = impostor.accept(tcp).await {
                leaked += channel.receiver.next(Connection::Hello).await.is_ok() as u32;
            }
        }
        leaked
    };
    let warned = mac.event(|event| matches!(event, Event::WrongCertificate { .. }).then_some(()));
    let (leaked, ()) = tokio::join!(timeout(LIMIT, trap), warned);
    assert!(mac.node.known().iter().all(|known| mac.node.is_mismatched(&known.id)));
    assert_eq!(leaked.unwrap_or(0), 0);
}

#[tokio::test(flavor = "multi_thread")]
async fn a_silent_pairing_frees_its_place() {
    let (mut mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    ubuntu.node.open_pairing(true);
    let mut silent = stranger().await.connect(&ubuntu.address, None).await.unwrap();
    silent.sender.send(&hello(Purpose::Pair, "")).await.unwrap();
    silent.receiver.next(Connection::Hello).await.unwrap();
    assert!(closes(&mut silent, Connection::Pair).await);
    pair(&mut mac, &mut ubuntu).await;
}

#[tokio::test(flavor = "multi_thread")]
async fn a_second_call_does_not_cancel_the_pairing_that_waits_for_an_answer() {
    let mut ubuntu = peer("Ubuntu", Device::Pc).await;
    ubuntu.node.open_pairing(true);
    let caller = loop {
        let identity = Identity::create().unwrap();
        if *identity.id < *ubuntu.node.id() {
            break Transport::new(Arc::new(identity)).unwrap();
        }
    };
    let mut first = caller.connect(&ubuntu.address, None).await.unwrap();
    first.sender.send(&hello(Purpose::Pair, "")).await.unwrap();
    first.receiver.next(Connection::Hello).await.unwrap();
    let mut exchange = Exchange::new(caller.id(), ubuntu.node.id()).unwrap();
    first.sender.send(&exchange.start()).await.unwrap();
    let number = exchange.receive(&first.receiver.next(Connection::Pair).await.unwrap()).unwrap().unwrap();
    first.sender.send(&number).await.unwrap();
    exchange.receive(&first.receiver.next(Connection::Pair).await.unwrap()).unwrap();
    let shown = ubuntu.digits().await;
    let mut second = caller.connect(&ubuntu.address, None).await.unwrap();
    second.sender.send(&hello(Purpose::Pair, "")).await.unwrap();
    assert!(closes(&mut second, Connection::Hello).await);
    assert!(ubuntu.node.confirm(&shown));
    let confirmed = timeout(LIMIT, first.receiver.next(Connection::Pair)).await.unwrap();
    assert_eq!(confirmed.unwrap().kind, Kind::PairConfirm);
}

#[tokio::test(flavor = "multi_thread")]
async fn silent_connections_of_one_address_are_limited() {
    let ubuntu = peer("Ubuntu", Device::Pc).await;
    let mut held = Vec::new();
    for _ in 0..4 {
        held.push(TcpStream::connect(&ubuntu.address).await.unwrap());
    }
    tokio::time::sleep(Duration::from_millis(100)).await;
    let mut fifth = TcpStream::connect(&ubuntu.address).await.unwrap();
    let closed = timeout(Duration::from_millis(500), fifth.read(&mut [0; 1])).await;
    assert!(matches!(closed, Ok(Ok(0) | Err(_))));
    tokio::time::sleep(times().hello).await;
    assert!(stranger().await.connect(&ubuntu.address, None).await.is_ok());
}

#[tokio::test(flavor = "multi_thread")]
async fn control_needs_the_right_and_ends_with_it() {
    let (mut mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    pair_and_connect(&mut mac, &mut ubuntu).await;
    let (mac_id, ubuntu_id) = (mac.node.id().to_owned(), ubuntu.node.id().to_owned());
    assert!(!mac.node.input(&ubuntu_id, &move_right()).await.unwrap());
    assert!(ubuntu.node.allow(&mac_id, ALL).await.unwrap());
    assert!(mac.node.enter(&ubuntu_id, AT_EDGE).await.unwrap());
    ubuntu
        .event(|event| {
            if let Event::Controlled { by: Some(enter), .. } = event {
                let _: () = assert_eq!(enter, AT_EDGE);
                Some(())
            } else {
                None
            }
        })
        .await;
    assert!(mac.node.input(&ubuntu_id, &move_right()).await.unwrap());
    ubuntu
        .event(|event| {
            if let Event::Input { message, .. } = event {
                let _: () = assert_eq!(message, move_right());
                Some(())
            } else {
                None
            }
        })
        .await;
    assert!(!ubuntu.node.enter(&mac_id, AT_EDGE).await.unwrap());

    assert!(!ubuntu.node.open_pairing(true));
    assert_eq!(ubuntu.node.pair("127.0.0.1:1", None).await, PairingResult::Busy);
    assert!(ubuntu.node.allow(&mac_id, Rights { gets_clipboard: false, ..ALL }).await.unwrap());
    assert!(!ubuntu.node.allow(&mac_id, ALL).await.unwrap());

    assert!(ubuntu.node.allow(&mac_id, Rights::default()).await.unwrap());
    mac.event(|event| matches!(event, Event::TakenBack { .. }).then_some(())).await;
    assert!(!mac.node.input(&ubuntu_id, &move_right()).await.unwrap());
    assert!(!mac.node.enter(&ubuntu_id, AT_EDGE).await.unwrap());
    assert!(!ubuntu.node.allow(&mac_id, ALL).await.unwrap());
}

#[tokio::test(flavor = "multi_thread")]
async fn a_phone_types_and_shares_its_clipboard() {
    let (mut phone, mut mac) = (peer("iPhone", Device::Phone).await, peer("Mac", Device::Pc).await);
    pair_and_connect(&mut phone, &mut mac).await;
    let (phone_id, mac_id) = (phone.node.id().to_owned(), mac.node.id().to_owned());
    let entry = Enter { edge: None, fraction: 0.0 };
    assert!(!phone.node.enter(&mac_id, entry).await.unwrap());
    assert!(mac.node.allow(&phone_id, ALL).await.unwrap());
    assert!(phone.node.allow(&mac_id, ALL).await.unwrap());
    tokio::time::sleep(Duration::from_millis(100)).await;
    assert!(!mac.node.enter(&phone_id, entry).await.unwrap());
    assert!(phone.node.enter(&mac_id, entry).await.unwrap());
    let text = Message::new(Kind::Write, "Tiếng Việt có dấu");
    assert!(phone.node.input(&mac_id, &text).await.unwrap());
    mac.event(|event| {
        if let Event::Input { message, .. } = event {
            let _: () = assert_eq!(message, text);
            Some(())
        } else {
            None
        }
    })
    .await;
    phone.node.leave(&mac_id).await.unwrap();
    mac.event(|event| matches!(event, Event::Controlled { by: None, .. }).then_some(())).await;
    assert!(phone.node.send_clipboard(&mac_id, "từ điện thoại").await.unwrap());
    mac.event(|event| {
        if let Event::Clipboard { message, .. } = event {
            let _: () = assert_eq!(message.content, "từ điện thoại".as_bytes());
            Some(())
        } else {
            None
        }
    })
    .await;
    assert!(mac.node.send_clipboard(&phone_id, "từ máy tính").await.unwrap());
    phone.event(|event| matches!(event, Event::Clipboard { .. }).then_some(())).await;
}

async fn raw_session(ubuntu: &mut Peer) -> (Channel, String) {
    let identity = Arc::new(Identity::create().unwrap());
    KnownDevices::open(&ubuntu.path).unwrap().paired(&identity.id, "Raw", Device::Pc, None).unwrap();
    let (own, path) = (ubuntu.identity.clone(), ubuntu.path.clone());
    *ubuntu = start("Ubuntu", Device::Pc, own, path, "127.0.0.1:0", times()).await;
    let mut channel = Transport::new(identity.clone()).unwrap().connect(&ubuntu.address, None).await.unwrap();
    channel.sender.send(&hello(Purpose::Session, TOKEN)).await.unwrap();
    channel.receiver.next(Connection::Hello).await.unwrap();
    ubuntu.connected().await;
    (channel, identity.id.clone())
}

#[tokio::test(flavor = "multi_thread")]
async fn a_controller_that_falls_silent_loses_control_within_a_second() {
    let mut ubuntu = peer("Ubuntu", Device::Pc).await;
    let (mut channel, id) = raw_session(&mut ubuntu).await;
    ubuntu.node.allow(&id, ALL).await.unwrap();
    channel.sender.send(&AT_EDGE.message()).await.unwrap();
    ubuntu.event(|event| matches!(event, Event::Controlled { by: Some(_), .. }).then_some(())).await;
    let since = Instant::now();
    ubuntu.event(|event| matches!(event, Event::Controlled { by: None, .. }).then_some(())).await;
    assert!((900..1300).contains(&since.elapsed().as_millis()), "{:?}", since.elapsed());
    timeout(LIMIT, async { while channel.receiver.next(Connection::Session).await.unwrap().kind != Kind::TakeBack {} }).await.unwrap();
    channel.sender.send(&move_right()).await.unwrap();
    assert!(!ubuntu.event_within(Duration::from_millis(300), |event| matches!(event, Event::Input { .. } | Event::Disconnected { .. })).await);
    assert!(ubuntu.node.is_connected(&id));
}

#[tokio::test(flavor = "multi_thread")]
async fn a_controlled_device_that_falls_silent_frees_the_mouse_within_a_second() {
    let mut mac = peer("Mac", Device::Pc).await;
    let (mut channel, id) = raw_session(&mut mac).await;
    channel.sender.send(&Message::new(Kind::Alive, [])).await.unwrap();
    let answering = async {
        while channel.receiver.next(Connection::Session).await.unwrap().kind != Kind::Enter {}
        channel.sender.send(&Message::flag(Kind::EnterReply, true)).await.unwrap();
        channel
    };
    let (is_accepted, _silent) = tokio::join!(mac.node.enter(&id, AT_EDGE), answering);
    assert!(is_accepted.unwrap());
    let since = Instant::now();
    mac.event(|event| matches!(event, Event::TakenBack { .. }).then_some(())).await;
    assert!((800..1300).contains(&since.elapsed().as_millis()), "{:?}", since.elapsed());
}

#[tokio::test(flavor = "multi_thread")]
async fn a_forbidden_message_of_a_paired_device_ends_the_session() {
    for message in [Message::new(Kind::Text, "x"), Message::new(Kind::PairConfirm, []), hello(Purpose::Session, TOKEN)] {
        let mut ubuntu = peer("Ubuntu", Device::Pc).await;
        let (mut channel, id) = raw_session(&mut ubuntu).await;
        channel.sender.send(&message).await.unwrap();
        assert!(closes(&mut channel, Connection::Session).await, "{message:?}");
        assert!(!ubuntu.node.is_connected(&id));
    }
}

#[tokio::test(flavor = "multi_thread")]
async fn input_without_control_is_ignored() {
    let mut ubuntu = peer("Ubuntu", Device::Pc).await;
    let (channel, id) = raw_session(&mut ubuntu).await;
    ubuntu.node.allow(&id, ALL).await.unwrap();
    channel.sender.send(&move_right()).await.unwrap();
    channel.sender.send(&AT_EDGE.message()).await.unwrap();
    channel.sender.send(&Message::new(Kind::Write, "x")).await.unwrap();
    channel.sender.send(&Message::new(Kind::Leave, [])).await.unwrap();
    channel.sender.send(&move_right()).await.unwrap();
    let mut seen = Vec::new();
    while let Ok(Some(event)) = timeout(Duration::from_millis(400), ubuntu.events.recv()).await {
        seen.push(match event {
            Event::Input { .. } => "input",
            Event::Controlled { by: Some(_), .. } => "controlled",
            Event::Controlled { by: None, .. } => "free",
            _ => "other",
        });
    }
    assert_eq!(seen, ["controlled", "free"]);
}

#[tokio::test(flavor = "multi_thread")]
async fn a_removed_device_is_cut_off() {
    let (mut mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    pair_and_connect(&mut mac, &mut ubuntu).await;
    ubuntu.node.forget(mac.node.id()).unwrap();
    mac.event(|event| matches!(event, Event::Disconnected { .. }).then_some(())).await;
    tokio::time::sleep(Duration::from_millis(1000)).await;
    assert!(!mac.node.is_connected(ubuntu.node.id()));
}

#[tokio::test(flavor = "multi_thread")]
async fn a_restart_reconnects_and_keeps_rights_but_a_new_pairing_drops_them() {
    let (mut mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    pair_and_connect(&mut mac, &mut ubuntu).await;
    let mac_id = mac.node.id().to_owned();
    ubuntu.node.allow(&mac_id, ALL).await.unwrap();
    let Peer { node, address, identity, path, .. } = ubuntu;
    drop(node);
    mac.event(|event| matches!(event, Event::Disconnected { .. }).then_some(())).await;
    tokio::time::sleep(Duration::from_millis(100)).await;
    let mut ubuntu = start("Ubuntu", Device::Pc, identity, path, &address, times()).await;
    mac.connected().await;
    ubuntu.connected().await;
    assert_eq!(ubuntu.node.rights(&mac_id), ALL);
    pair(&mut mac, &mut ubuntu).await;
    assert_eq!(ubuntu.node.rights(&mac_id), Rights::default());
}

#[tokio::test(flavor = "multi_thread")]
async fn both_users_can_choose_each_other() {
    let (mac, ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    mac.node.open_pairing(true);
    ubuntu.node.open_pairing(true);
    let (mac_id, ubuntu_id) = (mac.node.id().to_owned(), ubuntu.node.id().to_owned());
    let Peer { node: mac_node, address: mac_address, events: mut mac_events, .. } = mac;
    let Peer { node: ubuntu_node, address: ubuntu_address, events: mut ubuntu_events, .. } = ubuntu;
    let asked = async { tokio::join!(mac_node.pair(&ubuntu_address, Some(&ubuntu_id)), ubuntu_node.pair(&mac_address, Some(&mac_id))) };
    let confirm = async {
        loop {
            tokio::select! {
                Some(event) = mac_events.recv() => if let Event::Digits { digits, .. } = event { mac_node.confirm(&digits); },
                Some(event) = ubuntu_events.recv() => if let Event::Digits { digits, .. } = event { ubuntu_node.confirm(&digits); },
            }
        }
    };
    let both_know = async {
        while !(mac_node.is_known(&ubuntu_id) && ubuntu_node.is_known(&mac_id)) {
            tokio::time::sleep(Duration::from_millis(20)).await;
        }
    };
    let waiting = async { tokio::join!(asked, both_know) };
    let done = timeout(LIMIT, async {
        tokio::select! { ended = waiting => ended, _ = confirm => unreachable!() }
    })
    .await;
    assert!(done.is_ok());
}

#[test]
fn five_failed_pairings_lock_for_ten_minutes() {
    let mut gate = Gate::default();
    gate.is_open = true;
    let start = Instant::now();
    for _ in 0..5 {
        assert!(gate.accept(start));
        assert!(!gate.accept(start));
        gate.end();
        gate.count(false, start);
    }
    assert!(!gate.accept(start + Duration::from_secs(599)));
    assert!(gate.accept(start + Duration::from_secs(600)));
}

#[test]
fn trust_waits_a_minute_after_control() {
    let mut guard = Guard::default();
    let start = Instant::now();
    assert!(guard.allows_trust(start));
    guard.control(true, start);
    assert!(!guard.allows_trust(start + Duration::from_secs(3600)));
    guard.control(false, start);
    assert!(!guard.allows_trust(start + Duration::from_secs(59)));
    assert!(guard.allows_trust(start + Duration::from_secs(60)));
    guard.load().add();
    assert!(!guard.allows_trust(start + Duration::from_secs(3600)));
    guard.load().done(start + Duration::from_secs(3600));
    assert!(!guard.allows_trust(start + Duration::from_secs(3659)));
    assert!(guard.allows_trust(start + Duration::from_secs(3660)));
}

#[test]
fn a_damaged_file_is_kept_and_a_name_cannot_turn_its_direction() {
    let path = new_path();
    std::fs::write(&path, "[{\"id\":1}]").unwrap();
    assert!(KnownDevices::open(&path).unwrap().all().is_empty());
    assert!(path.with_extension("bad").exists());
    assert_eq!(lazy_link::hello::clean_name(" Mac\u{202e}gpj\u{7}\n "), "Macgpj");
    assert_eq!(lazy_link::hello::clean_name(&"👍".repeat(40)).encode_utf16().count(), 64);
}

#[tokio::test(flavor = "multi_thread")]
#[ignore = "takes a minute"]
async fn a_session_holds_for_as_many_rounds_as_in_an_hour() {
    let short = |time: Duration| time / 60;
    let real = Times::default();
    let fast = Times { alive: short(real.alive), silence: short(real.silence), ..times() };
    let mut mac = start("Mac", Device::Pc, Arc::new(Identity::create().unwrap()), new_path(), "127.0.0.1:0", fast).await;
    let mut ubuntu = start("Ubuntu", Device::Pc, Arc::new(Identity::create().unwrap()), new_path(), "127.0.0.1:0", fast).await;
    pair_and_connect(&mut mac, &mut ubuntu).await;
    let lost = mac.event_within(Duration::from_secs(60), |event| matches!(event, Event::Disconnected { .. })).await;
    assert!(!lost);
}

#[test]
fn only_addresses_of_the_own_networks_are_near() {
    for near in [
        "127.0.0.1",
        "192.168.1.11",
        "10.0.0.4",
        "172.20.0.1",
        "169.254.1.1",
        "100.64.0.1",
        "100.127.255.254",
        "::1",
        "fe80::1",
        "fd7a::1",
        "::ffff:192.168.1.2",
    ] {
        assert!(lazy_link::node::is_near(near.parse().unwrap()), "{near}");
    }
    for far in ["8.8.8.8", "100.128.0.1", "100.63.255.255", "172.32.0.1", "2001:db8::1", "::ffff:1.1.1.1"] {
        assert!(!lazy_link::node::is_near(far.parse().unwrap()), "{far}");
    }
}

#[tokio::test(flavor = "multi_thread")]
async fn a_paused_device_stays_away_until_its_user_wants_it() {
    let (mut mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    pair_and_connect(&mut mac, &mut ubuntu).await;
    let mac_id = mac.node.id().to_owned();
    ubuntu.node.pause(&mac_id, true);
    mac.event(|event| matches!(event, Event::Disconnected { .. }).then_some(())).await;
    tokio::time::sleep(Duration::from_millis(900)).await;
    assert!(!ubuntu.node.is_connected(&mac_id));
    ubuntu.node.pause(&mac_id, false);
    ubuntu.connected().await;
    mac.connected().await;
    mac.node.place(ubuntu.node.id(), 2).await.unwrap();
    ubuntu
        .event(|event| {
            if let Event::Place { edge, .. } = event {
                let _: () = assert_eq!(edge, 2);
                Some(())
            } else {
                None
            }
        })
        .await;
}

#[tokio::test(flavor = "multi_thread")]
async fn a_locked_computer_ends_control_and_accepts_none() {
    let (mut mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    pair_and_connect(&mut mac, &mut ubuntu).await;
    let (mac_id, ubuntu_id) = (mac.node.id().to_owned(), ubuntu.node.id().to_owned());
    let rights = Rights { controls: true, gets_clipboard: false, sends_clipboard: false };
    assert!(ubuntu.node.allow(&mac_id, rights).await.unwrap());
    let enter = Enter { edge: Some(2), fraction: 0.5 };
    assert!(mac.node.enter(&ubuntu_id, enter).await.unwrap());
    ubuntu.node.set_readiness(Readiness::Locked).await.unwrap();
    mac.event(|event| matches!(event, Event::TakenBack { .. }).then_some(())).await;
    assert!(!mac.node.enter(&ubuntu_id, enter).await.unwrap());
    ubuntu.node.set_readiness(Readiness::Ready).await.unwrap();
    assert!(mac.node.enter(&ubuntu_id, enter).await.unwrap());
}

#[tokio::test(flavor = "multi_thread")]
async fn a_peer_that_closes_after_a_silent_second_as_the_contract_says_is_dialed_again() {
    let contract = Arc::new(Identity::create().unwrap());
    let listener = TcpListener::bind("127.0.0.1:0").await.unwrap();
    let path = new_path();
    let mut known = KnownDevices::open(&path).unwrap();
    known.paired(&contract.id, "Original", Device::Pc, Some(listener.local_addr().unwrap().to_string())).unwrap();
    known.allow(&contract.id, ALL).unwrap();
    let mut own = start("Ubuntu", Device::Pc, Arc::new(Identity::create().unwrap()), path, "127.0.0.1:0", times()).await;
    let transport = Transport::new(contract).unwrap();
    for _ in 0..2 {
        let mut channels = Vec::new();
        for purpose in [Purpose::Session, Purpose::Data] {
            let (tcp, _) = timeout(LIMIT, listener.accept()).await.unwrap().unwrap();
            let mut channel = transport.accept(tcp).await.unwrap();
            let asked = Hello::read(&channel.receiver.next(Connection::Hello).await.unwrap().content).unwrap();
            assert_eq!(asked.purpose, purpose);
            channel.sender.send(&hello(purpose, &asked.session)).await.unwrap();
            channels.push(channel);
        }
        own.connected().await;
        channels[0].sender.send(&AT_EDGE.message()).await.unwrap();
        own.event(|event| matches!(event, Event::Controlled { by: Some(_), .. }).then_some(())).await;
        tokio::time::sleep(Duration::from_secs(1)).await;
        drop(channels);
        own.event(|event| matches!(event, Event::Controlled { by: None, .. }).then_some(())).await;
        own.event(|event| matches!(event, Event::Disconnected { .. }).then_some(())).await;
    }
}

#[tokio::test(flavor = "multi_thread")]
async fn more_than_two_thousand_inputs_in_a_second_take_the_right() {
    let (mut mac, mut ubuntu) = (peer("Mac", Device::Pc).await, peer("Ubuntu", Device::Pc).await);
    pair_and_connect(&mut mac, &mut ubuntu).await;
    let (mac_id, ubuntu_id) = (mac.node.id().to_owned(), ubuntu.node.id().to_owned());
    assert!(ubuntu.node.allow(&mac_id, ALL).await.unwrap());
    assert!(mac.node.enter(&ubuntu_id, AT_EDGE).await.unwrap());
    let turn = ubuntu.event(|event| if let Event::Controlled { by: Some(_), turn, .. } = event { Some(turn) } else { None }).await;
    assert!(!turn.is_cut());
    let (mut inputs, start) = (0, Instant::now());
    let sending = async {
        for _ in 0..2500 {
            if !mac.node.input(&ubuntu_id, &move_right()).await.unwrap() {
                break;
            }
        }
        start.elapsed()
    };
    let hearing = ubuntu.event(|event| {
        inputs += u32::from(matches!(event, Event::Input { .. }));
        matches!(event, Event::Controlled { by: None, .. }).then_some(())
    });
    let (taken, ()) = tokio::join!(sending, hearing);
    assert_eq!(inputs, 2000, "sent in {taken:?}");
    assert!(turn.is_cut());
    assert_eq!(ubuntu.node.rights(&mac_id), Rights { controls: false, ..ALL });
    assert!(ubuntu.node.is_connected(&mac_id) && !mac.node.enter(&ubuntu_id, AT_EDGE).await.unwrap());
}

#[tokio::test(flavor = "multi_thread")]
async fn a_computer_accepts_no_control_until_its_app_says_it_is_ready() {
    let identity = Arc::new(Identity::create().unwrap());
    let path = new_path();
    let listener = TcpListener::bind("127.0.0.1:0").await.unwrap();
    let address = listener.local_addr().unwrap().to_string();
    let (node, events) = Node::start(identity.clone(), "Ubuntu", Device::Pc, KnownDevices::open(&path).unwrap(), listener, times()).unwrap();
    let mut ubuntu = Peer { node, events, address, identity, path };
    let mut mac = peer("Mac", Device::Pc).await;
    pair_and_connect(&mut mac, &mut ubuntu).await;
    let ubuntu_id = ubuntu.node.id().to_owned();
    assert!(ubuntu.node.allow(mac.node.id(), ALL).await.unwrap());
    assert!(!mac.node.enter(&ubuntu_id, AT_EDGE).await.unwrap());
    ubuntu.node.set_readiness(Readiness::Ready).await.unwrap();
    assert!(mac.node.enter(&ubuntu_id, AT_EDGE).await.unwrap());
}

#[test]
fn known_devices_keep_their_order() {
    let path = new_path();
    let mut known = KnownDevices::open(&path).unwrap();
    let ids = ["a", "b", "c"].map(|digit| digit.repeat(64));
    let [first, second, third] = &ids;
    let order = |known: &KnownDevices| known.all().iter().map(|known| known.id.clone()).collect::<Vec<_>>();
    known.paired(first, "Mac", Device::Pc, None).unwrap();
    known.paired(second, "iPhone", Device::Phone, None).unwrap();
    known.allow(first, ALL).unwrap();
    assert_eq!(order(&known), ids[..2], "after a right is changed");
    known.met(first, "Mac mini", Device::Pc, Some("192.0.2.1:48610".into())).unwrap();
    assert_eq!(order(&known), ids[..2], "after it connects again");
    known.paired(first, "Mac", Device::Pc, None).unwrap();
    assert_eq!(order(&known), ids[..2], "after it is paired again");
    assert_eq!(known.find(first).unwrap().rights, Rights::default());
    known.paired(third, "Ubuntu", Device::Pc, None).unwrap();
    assert_eq!(order(&known), ids, "a new one comes last");
    assert_eq!(order(&KnownDevices::open(&path).unwrap()), ids, "after a restart");
    known.forget(first).unwrap();
    assert_eq!(order(&known), ids[1..], "after one is forgotten");
}
