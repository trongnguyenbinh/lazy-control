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

    static func next<Item: Equatable>(to item: Item, by step: Int, in all: [Item], where isShown: (Item) -> Bool) -> Item {
        guard var place = all.firstIndex(of: item), all.contains(where: isShown) else { return item }
        repeat { place = next(place, by: step, of: all.count) } while !isShown(all[place])
        return all[place]
    }
}
