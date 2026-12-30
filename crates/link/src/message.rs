use crate::Broken;
use serde_json::{Map, Value};

const HEADER: usize = 5;
const MAX_UNKNOWN: usize = 65_536;
const MAX_TEXT: usize = 1_048_576;
const MAX_PICTURE: usize = 10_485_760;
const MAX_PIXELS: u64 = 64_000_000;
const MAX_WRITE_UNITS: usize = 5000;
const MAX_WAKE: usize = 8;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Connection {
    Hello,
    Pair,
    Session,
    Data,
}

#[repr(u8)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Kind {
    Hello = 1,
    PairHash = 2,
    PairNumber = 3,
    PairConfirm = 4,
    Alive = 5,
    Enter = 6,
    EnterReply = 7,
    Leave = 8,
    Report = 9,
    Edge = 10,
    TakeBack = 11,
    Blocked = 12,
    Place = 13,
    Text = 14,
    Picture = 15,
    FilesOn = 16,
    ManageState = 24,
    Manage = 25,
    ManageReply = 26,
    ControlState = 27,
    Write = 28,
    ClipboardOn = 29,
}

impl Kind {
    pub fn of(number: u8) -> Option<Kind> {
        use Kind::*;
        [
            Hello,
            PairHash,
            PairNumber,
            PairConfirm,
            Alive,
            Enter,
            EnterReply,
            Leave,
            Report,
            Edge,
            TakeBack,
            Blocked,
            Place,
            Text,
            Picture,
            FilesOn,
            ManageState,
            Manage,
            ManageReply,
            ControlState,
            Write,
            ClipboardOn,
        ]
        .into_iter()
        .find(|kind| *kind as u8 == number)
    }

    fn connection(self) -> Connection {
        match self {
            Kind::Hello => Connection::Hello,
            Kind::PairHash | Kind::PairNumber | Kind::PairConfirm => Connection::Pair,
            Kind::Text | Kind::Picture => Connection::Data,
            _ => Connection::Session,
        }
    }

    fn fits(self, size: usize) -> bool {
        match self {
            Kind::Hello | Kind::ManageState => size <= 1024,
            Kind::PairHash | Kind::PairNumber => size == 32,
            Kind::PairConfirm | Kind::Alive | Kind::Leave | Kind::TakeBack => size == 0,
            Kind::Enter | Kind::Manage => size <= 256,
            Kind::EnterReply | Kind::Blocked | Kind::Place | Kind::FilesOn | Kind::ClipboardOn => size == 1,
            Kind::Report => (1..=9).contains(&size),
            Kind::Edge => size == 8,
            Kind::Text => size <= MAX_TEXT,
            Kind::Picture => size <= MAX_PICTURE,
            Kind::ManageReply | Kind::ControlState => size <= 128,
            Kind::Write => (1..=15_000).contains(&size),
        }
    }
}

fn skips(number: u8, size: usize, connection: Connection) -> bool {
    match number {
        0 | 19..=23 => false,
        17 => connection == Connection::Session && size <= 4096,
        18 => connection == Connection::Session && size <= 128,
        _ => size <= MAX_UNKNOWN,
    }
}

#[derive(Clone, PartialEq, Eq)]
pub struct Message {
    pub kind: Kind,
    pub content: Vec<u8>,
}

impl std::fmt::Debug for Message {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        write!(f, "{:?}", self.kind)
    }
}

impl Message {
    pub fn new(kind: Kind, content: impl Into<Vec<u8>>) -> Message {
        Message { kind, content: content.into() }
    }

    pub fn flag(kind: Kind, on: bool) -> Message {
        Message::new(kind, [on as u8])
    }

    pub fn json(kind: Kind, value: Value) -> Message {
        Message::new(kind, value.to_string())
    }

    pub fn pack(&self) -> Vec<u8> {
        assert!(self.kind.fits(self.content.len()), "{:?} cannot hold {} bytes", self.kind, self.content.len());
        let mut whole = Vec::with_capacity(HEADER + self.content.len());
        whole.extend((self.content.len() as u32).to_le_bytes());
        whole.push(self.kind as u8);
        whole.extend(&self.content);
        whole
    }

    pub fn is_on(&self) -> bool {
        self.content == [1]
    }

    pub fn check(&self) -> Result<(), Broken> {
        match self.kind {
            Kind::Hello => crate::hello::Hello::read(&self.content).map(drop),
            Kind::Enter => Enter::read(&self.content).map(drop),
            Kind::Report => report(&self.content),
            Kind::Edge => fraction(f64::from_le_bytes(self.content[..].try_into().map_err(|_| Broken("edge size"))?)).map(drop),
            Kind::EnterReply | Kind::Blocked | Kind::FilesOn | Kind::ClipboardOn => ensure(self.content[0] <= 1, "a flag is neither 0 nor 1"),
            Kind::Place => ensure(self.content[0] <= 3, "an edge is not known"),
            Kind::Write => written(&self.content),
            Kind::ControlState => ControlState::read(&self.content).map(drop),
            Kind::ManageState => manage_state(&self.content),
            Kind::Manage => manage(&self.content),
            Kind::ManageReply => manage_reply(&self.content),
            Kind::PairHash | Kind::PairNumber | Kind::PairConfirm | Kind::Alive | Kind::Leave | Kind::TakeBack | Kind::Text | Kind::Picture => Ok(()),
        }
    }
}

#[derive(Default)]
pub struct Decoder {
    waiting: Vec<u8>,
    skip: usize,
}

impl Decoder {
    pub fn feed(&mut self, bytes: &[u8]) {
        let skipped = self.skip.min(bytes.len());
        self.skip -= skipped;
        self.waiting.extend_from_slice(&bytes[skipped..]);
    }

    pub fn next(&mut self, connection: Connection) -> Result<Option<Message>, Broken> {
        loop {
            if self.waiting.len() < HEADER {
                return Ok(None);
            }
            let size = u32::from_le_bytes([self.waiting[0], self.waiting[1], self.waiting[2], self.waiting[3]]) as usize;
            let number = self.waiting[4];
            let Some(kind) = Kind::of(number) else {
                ensure(skips(number, size, connection), "a type or size is not allowed")?;
                let there = size.min(self.waiting.len() - HEADER);
                self.waiting.drain(..HEADER + there);
                self.skip = size - there;
                continue;
            };
            ensure(kind.connection() == connection, "a message is on the wrong connection")?;
            ensure(kind.fits(size), "a size is not allowed")?;
            if self.waiting.len() < HEADER + size {
                return Ok(None);
            }
            let content = self.waiting[HEADER..HEADER + size].to_vec();
            self.waiting.drain(..HEADER + size);
            let message = Message { kind, content };
            message.check()?;
            return Ok(Some(message));
        }
    }
}

#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Enter {
    pub edge: Option<u8>,
    pub fraction: f64,
}

impl Enter {
    pub fn read(content: &[u8]) -> Result<Enter, Broken> {
        let fields = object(content)?;
        let edge = match fields.get("edge") {
            None | Some(Value::Null) => None,
            Some(edge) => Some(whole(edge, 0, 3)? as u8),
        };
        let fraction = fraction(fields.get("fraction").and_then(Value::as_f64).ok_or(Broken("enter has no fraction"))?)?;
        Ok(Enter { edge, fraction })
    }

    pub fn message(self) -> Message {
        let mut fields = Map::new();
        if let Some(edge) = self.edge {
            fields.insert("edge".into(), edge.into());
        }
        fields.insert("fraction".into(), self.fraction.into());
        Message::json(Kind::Enter, fields.into())
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Readiness {
    Off,
    Locked,
    Ready,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct ControlState {
    pub readiness: Readiness,
    pub typing: bool,
}

impl ControlState {
    pub fn read(content: &[u8]) -> Result<ControlState, Broken> {
        let fields = object(content)?;
        let readiness = match text(&fields, "state")? {
            "ready" => Readiness::Ready,
            "locked" => Readiness::Locked,
            _ => Readiness::Off,
        };
        Ok(ControlState { readiness, typing: flag(&fields, "typing")? })
    }

    pub fn message(self) -> Message {
        let state = match self.readiness {
            Readiness::Off => "off",
            Readiness::Locked => "locked",
            Readiness::Ready => "ready",
        };
        Message::json(Kind::ControlState, serde_json::json!({ "state": state, "typing": self.typing }))
    }
}

pub fn is_clipboard(kind: Kind, content: &[u8]) -> bool {
    match kind {
        Kind::Text => !content.is_empty() && content.len() <= MAX_TEXT && std::str::from_utf8(content).is_ok(),
        Kind::Picture => {
            const START: &[u8] = b"\x89PNG\r\n\x1a\n\0\0\0\x0dIHDR";
            if content.len() < 24 || content.len() > MAX_PICTURE || !content.starts_with(START) {
                return false;
            }
            let side = |at: usize| u32::from_be_bytes([content[at], content[at + 1], content[at + 2], content[at + 3]]) as u64;
            (1..=MAX_PIXELS).contains(&(side(16) * side(20)))
        }
        _ => false,
    }
}

pub(crate) fn ensure(holds: bool, fault: &'static str) -> Result<(), Broken> {
    if holds { Ok(()) } else { Err(Broken(fault)) }
}

pub(crate) fn object(content: &[u8]) -> Result<Map<String, Value>, Broken> {
    match serde_json::from_slice(content) {
        Ok(Value::Object(fields)) => Ok(fields),
        _ => Err(Broken("the content is not a JSON object")),
    }
}

pub(crate) fn text<'a>(fields: &'a Map<String, Value>, name: &str) -> Result<&'a str, Broken> {
    fields.get(name).and_then(Value::as_str).ok_or(Broken("a text is missing"))
}

fn flag(fields: &Map<String, Value>, name: &str) -> Result<bool, Broken> {
    fields.get(name).and_then(Value::as_bool).ok_or(Broken("a flag is missing"))
}

pub(crate) fn whole(value: &Value, least: i64, most: i64) -> Result<i64, Broken> {
    value.as_i64().filter(|number| (least..=most).contains(number)).ok_or(Broken("a number is outside its range"))
}

fn optional_whole(fields: &Map<String, Value>, name: &str, most: i64) -> Result<(), Broken> {
    fields.get(name).map_or(Ok(()), |value| whole(value, 0, most).map(drop))
}

fn fraction(value: f64) -> Result<f64, Broken> {
    if (0.0..=1.0).contains(&value) { Ok(value) } else { Err(Broken("a fraction is outside 0 to 1")) }
}

fn report(content: &[u8]) -> Result<(), Broken> {
    ensure(matches!((content[0], content.len()), (1, 9) | (2, 8) | (3, 3)), "a report has the wrong number or length")
}

fn written(content: &[u8]) -> Result<(), Broken> {
    let text = std::str::from_utf8(content).map_err(|_| Broken("the text is not UTF-8"))?;
    ensure(text.encode_utf16().count() <= MAX_WRITE_UNITS, "the text is too long")?;
    ensure(text.chars().all(|c| matches!(c, '\n' | '\t') || !c.is_control()), "the text has a control character")
}

fn is_wake_address(value: &Value) -> bool {
    let Some(address) = value.as_str() else { return false };
    address.len() == 12
        && address.bytes().all(|b| matches!(b, b'0'..=b'9' | b'a'..=b'f'))
        && address.bytes().any(|b| b != b'0')
        && u8::from_str_radix(&address[..2], 16).is_ok_and(|first| first & 1 == 0)
}

fn manage_state(content: &[u8]) -> Result<(), Broken> {
    let fields = object(content)?;
    if !flag(&fields, "allowed")? {
        return Ok(());
    }
    for name in ["canSleep", "locked", "ringing"] {
        flag(&fields, name)?;
    }
    for name in ["charging", "muted"] {
        ensure(fields.get(name).is_none_or(Value::is_boolean), "a flag has the wrong type")?;
    }
    optional_whole(&fields, "battery", 100)?;
    optional_whole(&fields, "volume", 100)?;
    if fields.contains_key("countdown") {
        ensure(matches!(text(&fields, "countdown")?, "restart" | "shutDown"), "a countdown is not known")?;
    }
    let wake = fields.get("wake").and_then(Value::as_array).ok_or(Broken("wake is missing"))?;
    ensure(wake.len() <= MAX_WAKE && wake.iter().all(is_wake_address), "a wake address is not valid")
}

fn manage(content: &[u8]) -> Result<(), Broken> {
    let fields = object(content)?;
    request_of(&fields)?;
    if text(&fields, "action")? == "volume" {
        whole(fields.get("value").unwrap_or(&Value::Null), 0, 100)?;
    }
    Ok(())
}

fn request_of(fields: &Map<String, Value>) -> Result<i64, Broken> {
    whole(fields.get("request").unwrap_or(&Value::Null), 1, i32::MAX as i64)
}

pub fn refusal_of_manage(content: &[u8]) -> Result<Message, Broken> {
    let request = request_of(&object(content)?)?;
    Ok(Message::json(Kind::ManageReply, serde_json::json!({ "request": request, "result": "refused", "reason": "notAllowed" })))
}

fn manage_reply(content: &[u8]) -> Result<(), Broken> {
    let fields = object(content)?;
    request_of(&fields)?;
    match text(&fields, "result")? {
        "accepted" | "ending" | "cancelled" => Ok(()),
        "refused" | "failed" => {
            ensure(matches!(text(&fields, "reason")?, "notAllowed" | "busy" | "unavailable" | "locked" | "stopped" | "error"), "a reason is not known")
        }
        _ => Err(Broken("a result is not known")),
    }
}
