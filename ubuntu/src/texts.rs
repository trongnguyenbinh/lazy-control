use lazy_app::{ControlView, DeviceKind, DeviceView, LinkState, Options, PairingFault, Permission, Side, Snapshot, say, t};

pub const EXAMPLE: &str = "192.0.2.20";

pub fn fault(fault: PairingFault) -> String {
    match fault {
        PairingFault::Refused => t("fault.refused"),
        PairingFault::Crossed => t("fault.crossed"),
        PairingFault::Busy => t("fault.busy"),
        PairingFault::TimedOut => t("fault.timedOut"),
        PairingFault::LeftByPeer => t("fault.leftByPeer"),
        PairingFault::Broken => t("fault.broken"),
        PairingFault::Unreachable => t("fault.unreachable"),
        PairingFault::BadAddress => return say("fault.badAddress", &[EXAMPLE]),
    }
    .into()
}

pub fn link(device: &DeviceView) -> &'static str {
    match device.link {
        _ if device.is_replaced => t("link.replaced"),
        LinkState::Connected if device.kind == DeviceKind::Phone => t("link.connectedPhone"),
        LinkState::Connected if device.permission == Permission::Denied => t("link.connectedNotAllowed"),
        LinkState::Connected => t("link.connected"),
        LinkState::Lost => t("link.lost"),
        LinkState::Off => t("link.off"),
    }
}

pub fn is_away(snapshot: &Snapshot) -> bool {
    snapshot.control != ControlView::Here || snapshot.is_finishing
}

pub fn control(snapshot: &Snapshot) -> String {
    match &snapshot.control {
        ControlView::Here if snapshot.is_finishing => t("control.finishing").into(),
        ControlView::Here => t("control.here").into(),
        ControlView::There { name, .. } => say("control.there", &[name]),
        ControlView::Guest { name, .. } => say("control.guest", &[name]),
    }
}

pub fn side(side: Side) -> &'static str {
    match side {
        Side::Left => t("word.left"),
        Side::Top => t("word.top"),
        Side::Right => t("word.right"),
        Side::Bottom => t("word.bottom"),
    }
}

pub fn status(snapshot: &Snapshot) -> String {
    if is_away(snapshot) { control(snapshot) } else { t("control.ready").into() }
}

pub fn opposite(side: Side) -> Side {
    match side {
        Side::Left => Side::Right,
        Side::Top => Side::Bottom,
        Side::Right => Side::Left,
        Side::Bottom => Side::Top,
    }
}

pub fn spaced(digits: &str) -> String {
    format!("{} {}", &digits[..3.min(digits.len())], &digits[3.min(digits.len())..])
}

pub fn shortcut(options: &Options) -> String {
    let names = [(0x11, "Ctrl"), (0x44, "Alt"), (0x22, "Shift"), (0x88, "Super")];
    let mut parts: Vec<String> = names.iter().filter(|(bits, _)| options.shortcut_modifiers & bits != 0).map(|(_, name)| name.to_string()).collect();
    parts.push(match options.shortcut_usage {
        usage @ 0x04..=0x1d => char::from(b'A' + usage - 0x04).to_string(),
        usage @ 0x1e..=0x26 => (usage - 0x1d).to_string(),
        _ => "0".into(),
    });
    parts.join("+")
}
