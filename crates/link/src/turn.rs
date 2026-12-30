use std::sync::atomic::{AtomicU64, AtomicUsize, Ordering::SeqCst};
use std::sync::{Arc, Mutex};
use std::time::Instant;

#[derive(Default)]
pub(crate) struct Cuts(Arc<AtomicU64>);

impl Cuts {
    pub fn cut(&self) {
        self.0.fetch_add(1, SeqCst);
    }

    pub fn turn(&self) -> Turn {
        Turn { cuts: self.0.clone(), began: self.0.load(SeqCst) }
    }
}

#[derive(Debug, Clone, Default)]
pub struct Turn {
    cuts: Arc<AtomicU64>,
    began: u64,
}

impl Turn {
    pub fn is_cut(&self) -> bool {
        self.cuts.load(SeqCst) != self.began
    }
}

#[derive(Default)]
pub struct Load {
    waiting: AtomicUsize,
    emptied_at: Mutex<Option<Instant>>,
}

impl Load {
    pub fn add(&self) {
        self.waiting.fetch_add(1, SeqCst);
    }

    pub fn done(&self, now: Instant) {
        if self.waiting.fetch_sub(1, SeqCst) == 1 {
            *self.emptied_at.lock().unwrap() = Some(now);
        }
    }

    pub fn is_empty(&self) -> bool {
        self.waiting.load(SeqCst) == 0
    }

    pub fn emptied_at(&self) -> Option<Instant> {
        *self.emptied_at.lock().unwrap()
    }
}
