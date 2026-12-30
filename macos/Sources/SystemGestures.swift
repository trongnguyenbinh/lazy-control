import AppKit
import CoreGraphics

struct SystemShortcut: Equatable {
    let code: CGKeyCode
    let flags: CGEventFlags

    private static let arrow: UInt64 = CGEventFlags.maskControl.rawValue | CGEventFlags.maskSecondaryFn.rawValue
    private static let known: [Gesture: (id: String, usual: SystemShortcut?)] = [
        .spaceLeft: ("79", SystemShortcut(code: 123, flags: CGEventFlags(rawValue: arrow))),
        .spaceRight: ("81", SystemShortcut(code: 124, flags: CGEventFlags(rawValue: arrow))),
        .overview: ("32", SystemShortcut(code: 126, flags: CGEventFlags(rawValue: arrow))),
        .appWindows: ("33", SystemShortcut(code: 125, flags: CGEventFlags(rawValue: arrow))),
        .showDesktop: ("36", SystemShortcut(code: 103, flags: .maskSecondaryFn)),
        .apps: ("160", nil),
    ]
    private static let inApps: [Gesture: SystemShortcut] = [
        .back: SystemShortcut(code: 33, flags: .maskCommand), .forward: SystemShortcut(code: 30, flags: .maskCommand),
        .zoomIn: SystemShortcut(code: 24, flags: .maskCommand), .zoomOut: SystemShortcut(code: 27, flags: .maskCommand),
    ]

    static var saved: [String: Any] {
        CFPreferencesAppSynchronize("com.apple.symbolichotkeys" as CFString)
        return CFPreferencesCopyAppValue("AppleSymbolicHotKeys" as CFString, "com.apple.symbolichotkeys" as CFString) as? [String: Any] ?? [:]
    }

    static func of(_ gesture: Gesture, in saved: [String: Any]) -> SystemShortcut? {
        if let own = inApps[gesture] { return own }
        guard let (id, usual) = known[gesture] else { return nil }
        guard let entry = saved[id] as? [String: Any] else { return usual }
        guard (entry["enabled"] as? NSNumber)?.boolValue ?? true else { return nil }
        guard let numbers = (entry["value"] as? [String: Any])?["parameters"] as? [NSNumber], numbers.count == 3 else { return usual }
        guard let code = CGKeyCode(exactly: numbers[1]), code != 0xffff else { return nil }
        return SystemShortcut(code: code, flags: CGEventFlags(rawValue: numbers[2].uint64Value))
    }

    static func app(for gesture: Gesture) -> URL? {
        let paths: [String] = switch gesture {
        case .apps: ["/System/Applications/Apps.app", "/System/Applications/Launchpad.app"]
        case .overview: ["/System/Applications/Mission Control.app"]
        default: []
        }
        return paths.first(where: FileManager.default.fileExists).map { URL(filePath: $0) }
    }
}

struct SmoothScroll {
    static let pixelsPerStep = 20.0
    private static let share = 0.22
    private var rest = (vertical: 0.0, horizontal: 0.0)

    mutating func add(vertical: Int, horizontal: Int) {
        rest.vertical += Double(vertical) * Self.pixelsPerStep
        rest.horizontal += Double(horizontal) * Self.pixelsPerStep
    }

    mutating func next() -> (vertical: Int32, horizontal: Int32)? {
        let part = (vertical: Self.part(rest.vertical), horizontal: Self.part(rest.horizontal))
        guard part.vertical != 0 || part.horizontal != 0 else { return nil }
        rest.vertical -= part.vertical
        rest.horizontal -= part.horizontal
        return (Int32(part.vertical), Int32(part.horizontal))
    }

    private static func part(_ rest: Double) -> Double {
        let some = (rest * share).rounded(.awayFromZero)
        return abs(some) > abs(rest) ? rest.rounded(.towardZero) : some
    }
}
