import SwiftUI

struct KeyFace: ViewModifier {
    var isOn = false
    let isPressed: Bool
    var minHeight = Theme.touch

    func body(content: Content) -> some View {
        content
            .lineLimit(1)
            .minimumScaleFactor(0.6)
            .padding(4)
            .frame(maxWidth: .infinity, minHeight: minHeight)
            .foregroundStyle(isOn ? .white : Theme.text)
            .background(isOn ? Theme.accent : Theme.control, in: RoundedRectangle(cornerRadius: 14))
            .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(Theme.line))
            .contentShape(RoundedRectangle(cornerRadius: 14))
            .scaleEffect(isPressed ? 0.97 : 1)
            .opacity(isPressed ? 0.8 : 1)
    }
}

struct KeyButton: ButtonStyle {
    var isOn = false

    func makeBody(configuration: Configuration) -> some View {
        configuration.label.modifier(KeyFace(isOn: isOn, isPressed: configuration.isPressed))
    }
}
