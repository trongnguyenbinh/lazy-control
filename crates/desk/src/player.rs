use crate::gesture::Gesture;
use crate::keys::{CONTROL, ENTER, SHIFT, TAB};
use crate::screens::{Edge, Point, Screens};
use std::time::{Duration, Instant};

pub const ENTER_PUSH: f64 = 24.0;
pub const RETURN_PUSH: f64 = 80.0;
pub const INSIDE: f64 = 40.0;
const PUSH_WINDOW: Duration = Duration::from_millis(500);
const BUTTONS: [u8; 5] = [1, 2, 4, 8, 16];

#[derive(Debug, Clone, PartialEq)]
pub enum Do {
    Stay,
    Place { x: f64, y: f64 },
    Move { x: f64, y: f64, dx: f64, dy: f64 },
    Button { button: u8, down: bool, x: f64, y: f64 },
    Scroll { vertical: i8, horizontal: i8 },
    Key { usage: u8, down: bool },
    Media { usage: u16, down: bool },
    Text(String),
    Gesture(Gesture),
}

#[derive(Default)]
pub struct Push {
    distance: f64,
    along: f64,
    last: Option<Instant>,
}

impl Push {
    pub fn feed(&mut self, beyond: f64, along: f64, limit: f64, now: Instant) -> bool {
        if beyond <= 0.0 || self.last.is_some_and(|last| now.duration_since(last) > PUSH_WINDOW) {
            (self.distance, self.along) = (0.0, 0.0);
        }
        self.last = Some(now);
        if beyond > 0.0 {
            self.distance += beyond;
            self.along += along.abs();
        }
        let is_enough = self.distance >= limit && self.distance >= self.along;
        if is_enough {
            (self.distance, self.along) = (0.0, 0.0);
        }
        is_enough
    }
}

pub struct Player {
    at: Point,
    from: Option<Edge>,
    is_phone: bool,
    push: Push,
    buttons: u8,
    modifiers: u8,
    keys: [u8; 6],
    media: u16,
}

impl Player {
    pub fn enter(screens: &Screens, at: Point, edge: Option<Edge>, fraction: f64, is_phone: bool) -> (Player, Vec<Do>) {
        let start = edge.map_or(at, |edge| screens.at(edge, fraction, INSIDE));
        let player = Player { at: start, from: edge, is_phone, push: Push::default(), buttons: 0, modifiers: 0, keys: [0; 6], media: 0 };
        (player, vec![edge.map_or(Do::Stay, |_| Do::Place { x: start.x, y: start.y })])
    }

    pub fn at(&self) -> Point {
        self.at
    }

    pub fn moved_to(&mut self, at: Point) {
        self.at = at;
    }

    pub fn report(&mut self, content: &[u8], screens: &Screens, now: Instant) -> (Vec<Do>, Option<f64>) {
        match content {
            [1, modifiers, _, keys @ ..] => (self.keyboard(*modifiers, keys.try_into().unwrap_or_default()), None),
            [2, buttons, x1, x2, y1, y2, wheel, pan] => {
                let mut all = self.press(*buttons);
                let (dx, dy) = (i16::from_le_bytes([*x1, *x2]) as f64, i16::from_le_bytes([*y1, *y2]) as f64);
                let mut leaves = None;
                if dx != 0.0 || dy != 0.0 {
                    let wanted = Point { x: self.at.x + dx, y: self.at.y + dy };
                    self.at = screens.nearest(wanted);
                    all.push(Do::Move { x: self.at.x, y: self.at.y, dx, dy });
                    if let Some(edge) = self.from.filter(|_| self.buttons == 0) {
                        let along = if matches!(edge, Edge::Left | Edge::Right) { dy } else { dx };
                        if self.push.feed(screens.beyond(edge, wanted), along, RETURN_PUSH, now) {
                            leaves = Some(screens.fraction(edge, self.at));
                        }
                    }
                }
                if *wheel != 0 || *pan != 0 {
                    all.push(Do::Scroll { vertical: *wheel as i8, horizontal: *pan as i8 });
                }
                (all, leaves)
            }
            [3, low, high] => (self.play_media(u16::from_le_bytes([*low, *high])), None),
            _ => (Vec::new(), None),
        }
    }

    pub fn write(&self, text: &str) -> Vec<Do> {
        let mut all = Vec::new();
        for piece in text.split_inclusive(['\n', '\t']) {
            let words = piece.trim_end_matches(['\n', '\t']);
            if !words.is_empty() {
                all.push(Do::Text(words.to_owned()));
            }
            if piece.ends_with('\t') {
                all.extend([Do::Key { usage: TAB, down: true }, Do::Key { usage: TAB, down: false }]);
            } else if piece.ends_with('\n') {
                all.extend([
                    Do::Key { usage: SHIFT, down: true },
                    Do::Key { usage: ENTER, down: true },
                    Do::Key { usage: ENTER, down: false },
                    Do::Key { usage: SHIFT, down: false },
                ]);
            }
        }
        all
    }

    pub fn step_inside(&self, screens: &Screens) -> Option<Do> {
        let edge = self.from.filter(|edge| screens.beyond(*edge, self.at) > -INSIDE)?;
        let to = screens.at(edge, screens.fraction(edge, self.at), INSIDE);
        Some(Do::Move { x: to.x, y: to.y, dx: to.x - self.at.x, dy: to.y - self.at.y })
    }

    pub fn release(&mut self) -> Vec<Do> {
        let mut all = self.keyboard(0, [0; 6]);
        all.extend(self.press(0));
        all.extend(self.play_media(0));
        all
    }

    fn press(&mut self, buttons: u8) -> Vec<Do> {
        let changed = self.buttons ^ buttons;
        self.buttons = buttons;
        let place = self.at;
        BUTTONS
            .iter()
            .filter(|&&button| changed & button != 0)
            .map(|&button| Do::Button { button, down: buttons & button != 0, x: place.x, y: place.y })
            .collect()
    }

    fn keyboard(&mut self, modifiers: u8, keys: [u8; 6]) -> Vec<Do> {
        let mut all = Vec::new();
        for &usage in self.keys.iter().filter(|usage| **usage > 3 && !keys.contains(usage)) {
            all.push(Do::Key { usage, down: false });
        }
        let changed = self.modifiers ^ modifiers;
        for bit in (0..8).filter(|bit| changed & (1 << bit) != 0) {
            all.push(Do::Key { usage: CONTROL + bit, down: modifiers & (1 << bit) != 0 });
        }
        for (index, &usage) in keys.iter().enumerate() {
            if usage > 3 && !self.keys.contains(&usage) && !keys[..index].contains(&usage) {
                all.push(Do::Key { usage, down: true });
            }
        }
        (self.modifiers, self.keys) = (modifiers, keys);
        if self.is_phone { all.into_iter().filter_map(meant).collect() } else { all }
    }

    fn play_media(&mut self, usage: u16) -> Vec<Do> {
        if usage == self.media {
            return Vec::new();
        }
        let before = std::mem::replace(&mut self.media, usage);
        let mut all = Vec::new();
        if before != 0 {
            all.push(Do::Media { usage: before, down: false });
        }
        if usage != 0 {
            all.push(Do::Media { usage, down: true });
        }
        all
    }
}

fn meant(done: Do) -> Option<Do> {
    match done {
        Do::Key { usage, down } => match Gesture::of(usage) {
            Some(gesture) => down.then_some(Do::Gesture(gesture)),
            None => Some(done),
        },
        _ => Some(done),
    }
}
