use crate::turn::Load;
use std::sync::Arc;
use std::time::{Duration, Instant};

const QUIET_TIME: Duration = Duration::from_secs(60);

#[derive(Default)]
pub struct Guard {
    is_controlled: bool,
    ended_at: Option<Instant>,
    load: Arc<Load>,
}

impl Guard {
    pub fn control(&mut self, is_controlled: bool, now: Instant) {
        if self.is_controlled && !is_controlled {
            self.ended_at = Some(now);
        }
        self.is_controlled = is_controlled;
    }

    pub fn load(&self) -> Arc<Load> {
        self.load.clone()
    }

    pub fn wait(&self, now: Instant) -> Duration {
        if self.is_controlled || !self.load.is_empty() {
            return QUIET_TIME;
        }
        let ended_at = self.ended_at.max(self.load.emptied_at());
        ended_at.map_or(Duration::ZERO, |at| QUIET_TIME.saturating_sub(now.saturating_duration_since(at)))
    }

    pub fn allows_trust(&self, now: Instant) -> bool {
        self.wait(now).is_zero()
    }
}
