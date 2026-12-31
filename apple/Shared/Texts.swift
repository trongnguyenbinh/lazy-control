enum Texts {
    static func fault(_ fault: PairingFault) -> String {
        switch fault {
        case .refused: t("fault.refused")
        case .crossed: t("fault.crossed")
        case .busy: t("fault.busy")
        case .timedOut: t("fault.timedOut")
        case .leftByPeer: t("fault.leftByPeer")
        case .broken: t("fault.broken")
        case .unreachable: t("fault.unreachable")
        case .badAddress: t("fault.badAddress", exampleAddress)
        }
    }

    static let exampleAddress = "192.0.2.20"
    static var unsaved: String { t("saved.not") }
    static var replaced: String { t("link.replaced") }

    static func link(_ device: DeviceView) -> String {
        if device.isReplaced { return replaced }
        return switch device.link {
        case .connected: t("link.connected")
        case .lost: t("link.lost")
        case .off: t("link.off")
        }
    }

    static func spaced(_ digits: String) -> String {
        "\(digits.prefix(3)) \(digits.dropFirst(3))"
    }
}
