import Foundation

enum Finding {
    static func folded(_ text: String) -> String {
        text.folding(options: [.caseInsensitive, .diacriticInsensitive], locale: Locale(identifier: "en")).replacingOccurrences(of: "\u{111}", with: "d")
    }

    static func matches(_ typed: String, _ text: String) -> Bool {
        let text = folded(text)
        return folded(typed).split(whereSeparator: \.isWhitespace).allSatisfy { text.contains($0) }
    }

    static func next(_ place: Int, by step: Int, of count: Int) -> Int {
        count == 0 ? 0 : (place + step + count) % count
    }
}
