enum Demo: String, CaseIterable {
    case tour, pad, full, type, keys, computers, settings, journal, coach, denied, lost, stuck, unpaired, pair, compare

    var page: Page {
        switch self {
        case .full: .full
        case .type: .type
        case .keys: .keys
        default: .pad
        }
    }

    var panel: Panel? { Panel(rawValue: rawValue) }

    static var lines: [JournalLine] {[
        JournalLine(at: 1_798_531_045, text: words(key: "event.heard", values: [words(key: "event.computer", values: ["A"]), "1.7"]), isFault: false),
        JournalLine(at: 1_798_531_044, text: words(key: "event.quiet", values: ["1.0"]), isFault: true),
        JournalLine(at: 1_798_530_990, text: words(key: "event.connected", values: [words(key: "event.computer", values: ["A"])]), isFault: false),
    ]}
    var isPairing: Bool { self == .pair || self == .compare }

    var snapshot: Snapshot {
        Snapshot(
            name: "My iPhone",
            devices: devices,
            pairing: self == .compare
                ? .compare(name: "Ubuntu", digits: "482915", isConfirmed: false, canConfirm: true, secondsLeft: 48)
                : .closed,
            control: .here,
            trustWaitSeconds: 0,
            options: Options(swapsCommand: true, speedPercent: 100, shortcutModifiers: 5, shortcutUsage: 0x14),
            isSaved: true, isFinishing: false
        )
    }

    private var devices: [DeviceView] {
        switch self {
        case .unpaired: []
        case .tour: [computer("tour", words(key: "tour.computer", values: []))]
        default: [computer("mac", "MacBook"), computer("ubuntu", "Ubuntu")]
        }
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
