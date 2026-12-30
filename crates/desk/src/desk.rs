use crate::keys::{ALT, CONTROL, Q, is_modifier, modifier_bit, swapped};
use crate::player::{Do, ENTER_PUSH, INSIDE, Player, Push};
use crate::remap::{Remap, one_side};
use crate::reporter::Reporter;
use crate::screens::{Edge, Point, Screens};
use lazy_link::message::{Enter, Kind, Message};
use std::collections::{HashMap, HashSet};
use std::time::{Duration, Instant};

const OWN_MOUSE_DISTANCE: f64 = 20.0;
const OWN_MOUSE_WINDOW: Duration = Duration::from_millis(500);
const REFUSED_PAUSE: Duration = Duration::from_secs(2);
const AT_EDGE: f64 = 1.0;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Combo {
    pub modifiers: u8,
    pub usage: u8,
}

impl Default for Combo {
    fn default() -> Self {
        Combo { modifiers: modifier_bit(CONTROL) | modifier_bit(ALT), usage: Q }
    }
}

impl Combo {
    pub fn is_usable(self) -> bool {
        let sides = (self.modifiers | self.modifiers >> 4) & 0x0f;
        sides.count_ones() >= 2 && (0x04..=0x27).contains(&self.usage)
    }

    fn holds(self, modifiers: u8) -> bool {
        one_side(self.modifiers) == one_side(modifiers)
    }
}

#[derive(Debug, Clone, PartialEq)]
pub enum Mode {
    Here,
    Asking { id: String, edge: Edge },
    There { id: String, edge: Edge },
    Guest { id: String, is_phone: bool },
}

#[derive(Debug, Clone, PartialEq)]
pub enum Act {
    Ask { id: String, enter: Enter },
    Send { id: String, message: Message },
    Leave { id: String },
    Answer { id: String, message: Message },
    TakeBack,
    Capture,
    Free { x: f64, y: f64 },
    Do(Do),
}

#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Way {
    pub edge: Edge,
    pub swaps_command: bool,
    pub speed: f64,
}

pub struct Desk {
    screens: Screens,
    combo: Combo,
    ways: HashMap<String, Way>,
    remaps: HashMap<String, Vec<Remap>>,
    mode: Mode,
    at: Point,
    push: Push,
    reporter: Reporter,
    player: Option<Player>,
    held: HashSet<u8>,
    held_there: HashSet<u8>,
    held_buttons: HashSet<u8>,
    held_buttons_there: HashSet<u8>,
    refused: HashMap<String, Instant>,
    own_mouse: (f64, Option<Instant>),
}

impl Desk {
    pub fn new(screens: Screens) -> Desk {
        let at = screens.at(Edge::Left, 0.5, 0.0);
        Desk {
            screens,
            combo: Combo::default(),
            ways: HashMap::new(),
            remaps: HashMap::new(),
            mode: Mode::Here,
            at,
            push: Push::default(),
            reporter: Reporter::default(),
            player: None,
            held: HashSet::new(),
            held_there: HashSet::new(),
            held_buttons: HashSet::new(),
            held_buttons_there: HashSet::new(),
            refused: HashMap::new(),
            own_mouse: (0.0, None),
        }
    }

    pub fn mode(&self) -> &Mode {
        &self.mode
    }

    pub fn guest_at(&self) -> Option<Point> {
        self.player.as_ref().map(Player::at)
    }

    pub fn set_screens(&mut self, screens: Screens) {
        self.screens = screens;
        self.at = self.screens.nearest(self.at);
    }

    pub fn set_combo(&mut self, combo: Combo) -> bool {
        if combo.is_usable() {
            self.combo = combo;
        }
        combo.is_usable()
    }

    pub fn set_ways(&mut self, ways: HashMap<String, Way>) {
        self.ways = ways;
    }

    pub fn set_remaps(&mut self, remaps: HashMap<String, Vec<Remap>>) {
        self.remaps = remaps;
    }

    pub fn moved(&mut self, at: Point, dx: f64, dy: f64, now: Instant) -> (bool, Vec<Act>) {
        match &self.mode {
            Mode::There { id, .. } => {
                let speed = self.ways.get(id).map_or(1.0, |way| way.speed);
                let id = id.clone();
                let sent = self.reporter.moved(dx * speed, dy * speed, now);
                (true, sends(&id, sent))
            }
            Mode::Asking { .. } => (false, Vec::new()),
            Mode::Guest { is_phone, .. } => {
                let is_phone = *is_phone;
                self.at = at;
                if let Some(player) = &mut self.player {
                    player.moved_to(at);
                }
                (false, if !is_phone && self.is_own_mouse(dx, dy, now) { self.take_back() } else { Vec::new() })
            }
            Mode::Here => {
                self.at = self.screens.nearest(at);
                let wanted = Point { x: at.x + dx, y: at.y + dy };
                let Some((id, edge)) = self.target(wanted, dx, dy, now) else { return (false, Vec::new()) };
                if self.screens.beyond(edge, self.at) < -AT_EDGE {
                    return (false, Vec::new());
                }
                if !self.push.feed(self.screens.beyond(edge, wanted), 0.0, ENTER_PUSH, now) {
                    return (false, Vec::new());
                }
                (false, self.ask(id, edge))
            }
        }
    }

    pub fn touched(&mut self, edge: Edge, fraction: f64, now: Instant) -> Vec<Act> {
        if self.mode != Mode::Here {
            return Vec::new();
        }
        self.at = self.screens.at(edge, fraction, 0.0);
        let found = self.ways.iter().find(|(_, way)| way.edge == edge).map(|(id, _)| id.clone());
        match found.filter(|id| !self.is_paused(id, now)) {
            Some(id) => self.ask(id, edge),
            None => vec![Act::Free { x: self.at.x, y: self.at.y }],
        }
    }

    fn target(&self, wanted: Point, dx: f64, dy: f64, now: Instant) -> Option<(String, Edge)> {
        if !self.held_buttons.is_empty() {
            return None;
        }
        self.ways
            .iter()
            .filter(|(id, way)| {
                let outward = match way.edge {
                    Edge::Left => -dx,
                    Edge::Right => dx,
                    Edge::Top => -dy,
                    Edge::Bottom => dy,
                };
                outward > 0.0 && self.screens.beyond(way.edge, wanted) > 0.0 && !self.is_paused(id, now)
            })
            .map(|(id, way)| (id.clone(), way.edge))
            .next()
    }

    fn is_paused(&self, id: &str, now: Instant) -> bool {
        self.refused.get(id).is_some_and(|at| now.duration_since(*at) < REFUSED_PAUSE)
    }

    fn ask(&mut self, id: String, edge: Edge) -> Vec<Act> {
        let enter = Enter { edge: Some(edge.opposite() as u8), fraction: self.screens.fraction(edge, self.at) };
        self.mode = Mode::Asking { id: id.clone(), edge };
        vec![Act::Ask { id, enter }]
    }

    pub fn answered(&mut self, id: &str, is_accepted: bool, now: Instant) -> Vec<Act> {
        let Mode::Asking { id: asked, edge } = &self.mode else {
            return if is_accepted { vec![Act::Leave { id: id.to_owned() }] } else { Vec::new() };
        };
        if asked != id {
            return Vec::new();
        }
        let edge = *edge;
        if !is_accepted {
            self.refused.insert(id.to_owned(), now);
            self.mode = Mode::Here;
            return self.free(edge, None);
        }
        self.mode = Mode::There { id: id.to_owned(), edge };
        self.reporter = Reporter::default();
        self.held_there.clear();
        self.held_buttons_there.clear();
        vec![Act::Capture]
    }

    pub fn key(&mut self, usage: u8, down: bool) -> (bool, Vec<Act>) {
        let was_held = self.held.contains(&usage);
        if down {
            self.held.insert(usage);
        } else {
            self.held.remove(&usage);
        }
        if down && usage == self.combo.usage && self.combo.holds(self.modifiers()) {
            let acts = self.come_home();
            if !acts.is_empty() {
                self.held_there.insert(usage);
                return (true, acts);
            }
        }
        let Mode::There { id, .. } = &self.mode else {
            return (!down && self.held_there.remove(&usage) || down && self.held_there.contains(&usage), Vec::new());
        };
        if down && was_held && !self.held_there.contains(&usage) || !down && !self.held_there.contains(&usage) {
            return (false, Vec::new());
        }
        if down {
            self.held_there.insert(usage);
        } else {
            self.held_there.remove(&usage);
        }
        let id = id.clone();
        let is_swapped = self.ways.get(&id).is_some_and(|way| way.swaps_command);
        let sent = |usage| if is_swapped { swapped(usage) } else { usage };
        if down && !is_modifier(usage) {
            let modifiers = self.modifiers();
            if let Some(remap) = self.remaps.get(&id).and_then(|all| all.iter().find(|remap| remap.is_on && remap.is_from(modifiers, usage))) {
                let messages = if was_held { Vec::new() } else { self.reporter.combo(remap.to_modifiers, remap.to_usage) };
                return (true, sends(&id, messages));
            }
        }
        let mut all = Vec::new();
        if down {
            let away: Vec<u8> = self.held_there.iter().copied().filter(|held| is_modifier(*held) && *held != usage).map(sent).collect();
            for held in away {
                if !self.reporter.holds(held) {
                    all.extend(self.reporter.key(held, true));
                }
            }
        }
        all.extend(self.reporter.key(sent(usage), down));
        (true, sends(&id, all))
    }

    pub fn media(&mut self, usage: u16) -> (bool, Vec<Act>) {
        let Mode::There { id, .. } = &self.mode else { return (false, Vec::new()) };
        let id = id.clone();
        (true, sends(&id, self.reporter.media(usage)))
    }

    pub fn button(&mut self, button: u8, down: bool) -> (bool, Vec<Act>) {
        if down {
            self.held_buttons.insert(button);
        } else {
            self.held_buttons.remove(&button);
        }
        let Mode::There { id, .. } = &self.mode else { return (!down && self.held_buttons_there.remove(&button), Vec::new()) };
        if down {
            self.held_buttons_there.insert(button);
        } else if !self.held_buttons_there.remove(&button) {
            return (false, Vec::new());
        }
        let id = id.clone();
        (true, sends(&id, self.reporter.button(button, down)))
    }

    pub fn scrolled(&mut self, vertical: i32, horizontal: i32, now: Instant) -> (bool, Vec<Act>) {
        let Mode::There { id, .. } = &self.mode else { return (false, Vec::new()) };
        let id = id.clone();
        (true, sends(&id, self.reporter.scrolled(vertical, horizontal, now)))
    }

    pub fn tick(&mut self, now: Instant) -> Vec<Act> {
        let Mode::There { id, .. } = &self.mode else { return Vec::new() };
        let id = id.clone();
        sends(&id, self.reporter.due(now))
    }

    pub fn come_home(&mut self) -> Vec<Act> {
        match &self.mode {
            Mode::Here => Vec::new(),
            Mode::Guest { .. } => self.take_back(),
            Mode::Asking { id, edge } | Mode::There { id, edge } => {
                let (id, edge) = (id.clone(), *edge);
                let mut acts = sends(&id, self.reporter.release());
                acts.push(Act::Leave { id });
                self.mode = Mode::Here;
                acts.extend(self.free(edge, None));
                acts
            }
        }
    }

    pub fn answer_from(&mut self, id: &str, message: &Message) -> Vec<Act> {
        let Mode::There { id: there, edge } = &self.mode else { return Vec::new() };
        if there != id || message.kind != Kind::Edge {
            return Vec::new();
        }
        let edge = *edge;
        let Ok(bytes) = message.content[..].try_into() else { return Vec::new() };
        let mut acts = sends(id, self.reporter.release());
        acts.push(Act::Leave { id: id.to_owned() });
        self.mode = Mode::Here;
        acts.extend(self.free(edge, Some(f64::from_le_bytes(bytes))));
        acts
    }

    pub fn lost(&mut self, id: &str) -> Vec<Act> {
        match &self.mode {
            Mode::Asking { id: target, edge } | Mode::There { id: target, edge } if target == id => {
                let edge = *edge;
                self.mode = Mode::Here;
                self.reporter = Reporter::default();
                self.free(edge, None)
            }
            _ => Vec::new(),
        }
    }

    pub fn guest_enters(&mut self, id: &str, is_phone: bool, enter: Enter) -> Vec<Act> {
        let mut acts = match &self.mode {
            Mode::Guest { .. } => self.end_guest(),
            Mode::Asking { edge, .. } | Mode::There { edge, .. } => {
                let edge = *edge;
                self.free(edge, None)
            }
            Mode::Here => Vec::new(),
        };
        let edge = enter.edge.filter(|_| !is_phone).and_then(Edge::of);
        let (player, first) = Player::enter(&self.screens, self.at, edge, enter.fraction, is_phone);
        self.player = Some(player);
        self.own_mouse = (0.0, None);
        self.mode = Mode::Guest { id: id.to_owned(), is_phone };
        acts.extend(first.into_iter().map(Act::Do));
        acts
    }

    pub fn guest_input(&mut self, id: &str, message: &Message, now: Instant) -> Vec<Act> {
        if !matches!(&self.mode, Mode::Guest { id: guest, .. } if guest == id) {
            return Vec::new();
        }
        let Some(player) = &mut self.player else { return Vec::new() };
        if message.kind == Kind::Write {
            return std::str::from_utf8(&message.content).map(|text| player.write(text)).unwrap_or_default().into_iter().map(Act::Do).collect();
        }
        let (all, leaves) = player.report(&message.content, &self.screens, now);
        let mut acts: Vec<Act> = all.into_iter().map(Act::Do).collect();
        if let Some(fraction) = leaves {
            acts.push(Act::Answer { id: id.to_owned(), message: Message::new(Kind::Edge, fraction.to_le_bytes()) });
        }
        acts
    }

    pub fn guest_leaves(&mut self, id: &str) -> Vec<Act> {
        if !matches!(&self.mode, Mode::Guest { id: guest, .. } if guest == id) {
            return Vec::new();
        }
        let step = self.player.as_ref().and_then(|player| player.step_inside(&self.screens));
        let mut acts = self.end_guest();
        acts.extend(step.map(Act::Do));
        acts
    }

    fn end_guest(&mut self) -> Vec<Act> {
        self.mode = Mode::Here;
        self.push = Push::default();
        self.player.take().map(|mut player| player.release()).unwrap_or_default().into_iter().map(Act::Do).collect()
    }

    fn take_back(&mut self) -> Vec<Act> {
        let mut acts = vec![Act::TakeBack];
        acts.extend(self.end_guest());
        acts
    }

    fn is_own_mouse(&mut self, dx: f64, dy: f64, now: Instant) -> bool {
        let (distance, last) = self.own_mouse;
        let kept = if last.is_some_and(|last| now.duration_since(last) <= OWN_MOUSE_WINDOW) { distance } else { 0.0 };
        self.own_mouse = (kept + dx.abs() + dy.abs(), Some(now));
        self.own_mouse.0 >= OWN_MOUSE_DISTANCE
    }

    fn free(&mut self, edge: Edge, fraction: Option<f64>) -> Vec<Act> {
        let fraction = fraction.unwrap_or_else(|| self.screens.fraction(edge, self.at));
        self.at = self.screens.at(edge, fraction, INSIDE);
        self.push = Push::default();
        vec![Act::Free { x: self.at.x, y: self.at.y }]
    }

    fn modifiers(&self) -> u8 {
        self.held.iter().filter(|usage| is_modifier(**usage)).fold(0, |bits, usage| bits | modifier_bit(*usage))
    }
}

fn sends(id: &str, messages: Vec<Message>) -> Vec<Act> {
    messages.into_iter().map(|message| Act::Send { id: id.to_owned(), message }).collect()
}
