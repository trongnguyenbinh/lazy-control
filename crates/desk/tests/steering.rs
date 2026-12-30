use lazy_desk::{Act, Steering, Touch};
use lazy_link::message::{Kind, Message};
use std::time::{Duration, Instant};

const MOVE: Touch = Touch::Move { dx: 5.0, dy: 0.0 };

fn kinds(acts: &[Act]) -> Vec<&'static str> {
    acts.iter()
        .map(|act| match act {
            Act::Ask { .. } => "ask",
            Act::Leave { .. } => "leave",
            Act::Send { message: Message { kind: Kind::Write, .. }, .. } => "write",
            Act::Send { .. } => "report",
            _ => "other",
        })
        .collect()
}

#[test]
fn the_first_touch_asks_and_waits() {
    let start = Instant::now();
    let mut steering = Steering::new("mac", start);
    assert_eq!(kinds(&steering.touch(MOVE, start)), ["ask"]);
    assert!(steering.touch(Touch::Text("xin chào".into()), start).is_empty());
    assert_eq!(kinds(&steering.answered(true, start)), ["report", "write"]);
}

#[test]
fn after_a_refusal_only_later_input_asks_again() {
    let start = Instant::now();
    let mut steering = Steering::new("mac", start);
    steering.touch(MOVE, start);
    assert!(steering.answered(false, start).is_empty());
    assert!(steering.touch(MOVE, start + Duration::from_millis(500)).is_empty());
    assert!(steering.tick(start + Duration::from_secs(3)).is_empty(), "old movement is dropped");
    assert_eq!(kinds(&steering.touch(MOVE, start + Duration::from_secs(3))), ["ask"]);
}

#[test]
fn text_waits_for_the_pause_between_two_requests() {
    let start = Instant::now();
    let mut steering = Steering::new("mac", start);
    steering.touch(MOVE, start);
    steering.answered(true, start);
    assert_eq!(kinds(&steering.leave()), ["leave"]);
    assert!(steering.touch(Touch::Text("a".into()), start + Duration::from_secs(1)).is_empty());
    assert_eq!(kinds(&steering.tick(start + Duration::from_secs(2))), ["ask"]);
    assert_eq!(kinds(&steering.answered(true, start + Duration::from_secs(2))), ["write"]);
}

#[test]
fn control_ends_after_ten_quiet_seconds_and_releases() {
    let start = Instant::now();
    let mut steering = Steering::new("mac", start);
    steering.touch(MOVE, start);
    steering.answered(true, start);
    assert!(steering.tick(start + Duration::from_secs(9)).is_empty());
    assert_eq!(kinds(&steering.tick(start + Duration::from_secs(10))), ["leave"]);
    assert!(!steering.is_active());
}

#[test]
fn a_shortcut_is_pressed_and_released_in_order() {
    let start = Instant::now();
    let mut steering = Steering::new("mac", start);
    steering.touch(MOVE, start);
    steering.answered(true, start);
    let acts = steering.touch(Touch::Tap { modifiers: 0x08, usage: 6 }, start + Duration::from_secs(1));
    let states: Vec<[u8; 2]> =
        acts.iter().map(|act| if let Act::Send { message, .. } = act { [message.content[1], message.content[3]] } else { [9, 9] }).collect();
    assert_eq!(states, [[8, 0], [8, 6], [8, 0], [0, 0]]);
}

#[test]
fn text_keeps_its_lines_and_loses_control_characters() {
    assert_eq!(lazy_desk::steering::cleaned("a\r\nb\rc\u{1b}[31m\u{0}"), "a\nb\nc[31m");
}

#[test]
fn text_that_was_refused_or_cut_off_comes_back() {
    let start = Instant::now();
    let mut steering = Steering::new("mac", start);
    steering.touch(Touch::Text("Tiếng ".into()), start);
    steering.touch(Touch::Text("Việt".into()), start);
    steering.touch(MOVE, start);
    steering.answered(false, start);
    assert_eq!(steering.take_unsent().as_deref(), Some("Tiếng Việt"));
    assert_eq!(steering.take_unsent(), None);
    steering.touch(Touch::Text("a".into()), start);
    steering.taken_back();
    assert_eq!(steering.take_unsent().as_deref(), Some("a"));
}
