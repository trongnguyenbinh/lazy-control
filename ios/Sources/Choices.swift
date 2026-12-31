import SwiftUI

protocol Choice: Hashable, CaseIterable where AllCases: RandomAccessCollection {
    var title: String { get }
}

extension Language: Choice {}
extension KeyNames: Choice { var title: String { rawValue } }

enum Feel: String, Choice {
    case off, light, strong

    var title: String {
        switch self {
        case .off: t("choice.feelOff")
        case .light: t("choice.feelLight")
        case .strong: t("choice.feelStrong")
        }
    }
}

enum Speed: String, Choice {
    case slow, medium, fast

    var title: String {
        switch self {
        case .slow: t("choice.slow")
        case .medium: t("choice.medium")
        case .fast: t("choice.fast")
        }
    }

    var factor: Double {
        switch self {
        case .slow: 0.6
        case .medium: 1
        case .fast: 1.6
        }
    }
}

enum Hand: String, Choice {
    case left, right

    var title: String {
        switch self {
        case .left: t("side.left")
        case .right: t("side.right")
        }
    }
}

struct Choices: DynamicProperty {
    @AppStorage("hand") var hand = Hand.right
    @AppStorage("feel") var feel = Feel.light
    @AppStorage("speed") var speed = Speed.medium
    @AppStorage("showsMouseButtons") var showsMouseButtons = false
    @AppStorage("staysAwake") var staysAwake = true
    @AppStorage("typesDirectly") var typesDirectly = false
    @AppStorage("knowsGestures") var knowsGestures = false
}
