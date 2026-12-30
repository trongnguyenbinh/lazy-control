use crate::model::Played;
use lazy_link::turn::{Load, Turn};
use std::collections::{HashMap, HashSet};
use std::sync::atomic::{AtomicUsize, Ordering::SeqCst};
use std::sync::{Arc, Mutex};
use std::time::Instant;

const MOST_WAITING: usize = 25_000;
const MOST_UNITS: usize = 100_000;

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
enum Held {
    Key(u8),
    Media(u16),
    Button(u8),
}

#[derive(Default)]
pub struct Share {
    waiting: AtomicUsize,
    units: AtomicUsize,
}

impl Share {
    pub fn is_full(&self) -> bool {
        self.waiting.load(SeqCst) >= MOST_WAITING || self.units.load(SeqCst) >= MOST_UNITS
    }
}

#[derive(Clone, Default)]
pub struct Guest {
    pub turn: Turn,
    share: Arc<Share>,
}

pub struct Playing {
    load: Arc<Load>,
    shares: Mutex<HashMap<String, Arc<Share>>>,
    held: Mutex<HashSet<Held>>,
}

impl Playing {
    pub fn new(load: Arc<Load>) -> Arc<Playing> {
        Arc::new(Playing { load, shares: Mutex::default(), held: Mutex::default() })
    }

    pub fn is_empty(&self) -> bool {
        self.load.is_empty()
    }

    pub fn guest(&self, id: &str, turn: Turn) -> Guest {
        Guest { turn, share: self.shares.lock().unwrap().entry(id.to_owned()).or_default().clone() }
    }

    pub fn ticket(self: &Arc<Self>, guest: &Guest, played: &Played) -> Arc<Ticket> {
        let change = match *played {
            Played::Key { usage, down } => Some((Held::Key(usage), down)),
            Played::Media { usage, down } => Some((Held::Media(usage), down)),
            Played::Button { button, down, .. } => Some((Held::Button(button), down)),
            _ => None,
        };
        let units = if let Played::Text { text } = played { text.encode_utf16().count() } else { 0 };
        self.load.add();
        guest.share.waiting.fetch_add(1, SeqCst);
        guest.share.units.fetch_add(units, SeqCst);
        Arc::new(Ticket { guest: guest.clone(), playing: self.clone(), change, units })
    }
}

impl Guest {
    pub fn is_full(&self) -> bool {
        self.share.is_full()
    }
}

#[derive(uniffi::Object)]
pub struct Ticket {
    guest: Guest,
    playing: Arc<Playing>,
    change: Option<(Held, bool)>,
    units: usize,
}

#[uniffi::export]
impl Ticket {
    pub fn starts(&self) -> bool {
        match self.change {
            Some((held, false)) => self.playing.held.lock().unwrap().remove(&held),
            _ if self.guest.turn.is_cut() => false,
            Some((held, true)) => {
                self.playing.held.lock().unwrap().insert(held);
                true
            }
            None => true,
        }
    }

    pub fn is_over(&self) -> bool {
        self.guest.turn.is_cut()
    }
}

impl Drop for Ticket {
    fn drop(&mut self) {
        self.guest.share.waiting.fetch_sub(1, SeqCst);
        self.guest.share.units.fetch_sub(self.units, SeqCst);
        self.playing.load.done(Instant::now());
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_queue_of_one_device_does_not_fill_that_of_another() {
        let playing = Playing::new(Arc::default());
        let (first, second) = (playing.guest("a", Turn::default()), playing.guest("b", Turn::default()));
        let text = Played::Text { text: "x".repeat(MOST_UNITS) };
        let waiting = playing.ticket(&first, &text);
        assert!(first.is_full() && !second.is_full() && playing.guest("a", Turn::default()).is_full());
        assert!(!playing.is_empty());
        drop(waiting);
        assert!(!first.is_full() && playing.is_empty());
    }
}
