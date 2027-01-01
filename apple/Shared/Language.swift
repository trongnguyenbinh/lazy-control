import Foundation
import Observation

enum Language: String, CaseIterable {
    case system, en, vi

    var title: String {
        switch self {
        case .system: t("language.system")
        case .en: t("language.en")
        case .vi: t("language.vi")
        }
    }

    fileprivate var tag: String { self == .system ? Locale.preferredLanguages.first ?? "en" : rawValue }
}

@Observable final class Speech: @unchecked Sendable {
    static let shared = Speech()
    private static let key = "language"

    var language: Language {
        didSet {
            UserDefaults.standard.set(language.rawValue, forKey: Self.key)
            setLanguage(tag: language.tag)
        }
    }

    private init() {
        language = UserDefaults.standard.string(forKey: Self.key).flatMap(Language.init) ?? .system
        setLanguage(tag: language.tag)
    }

    var isVietnamese: Bool { language.tag.lowercased().hasPrefix("vi") }

    var locale: Locale {
        var parts = Locale.Components(locale: .current)
        parts.languageComponents = .init(identifier: isVietnamese ? "vi" : "en")
        parts.region = Locale.current.region
        return Locale(components: parts)
    }
}

func t(_ key: String, _ values: String...) -> String {
    _ = Speech.shared.language
    return words(key: key, values: values)
}
