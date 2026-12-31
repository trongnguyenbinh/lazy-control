use crate::Ticket;
use std::sync::Arc;

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum DeviceKind {
    Computer,
    Phone,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum LinkState {
    Connected,
    Lost,
    Off,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum Side {
    Left,
    Top,
    Right,
    Bottom,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum Permission {
    Unknown,
    Denied,
    Locked,
    Granted,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum HostState {
    Ready,
    Locked,
    NotAllowed,
}

#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, uniffi::Record)]
pub struct Rights {
    pub controls: bool,
    pub gets_clipboard: bool,
    pub sends_clipboard: bool,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum Right {
    Controls,
    GetsClipboard,
    SendsClipboard,
}

impl From<Right> for lazy_link::known::Right {
    fn from(right: Right) -> Self {
        match right {
            Right::Controls => Self::Controls,
            Right::GetsClipboard => Self::GetsClipboard,
            Right::SendsClipboard => Self::SendsClipboard,
        }
    }
}

#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct DeviceView {
    pub id: String,
    pub name: String,
    pub kind: DeviceKind,
    pub link: LinkState,
    pub rights: Rights,
    pub side: Option<Side>,
    pub permission: Permission,
    pub takes_clipboard: bool,
    pub is_replaced: bool,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum PairingFault {
    Refused,
    Crossed,
    Busy,
    TimedOut,
    LeftByPeer,
    Broken,
    Unreachable,
    BadAddress,
}

#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum PairingView {
    Closed,
    Waiting,
    Calling { address: String },
    Compare { name: String, digits: String, is_confirmed: bool, can_confirm: bool, seconds_left: u32 },
    Paired { id: String, name: String },
    Failed { fault: PairingFault },
}

#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum ControlView {
    Here,
    There { id: String, name: String },
    Guest { id: String, name: String },
}

#[derive(Debug, Clone, Copy, PartialEq, uniffi::Record)]
pub struct Options {
    pub swaps_command: bool,
    pub speed_percent: u32,
    pub shortcut_modifiers: u8,
    pub shortcut_usage: u8,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Record)]
pub struct KeyShortcut {
    pub is_on: bool,
    pub from_modifiers: u8,
    pub from_usage: u8,
    pub to_modifiers: u8,
    pub to_usage: Option<u8>,
}

impl From<lazy_desk::Remap> for KeyShortcut {
    fn from(own: lazy_desk::Remap) -> Self {
        let lazy_desk::Remap { is_on, from_modifiers, from_usage, to_modifiers, to_usage } = own;
        KeyShortcut { is_on, from_modifiers, from_usage, to_modifiers, to_usage }
    }
}

impl From<KeyShortcut> for lazy_desk::Remap {
    fn from(own: KeyShortcut) -> Self {
        let KeyShortcut { is_on, from_modifiers, from_usage, to_modifiers, to_usage } = own;
        lazy_desk::Remap { is_on, from_modifiers, from_usage, to_modifiers, to_usage }
    }
}

#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct Snapshot {
    pub name: String,
    pub devices: Vec<DeviceView>,
    pub pairing: PairingView,
    pub control: ControlView,
    pub trust_wait_seconds: u32,
    pub options: Options,
    pub is_saved: bool,
    pub is_finishing: bool,
}

#[derive(Debug, Clone, Copy, PartialEq, uniffi::Record)]
pub struct ScreenRect {
    pub x: f64,
    pub y: f64,
    pub width: f64,
    pub height: f64,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum Gesture {
    Back,
    Forward,
    ZoomIn,
    ZoomOut,
    SpaceLeft,
    SpaceRight,
    Overview,
    AppWindows,
    Apps,
    ShowDesktop,
}

macro_rules! same_gestures {
    ($($name:ident),*) => {
        impl From<lazy_desk::Gesture> for Gesture {
            fn from(own: lazy_desk::Gesture) -> Self {
                match own { $(lazy_desk::Gesture::$name => Gesture::$name),* }
            }
        }

        impl From<Gesture> for lazy_desk::Gesture {
            fn from(own: Gesture) -> Self {
                match own { $(Gesture::$name => lazy_desk::Gesture::$name),* }
            }
        }
    };
}

same_gestures!(Back, Forward, ZoomIn, ZoomOut, SpaceLeft, SpaceRight, Overview, AppWindows, Apps, ShowDesktop);

#[derive(Debug, Clone, PartialEq, uniffi::Enum)]
pub enum Played {
    Stay,
    Place { x: f64, y: f64 },
    Move { x: f64, y: f64, dx: f64, dy: f64 },
    Button { button: u8, down: bool, x: f64, y: f64 },
    Scroll { vertical: i8, horizontal: i8 },
    Key { usage: u8, down: bool },
    Media { usage: u16, down: bool },
    Text { text: String },
    Gesture { gesture: Gesture },
}

#[derive(Debug, Clone, PartialEq, uniffi::Enum)]
pub enum PhoneTouch {
    Move { dx: f64, dy: f64 },
    Scroll { vertical: i32, horizontal: i32 },
    Button { button: u8, down: bool },
    Tap { modifiers: u8, usage: u8 },
    Media { usage: u16 },
    Text { text: String },
    Gesture { gesture: Gesture },
}

#[derive(Debug, uniffi::Error)]
pub enum AppError {
    Storage { reason: String },
    Network { reason: String },
}

impl std::fmt::Display for AppError {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        match self {
            AppError::Storage { reason } => write!(f, "storage: {reason}"),
            AppError::Network { reason } => write!(f, "network: {reason}"),
        }
    }
}

impl std::error::Error for AppError {}

#[uniffi::export(with_foreign)]
pub trait Platform: Send + Sync {
    fn changed(&self);
    fn capture(&self);
    fn free(&self, x: f64, y: f64);
    fn play(&self, played: Played, ticket: Arc<Ticket>);
    fn set_clipboard(&self, text: String);
}
