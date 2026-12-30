pub mod guard;
pub mod hello;
pub mod identity;
pub mod known;
pub mod message;
pub mod node;
pub mod pairing;
mod session;
pub mod session_end;
pub mod times;
pub mod tls;
pub mod turn;
pub mod typing;

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Broken(pub &'static str);

impl std::fmt::Display for Broken {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.write_str(self.0)
    }
}

impl std::error::Error for Broken {}

impl From<Broken> for std::io::Error {
    fn from(error: Broken) -> Self {
        std::io::Error::new(std::io::ErrorKind::InvalidData, error)
    }
}
