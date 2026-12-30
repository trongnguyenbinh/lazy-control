use crate::message::{Kind, Message};

const BACKSPACE: u8 = 0x2a;
const MAX_KEPT_UNITS: usize = 200;
const MAX_WRITE_UNITS: usize = 5000;

#[derive(Default)]
pub struct TypedText {
    sent: Vec<String>,
}

impl TypedText {
    pub fn change(&mut self, clusters: &[String], finished: usize) -> Vec<Message> {
        let same = self.sent.iter().zip(clusters).take_while(|(sent, now)| sent == now).count();
        let mut messages = Vec::new();
        for _ in same..self.sent.len() {
            messages.push(key(BACKSPACE));
            messages.push(key(0));
        }
        self.sent.truncate(same);
        if finished > same {
            messages.extend(writes(&clusters[same..finished].concat()));
            self.sent.extend_from_slice(&clusters[same..finished]);
        }
        messages
    }

    pub fn is_full(&self) -> bool {
        self.sent.iter().map(|cluster| cluster.encode_utf16().count()).sum::<usize>() > MAX_KEPT_UNITS
    }

    pub fn forget(&mut self) {
        self.sent.clear();
    }
}

fn key(usage: u8) -> Message {
    Message::new(Kind::Report, [1, 0, 0, usage, 0, 0, 0, 0, 0])
}

pub fn writes(text: &str) -> Vec<Message> {
    let mut parts = vec![String::new()];
    let mut units = 0;
    for c in text.chars() {
        units += c.len_utf16();
        if units > MAX_WRITE_UNITS {
            parts.push(String::new());
            units = c.len_utf16();
        }
        parts.last_mut().unwrap().push(c);
    }
    parts.into_iter().filter(|part| !part.is_empty()).map(|part| Message::new(Kind::Write, part)).collect()
}
