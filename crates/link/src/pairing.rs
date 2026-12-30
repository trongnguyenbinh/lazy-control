use crate::Broken;
use crate::message::{Kind, Message, ensure};
use aws_lc_rs::rand::{SecureRandom, SystemRandom};
use std::time::{Duration, Instant};

const DIGIT_LIMIT: u32 = 1_000_000;
const MAX_FAILURES: u32 = 5;
const LOCK_TIME: Duration = Duration::from_secs(600);

pub fn sha256(parts: &[&[u8]]) -> [u8; 32] {
    let mut hash = aws_lc_rs::digest::Context::new(&aws_lc_rs::digest::SHA256);
    for part in parts {
        hash.update(part);
    }
    hash.finish().as_ref().try_into().unwrap()
}

pub fn random<const N: usize>() -> [u8; N] {
    let mut bytes = [0; N];
    SystemRandom::new().fill(&mut bytes).expect("the system gives random bytes");
    bytes
}

pub fn hex(bytes: &[u8]) -> String {
    bytes.iter().map(|byte| format!("{byte:02x}")).collect()
}

pub fn is_id(text: &str) -> bool {
    text.len() == 64 && text.bytes().all(|b| matches!(b, b'0'..=b'9' | b'a'..=b'f'))
}

pub fn digits(id_a: &str, number_a: &[u8], id_b: &str, number_b: &[u8]) -> String {
    let raw = |id: &str| -> Vec<u8> { (0..64).step_by(2).map(|at| u8::from_str_radix(&id[at..at + 2], 16).unwrap()).collect() };
    let (low, high) = if id_a < id_b { ((id_a, number_a), (id_b, number_b)) } else { ((id_b, number_b), (id_a, number_a)) };
    let hash = sha256(&[&raw(low.0), &raw(high.0), low.1, high.1]);
    format!("{:06}", u32::from_be_bytes([hash[0], hash[1], hash[2], hash[3]]) % DIGIT_LIMIT)
}

#[derive(Debug, Clone, PartialEq, Eq)]
enum Step {
    AwaitsHash,
    AwaitsNumber([u8; 32]),
    AwaitsConfirm,
    ConfirmedByPeer,
    Failed,
}

pub struct Exchange {
    own: String,
    peer: String,
    number: [u8; 32],
    step: Step,
    digits: Option<String>,
    is_confirmed: bool,
}

impl Exchange {
    pub fn new(own: &str, peer: &str) -> Result<Exchange, Broken> {
        ensure(is_id(own) && is_id(peer) && own != peer, "a device cannot pair with itself")?;
        Ok(Exchange { own: own.into(), peer: peer.into(), number: random(), step: Step::AwaitsHash, digits: None, is_confirmed: false })
    }

    pub fn start(&self) -> Message {
        Message::new(Kind::PairHash, sha256(&[&self.number]))
    }

    pub fn digits(&self) -> Option<&str> {
        self.digits.as_deref()
    }

    pub fn has_hash(&self) -> bool {
        self.step != Step::AwaitsHash
    }

    pub fn is_complete(&self) -> bool {
        self.is_confirmed && self.step == Step::ConfirmedByPeer
    }

    pub fn receive(&mut self, message: &Message) -> Result<Option<Message>, Broken> {
        match (std::mem::replace(&mut self.step, Step::Failed), message.kind) {
            (Step::AwaitsHash, Kind::PairHash) => {
                let hash: [u8; 32] = message.content[..].try_into().map_err(|_| Broken("the hash has the wrong size"))?;
                ensure(hash != sha256(&[&self.number]), "the other side repeats the hash")?;
                self.step = Step::AwaitsNumber(hash);
                Ok(Some(Message::new(Kind::PairNumber, self.number)))
            }
            (Step::AwaitsNumber(hash), Kind::PairNumber) => {
                ensure(sha256(&[&message.content]) == hash, "the number does not match its hash")?;
                self.digits = Some(digits(&self.own, &self.number, &self.peer, &message.content));
                self.step = Step::AwaitsConfirm;
                Ok(None)
            }
            (Step::AwaitsConfirm, Kind::PairConfirm) => {
                self.step = Step::ConfirmedByPeer;
                Ok(None)
            }
            _ => Err(Broken("a message of the pairing is out of order")),
        }
    }

    pub fn confirm(&mut self, seen: &str) -> Option<Message> {
        if self.is_confirmed || self.step == Step::Failed || self.digits.as_deref() != Some(seen) {
            return None;
        }
        self.is_confirmed = true;
        Some(Message::new(Kind::PairConfirm, []))
    }
}

#[derive(Default)]
pub struct Gate {
    pub is_open: bool,
    is_busy: bool,
    failures: u32,
    locked_at: Option<Instant>,
}

impl Gate {
    pub fn accept(&mut self, now: Instant) -> bool {
        self.is_open && self.locked_at.is_none_or(|at| now.duration_since(at) >= LOCK_TIME) && self.start()
    }

    pub fn start(&mut self) -> bool {
        !std::mem::replace(&mut self.is_busy, true)
    }

    pub fn end(&mut self) {
        self.is_busy = false;
    }

    pub fn count(&mut self, is_paired: bool, now: Instant) {
        self.failures = if is_paired { 0 } else { self.failures + 1 };
        if self.failures >= MAX_FAILURES {
            self.failures = 0;
            self.locked_at = Some(now);
        }
    }
}
