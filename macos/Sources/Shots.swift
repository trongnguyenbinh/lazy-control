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

    static let journal: [JournalLine] = [
        JournalLine(at: 1_798_531_045, text: "Nghe lại Máy A sau 1,7 giây", isFault: false),
        JournalLine(at: 1_798_531_044, text: "Mạng khựng 1,0 giây, đã trả chuột phím", isFault: true),
        JournalLine(at: 1_798_531_000, text: "Bắt đầu điều khiển Máy A", isFault: false),
        JournalLine(at: 1_798_530_990, text: "Đã nối với Máy A", isFault: false),
    ]

    static func model(
        _ page: MacPage, control: ControlView = .here, pairing: PairingView = .waiting, wait: UInt32 = 0, isPaired: Bool = true,
        system: SystemRights = SystemRights(input: true, control: true, clipboard: true)
    ) -> Model {
        let rights = Rights(controls: true, getsClipboard: true, sendsClipboard: false)
        let devices = [
            DeviceView(id: "u", name: "Ubuntu mẫu", kind: .computer, link: .connected, rights: rights, side: .left, permission: .granted, takesClipboard: false, isReplaced: false),
            DeviceView(id: "p", name: "iPhone mẫu", kind: .phone, link: .connected, rights: Rights(controls: true, getsClipboard: false, sendsClipboard: true), side: nil, permission: .unknown, takesClipboard: false, isReplaced: false),
        ]
        let snapshot = Snapshot(
            name: "MacBook mẫu", devices: isPaired ? devices : [], pairing: pairing, control: control, trustWaitSeconds: wait,
            options: Options(swapsCommand: true, speedPercent: 100, shortcutModifiers: 5, shortcutUsage: 0x14), isSaved: true, isFinishing: false)
        return Model(demo: snapshot, system: system, page: page)
    }

    private static var cases: [(String, Model, Bool)] {
        let compare = PairingView.compare(name: "Ubuntu mẫu", digits: "482915", isConfirmed: false, canConfirm: true, secondsLeft: 48)
        return [
            ("devices", model(.devices), false),
            ("devices-dark-there", model(.devices, control: .there(id: "u", name: "Ubuntu mẫu")), true),
            ("devices-empty", model(.devices, isPaired: false, system: SystemRights()), false),
            ("pair", model(.pair), false),
            ("pair-compare", model(.pair, pairing: compare), false),
            ("pair-fault", model(.pair, pairing: .failed(fault: .leftByPeer)), true),
            ("pair-done", model(.pair, pairing: .paired(id: "u", name: "Ubuntu mẫu")), false),
            ("rights", model(.rights), false),
            ("rights-guest", model(.rights, control: .guest(id: "p", name: "iPhone mẫu"), wait: 60), true),
            ("keys", model(.keys), false),
            ("journal", model(.journal), false),
            ("setup", model(.setup, system: SystemRights()), false),
        ]
    }
}
