use lazy_app::{ControlView, LinkState, Options, PairingFault, Side, Snapshot};

pub fn fault(fault: PairingFault) -> &'static str {
    match fault {
        PairingFault::Refused => "Máy này đã hủy ghép.",
        PairingFault::Crossed => "Hai máy cùng gọi nhau nên máy này nhường lượt. Thử lại.",
        PairingFault::Busy => "Máy này đang ghép dở, hoặc đang hay vừa bị điều khiển. Chờ 60 giây rồi thử lại.",
        PairingFault::TimedOut => "Đã quá 60 giây.",
        PairingFault::LeftByPeer => "Máy kia đã hủy, bị ngắt, hoặc chưa mở trang Thêm máy.",
        PairingFault::Broken => "Máy kia gửi dữ liệu sai nên việc ghép bị dừng.",
        PairingFault::Unreachable => "Không gọi được máy kia. Kiểm tra địa chỉ, và mở trang Thêm máy trên máy đó.",
        PairingFault::BadAddress => "Đây chưa phải địa chỉ. Nhập dạng 192.0.2.20 hoặc tên máy.",
    }
}

pub const UNSAVED: &str = "Chưa lưu được thay đổi vừa rồi, nên mở lại app là thiết lập và quyền cũ quay về. Kiểm tra dung lượng ổ đĩa rồi đổi lại.";
pub const REPLACED: &str = "Một máy khác đang trả lời ở địa chỉ đã lưu, nên app không nối. Nếu bạn vừa cài lại máy này thì bỏ ghép rồi ghép lại.";

pub fn link(link: LinkState) -> &'static str {
    match link {
        LinkState::Connected => "Đã kết nối",
        LinkState::Lost => "Mất kết nối, đang thử lại",
        LinkState::Off => "Đã ngắt kết nối",
    }
}

pub fn control(snapshot: &Snapshot) -> String {
    match &snapshot.control {
        ControlView::Here if snapshot.is_finishing => "Đang gõ nốt chữ vừa nhận".into(),
        ControlView::Here => "Chuột phím đang ở máy này".into(),
        ControlView::There { name, .. } => format!("Đang điều khiển {name}"),
        ControlView::Guest { name, .. } => format!("{name} đang điều khiển máy này"),
    }
}

pub fn side(side: Side) -> &'static str {
    match side {
        Side::Left => "trái",
        Side::Top => "trên",
        Side::Right => "phải",
        Side::Bottom => "dưới",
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
