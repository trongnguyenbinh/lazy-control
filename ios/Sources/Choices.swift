import SwiftUI

enum Feel: String, CaseIterable {
    case off = "Tắt", light = "Nhẹ", strong = "Rõ"
}

enum Speed: String, CaseIterable {
    case slow = "Chậm", medium = "Vừa", fast = "Nhanh"

    var factor: Double {
        switch self {
        case .slow: 0.6
        case .medium: 1
        case .fast: 1.6
        }
    }
}

enum Hand: String, CaseIterable {
    case left = "Trái", right = "Phải"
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
