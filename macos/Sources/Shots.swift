import SwiftUI

@MainActor
enum Shots {
    static func write(to folder: URL) {
        for (name, model, isDark) in cases {
            let view = NSHostingView(rootView: MainWindow(model: model).frame(width: 900, height: 680))
            view.frame = NSRect(x: 0, y: 0, width: 900, height: 680)
            let window = NSWindow(contentRect: view.frame, styleMask: .borderless, backing: .buffered, defer: false)
            window.appearance = NSAppearance(named: isDark ? .darkAqua : .aqua)
            window.contentView = view
            view.layoutSubtreeIfNeeded()
            RunLoop.main.run(until: .now + 0.3)
            guard let image = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { continue }
            view.cacheDisplay(in: view.bounds, to: image)
            try? image.representation(using: .png, properties: [:])?.write(to: folder.appending(path: "\(name).png"))
        }
        exit(0)
    }

    static var journal: [JournalLine] {[
        JournalLine(at: 1_798_531_045, text: t("event.heard", t("event.computer", "A"), "1.7"), isFault: false),
        JournalLine(at: 1_798_531_044, text: t("event.quiet", "1.0"), isFault: true),
        JournalLine(at: 1_798_531_000, text: t("event.controls", t("event.computer", "A")), isFault: false),
        JournalLine(at: 1_798_530_990, text: t("event.connected", t("event.computer", "A")), isFault: false),
    ]}

    static func model(
        _ page: MacPage, control: ControlView = .here, pairing: PairingView = .waiting, wait: UInt32 = 0, isPaired: Bool = true,
        system: SystemRights = SystemRights(input: true, control: true, clipboard: true)
    ) -> Model {
        let rights = Rights(controls: true, getsClipboard: true, sendsClipboard: false)
        let devices = [
            DeviceView(id: "u", name: "Ubuntu", kind: .computer, link: .connected, rights: rights, side: .left, permission: .granted, takesClipboard: false, isReplaced: false),
            DeviceView(id: "p", name: "iPhone", kind: .phone, link: .connected, rights: Rights(controls: true, getsClipboard: false, sendsClipboard: true), side: nil, permission: .unknown, takesClipboard: false, isReplaced: false),
        ]
        let snapshot = Snapshot(
            name: "MacBook", devices: isPaired ? devices : [], pairing: pairing, control: control, trustWaitSeconds: wait,
            options: Options(swapsCommand: true, speedPercent: 100, shortcutModifiers: 5, shortcutUsage: 0x14), isSaved: true, isFinishing: false)
        return Model(demo: snapshot, system: system, page: page)
    }

    private static var cases: [(String, Model, Bool)] {
        let compare = PairingView.compare(name: "Ubuntu", digits: "482915", isConfirmed: false, canConfirm: true, secondsLeft: 48)
        return [
            ("devices", model(.devices), false),
            ("devices-dark-there", model(.devices, control: .there(id: "u", name: "Ubuntu")), true),
            ("devices-empty", model(.devices, isPaired: false, system: SystemRights()), false),
            ("pair", model(.pair), false),
            ("pair-compare", model(.pair, pairing: compare), false),
            ("pair-fault", model(.pair, pairing: .failed(fault: .leftByPeer)), true),
            ("pair-done", model(.pair, pairing: .paired(id: "u", name: "Ubuntu")), false),
            ("rights", model(.rights), false),
            ("rights-guest", model(.rights, control: .guest(id: "p", name: "iPhone"), wait: 60), true),
            ("keys", model(.keys), false),
            ("journal", model(.journal), false),
            ("setup", model(.setup, system: SystemRights()), false),
        ]
    }
}
