use crate::keys::{is_modifier, modifier_bit};
use lazy_link::message::{Kind, Message};
use std::time::{Duration, Instant};

pub const MOTION_GAP: Duration = Duration::from_millis(8);
const LARGEST: f64 = 32_767.0;

#[derive(Default)]
pub struct Reporter {
    modifiers: u8,
    keys: Vec<u8>,
    buttons: u8,
    dx: f64,
    dy: f64,
    vertical: i32,
    horizontal: i32,
    sent_at: Option<Instant>,
}

impl Reporter {
    pub fn key(&mut self, usage: u8, down: bool) -> Vec<Message> {
        if is_modifier(usage) {
            let bit = modifier_bit(usage);
            self.modifiers = if down { self.modifiers | bit } else { self.modifiers & !bit };
        } else if down {
            if self.keys.contains(&usage) {
                return Vec::new();
            }
            self.keys.push(usage);
        } else {
            self.keys.retain(|held| *held != usage);
        }
        let mut all = self.flush();
        all.push(self.keyboard());
        all
    }

    pub fn holds(&self, usage: u8) -> bool {
        self.modifiers & modifier_bit(usage) != 0
    }

    pub fn combo(&mut self, modifiers: u8, usage: Option<u8>) -> Vec<Message> {
        const SUPER: u8 = 0x88;
        const ALONE: u8 = 0x01;
        let mut all = self.flush();
        let had = self.modifiers;
        let kept = if usage.is_some() { had & modifiers } else { 0 };
        let mut show = |own: &mut Self, bits: u8| {
            if own.modifiers != bits {
                own.modifiers = bits;
                all.push(own.keyboard());
            }
        };
        if usage.is_some() {
            show(self, had | modifiers);
        }
        if had & !kept & SUPER != 0 && self.modifiers == had {
            show(self, had ^ ALONE);
            show(self, had);
        }
        show(self, if usage.is_some() { modifiers } else { 0 });
        show(self, modifiers);
        if let Some(usage) = usage {
            all.extend(self.key(usage, true));
            all.extend(self.key(usage, false));
        }
        self.modifiers = kept;
        all.push(self.keyboard());
        all
    }

    pub fn media(&mut self, usage: u16) -> Vec<Message> {
        let mut all = self.flush();
        let [low, high] = usage.to_le_bytes();
        all.push(Message::new(Kind::Report, [3, low, high]));
        all.push(Message::new(Kind::Report, [3, 0, 0]));
        all
    }

    pub fn button(&mut self, button: u8, down: bool) -> Vec<Message> {
        let mut all = self.flush();
        self.buttons = if down { self.buttons | button } else { self.buttons & !button };
        all.push(self.mouse(0, 0, 0, 0));
        all
    }

    pub fn moved(&mut self, dx: f64, dy: f64, now: Instant) -> Vec<Message> {
        self.dx += dx;
        self.dy += dy;
        self.due(now)
    }

    pub fn scrolled(&mut self, vertical: i32, horizontal: i32, now: Instant) -> Vec<Message> {
        self.vertical += vertical;
        self.horizontal += horizontal;
        self.due(now)
    }

    pub fn due(&mut self, now: Instant) -> Vec<Message> {
        if self.sent_at.is_some_and(|at| now.duration_since(at) < MOTION_GAP) {
            return Vec::new();
        }
        let all = self.flush();
        if !all.is_empty() {
            self.sent_at = Some(now);
        }
        all
    }

    pub fn has_buttons(&self) -> bool {
        self.buttons != 0
    }

    pub fn release(&mut self) -> Vec<Message> {
        let mut all = self.flush();
        if self.modifiers != 0 || !self.keys.is_empty() {
            (self.modifiers, self.keys) = (0, Vec::new());
            all.push(self.keyboard());
        }
        if self.buttons != 0 {
            self.buttons = 0;
            all.push(self.mouse(0, 0, 0, 0));
        }
        all
    }

    fn keyboard(&self) -> Message {
        let mut content = [1, self.modifiers, 0, 0, 0, 0, 0, 0, 0];
        for (place, usage) in content[3..].iter_mut().zip(self.keys.iter().rev().take(6).rev()) {
            *place = *usage;
        }
        Message::new(Kind::Report, content)
    }

    fn mouse(&self, dx: i16, dy: i16, vertical: i8, horizontal: i8) -> Message {
        let ([x1, x2], [y1, y2]) = (dx.to_le_bytes(), dy.to_le_bytes());
        Message::new(Kind::Report, [2, self.buttons, x1, x2, y1, y2, vertical as u8, horizontal as u8])
    }

    fn flush(&mut self) -> Vec<Message> {
        let mut all = Vec::new();
        loop {
            let (dx, dy) = (self.dx.trunc().clamp(-LARGEST, LARGEST), self.dy.trunc().clamp(-LARGEST, LARGEST));
            let (vertical, horizontal) = (self.vertical.clamp(-127, 127), self.horizontal.clamp(-127, 127));
            if dx == 0.0 && dy == 0.0 && vertical == 0 && horizontal == 0 {
                return all;
            }
            self.dx -= dx;
            self.dy -= dy;
            self.vertical -= vertical;
            self.horizontal -= horizontal;
            all.push(self.mouse(dx as i16, dy as i16, vertical as i8, horizontal as i8));
        }
    }
}
