use std::time::Duration;

#[derive(Debug, Clone, Copy)]
pub struct Times {
    pub hello: Duration,
    pub pairing: Duration,
    pub hash: Duration,
    pub alive: Duration,
    pub silence: Duration,
    pub control_alive: Duration,
    pub control_silence: Duration,
    pub enter_reply: Duration,
    pub second_dial: Duration,
    pub retry: Duration,
}

impl Default for Times {
    fn default() -> Self {
        Times {
            hello: Duration::from_secs(10),
            pairing: Duration::from_secs(60),
            hash: Duration::from_secs(5),
            alive: Duration::from_secs(5),
            silence: Duration::from_secs(15),
            control_alive: Duration::from_millis(100),
            control_silence: Duration::from_secs(1),
            enter_reply: Duration::from_millis(800),
            second_dial: Duration::from_secs(3),
            retry: Duration::from_secs(5),
        }
    }
}
