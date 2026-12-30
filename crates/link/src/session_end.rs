use std::io;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum EndReason {
    Here,
    There,
    Silent,
    Network,
}

impl EndReason {
    pub fn of(error: &io::Error) -> EndReason {
        let text = error.to_string();
        let is_plain_end = text.is_empty() || text == io::Error::from(io::ErrorKind::UnexpectedEof).to_string();
        match error.kind() {
            io::ErrorKind::TimedOut => EndReason::Silent,
            io::ErrorKind::UnexpectedEof if is_plain_end => EndReason::There,
            _ => EndReason::Network,
        }
    }

    pub fn wire(self) -> &'static str {
        match self {
            EndReason::Here => "here",
            EndReason::There => "there",
            EndReason::Silent => "silent",
            EndReason::Network => "network",
        }
    }
}
