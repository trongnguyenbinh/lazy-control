import SwiftUI

@MainActor
enum Shots {
    static func write(to folder: URL) {
        let size = NSRect(x: 0, y: 0, width: 1000, height: 720)
        for (name, model) in cases {
            for (look, isDark) in [("light", false), ("dark", true)] { write(model, isDark, size, to: folder.appending(path: "\(name)-\(look).png")) }
        }
        for (look, isDark) in [("light", false), ("dark", true)] {
            write(model(.home), isDark, NSRect(x: 0, y: 0, width: 780, height: 600), to: folder.appending(path: "home-small-\(look).png"))
        }
        exit(0)
    }

    private static func write(_ model: Model, _ isDark: Bool, _ size: NSRect, to place: URL) {
        let view = NSHostingView(rootView: MainWindow(model: model).frame(width: size.width, height: size.height))
        view.frame = size
        let window = NSWindow(contentRect: size, styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
        (window.titleVisibility, window.titlebarAppearsTransparent) = (.hidden, true)
        window.appearance = NSAppearance(named: isDark ? .darkAqua : .aqua)
        window.contentView = view
        view.layoutSubtreeIfNeeded()
        RunLoop.main.run(until: .now + 0.3)
        guard let frame = view.superview, let image = frame.bitmapImageRepForCachingDisplay(in: frame.bounds) else { return }
        frame.cacheDisplay(in: frame.bounds, to: image)
        try? image.representation(using: .png, properties: [:])?.write(to: place)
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

    private static var cases: [(String, Model)] {
        let compare = PairingView.compare(name: "Ubuntu", digits: "482915", isConfirmed: false, canConfirm: true, secondsLeft: 48)
        let finding = model(.home)
        finding.isFinding = true
        return [
            ("home", model(.home)),
            ("home-there", model(.home, control: .there(id: "u", name: "Ubuntu"))),
            ("home-empty", model(.home, isPaired: false, system: SystemRights())),
            ("find", finding),
            ("devices", model(.devices)),
            ("pair", model(.pair)),
            ("pair-compare", model(.pair, pairing: compare)),
            ("pair-fault", model(.pair, pairing: .failed(fault: .leftByPeer))),
            ("pair-done", model(.pair, pairing: .paired(id: "u", name: "Ubuntu"))),
            ("rights", model(.rights)),
            ("rights-guest", model(.rights, control: .guest(id: "p", name: "iPhone"), wait: 60)),
            ("keys", model(.keys)),
            ("journal", model(.journal)),
            ("setup", model(.setup, system: SystemRights())),
        ]
    }
}
