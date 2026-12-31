import AppKit

enum Shortcut {
    private static let signs: [(UInt8, NSEvent.ModifierFlags, String)] = [
        (0x01, .control, "⌃"), (0x04, .option, "⌥"), (0x02, .shift, "⇧"), (0x08, .command, "⌘"),
    ]

    static func text(_ options: Options) -> String {
        let signs = signs.filter { options.shortcutModifiers & ($0.0 | $0.0 << 4) != 0 }.map(\.2).joined()
        return signs + letter(options.shortcutUsage)
    }

    static func readAny(_ event: NSEvent) -> (modifiers: UInt8, usage: UInt8)? {
        guard let usage = usageOfMacKey(code: event.keyCode), 0x04...0x65 ~= usage else { return nil }
        let modifiers = signs.reduce(UInt8(0)) { event.modifierFlags.contains($1.1) ? $0 | $1.0 : $0 }
        return modifiers != 0 || 0x3a...0x45 ~= usage ? (modifiers, usage) : nil
    }

    static func here(_ modifiers: UInt8, _ usage: UInt8) -> String {
        signs.filter { modifiers & ($0.0 | $0.0 << 4) != 0 }.map(\.2).joined() + key(usage)
    }

    static func there(_ modifiers: UInt8, _ usage: UInt8?) -> String {
        let names: [(UInt8, String)] = [(0x01, "Ctrl"), (0x08, "Super"), (0x04, "Alt"), (0x02, "Shift")]
        return (names.filter { modifiers & ($0.0 | $0.0 << 4) != 0 }.map(\.1) + (usage.map { [key($0)] } ?? [])).joined(separator: "+")
    }

    static func key(_ usage: UInt8) -> String {
        let named: [UInt8: String] = [
            0x28: "Enter", 0x29: "Esc", 0x2a: "Backspace", 0x2b: "Tab", 0x2c: words(key: "key.space", values: []), 0x2d: "-", 0x2e: "=", 0x2f: "[", 0x30: "]", 0x31: "\\",
            0x33: ";", 0x34: "'", 0x35: "`", 0x36: ",", 0x37: ".", 0x38: "/", 0x39: "Caps Lock", 0x4a: "Home", 0x4b: "Page Up", 0x4c: "Delete",
            0x4d: "End", 0x4e: "Page Down", 0x4f: "→", 0x50: "←", 0x51: "↓", 0x52: "↑",
        ]
        if 0x3a...0x45 ~= usage { return "F\(usage - 0x39)" }
        return named[usage] ?? (0x04...0x27 ~= usage ? letter(usage) : words(key: "key.other", values: ["\(usage)"]))
    }

    static func read(_ event: NSEvent) -> (modifiers: UInt8, usage: UInt8)? {
        guard let usage = usageOfMacKey(code: event.keyCode), 0x04...0x27 ~= usage else { return nil }
        let modifiers = signs.reduce(UInt8(0)) { event.modifierFlags.contains($1.1) ? $0 | $1.0 : $0 }
        return modifiers.nonzeroBitCount >= 2 ? (modifiers, usage) : nil
    }

    static func isPressed(_ event: CGEvent, _ options: Options) -> Bool {
        let flags: [(UInt8, CGEventFlags)] = [(0x01, .maskControl), (0x04, .maskAlternate), (0x02, .maskShift), (0x08, .maskCommand)]
        let held = flags.reduce(UInt8(0)) { event.flags.contains($1.1) ? $0 | $1.0 : $0 }
        let wanted = (options.shortcutModifiers | options.shortcutModifiers >> 4) & 0x0f
        let code = UInt16(truncatingIfNeeded: event.getIntegerValueField(.keyboardEventKeycode))
        return held == wanted && usageOfMacKey(code: code) == options.shortcutUsage
    }

    private static func letter(_ usage: UInt8) -> String {
        switch usage {
        case 0x04...0x1d: String(UnicodeScalar(65 + usage - 0x04))
        case 0x1e...0x26: String(usage - 0x1d)
        default: "0"
        }
    }
}
