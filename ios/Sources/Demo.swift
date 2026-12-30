enum Demo: String, CaseIterable {
    case pad, full, type, keys, computers, settings, journal, coach, denied, lost, stuck, unpaired, pair, compare

    var page: Page {
        switch self {
        case .full: .full
        case .type: .type
        case .keys: .keys
        default: .pad
        }
    }

    var panel: Panel? { Panel(rawValue: rawValue) }

    static let lines = [
        JournalLine(at: 1_798_531_045, text: "Nghe lại Máy A sau 1,7 giây", isFault: false),
        JournalLine(at: 1_798_531_044, text: "Mạng khựng 1,0 giây, đã trả chuột phím", isFault: true),
        JournalLine(at: 1_798_530_990, text: "Đã nối với Máy A", isFault: false),
    ]
    var isPairing: Bool { self == .pair || self == .compare }

    var snapshot: Snapshot {
        Snapshot(
            name: "iPhone mẫu",
            devices: self == .unpaired ? [] : [computer("mac", "MacBook mẫu"), computer("ubuntu", "Ubuntu mẫu")],
            pairing: self == .compare
                ? .compare(name: "Ubuntu mẫu", digits: "482915", isConfirmed: false, canConfirm: true, secondsLeft: 48)
                : .closed,
            control: .here,
            trustWaitSeconds: 0,
            options: Options(swapsCommand: true, speedPercent: 100, shortcutModifiers: 5, shortcutUsage: 0x14),
            isSaved: true, isFinishing: false
        )
    }

    private func computer(_ id: String, _ name: String) -> DeviceView {
        DeviceView(
            id: id,
            name: name,
            kind: .computer,
            link: self == .lost || self == .stuck ? .lost : .connected,
            rights: Rights(controls: false, getsClipboard: true, sendsClipboard: true),
            side: nil,
            permission: self == .denied ? .denied : .granted,
            takesClipboard: self != .denied,
            isReplaced: false
        )
    }
}
