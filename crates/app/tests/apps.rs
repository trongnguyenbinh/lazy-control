use lazy_app::*;
use std::cell::Cell;
use std::collections::HashSet;
use std::io::{Read, Write};
use std::net::{Shutdown, TcpListener, TcpStream};
use std::sync::atomic::{AtomicBool, Ordering::Relaxed};
use std::sync::{Arc, Mutex, mpsc};
use std::time::{Duration, Instant};

const LIMIT: Duration = Duration::from_secs(8);
const ALL: Rights = Rights { controls: true, gets_clipboard: true, sends_clipboard: true };
const C: u8 = 0x06;

#[derive(Default)]
struct Hands {
    is_captured: bool,
    down: HashSet<u8>,
    played: Vec<(Instant, Played)>,
    clipboard: Vec<String>,
    freed_at: Option<Instant>,
}

#[derive(Default)]
struct Fake(Mutex<Hands>);

impl Platform for Fake {
    fn changed(&self) {}

    fn capture(&self) {
        self.0.lock().unwrap().is_captured = true;
    }

    fn free(&self, _x: f64, _y: f64) {
        let mut hands = self.0.lock().unwrap();
        hands.is_captured = false;
        hands.freed_at = Some(Instant::now());
    }

    fn play(&self, played: Played, ticket: Arc<Ticket>) {
        if !ticket.starts() {
            return;
        }
        let mut hands = self.0.lock().unwrap();
        if let Played::Key { usage, down } = played {
            assert!(if down { hands.down.insert(usage) } else { hands.down.remove(&usage) }, "{usage:x} {down}");
        }
        hands.played.push((Instant::now(), played));
    }

    fn set_clipboard(&self, text: String) {
        self.0.lock().unwrap().clipboard.push(text);
    }
}

struct Machine {
    folder: std::path::PathBuf,
    app: Arc<Engine>,
    body: Arc<Fake>,
}

struct Slow {
    body: Arc<Fake>,
    waiting: mpsc::Sender<(Played, Arc<Ticket>)>,
}

impl Slow {
    fn over(body: Arc<Fake>, pace: Duration) -> Arc<dyn Platform> {
        let (waiting, given) = mpsc::channel::<(Played, Arc<Ticket>)>();
        let hands = body.clone();
        std::thread::spawn(move || {
            for (played, ticket) in given {
                let is_text = matches!(played, Played::Text { .. }) && !ticket.is_over();
                hands.play(played, ticket);
                if is_text {
                    std::thread::sleep(pace);
                }
            }
        });
        Arc::new(Slow { body, waiting })
    }
}

impl Platform for Slow {
    fn changed(&self) {}

    fn capture(&self) {
        self.body.capture();
    }

    fn free(&self, x: f64, y: f64) {
        self.body.free(x, y);
    }

    fn play(&self, played: Played, ticket: Arc<Ticket>) {
        let _ = self.waiting.send((played, ticket));
    }

    fn set_clipboard(&self, text: String) {
        self.body.set_clipboard(text);
    }
}

fn machine(name: &str, kind: DeviceKind, default_side: Option<Side>) -> Machine {
    machine_over(name, kind, default_side, |body| body)
}

fn machine_over(name: &str, kind: DeviceKind, default_side: Option<Side>, hands: impl FnOnce(Arc<Fake>) -> Arc<dyn Platform>) -> Machine {
    static NEXT: Mutex<u32> = Mutex::new(0);
    let number = {
        let mut next = NEXT.lock().unwrap();
        *next += 1;
        *next
    };
    let folder = std::env::temp_dir().join(format!("lazy-app-{}-{number}", std::process::id()));
    let body = Arc::new(Fake::default());
    let setup =
        Setup { folder: folder.to_string_lossy().into(), name: name.into(), kind, listen: "127.0.0.1:0".into(), default_side, certificate: None, key: None };
    let app = Engine::new(setup, hands(body.clone())).unwrap();
    app.set_host(HostState::Ready);
    app.set_screens(vec![ScreenRect { x: 0.0, y: 0.0, width: 1600.0, height: 1000.0 }]);
    Machine { folder, app, body }
}

fn until(what: &str, holds: impl Fn() -> bool) {
    let start = Instant::now();
    while !holds() {
        assert!(start.elapsed() < LIMIT, "{what}");
        std::thread::sleep(Duration::from_millis(2));
    }
}

fn digits(machine: &Machine) -> Option<String> {
    match machine.app.snapshot().pairing {
        PairingView::Compare { digits, can_confirm: true, .. } => Some(digits),
        _ => None,
    }
}

fn pair_over(caller: &Machine, waiting: &Machine, port: u16) {
    waiting.app.open_pairing(true);
    caller.app.call(format!("127.0.0.1:{port}"));
    until("both show digits", || digits(caller).is_some() && digits(waiting).is_some());
    let shown = digits(caller).unwrap();
    assert_eq!(Some(&shown), digits(waiting).as_ref());
    assert!(!caller.app.confirm("nonsense".into()));
    assert!(caller.app.confirm(shown.clone()));
    assert!(waiting.app.confirm(shown));
    let is_paired = |machine: &Machine| matches!(machine.app.snapshot().pairing, PairingView::Paired { ref id, .. } if !id.is_empty());
    until("both are paired", || is_paired(caller) && is_paired(waiting));
    until("both are connected", || [caller, waiting].iter().all(|m| m.app.snapshot().devices.iter().any(|d| d.link == LinkState::Connected)));
}

fn only(machine: &Machine) -> DeviceView {
    machine.app.snapshot().devices[0].clone()
}

fn allow(machine: &Machine, id: String, rights: Rights) {
    machine.app.allow(id.clone(), Right::GetsClipboard, rights.gets_clipboard);
    machine.app.allow(id.clone(), Right::SendsClipboard, rights.sends_clipboard);
    machine.app.allow(id, Right::Controls, rights.controls);
}

fn captured(machine: &Machine) -> bool {
    machine.body.0.lock().unwrap().is_captured
}

fn computers() -> (Machine, Machine) {
    computers_over(|port| port)
}

fn computers_over(way: impl FnOnce(u16) -> u16) -> (Machine, Machine) {
    let (mac, ubuntu) = (machine("Mac", DeviceKind::Computer, Some(Side::Left)), machine("Ubuntu", DeviceKind::Computer, None));
    pair_over(&ubuntu, &mac, way(mac.app.port()));
    until("Ubuntu learns its side", || only(&ubuntu).side == Some(Side::Right));
    allow(&ubuntu, only(&ubuntu).id, ALL);
    until("the right is given", || only(&ubuntu).rights == ALL);
    (mac, ubuntu)
}

fn go_left(mac: &Machine) {
    until("the pointer crosses", || {
        if captured(mac) {
            return true;
        }
        mac.app.local_moved(0.0, 400.0, -30.0, 0.0);
        false
    });
}

fn come_back(mac: &Machine) {
    until("the pointer returns", || {
        if !captured(mac) {
            return true;
        }
        mac.app.local_moved(0.0, 400.0, 60.0, 0.0);
        false
    });
}

#[test]
fn two_computers_share_the_mouse_fifty_times_over_the_link() {
    let (mac, ubuntu) = computers();
    for round in 0..50 {
        go_left(&mac);
        assert!(matches!(mac.app.snapshot().control, ControlView::There { .. }));
        assert!(mac.app.local_key(C, true));
        until("the key arrives", || ubuntu.body.0.lock().unwrap().down.contains(&C));
        if round % 2 == 0 {
            assert!(mac.app.local_key(C, false));
        }
        come_back(&mac);
        until("everything is released", || ubuntu.body.0.lock().unwrap().down.is_empty());
        until("both are free", || [&mac, &ubuntu].iter().all(|m| m.app.snapshot().control == ControlView::Here));
        if round % 2 == 1 {
            assert!(mac.app.local_key(C, false));
        }
    }
    mac.app.close();
    ubuntu.app.close();
}

#[test]
fn without_the_right_the_mouse_stays_and_the_view_tells_why() {
    let (mac, ubuntu) = computers();
    allow(&ubuntu, only(&ubuntu).id, Rights::default());
    until("the right is gone", || only(&ubuntu).rights == Rights::default());
    until("the refusal is shown", || {
        assert!(!mac.app.local_moved(0.0, 400.0, -30.0, 0.0));
        only(&mac).permission == Permission::Denied
    });
    assert!(!captured(&mac));
}

#[test]
fn a_dead_link_frees_the_mouse_within_a_second() {
    let (mac, ubuntu) = computers();
    go_left(&mac);
    mac.app.local_key(C, true);
    until("the key arrives", || !ubuntu.body.0.lock().unwrap().down.is_empty());
    let cut = Instant::now();
    ubuntu.app.connect(only(&ubuntu).id, false);
    until("the mouse is free", || !captured(&mac));
    assert!(cut.elapsed() < Duration::from_millis(1100), "{:?}", cut.elapsed());
    until("Ubuntu releases", || ubuntu.body.0.lock().unwrap().down.is_empty());
    assert_eq!(only(&ubuntu).link, LinkState::Off);
}

#[test]
fn copied_text_goes_only_where_it_is_allowed_and_does_not_return() {
    let (mac, ubuntu) = computers();
    mac.app.copied("không ai nhận".into());
    std::thread::sleep(Duration::from_millis(150));
    assert!(ubuntu.body.0.lock().unwrap().clipboard.is_empty());
    allow(&mac, only(&mac).id, ALL);
    until("the right is given", || only(&mac).rights == ALL);
    mac.app.copied("Tiếng Việt có dấu".into());
    until("the text arrives", || ubuntu.body.0.lock().unwrap().clipboard == ["Tiếng Việt có dấu"]);
    ubuntu.app.copied("Tiếng Việt có dấu".into());
    ubuntu.app.copied("từ Ubuntu".into());
    until("the answer arrives", || mac.body.0.lock().unwrap().clipboard == ["từ Ubuntu"]);
}

#[test]
fn a_phone_steers_both_computers_and_writes_vietnamese() {
    let (mac, ubuntu) = (machine("Mac", DeviceKind::Computer, None), machine("Ubuntu", DeviceKind::Computer, None));
    let phone = machine("iPhone", DeviceKind::Phone, None);
    for computer in [&mac, &ubuntu] {
        phone.app.pairing_seen();
        pair_named(&phone, computer);
        assert_eq!(phone.app.snapshot().devices.iter().filter(|d| d.permission == Permission::Granted).count(), 0);
    }
    for (computer, name) in [(&mac, "Mac"), (&ubuntu, "Ubuntu")] {
        let target = phone.app.snapshot().devices.into_iter().find(|device| device.name == name).unwrap().id;
        phone.app.steer(target.clone(), PhoneTouch::Move { dx: 9.0, dy: 0.0 });
        std::thread::sleep(Duration::from_millis(100));
        phone.app.steer(target.clone(), PhoneTouch::Text { text: "chưa được phép".into() });
        until("the text comes back", || phone.app.take_unsent().as_deref() == Some("chưa được phép"));
        assert!(!phone.app.snapshot().devices.iter().any(|device| device.id == target && device.takes_clipboard));
        assert!(computer.body.0.lock().unwrap().played.is_empty());
        allow(computer, only(computer).id, ALL);
        until("the phone sees the right", || phone.app.snapshot().devices.iter().any(|device| device.id == target && device.permission == Permission::Granted));
        until("the phone sees the clipboard right", || phone.app.snapshot().devices.iter().any(|device| device.id == target && device.takes_clipboard));
        phone.app.steer(target.clone(), PhoneTouch::Text { text: "Tiếng Việt có dấu".into() });
        let written = Played::Text { text: "Tiếng Việt có dấu".into() };
        until("the text arrives", || computer.body.0.lock().unwrap().played.iter().any(|(_, played)| *played == written));
        phone.app.steer(target.clone(), PhoneTouch::Tap { modifiers: 1, usage: C });
        until("the shortcut ends", || {
            let hands = computer.body.0.lock().unwrap();
            hands.down.is_empty() && hands.played.iter().any(|(_, played)| *played == Played::Key { usage: C, down: false })
        });
        assert!(phone.app.send_clipboard(target, "từ iPhone".into()));
        until("the clipboard arrives", || computer.body.0.lock().unwrap().clipboard == ["từ iPhone"]);
        phone.app.stop_steering();
        until("the computer is free", || computer.app.snapshot().control == ControlView::Here);
    }
}

fn pair_named(phone: &Machine, computer: &Machine) {
    computer.app.open_pairing(true);
    phone.app.call(format!("127.0.0.1:{}", computer.app.port()));
    until("both show digits", || digits(phone).is_some() && digits(computer).is_some());
    let shown = digits(phone).unwrap();
    assert!(phone.app.confirm(shown.clone()) && computer.app.confirm(shown));
    until("paired", || matches!(phone.app.snapshot().pairing, PairingView::Paired { .. }));
    until("connected", || phone.app.snapshot().devices.iter().all(|device| device.link == LinkState::Connected));
}

#[test]
fn motion_arrives_quickly_on_this_machine() {
    let (mac, ubuntu) = computers();
    go_left(&mac);
    let mut taken = Vec::new();
    for _ in 0..200 {
        std::thread::sleep(Duration::from_millis(9));
        let before = ubuntu.body.0.lock().unwrap().played.len();
        let start = Instant::now();
        mac.app.local_moved(0.0, 400.0, -1.0, 1.0);
        until("the movement arrives", || ubuntu.body.0.lock().unwrap().played.len() > before);
        taken.push(ubuntu.body.0.lock().unwrap().played.last().unwrap().0.duration_since(start).as_secs_f64() * 1000.0);
    }
    taken.sort_by(f64::total_cmp);
    println!("one way p50 {:.2} ms, p95 {:.2} ms, most {:.2} ms", taken[100], taken[190], taken[199]);
    assert!(taken[190] < 20.0);
}

#[test]
fn addresses_are_checked_before_they_are_called() {
    assert_eq!(address_of(" 192.0.2.20 ").as_deref(), Some("192.0.2.20:48610"));
    assert_eq!(address_of("ubuntu.local:5000").as_deref(), Some("ubuntu.local:5000"));
    for wrong in ["", "192.0.2", "192.0.2.256", "a b", "-a", "a:0", "a:70000", "http://x", "a..b"] {
        assert_eq!(address_of(wrong), None, "{wrong}");
    }
}

#[test]
fn a_computer_without_system_permission_does_not_swallow_the_mouse() {
    let (mac, ubuntu) = computers();
    ubuntu.app.set_host(HostState::NotAllowed);
    until("the refusal is shown", || {
        assert!(!mac.app.local_moved(0.0, 400.0, -30.0, 0.0));
        only(&mac).permission == Permission::Denied
    });
    assert!(!captured(&mac));
}

#[test]
fn the_journal_tells_why_control_ended_and_holds_no_typed_or_copied_text() {
    let (mac, ubuntu) = computers();
    mac.app.set_detailed(true);
    ubuntu.app.set_detailed(true);
    allow(&mac, only(&mac).id, ALL);
    until("the right is given", || only(&mac).rights == ALL);
    go_left(&mac);
    mac.app.local_moved(0.0, 400.0, -9.0, 0.0);
    mac.app.local_key(C, true);
    mac.app.copied("bí mật".into());
    until("the text arrives", || !ubuntu.body.0.lock().unwrap().clipboard.is_empty());
    until("the key arrives", || !ubuntu.body.0.lock().unwrap().down.is_empty());
    ubuntu.app.come_home();
    until("the mouse is free", || !captured(&mac));
    ubuntu.app.connect(only(&ubuntu).id, false);
    until("the link is gone", || only(&mac).link == LinkState::Lost);
    let read = |machine: &Machine| journal(machine);
    until("the last line about the end is written", || [&mac, &ubuntu].iter().all(|machine| read(machine).contains("disconnected: ")));
    let (here, there) = (read(&mac), read(&ubuntu));
    assert!(
        here.contains("accepted true") && here.contains("sent: ") && here.contains("controlEnds") && here.contains("\"lost\"") && here.contains("\"there\""),
        "{here}"
    );
    assert!(there.contains("received: ") && there.contains("asked to come home") && there.contains("\"lost\"") && there.contains("\"here\""), "{there}");
    for text in [&here, &there] {
        assert!(!text.contains("mật") && !text.to_lowercase().contains("key"), "{text}");
    }
}

#[derive(Clone, Default)]
struct Network(Arc<AtomicBool>);

impl Network {
    fn carry(&self, to: u16) -> u16 {
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let network = self.clone();
        std::thread::spawn(move || {
            for from in listener.incoming().flatten() {
                let Ok(other) = TcpStream::connect(("127.0.0.1", to)) else { continue };
                for (mut source, mut target) in [(from.try_clone().unwrap(), other.try_clone().unwrap()), (other, from)] {
                    let network = network.clone();
                    std::thread::spawn(move || {
                        let mut part = [0; 4096];
                        while let Ok(count @ 1..) = source.read(&mut part) {
                            while network.0.load(Relaxed) {
                                std::thread::sleep(Duration::from_millis(1));
                            }
                            if target.write_all(&part[..count]).is_err() {
                                break;
                            }
                        }
                        let _ = target.shutdown(Shutdown::Both);
                    });
                }
            }
        });
        port
    }

    fn stop(&self, is_stopped: bool) {
        self.0.store(is_stopped, Relaxed);
    }
}

const V: u8 = 0x19;

fn journal(machine: &Machine) -> String {
    machine.app.journal_text() + &std::fs::read_to_string(machine.folder.join("journal/detail.log")).unwrap_or_default()
}

fn stall(length: Duration) {
    let network = Network::default();
    let (mac, ubuntu) = computers_over(|port| network.carry(port));
    go_left(&mac);
    assert!(mac.app.local_key(C, true));
    until("the key arrives", || ubuntu.body.0.lock().unwrap().down.contains(&C));
    let start = Instant::now();
    network.stop(true);
    let (mut freed, mut released) = (None, None);
    std::thread::sleep(Duration::from_millis(30));
    let before = ubuntu.body.0.lock().unwrap().played.len();
    while start.elapsed() < length {
        mac.app.local_moved(800.0, 400.0, -2.0, 1.0);
        if start.elapsed() > Duration::from_millis(200) {
            mac.app.local_key(V, true);
        }
        if !captured(&mac) {
            freed.get_or_insert(start.elapsed());
        }
        if ubuntu.body.0.lock().unwrap().down.is_empty() {
            released.get_or_insert(start.elapsed());
        }
        std::thread::sleep(Duration::from_millis(8));
    }
    network.stop(false);
    if length < Duration::from_secs(1) {
        assert_eq!((freed, released), (None, None), "a short stall changes nothing");
        until("the late key arrives", || ubuntu.body.0.lock().unwrap().down.contains(&V));
        until("the stall is written", || journal(&mac).contains("\"heard\"") || journal(&ubuntu).contains("\"heard\""));
    } else {
        for at in [freed, released] {
            assert!((700..1300).contains(&at.expect("both are free").as_millis()), "{at:?}");
        }
        std::thread::sleep(Duration::from_millis(400));
        let hands = ubuntu.body.0.lock().unwrap();
        let late: Vec<_> = hands.played[before..].iter().filter(|(_, played)| !matches!(played, Played::Key { usage: C, down: false })).collect();
        assert!(
            late.iter().all(|(at, played)| at.duration_since(start) < Duration::from_millis(30) || matches!(played, Played::Move { dx: 40.0, .. })),
            "{late:?}"
        );
        assert!(hands.down.is_empty());
    }
    mac.app.local_key(C, false);
    mac.app.local_key(V, false);
    let is_cut = length > Duration::from_secs(15);
    until("they are connected", || [&mac, &ubuntu].iter().all(|m| only(m).link == LinkState::Connected));
    assert_eq!(journal(&mac).contains("\"lost\""), is_cut, "{}", journal(&mac));
    assert_eq!(journal(&ubuntu).contains("\"lost\""), is_cut, "{}", journal(&ubuntu));
    come_back(&mac);
    until("both are free", || [&mac, &ubuntu].iter().all(|m| m.app.snapshot().control == ControlView::Here));
    go_left(&mac);
    assert!(mac.app.local_key(C, true));
    until("a new key arrives", || ubuntu.body.0.lock().unwrap().down.contains(&C));
    come_back(&mac);
    until("nothing stays pressed", || ubuntu.body.0.lock().unwrap().down.is_empty());
}

#[test]
fn a_stall_of_eight_tenths_changes_nothing() {
    stall(Duration::from_millis(800));
}

#[test]
fn a_stall_of_more_than_a_second_ends_control_and_keeps_the_link() {
    stall(Duration::from_millis(1200));
}

#[test]
fn a_stall_of_five_seconds_ends_control_and_keeps_the_link() {
    stall(Duration::from_secs(5));
}

#[test]
fn a_stall_of_twenty_seconds_ends_the_link_and_it_comes_back() {
    stall(Duration::from_secs(20));
}

#[test]
fn chosen_shortcuts_are_kept_for_each_computer_and_wrong_ones_are_not() {
    let (mac, ubuntu) = computers();
    let id = only(&mac).id;
    let mut rows = mac.app.key_shortcuts(id.clone());
    assert_eq!(rows, usual_key_shortcuts());
    rows[0].is_on = true;
    assert!(mac.app.set_key_shortcuts(id.clone(), rows.clone()));
    assert!(!mac.app.set_key_shortcuts(id.clone(), vec![rows[0], rows[0]]), "the same keys twice");
    assert!(!mac.app.set_key_shortcuts(id.clone(), vec![KeyShortcut { from_usage: 0, ..rows[0] }]));
    assert_eq!(mac.app.key_shortcuts(id.clone()), rows);
    let saved = std::fs::read_to_string(mac.folder.join("settings.json")).unwrap();
    assert!(saved.contains("shortcuts") && saved.contains(&id));
    go_left(&mac);
    mac.app.local_key(0xe0, true);
    mac.app.local_key(0x52, true);
    let is_super = |down| move |(_, played): &&(Instant, Played)| *played == Played::Key { usage: 0xe3, down };
    until("super is pressed twice", || ubuntu.body.0.lock().unwrap().played.iter().filter(is_super(false)).count() == 2);
    mac.app.local_key(0x52, false);
    mac.app.local_key(0xe0, false);
    std::thread::sleep(Duration::from_millis(100));
    let hands = ubuntu.body.0.lock().unwrap();
    assert!(hands.down.is_empty() && hands.played.iter().filter(is_super(true)).count() == 2);
    assert!(!hands.played.iter().any(|(_, played)| matches!(played, Played::Key { usage: 0x52, .. })));
}

const PACE: Duration = Duration::from_millis(100);

fn phone_with_slow_computer() -> (Machine, Machine, String) {
    let computer = machine_over("Mac", DeviceKind::Computer, None, |body| Slow::over(body, PACE));
    let phone = machine("iPhone", DeviceKind::Phone, None);
    pair_named(&phone, &computer);
    allow(&computer, only(&computer).id, ALL);
    until("the phone sees the right", || only(&phone).permission == Permission::Granted);
    let target = only(&phone).id;
    (phone, computer, target)
}

fn write(phone: &Machine, target: &str, text: String) {
    phone.app.steer(target.to_owned(), PhoneTouch::Text { text });
}

fn written(computer: &Machine) -> usize {
    computer.body.0.lock().unwrap().played.iter().filter(|(_, played)| matches!(played, Played::Text { .. })).count()
}

fn nothing_waiting_is_played_after(stop: impl FnOnce(&Machine)) {
    let (phone, computer, target) = phone_with_slow_computer();
    let press_and_write = || {
        phone.app.steer(target.clone(), PhoneTouch::Button { button: 1, down: true });
        for number in 0..200 {
            write(&phone, &target, format!("chữ {number}"));
        }
    };
    press_and_write();
    let stalls = Cell::new(0);
    until("some text is played", || {
        let journal = phone.app.journal_text();
        let ended = journal.matches("\"controlEnds\"").count();
        assert!(ended <= journal.matches("\"quiet\"").count(), "control ends only after a stall");
        if ended > stalls.replace(ended) {
            press_and_write();
        }
        written(&computer) >= 3
    });
    stop(&computer);
    let is_pressed = |computer: &Machine| {
        let hands = computer.body.0.lock().unwrap();
        let last = hands.played.iter().rev().find_map(|(_, played)| if let Played::Button { down, .. } = played { Some(*down) } else { None });
        last.expect("the button was pressed")
    };
    let at_stop = written(&computer);
    until("the button is released", || !is_pressed(&computer));
    std::thread::sleep(PACE * 8);
    assert!(written(&computer) <= at_stop + 1, "{at_stop} then {}", written(&computer));
    assert!(written(&computer) < 100);
}

#[test]
fn text_that_waits_is_dropped_when_the_right_is_taken() {
    nothing_waiting_is_played_after(|computer| allow(computer, only(computer).id, Rights::default()));
}

#[test]
fn text_that_waits_is_dropped_when_the_user_takes_control_back() {
    nothing_waiting_is_played_after(|computer| computer.app.come_home());
}

#[test]
fn text_that_waits_is_dropped_when_the_pairing_or_the_link_ends() {
    std::thread::scope(|scope| {
        scope.spawn(|| nothing_waiting_is_played_after(|computer| computer.app.forget(only(computer).id)));
        scope.spawn(|| nothing_waiting_is_played_after(|computer| computer.app.connect(only(computer).id, false)));
        scope.spawn(|| nothing_waiting_is_played_after(|computer| computer.app.set_host(HostState::Locked)));
    });
}

#[test]
fn text_is_finished_after_the_phone_leaves_but_not_after_the_right_is_taken() {
    let (phone, computer, target) = phone_with_slow_computer();
    for number in 0..10 {
        write(&phone, &target, format!("chữ {number}"));
    }
    until("the first is played", || written(&computer) >= 1);
    phone.app.stop_steering();
    until("control ends", || computer.app.snapshot().control == ControlView::Here);
    assert!(written(&computer) < 10);
    until("the rest is played", || written(&computer) == 10);
    for number in 0..30 {
        write(&phone, &target, format!("chữ {number}"));
    }
    until("more is played", || written(&computer) > 11);
    phone.app.stop_steering();
    until("control ends again", || computer.app.snapshot().control == ControlView::Here);
    allow(&computer, only(&computer).id, Rights::default());
    until("the right is gone", || !only(&computer).rights.controls);
    let at_stop = written(&computer);
    std::thread::sleep(PACE * 5);
    assert!(written(&computer) <= at_stop + 1 && at_stop < 35);
}

#[test]
fn more_text_than_a_computer_may_hold_takes_the_right() {
    let (phone, computer, target) = phone_with_slow_computer();
    for _ in 0..40 {
        write(&phone, &target, "x".repeat(4_900));
    }
    until("the right is taken", || !only(&computer).rights.controls);
    let at_stop = written(&computer);
    std::thread::sleep(PACE * 5);
    assert!(written(&computer) <= at_stop + 1);
    assert_eq!(only(&computer).link, LinkState::Connected);
    assert!(only(&computer).rights.gets_clipboard && computer.app.journal_text().contains("too much input"));
}

#[test]
fn a_right_that_could_not_be_saved_is_shown() {
    let (mac, ubuntu) = computers();
    assert!(ubuntu.app.snapshot().is_saved);
    let kept = ubuntu.folder.with_extension("away");
    std::fs::rename(&ubuntu.folder, &kept).unwrap();
    allow(&ubuntu, only(&ubuntu).id, Rights::default());
    until("the fault is shown", || !ubuntu.app.snapshot().is_saved);
    assert_eq!(only(&ubuntu).rights, Rights::default());
    std::fs::rename(&kept, &ubuntu.folder).unwrap();
    allow(&ubuntu, only(&ubuntu).id, Rights::default());
    until("the same choice is saved now", || ubuntu.app.snapshot().is_saved);
    assert!(!std::fs::read_to_string(ubuntu.folder.join("known.json")).unwrap().contains("\"controls\":true"));
    drop(mac);
}

#[test]
fn text_sent_just_before_the_phone_app_is_left_is_played_to_the_end() {
    let (phone, computer, target) = phone_with_slow_computer();
    for round in 1..=6 {
        write(&phone, &target, "dòng\n".repeat(6));
        std::thread::sleep(Duration::from_millis(100));
        phone.app.stop_steering();
        phone.app.connect(target.clone(), false);
        until("the link ends", || only(&computer).link == LinkState::Lost);
        let begun = Instant::now();
        while written(&computer) != round * 6 {
            assert!(
                begun.elapsed() < LIMIT,
                "round {round}: {} played, unsent {:?}\n{}",
                written(&computer),
                phone.app.take_unsent(),
                computer.app.journal_text()
            );
            std::thread::sleep(Duration::from_millis(5));
        }
        phone.app.connect(target.clone(), true);
        until("the phone may steer again", || only(&phone).permission == Permission::Granted);
        std::thread::sleep(Duration::from_secs(2));
    }
}

#[test]
fn a_phone_that_is_left_and_opened_at_once_stays_connected() {
    let (phone, computer, target) = phone_with_slow_computer();
    phone.app.connect(target.clone(), false);
    phone.app.connect(target, true);
    std::thread::sleep(Duration::from_millis(300));
    until("they are connected", || only(&phone).link == LinkState::Connected && only(&computer).link == LinkState::Connected);
}

#[test]
fn long_direct_typing_keeps_the_right_and_the_order() {
    let (phone, computer, target) = phone_with_slow_computer();
    let usage = |number: u32| 0x04 + (number % 26) as u8;
    let start = Instant::now();
    for number in 0..1500 {
        phone.app.steer(target.clone(), PhoneTouch::Tap { modifiers: if number % 7 == 0 { 2 } else { 0 }, usage: usage(number) });
    }
    let typed = |computer: &Machine| -> Vec<u8> {
        let hands = computer.body.0.lock().unwrap();
        hands.played.iter().filter_map(|(_, played)| if let Played::Key { usage: usage @ ..0xe0, down: true } = played { Some(*usage) } else { None }).collect()
    };
    until("everything is typed", || typed(&computer).len() == 1500);
    assert!(start.elapsed() > Duration::from_secs(3), "{:?}", start.elapsed());
    assert_eq!(typed(&computer), (0..1500).map(usage).collect::<Vec<_>>());
    assert!(only(&computer).rights.controls && !computer.app.journal_text().contains("too much input"));
}

#[test]
fn a_full_queue_costs_only_the_phone_that_filled_it_and_trust_waits_for_the_queue() {
    let (phone, computer, target) = phone_with_slow_computer();
    let other = machine("iPad", DeviceKind::Phone, None);
    let started = Instant::now();
    until("the safety lock is open", || computer.app.snapshot().trust_wait_seconds == 0 || started.elapsed() > LIMIT);
    pair_named(&other, &computer);
    let own = |computer: &Machine, name: &str| computer.app.snapshot().devices.into_iter().find(|device| device.name == name).unwrap();
    allow(&computer, own(&computer, "iPad").id, ALL);
    until("the iPad sees the right", || only(&other).permission == Permission::Granted);
    write(&phone, &target, "x\n".repeat(2_400));
    until("some is played", || written(&computer) > 2);
    phone.app.stop_steering();
    until("control ends", || computer.app.snapshot().control == ControlView::Here);
    assert!(computer.app.snapshot().is_finishing);
    other.app.steer(only(&other).id, PhoneTouch::Move { dx: 5.0, dy: 0.0 });
    until("the iPad controls", || matches!(computer.app.snapshot().control, ControlView::Guest { .. }));
    other.app.stop_steering();
    until("control ends again", || computer.app.snapshot().control == ControlView::Here);
    std::thread::sleep(Duration::from_millis(1500));
    assert_eq!(computer.app.snapshot().trust_wait_seconds, 60, "the count has not begun");
    assert!(own(&computer, "iPad").rights.controls && own(&computer, "iPhone").rights.controls);
    computer.app.come_home();
    until("nothing is left", || !computer.app.snapshot().is_finishing);
    std::thread::sleep(Duration::from_millis(1500));
    assert!(computer.app.snapshot().trust_wait_seconds < 60);
}

#[test]
fn a_switch_pressed_before_the_page_is_drawn_again_keeps_the_other_rights() {
    let (_mac, ubuntu) = computers();
    let id = only(&ubuntu).id;
    ubuntu.app.allow(id.clone(), Right::GetsClipboard, false);
    assert_eq!(only(&ubuntu).rights, Rights { gets_clipboard: false, ..ALL });
    ubuntu.app.allow(id.clone(), Right::SendsClipboard, false);
    assert_eq!(only(&ubuntu).rights, Rights { controls: true, ..Rights::default() });
    ubuntu.app.allow(id.clone(), Right::Controls, false);
    ubuntu.app.allow(id, Right::GetsClipboard, true);
    assert_eq!(only(&ubuntu).rights, Rights { gets_clipboard: true, ..Rights::default() });
}

#[test]
fn quick_presses_of_one_switch_end_as_the_last_one() {
    let (phone, computer, _) = phone_with_slow_computer();
    let id = only(&computer).id;
    for round in 0..40 {
        let last = round % 2 == 0;
        for is_on in [last, !last, last, !last, last] {
            computer.app.allow(id.clone(), Right::Controls, is_on);
            assert_eq!(only(&computer).rights, Rights { controls: is_on, ..ALL }, "round {round}");
        }
        std::thread::sleep(Duration::from_millis(60));
        until("the phone sees the last press", || (only(&phone).permission == Permission::Granted) == last);
    }
}
