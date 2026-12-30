use crate::desk::Act;
use crate::gesture::Gesture;
use crate::keys::CONTROL;
use crate::reporter::Reporter;
use lazy_link::message::{Enter, Message};
use lazy_link::typing::writes;
use std::collections::VecDeque;
use std::time::{Duration, Instant};

const ENTER_GAP: Duration = Duration::from_secs(2);
const IDLE_LIMIT: Duration = Duration::from_secs(10);
const MAX_WAITING: usize = 20_000;

#[derive(Debug, Clone, PartialEq)]
pub enum Touch {
    Move { dx: f64, dy: f64 },
    Scroll { vertical: i32, horizontal: i32 },
    Button { button: u8, down: bool },
    Tap { modifiers: u8, usage: u8 },
    Media { usage: u16 },
    Gesture(Gesture),
    Text(String),
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Step {
    Idle,
    Asking,
    Active,
}

pub struct Steering {
    id: String,
    step: Step,
    waiting: VecDeque<Touch>,
    unsent: Vec<String>,
    reporter: Reporter,
    asked_at: Option<Instant>,
    touched_at: Instant,
}

impl Steering {
    pub fn new(id: &str, now: Instant) -> Steering {
        Steering {
            id: id.into(),
            step: Step::Idle,
            waiting: VecDeque::new(),
            unsent: Vec::new(),
            reporter: Reporter::default(),
            asked_at: None,
            touched_at: now,
        }
    }

    pub fn id(&self) -> &str {
        &self.id
    }

    pub fn is_active(&self) -> bool {
        self.step == Step::Active
    }

    pub fn touch(&mut self, touch: Touch, now: Instant) -> Vec<Act> {
        self.touched_at = now;
        if self.step == Step::Active {
            return self.play(touch, now);
        }
        let may_ask = self.may_ask(now);
        if (self.step == Step::Asking || may_ask || matches!(touch, Touch::Text(_))) && self.waiting.len() < MAX_WAITING {
            self.waiting.push_back(touch);
        }
        if self.step == Step::Idle && may_ask { self.ask(now) } else { Vec::new() }
    }

    pub fn answered(&mut self, is_accepted: bool, now: Instant) -> Vec<Act> {
        if self.step != Step::Asking {
            return if is_accepted { vec![Act::Leave { id: self.id.clone() }] } else { Vec::new() };
        }
        if !is_accepted {
            self.step = Step::Idle;
            self.drop_waiting();
            return Vec::new();
        }
        let waiting = std::mem::take(&mut self.waiting);
        self.step = Step::Active;
        self.reporter = Reporter::default();
        waiting.into_iter().flat_map(|touch| self.play(touch, now)).collect()
    }

    pub fn tick(&mut self, now: Instant) -> Vec<Act> {
        match self.step {
            Step::Active if now.duration_since(self.touched_at) >= IDLE_LIMIT && !self.reporter.has_buttons() => self.leave(),
            Step::Active => self.sends(|reporter| reporter.due(now)),
            Step::Idle if !self.waiting.is_empty() && self.may_ask(now) => self.ask(now),
            _ => Vec::new(),
        }
    }

    pub fn leave(&mut self) -> Vec<Act> {
        self.drop_waiting();
        let was = std::mem::replace(&mut self.step, Step::Idle);
        if was == Step::Idle {
            return Vec::new();
        }
        let mut acts = self.sends(Reporter::release);
        acts.push(Act::Leave { id: self.id.clone() });
        acts
    }

    pub fn taken_back(&mut self) {
        self.step = Step::Idle;
        self.drop_waiting();
        self.reporter = Reporter::default();
    }

    pub fn take_unsent(&mut self) -> Option<String> {
        let all = std::mem::take(&mut self.unsent);
        (!all.is_empty()).then(|| all.concat())
    }

    fn drop_waiting(&mut self) {
        self.unsent.extend(self.waiting.drain(..).filter_map(|touch| if let Touch::Text(text) = touch { Some(text) } else { None }));
    }

    fn may_ask(&self, now: Instant) -> bool {
        self.asked_at.is_none_or(|at| now.duration_since(at) >= ENTER_GAP)
    }

    fn ask(&mut self, now: Instant) -> Vec<Act> {
        self.step = Step::Asking;
        self.asked_at = Some(now);
        vec![Act::Ask { id: self.id.clone(), enter: Enter { edge: None, fraction: 0.0 } }]
    }

    fn play(&mut self, touch: Touch, now: Instant) -> Vec<Act> {
        self.sends(|reporter| match touch {
            Touch::Move { dx, dy } => reporter.moved(dx, dy, now),
            Touch::Scroll { vertical, horizontal } => reporter.scrolled(vertical, horizontal, now),
            Touch::Button { button, down } => reporter.button(button, down),
            Touch::Media { usage } => reporter.media(usage),
            Touch::Text(text) => {
                let mut all = reporter.release();
                all.extend(writes(&cleaned(&text)));
                all
            }
            Touch::Gesture(gesture) => tap(reporter, 0, gesture.usage()),
            Touch::Tap { modifiers, usage } => tap(reporter, modifiers, usage),
        })
    }

    fn sends(&mut self, make: impl FnOnce(&mut Reporter) -> Vec<Message>) -> Vec<Act> {
        make(&mut self.reporter).into_iter().map(|message| Act::Send { id: self.id.clone(), message }).collect()
    }
}

pub fn cleaned(text: &str) -> String {
    text.replace("\r\n", "\n").replace('\r', "\n").chars().filter(|c| matches!(c, '\n' | '\t') || !c.is_control()).collect()
}

fn tap(reporter: &mut Reporter, modifiers: u8, usage: u8) -> Vec<Message> {
    let held: Vec<u8> = (0..8).filter(|bit| modifiers & (1 << bit) != 0).map(|bit| CONTROL + bit).collect();
    let mut all = Vec::new();
    for key in held.iter().copied().chain([usage]) {
        all.extend(reporter.key(key, true));
    }
    for key in [usage].into_iter().chain(held.iter().rev().copied()) {
        all.extend(reporter.key(key, false));
    }
    all
}
