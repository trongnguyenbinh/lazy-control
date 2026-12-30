use lazy_desk::desk::Way;
use lazy_desk::keys::{self, ALT, COMMAND, CONTROL, Q};
use lazy_desk::{Act, Combo, Desk, Do, Edge, Mode, Point, Rect, Screens};
use lazy_link::message::{Enter, Kind, Message};
use std::collections::{HashMap, HashSet};
use std::time::{Duration, Instant};

const C: u8 = 0x06;
const V: u8 = 0x19;

fn screen(width: f64, height: f64) -> Screens {
    Screens::new(vec![Rect { x: 0.0, y: 0.0, width, height }])
}

struct Pair {
    mac: Desk,
    ubuntu: Desk,
    now: Instant,
    mac_captured: bool,
    ubuntu_captured: bool,
    down_on_ubuntu: HashSet<u8>,
    down_on_mac: HashSet<u8>,
    buttons: HashSet<u8>,
    played: Vec<Do>,
    mac_at: Point,
    mac_drift: (f64, f64),
    refuses: bool,
}

impl Pair {
    fn new() -> Pair {
        let way = |edge, swaps_command| Way { edge, swaps_command, speed: 1.0 };
        let (mut mac, mut ubuntu) = (Desk::new(screen(1512.0, 982.0)), Desk::new(screen(1920.0, 1080.0)));
        mac.set_ways(HashMap::from([("ubuntu".into(), way(Edge::Left, true))]));
        ubuntu.set_ways(HashMap::from([("mac".into(), way(Edge::Right, true))]));
        Pair {
            mac,
            ubuntu,
            now: Instant::now(),
            mac_captured: false,
            ubuntu_captured: false,
            down_on_ubuntu: HashSet::new(),
            down_on_mac: HashSet::new(),
            buttons: HashSet::new(),
            played: Vec::new(),
            mac_at: Point { x: 700.0, y: 500.0 },
            mac_drift: (0.0, 0.0),
            refuses: false,
        }
    }

    fn carry(&mut self, is_mac: bool, acts: Vec<Act>) {
        for act in acts {
            self.now += Duration::from_micros(200);
            let now = self.now;
            match act {
                Act::Ask { id, enter } => {
                    let accepted = !self.refuses;
                    if accepted {
                        let own = if is_mac { "mac" } else { "ubuntu" };
                        let acts = self.other(is_mac).guest_enters(own, false, enter);
                        self.carry(!is_mac, acts);
                    }
                    let acts = self.own(is_mac).answered(&id, accepted, now);
                    self.carry(is_mac, acts);
                }
                Act::Send { message, .. } => {
                    let own = if is_mac { "mac" } else { "ubuntu" };
                    let acts = self.other(is_mac).guest_input(own, &message, now);
                    self.carry(!is_mac, acts);
                }
                Act::Leave { .. } => {
                    let own = if is_mac { "mac" } else { "ubuntu" };
                    let acts = self.other(is_mac).guest_leaves(own);
                    self.carry(!is_mac, acts);
                }
                Act::Answer { message, .. } => {
                    let own = if is_mac { "mac" } else { "ubuntu" };
                    let acts = self.other(is_mac).answer_from(own, &message);
                    self.carry(!is_mac, acts);
                }
                Act::TakeBack => {
                    let own = if is_mac { "mac" } else { "ubuntu" };
                    let acts = self.other(is_mac).lost(own);
                    self.carry(!is_mac, acts);
                }
                Act::Capture => *(if is_mac { &mut self.mac_captured } else { &mut self.ubuntu_captured }) = true,
                Act::Free { x, y } => {
                    if is_mac {
                        self.mac_captured = false;
                        let real = screen(1512.0, 982.0).nearest(Point { x: self.mac_at.x + self.mac_drift.0, y: self.mac_at.y + self.mac_drift.1 });
                        self.mac_drift = (x - real.x, y - real.y);
                        self.mac_at = Point { x, y };
                    } else {
                        self.ubuntu_captured = false;
                    }
                }
                Act::Do(done) => {
                    let keys = if is_mac { &mut self.down_on_mac } else { &mut self.down_on_ubuntu };
                    match &done {
                        Do::Key { usage, down: true } => assert!(keys.insert(*usage), "{usage:x} pressed twice"),
                        Do::Key { usage, down: false } => assert!(keys.remove(usage), "{usage:x} released twice"),
                        Do::Button { button, down: true, .. } => assert!(self.buttons.insert(*button)),
                        Do::Button { button, down: false, .. } => assert!(self.buttons.remove(button)),
                        _ => {}
                    }
                    self.played.push(done);
                }
            }
        }
    }

    fn own(&mut self, is_mac: bool) -> &mut Desk {
        if is_mac { &mut self.mac } else { &mut self.ubuntu }
    }

    fn other(&mut self, is_mac: bool) -> &mut Desk {
        self.own(!is_mac)
    }

    fn mac_moves(&mut self, dx: f64, dy: f64) -> bool {
        self.now += Duration::from_millis(9);
        let was_captured = self.mac_captured;
        let jump = if was_captured { (0.0, 0.0) } else { std::mem::take(&mut self.mac_drift) };
        if !was_captured {
            self.mac_at = screen(1512.0, 982.0).nearest(Point { x: self.mac_at.x + dx, y: self.mac_at.y + dy });
        }
        let (swallowed, acts) = self.mac.moved(self.mac_at, dx + jump.0, dy + jump.1, self.now);
        if was_captured {
            self.mac_drift = (self.mac_drift.0 + dx, self.mac_drift.1 + dy);
        }
        self.carry(true, acts);
        swallowed
    }

    fn mac_key(&mut self, usage: u8, down: bool) -> bool {
        let (swallowed, acts) = self.mac.key(usage, down);
        self.carry(true, acts);
        swallowed
    }

    fn go_left(&mut self) {
        for _ in 0..200 {
            if self.mac_captured {
                return;
            }
            self.mac_moves(-40.0, 0.0);
        }
        panic!("the pointer never crossed");
    }

    fn come_back(&mut self) {
        for _ in 0..200 {
            if !self.mac_captured {
                return;
            }
            self.mac_moves(40.0, 0.0);
        }
        panic!("the pointer never came back");
    }

    fn is_clean(&self) -> bool {
        self.down_on_ubuntu.is_empty() && self.down_on_mac.is_empty() && self.buttons.is_empty()
    }
}

#[test]
fn the_pointer_crosses_fifty_times_each_way_and_nothing_stays_pressed() {
    let mut pair = Pair::new();
    for round in 0..50 {
        pair.go_left();
        assert!(matches!(pair.mac.mode(), Mode::There { .. }) && matches!(pair.ubuntu.mode(), Mode::Guest { .. }));
        assert!(pair.mac_key(C, true));
        if round % 2 == 0 {
            assert!(pair.mac_key(C, false));
        }
        pair.come_back();
        assert!(pair.is_clean(), "round {round}");
        assert_eq!((pair.mac.mode(), pair.ubuntu.mode()), (&Mode::Here, &Mode::Here));
        if round % 2 == 1 {
            assert!(pair.mac_key(C, false), "the release belongs to the press that was swallowed");
        }
        for _ in 0..4 {
            pair.mac_moves(40.0, 0.0);
        }
    }
    for _ in 0..50 {
        let acts = pair.ubuntu.touched(Edge::Right, 0.5, pair.now);
        pair.carry(false, acts);
        assert!(pair.ubuntu_captured && matches!(pair.mac.mode(), Mode::Guest { .. }));
        let mut steps = 0;
        while pair.ubuntu_captured {
            pair.now += Duration::from_millis(9);
            let (_, acts) = pair.ubuntu.moved(Point::default(), -40.0, 0.0, pair.now);
            pair.carry(false, acts);
            let left = 4.0;
            pair.mac_at = Point { x: left, y: 400.0 };
            steps += 1;
            assert!(steps < 200);
            if steps == 1 {
                let (_, acts) = pair.ubuntu.moved(Point::default(), 100.0, 0.0, pair.now + Duration::from_millis(9));
                pair.carry(false, acts);
                pair.now += Duration::from_millis(9);
            }
        }
        assert!(pair.is_clean());
    }
}

#[test]
fn the_pointer_arrives_at_the_same_height_and_returns_there() {
    let mut pair = Pair::new();
    pair.mac_at = Point { x: 5.0, y: 98.1 * 7.0 };
    pair.go_left();
    let Some(Do::Place { x, y }) = pair.played.first() else { panic!("no place") };
    assert_eq!(*x, 1879.0);
    assert!((y / 1079.0 - 0.7).abs() < 0.001, "{y}");
    pair.mac_moves(-300.0, -540.0);
    pair.come_back();
    assert_eq!(pair.mac_at.x, 40.0);
    assert!((pair.mac_at.y / 981.0 - 0.2).abs() < 0.01, "{}", pair.mac_at.y);
}

#[test]
fn command_becomes_control_and_the_shortcut_brings_the_mouse_home() {
    let mut pair = Pair::new();
    pair.go_left();
    pair.mac_key(COMMAND, true);
    pair.mac_key(C, true);
    assert_eq!(pair.down_on_ubuntu, HashSet::from([CONTROL, C]));
    pair.mac_key(C, false);
    pair.mac_key(COMMAND, false);
    pair.mac_key(CONTROL, true);
    pair.mac_key(ALT, true);
    assert!(pair.mac_key(Q, true));
    assert_eq!(pair.mac.mode(), &Mode::Here);
    assert!(!pair.mac_captured && pair.is_clean());
    assert!(!pair.played.contains(&Do::Key { usage: Q, down: true }));
    for usage in [Q, ALT, CONTROL] {
        assert!(pair.mac_key(usage, false), "{usage:x}");
    }
    assert!(!pair.mac_key(Q, true) && !pair.mac_key(Q, false));
}

#[test]
fn a_key_that_was_down_before_the_crossing_is_released_at_home() {
    let mut pair = Pair::new();
    assert!(!pair.mac_key(V, true));
    pair.go_left();
    assert!(!pair.mac_key(V, true));
    assert!(!pair.mac_key(V, false));
    assert!(pair.mac_key(V, true));
    assert!(pair.mac_key(V, true), "a repeat is swallowed");
    assert_eq!(pair.down_on_ubuntu, HashSet::from([V]));
    assert!(pair.mac_key(V, false));
    assert!(pair.is_clean());
}

#[test]
fn a_held_button_keeps_the_pointer_here_and_there() {
    let mut pair = Pair::new();
    pair.mac.button(1, true);
    for _ in 0..60 {
        pair.mac_moves(-40.0, 0.0);
    }
    assert!(!pair.mac_captured);
    pair.mac.button(1, false);
    pair.go_left();
    let (_, acts) = pair.mac.button(1, true);
    pair.carry(true, acts);
    for _ in 0..80 {
        pair.mac_moves(40.0, 0.0);
    }
    assert!(pair.mac_captured, "a drag does not cross");
    let (swallowed, acts) = pair.mac.button(1, false);
    assert!(swallowed);
    pair.carry(true, acts);
    pair.come_back();
    assert!(pair.is_clean());
}

#[test]
fn a_refusal_leaves_the_mouse_here_and_waits_before_asking_again() {
    let mut pair = Pair::new();
    pair.refuses = true;
    for _ in 0..60 {
        assert!(!pair.mac_moves(-40.0, 0.0));
    }
    assert_eq!(pair.mac.mode(), &Mode::Here);
    let now = pair.now;
    let (_, acts) = pair.mac.moved(Point { x: 0.0, y: 5.0 }, -100.0, 0.0, now);
    assert!(acts.is_empty());
    let (_, acts) = pair.mac.moved(Point { x: 0.0, y: 5.0 }, -100.0, 0.0, now + Duration::from_secs(3));
    assert!(matches!(acts[..], [Act::Ask { .. }]));
}

#[test]
fn a_lost_connection_brings_the_mouse_home_and_the_guest_releases() {
    let mut pair = Pair::new();
    pair.go_left();
    pair.mac_key(C, true);
    let acts = pair.mac.lost("ubuntu");
    pair.carry(true, acts);
    assert!(!pair.mac_captured && pair.mac.mode() == &Mode::Here);
    let acts = pair.ubuntu.guest_leaves("mac");
    pair.carry(false, acts);
    assert!(pair.is_clean());
}

#[test]
fn the_own_mouse_takes_back_from_a_computer_but_not_from_a_phone() {
    for is_phone in [false, true] {
        let mut desk = Desk::new(screen(1512.0, 982.0));
        desk.guest_enters("guest", is_phone, Enter { edge: None, fraction: 0.0 });
        desk.guest_input("guest", &Message::new(Kind::Report, [1, 1, 0, C, 0, 0, 0, 0, 0]), Instant::now());
        let (_, acts) = desk.moved(Point { x: 50.0, y: 50.0 }, 12.0, 0.0, Instant::now());
        assert!(acts.is_empty());
        let (_, acts) = desk.moved(Point { x: 62.0, y: 50.0 }, 12.0, 0.0, Instant::now());
        if is_phone {
            assert!(acts.is_empty());
        } else {
            let released = [C, CONTROL].map(|usage| Act::Do(Do::Key { usage, down: false }));
            assert_eq!(acts, [&[Act::TakeBack][..], &released].concat());
        }
    }
}

#[test]
fn a_phone_moves_clicks_and_writes_where_the_pointer_is() {
    let mut desk = Desk::new(screen(1512.0, 982.0));
    let now = Instant::now();
    desk.moved(Point { x: 300.0, y: 200.0 }, 0.0, 0.0, now);
    assert_eq!(desk.guest_enters("phone", true, Enter { edge: Some(0), fraction: 0.5 }), [Act::Do(Do::Stay)]);
    let acts = desk.guest_input("phone", &Message::new(Kind::Report, [2, 0, 10, 0, 5, 0, 0, 0]), now);
    assert_eq!(acts, [Act::Do(Do::Move { x: 310.0, y: 205.0, dx: 10.0, dy: 5.0 })]);
    for _ in 0..100 {
        let acts = desk.guest_input("phone", &Message::new(Kind::Report, [2, 0, 0, 0x80, 0, 0, 0, 0]), now);
        assert!(!acts.iter().any(|act| matches!(act, Act::Answer { .. })), "a phone has no edge");
    }
    let acts = desk.guest_input("phone", &Message::new(Kind::Write, "Chào\nbạn"), now);
    let key = |usage, down| Act::Do(Do::Key { usage, down });
    let text = |text: &str| Act::Do(Do::Text(text.into()));
    assert_eq!(acts, [text("Chào"), key(keys::SHIFT, true), key(keys::ENTER, true), key(keys::ENTER, false), key(keys::SHIFT, false), text("bạn")]);
}

#[test]
fn fast_motion_is_joined_and_none_of_it_is_lost() {
    let mut pair = Pair::new();
    pair.go_left();
    let (start, mut moved, mut reports) = (pair.now + Duration::from_secs(1), 0, 0);
    let mut count = |acts: Vec<Act>| {
        for act in acts {
            if let Act::Send { message, .. } = act {
                reports += 1;
                moved += i16::from_le_bytes([message.content[2], message.content[3]]) as i32;
            }
        }
    };
    for step in 0..1000 {
        count(pair.mac.moved(Point::default(), -1.5, 0.0, start + Duration::from_millis(step)).1);
    }
    count(pair.mac.tick(start + Duration::from_millis(1100)));
    assert_eq!(moved, -1500);
    assert!(reports <= 127, "{reports}");
}

#[test]
fn a_shortcut_needs_two_modifiers_and_a_letter_or_digit() {
    assert!(Combo::default().is_usable());
    assert!(!Combo { modifiers: 0x01, usage: Q }.is_usable());
    assert!(!Combo { modifiers: 0x11, usage: Q }.is_usable());
    assert!(!Combo { modifiers: 0x05, usage: 0x28 }.is_usable());
}

#[test]
fn every_key_maps_both_ways() {
    for usage in 0x04..=0xe7u8 {
        if let Some(code) = keys::to_mac(usage) {
            assert_eq!(keys::from_mac(code), Some(usage));
        }
        if let Some(code) = keys::to_linux(usage) {
            assert_eq!(keys::from_linux(code), Some(usage));
        }
    }
    assert_eq!((keys::to_mac(Q), keys::to_linux(Q)), (Some(12), Some(16)));
}

#[test]
fn the_jump_of_the_pointer_after_a_return_does_not_cross_again() {
    let mut mac = Desk::new(screen(1512.0, 982.0));
    mac.set_ways(HashMap::from([("ubuntu".into(), Way { edge: Edge::Left, swaps_command: true, speed: 1.0 })]));
    let now = Instant::now();
    mac.moved(Point { x: 0.0, y: 400.0 }, -30.0, 0.0, now);
    mac.answered("ubuntu", true, now);
    let acts = mac.answer_from("ubuntu", &Message::new(Kind::Edge, 0.4_f64.to_le_bytes()));
    let Some(Act::Free { x, y }) = acts.last().cloned() else { panic!("{acts:?}") };
    let later = now + Duration::from_millis(5);
    assert_eq!(mac.moved(Point { x, y }, -74.0, 0.0, later), (false, Vec::new()));
    assert_eq!(*mac.mode(), Mode::Here);
    assert_eq!(mac.moved(Point { x: 0.0, y }, -30.0, 0.0, later).1.len(), 1, "a push at the edge still crosses");
}

const LEFT: usize = 0;
const RIGHT: usize = 1;
const UP: usize = 2;
const DOWN: usize = 3;
type Part = (u32, [f64; 4]);

const SEEN: [&[Part]; 7] = [
    &[(11, [352.0, 0.0, 252.0, 0.0]), (61, [0.0, 217.0, 0.0, 326.0]), (19, [0.0, 210.0, 30.0, 105.0])],
    &[(2, [27.0, 0.0, 9.0, 0.0]), (31, [0.0, 71.0, 0.0, 76.0])],
    &[(15, [0.0, 18.0, 0.0, 3.0]), (40, [0.0, 62.0, 0.0, 2.0])],
    &[(16, [0.0, 98.0, 0.0, 48.0])],
    &[(8, [0.0, 53.0, 0.0, 26.0])],
    &[(32, [11.0, 12.0, 5.0, 8.0]), (18, [0.0, 42.0, 0.0, 7.0])],
    &[(11, [0.0, 34.0, 0.0, 20.0])],
];

fn turned(way: Edge, (inward, along): (f64, f64)) -> (f64, f64) {
    match way {
        Edge::Left => (-inward, along),
        Edge::Right => (inward, along),
        Edge::Top => (along, -inward),
        Edge::Bottom => (along, inward),
    }
}

fn steps(way: Edge, (count, totals): Part) -> impl Iterator<Item = (f64, f64)> {
    let each = count as f64;
    let step = turned(way, ((totals[LEFT] - totals[RIGHT]) / each, (totals[DOWN] - totals[UP]) / each));
    std::iter::repeat_n(step, count as usize)
}

struct Visit {
    host: Desk,
    guest: Desk,
    now: Instant,
}

impl Visit {
    fn new(way: Edge) -> Visit {
        let (mut host, mut guest) = (Desk::new(screen(1512.0, 982.0)), Desk::new(screen(1920.0, 1080.0)));
        host.set_ways(HashMap::from([("guest".into(), Way { edge: way, swaps_command: true, speed: 1.0 })]));
        let now = Instant::now();
        let acts = host.touched(way, 0.5, now);
        let [Act::Ask { enter, .. }] = &acts[..] else { panic!("{acts:?}") };
        guest.guest_enters("host", false, *enter);
        host.answered("guest", true, now);
        Visit { host, guest, now }
    }

    fn moves(&mut self, (dx, dy): (f64, f64)) -> bool {
        self.now += Duration::from_millis(8);
        let mut sent = self.host.moved(Point::default(), dx, dy, self.now).1;
        sent.extend(self.host.tick(self.now));
        let mut is_over = false;
        for act in sent {
            let Act::Send { message, .. } = act else { panic!("{act:?}") };
            let acts = self.guest.guest_input("host", &message, self.now);
            is_over |= acts.iter().any(|act| matches!(act, Act::Answer { .. }));
        }
        is_over
    }
}

#[test]
fn movements_of_a_real_hand_do_not_end_a_visit_at_any_edge() {
    for way in [Edge::Left, Edge::Right, Edge::Top, Edge::Bottom] {
        for (number, parts) in SEEN.iter().enumerate() {
            let mut visit = Visit::new(way);
            for part in *parts {
                visit.now += Duration::from_millis(300);
                for step in steps(way, *part) {
                    assert!(!visit.moves(step), "visit {number} to {way:?} ended by itself");
                }
            }
        }
    }
}

#[test]
fn a_firm_push_ends_the_visit_at_any_edge_and_sliding_along_it_does_not() {
    for way in [Edge::Left, Edge::Right, Edge::Top, Edge::Bottom] {
        let mut visit = Visit::new(way);
        assert!((0..60).all(|_| !visit.moves(turned(way, (-2.0, 4.0)))), "{way:?} ended while sliding");
        assert!((0..60).any(|_| visit.moves(turned(way, (-10.0, 0.0)))), "{way:?} did not end");
    }
}

#[test]
fn after_a_return_the_hand_that_goes_on_the_same_way_does_not_cross_again() {
    let mut pair = Pair::new();
    pair.go_left();
    pair.come_back();
    assert_eq!((pair.mac.mode(), pair.mac_at.x), (&Mode::Here, 40.0));
    let Some(Do::Move { x, .. }) = pair.played.last() else { panic!("{:?}", pair.played.last()) };
    assert_eq!(*x, 1879.0, "the guest's pointer steps away from the edge");
    for _ in 0..30 {
        pair.mac_moves(9.0, 2.0);
        assert_eq!(pair.mac.mode(), &Mode::Here);
    }
}

#[test]
fn a_gesture_of_a_phone_is_one_thing_to_do_and_a_computer_has_only_keys() {
    let now = Instant::now();
    for (number, gesture) in lazy_desk::Gesture::ALL.into_iter().enumerate() {
        let press = |usage| Message::new(Kind::Report, [1, 0, 0, usage, 0, 0, 0, 0, 0]);
        assert_eq!(gesture.usage(), 0x68 + number as u8);
        let mut desk = Desk::new(screen(1512.0, 982.0));
        desk.guest_enters("phone", true, Enter { edge: None, fraction: 0.0 });
        assert_eq!(desk.guest_input("phone", &press(gesture.usage()), now), [Act::Do(Do::Gesture(gesture))]);
        assert!(desk.guest_input("phone", &press(0), now).is_empty());
        assert!(desk.guest_leaves("phone").is_empty(), "nothing stays pressed");
        desk.guest_enters("mac", false, Enter { edge: Some(0), fraction: 0.5 });
        assert_eq!(desk.guest_input("mac", &press(gesture.usage()), now), [Act::Do(Do::Key { usage: gesture.usage(), down: true })]);
    }
}

fn typed(acts: &[Act]) -> Vec<(u8, u8)> {
    acts.iter().map(|act| if let Act::Send { message, .. } = act { (message.content[1], message.content[3]) } else { panic!("{act:?}") }).collect()
}

fn away_with(row: lazy_desk::Remap) -> Desk {
    let mut desk = Desk::new(screen(1512.0, 982.0));
    desk.set_ways(HashMap::from([("ubuntu".into(), Way { edge: Edge::Left, swaps_command: true, speed: 1.0 })]));
    desk.set_remaps(HashMap::from([("ubuntu".into(), vec![lazy_desk::Remap { is_on: true, ..row }])]));
    desk.touched(Edge::Left, 0.5, Instant::now());
    desk.answered("ubuntu", true, Instant::now());
    desk
}

const ARROW_UP: u8 = 0x52;
const NEXT: u8 = 0x4f;
const SUPER_ON: u8 = 0x08;

#[test]
fn a_chosen_shortcut_opens_activities_once_and_the_held_key_opens_it_no_second_time() {
    let mut desk = away_with(lazy_desk::Remap::usual()[0]);
    assert_eq!(typed(&desk.key(CONTROL, true).1), [(SUPER_ON, 0)]);
    let sent = typed(&desk.key(ARROW_UP, true).1);
    assert_eq!(sent, [(SUPER_ON | 1, 0), (SUPER_ON, 0), (0, 0), (SUPER_ON, 0), (0, 0)], "control in between, then super alone");
    assert_eq!(desk.key(ARROW_UP, true), (true, Vec::new()), "a repeat does nothing");
    assert!(typed(&desk.key(ARROW_UP, false).1).iter().all(|keys| *keys == (0, 0)));
    assert!(typed(&desk.key(CONTROL, false).1).iter().all(|keys| *keys == (0, 0)));
}

#[test]
fn a_chosen_shortcut_repeats_while_its_modifier_stays_down_and_other_keys_get_it_back() {
    let mut desk = away_with(lazy_desk::Remap::usual()[2]);
    desk.key(CONTROL, true);
    for _ in 0..2 {
        assert_eq!(typed(&desk.key(NEXT, true).1), [(0x0c, 0), (0x0c, NEXT), (0x0c, 0), (SUPER_ON, 0)]);
        desk.key(NEXT, false);
    }
    let mut desk = away_with(lazy_desk::Remap::usual()[0]);
    desk.key(CONTROL, true);
    desk.key(ARROW_UP, true);
    desk.key(ARROW_UP, false);
    assert_eq!(typed(&desk.key(C, true).1), [(SUPER_ON, 0), (SUPER_ON, C)], "the modifier that is still held comes back");
    desk.key(C, false);
    assert_eq!(typed(&desk.key(CONTROL, false).1), [(0, 0)]);
}

#[test]
fn only_the_exact_keys_are_replaced_and_function_keys_go_as_they_are() {
    let mut desk = away_with(lazy_desk::Remap::usual()[0]);
    desk.key(CONTROL, true);
    desk.key(ALT, true);
    assert_eq!(typed(&desk.key(ARROW_UP, true).1), [(0x0c, ARROW_UP)]);
    desk.come_home();
    let mut desk = away_with(lazy_desk::Remap { is_on: true, from_modifiers: 0, from_usage: 0x3a, to_modifiers: 0, to_usage: Some(0x3e) });
    assert_eq!(typed(&desk.key(0x3a, true).1), [(0, 0x3e), (0, 0), (0, 0)]);
    for usage in 0x3b..=0x45 {
        assert_eq!(typed(&desk.key(usage, true).1), [(0, usage)]);
        desk.key(usage, false);
    }
}

#[test]
fn the_way_home_comes_before_a_chosen_shortcut() {
    let row = lazy_desk::Remap { is_on: true, from_modifiers: 0x05, from_usage: Q, to_modifiers: 0x08, to_usage: None };
    let mut desk = away_with(row);
    desk.key(CONTROL, true);
    desk.key(ALT, true);
    desk.key(Q, true);
    assert_eq!(*desk.mode(), Mode::Here);
}

#[test]
fn a_shortcut_needs_keys_that_exist() {
    let good = lazy_desk::Remap::usual()[0];
    assert!(lazy_desk::Remap::usual().iter().all(|row| row.is_usable() && !row.is_on));
    for bad in [
        lazy_desk::Remap { from_modifiers: 0, ..good },
        lazy_desk::Remap { from_usage: CONTROL, ..good },
        lazy_desk::Remap { to_modifiers: 0, ..good },
        lazy_desk::Remap { to_usage: Some(0x68), ..good },
    ] {
        assert!(!bad.is_usable(), "{bad:?}");
    }
}
