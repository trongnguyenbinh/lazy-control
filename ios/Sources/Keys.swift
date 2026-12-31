struct Modifier: Hashable {
    let name: String
    let bit: UInt8
}

enum KeyNames: String, CaseIterable {
    case mac = "Mac"
    case ubuntu = "Ubuntu"

    static func likely(for computer: String) -> KeyNames {
        computer.contains("Mac") ? .mac : .ubuntu
    }

    var modifiers: [Modifier] {
        switch self {
        case .mac: [Modifier(name: "Cmd", bit: 8), Modifier(name: "Option", bit: 4), Modifier(name: "Ctrl", bit: 1), Modifier(name: "Shift", bit: 2)]
        case .ubuntu: [Modifier(name: "Ctrl", bit: 1), Modifier(name: "Alt", bit: 4), Modifier(name: "Super", bit: 8), Modifier(name: "Shift", bit: 2)]
        }
    }
}

struct TypedChange: Equatable {
    let deleted: Int
    let inserted: String

    init(from old: String, to new: String) {
        let same = zip(old, new).prefix { $0 == $1 }.count
        deleted = old.count - same
        inserted = String(new.dropFirst(same))
    }
}

enum Stroke: Equatable {
    case key(UInt8, isShifted: Bool)
    case text(String)
}

enum Usage {
    static let enter: UInt8 = 0x28
    static let delete: UInt8 = 0x2a
    static let shift: UInt8 = 2
    private static let signs: [Character: Stroke] = {
        var all: [Character: Stroke] = ["\n": .key(enter, isShifted: false), "\r": .key(enter, isShifted: false), "\r\n": .key(enter, isShifted: false), "\t": .key(0x2b, isShifted: false)]
        let plain = zip("1234567890-=[]\\;'`,./", [0x1e, 0x1f, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x2d, 0x2e, 0x2f, 0x30, 0x31, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38] as [UInt8])
        for ((sign, usage), shifted) in zip(plain, "!@#$%^&*()_+{}|:\"~<>?") {
            all[sign] = .key(usage, isShifted: false)
            all[shifted] = .key(usage, isShifted: true)
        }
        return all
    }()

    static func strokes(for typed: String) -> [Stroke] {
        var all: [Stroke] = []
        for character in typed {
            if let sign = signs[character] {
                all.append(sign)
            } else if character.isASCII, let usage = of(character) {
                all.append(.key(usage, isShifted: character.isUppercase))
            } else {
                return [.text(typed)]
            }
        }
        return all
    }

    static func of(_ character: Character) -> UInt8? {
        if character == "\n" { return enter }
        guard let letter = character.lowercased().first?.asciiValue else { return nil }
        switch letter {
        case UInt8(ascii: "a")...UInt8(ascii: "z"): return letter - UInt8(ascii: "a") + 0x04
        case UInt8(ascii: "1")...UInt8(ascii: "9"): return letter - UInt8(ascii: "1") + 0x1e
        case UInt8(ascii: "0"): return 0x27
        case UInt8(ascii: " "): return 0x2c
        default: return nil
        }
    }

    static func name(of typed: String) -> String {
        switch typed {
        case "\n": "Enter"
        case " ": words(key: "key.space", values: [])
        case "\t": "Tab"
        default: typed.uppercased()
        }
    }

    static func onlyInserted(in new: String, since old: String) -> Character? {
        let changes = new.difference(from: old)
        guard changes.count == 1, case let .insert(_, character, _) = changes.first else { return nil }
        return character
    }
}
