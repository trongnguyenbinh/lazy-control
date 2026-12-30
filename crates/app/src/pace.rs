use std::collections::VecDeque;
use std::time::{Duration, Instant};

const MOST: usize = 1000;
const TIME: Duration = Duration::from_millis(1050);

#[derive(Default)]
pub struct Pace {
    sent: VecDeque<Instant>,
}

impl Pace {
    pub fn wait(&self, now: Instant) -> Duration {
        match self.sent.front() {
            Some(first) if self.sent.len() >= MOST => TIME.saturating_sub(now.saturating_duration_since(*first)),
            _ => Duration::ZERO,
        }
    }

    pub fn sent(&mut self, now: Instant) {
        if self.sent.len() >= MOST {
            self.sent.pop_front();
        }
        self.sent.push_back(now);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn no_second_holds_more_than_a_thousand() {
        let (mut pace, mut now, mut all) = (Pace::default(), Instant::now(), Vec::new());
        for _ in 0..3500 {
            now += pace.wait(now);
            pace.sent(now);
            all.push(now);
        }
        assert!(all.windows(MOST + 1).all(|part| part[MOST] - part[0] > Duration::from_secs(1)));
        assert!(now - all[0] < Duration::from_secs(4));
    }
}
