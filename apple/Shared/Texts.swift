enum Texts {
    static func fault(_ fault: PairingFault) -> String {
        switch fault {
        case .refused: "Máy này đã hủy ghép."
        case .crossed: "Hai máy cùng gọi nhau nên máy này nhường lượt. Thử lại."
        case .busy: "Máy này đang ghép dở, hoặc đang hay vừa bị điều khiển. Chờ 60 giây rồi thử lại."
        case .timedOut: "Đã quá 60 giây."
        case .leftByPeer: "Máy kia đã hủy, bị ngắt, hoặc chưa mở trang Thêm máy."
        case .broken: "Máy kia gửi dữ liệu sai nên việc ghép bị dừng."
        case .unreachable: "Không gọi được máy kia. Kiểm tra địa chỉ, và mở trang Thêm máy trên máy đó."
        case .badAddress: "Đây chưa phải địa chỉ. Nhập dạng 192.0.2.20 hoặc tên máy."
        }
    }

    static let unsaved = "Chưa lưu được thay đổi vừa rồi, nên mở lại app là thiết lập và quyền cũ quay về. Kiểm tra dung lượng ổ đĩa rồi đổi lại."
    static let replaced = "Một máy khác đang trả lời ở địa chỉ đã lưu, nên app không nối. Nếu bạn vừa cài lại máy này thì bỏ ghép rồi ghép lại."

    static func link(_ device: DeviceView) -> String {
        if device.isReplaced { return replaced }
        return switch device.link {
        case .connected: "Đã kết nối"
        case .lost: "Mất kết nối, đang thử lại"
        case .off: "Đã ngắt kết nối"
        }
    }

    static func spaced(_ digits: String) -> String {
        "\(digits.prefix(3)) \(digits.dropFirst(3))"
    }
}
