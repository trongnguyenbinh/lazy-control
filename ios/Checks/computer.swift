import Foundation

final class Hands: Platform, @unchecked Sendable {
    static let deletesBeforeDrop = 25
    private let lock = NSLock()
    private var deletes = 0
    private var hasDropped = false

    var mustDrop: Bool {
        lock.withLock {
            guard deletes >= Self.deletesBeforeDrop, !hasDropped else { return false }
            hasDropped = true
            return true
        }
    }

    func changed() {}
    func capture() {}
    func free(x: Double, y: Double) {}

    func play(played: Played, ticket: Ticket) {
        guard ticket.starts() else { return }
        if case let .key(usage, true) = played { lock.withLock { deletes = usage == 0x2a ? deletes + 1 : 0 } }
        switch played {
        case let .text(text): report("text of \(text.count) characters, expected: \(["Tiếng Việt có dấu", "đ", "ê", "ế"].contains(text)) \(text.count == 1 ? text : "")")
        case .move: report("move")
        case .scroll: report("scroll")
        case let .button(button, down, _, _): report("button \(button) \(down ? "down" : "up")")
        case let .gesture(gesture): report("gesture \(gesture)")
        default: report("\(played)")
        }
    }

    func setClipboard(text: String) {
        report("clipboard of \(text.count) characters, expected: \(text == "từ iPhone")")
    }
}

@Sendable func report(_ line: String) {
    print(line)
    fflush(stdout)
}

@main struct Computer {
    static func main() async throws {
        let folder = FileManager.default.temporaryDirectory.appending(path: UUID().uuidString).path()
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let hands = Hands()
        let open = {
            let engine = try Engine(
                setup: Setup(folder: folder, name: "Test Mac", kind: .computer, listen: "127.0.0.1:48999", defaultSide: nil, certificate: nil, key: nil),
                platform: hands
            )
            engine.setHost(host: .ready)
            engine.setScreens(screens: [ScreenRect(x: 0, y: 0, width: 1600, height: 1000)])
            return engine
        }
        var engine = try open()
        engine.openPairing(isOpen: true)
        report("waiting on 127.0.0.1:\(engine.port())")
        var link = LinkState.off
        for _ in 0..<2500 {
            if hands.mustDrop {
                engine.close()
                report("dropped")
                try await Task.sleep(for: .seconds(2))
                engine = try open()
                report("back")
            }
            let now = engine.snapshot()
            if case let .compare(_, digits, false, true, _) = now.pairing, engine.confirm(digits: digits) { report("confirmed") }
            if let phone = now.devices.first {
                if phone.link != link {
                    link = phone.link
                    report("\(link)")
                }
                if !phone.rights.controls, link == .connected {
                    try await Task.sleep(for: .seconds(6))
                    for right in [Right.getsClipboard, .sendsClipboard, .controls] { engine.allow(id: phone.id, right: right, isOn: true) }
                    report("allowed")
                    try await Task.sleep(for: .seconds(1))
                }
            }
            try await Task.sleep(for: .milliseconds(200))
        }
        engine.close()
    }
}
