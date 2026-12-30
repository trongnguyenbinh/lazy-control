use crate::Broken;
use crate::message::{Kind, Message, ensure, object, text, whole};
use serde_json::{Value, json};

pub const VERSION: i64 = 4;
const MAX_NAME: usize = 64;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Purpose {
    Pair,
    Session,
    Data,
    Files,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Device {
    Pc,
    Phone,
}

impl Device {
    pub fn wire(self) -> &'static str {
        match self {
            Device::Pc => "pc",
            Device::Phone => "phone",
        }
    }

    pub fn of(name: Option<&Value>) -> Device {
        if name.and_then(Value::as_str) == Some("phone") { Device::Phone } else { Device::Pc }
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Hello {
    pub version: i64,
    pub name: String,
    pub purpose: Purpose,
    pub session: String,
    pub device: Device,
}

impl Hello {
    pub fn read(content: &[u8]) -> Result<Hello, Broken> {
        let fields = object(content)?;
        let version = whole(fields.get("version").unwrap_or(&Value::Null), 1, i64::MAX)?;
        let purpose = match text(&fields, "purpose")? {
            "pair" => Purpose::Pair,
            "session" => Purpose::Session,
            "data" => Purpose::Data,
            "files" => Purpose::Files,
            _ => return Err(Broken("the purpose is not known")),
        };
        let session = text(&fields, "session")?.to_owned();
        let is_token = session.len() == 32 && session.bytes().all(|b| matches!(b, b'0'..=b'9' | b'a'..=b'f'));
        ensure(if purpose == Purpose::Pair { session.is_empty() } else { is_token }, "the session is not valid")?;
        Ok(Hello { version, name: clean_name(text(&fields, "name")?), purpose, session, device: Device::of(fields.get("kind")) })
    }

    pub fn message(&self) -> Message {
        let purpose = match self.purpose {
            Purpose::Pair => "pair",
            Purpose::Session => "session",
            Purpose::Data => "data",
            Purpose::Files => "files",
        };
        Message::json(
            Kind::Hello,
            json!({ "version": self.version, "name": self.name, "purpose": purpose, "session": self.session, "kind": self.device.wire() }),
        )
    }
}

pub fn clean_name(reported: &str) -> String {
    let mut units = 0;
    let shown: String = reported.chars().filter(|c| !c.is_control() && !turns_direction(*c)).collect();
    shown
        .trim()
        .chars()
        .take_while(|c| {
            units += c.len_utf16();
            units <= MAX_NAME
        })
        .collect::<String>()
        .trim_end()
        .to_owned()
}

fn turns_direction(c: char) -> bool {
    matches!(c, '\u{061c}' | '\u{200e}' | '\u{200f}' | '\u{202a}'..='\u{202e}' | '\u{2066}'..='\u{2069}')
}
