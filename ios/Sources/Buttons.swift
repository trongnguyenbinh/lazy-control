import SwiftUI

struct RoundFace: ViewModifier {
    var isOn = false
    var size = Theme.touch
    @Environment(\.isEnabled) private var isEnabled

    func body(content: Content) -> some View {
        content
            .font(.system(size: 19))
            .frame(width: size, height: size)
            .foregroundStyle(isOn ? .white : Theme.text)
            .background(isOn ? Theme.accent : Theme.panel, in: Circle())
            .overlay(Circle().strokeBorder(Theme.line))
            .contentShape(Circle())
            .opacity(isEnabled ? 1 : 0.4)
    }
}

struct RoundButton: View {
    let symbol: String
    let name: String
    var size = Theme.touch
    var isOn = false
    let action: () -> Void

    var body: some View {
        Button(action: action) { Image(systemName: symbol).modifier(RoundFace(isOn: isOn, size: size)) }
            .buttonStyle(.plain).accessibilityLabel(name)
    }
}

struct DockButton: ButtonStyle {
    var isMain = false
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .frame(maxWidth: .infinity, minHeight: 56)
            .foregroundStyle(isMain ? .white : Theme.text)
            .background(isMain ? Theme.accent : Theme.panel, in: RoundedRectangle(cornerRadius: 16))
            .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(isMain ? .clear : Theme.line))
            .contentShape(RoundedRectangle(cornerRadius: 16))
            .opacity(isEnabled ? 1 : 0.4)
            .scaleEffect(configuration.isPressed ? 0.97 : 1)
    }
}

struct DockLabel: View {
    let symbol: String
    let title: String
    @Environment(\.dynamicTypeSize) private var textSize

    var body: some View {
        VStack(spacing: 3) {
            Image(systemName: symbol).font(.system(size: textSize.isAccessibilitySize ? 28 : 20)).frame(height: 24)
            if !textSize.isAccessibilitySize { Text(title).font(.caption).lineLimit(1).minimumScaleFactor(0.7) }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(title)
    }
}

struct ClipboardButton: View {
    let model: PhoneModel
    let isSmall: Bool
    @Environment(\.dynamicTypeSize) private var textSize
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        let isAllowed = model.target?.takesClipboard ?? false
        VStack(spacing: 0) {
            PasteButton(payloadType: String.self) { texts in
                guard let text = texts.first else { return }
                Task { await model.sendClipboard(text) }
            }
            .labelStyle(.iconOnly)
            .buttonBorderShape(isSmall ? .circle : .roundedRectangle(radius: 9))
            .controlSize(isSmall ? .regular : .small)
            .tint(Theme.accent)
            .accessibilityLabel(t("phone.sendClipboard"))
            .accessibilityHint(isAllowed ? "" : t("phone.clipboardOff", model.target?.name ?? t("word.otherDeviceFirst"), Own.device))
            if !isSmall, !textSize.isAccessibilitySize { Text("Clipboard").font(.caption).lineLimit(1).minimumScaleFactor(0.7).accessibilityHidden(true) }
        }
        .dynamicTypeSize(...DynamicTypeSize.xxxLarge)
        .frame(maxWidth: isSmall ? Theme.touch : .infinity, minHeight: isSmall ? Theme.touch : 56)
        .background(isSmall ? .clear : Theme.panel, in: RoundedRectangle(cornerRadius: 16))
        .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(isSmall ? .clear : Theme.line))
        .opacity(isEnabled ? 1 : 0.4)
        .disabled(!isAllowed)
    }
}

struct LinkDot: View {
    let link: LinkState?
    let isStuck: Bool

    var body: some View {
        switch link {
        case .connected: Circle().fill(Theme.linked).frame(width: 10, height: 10)
        case .lost where !isStuck: ProgressView().controlSize(.mini).frame(width: 12, height: 12)
        default: Circle().strokeBorder(Theme.bad, lineWidth: 2).frame(width: 11, height: 11)
        }
    }
}

struct ComputerButton: View {
    let computer: DeviceView
    let isStuck: Bool
    let action: () -> Void

    private var state: String {
        switch computer.link {
        case .connected: t("link.connected")
        case .lost: isStuck ? t("link.stuck") : t("link.again")
        case .off: t("link.offShort")
        }
    }

    var body: some View {
        Button(action: action) {
            HStack(spacing: 8) {
                LinkDot(link: computer.link, isStuck: isStuck)
                Text(computer.link == .lost && !isStuck ? t("link.againShort") : computer.name).fontWeight(.semibold).lineLimit(1).minimumScaleFactor(0.6).truncationMode(.middle)
                Image(systemName: "chevron.down").font(.system(size: 13, weight: .semibold))
            }
            .padding(.horizontal, 14)
            .frame(minHeight: Theme.touch)
            .background(Theme.panel, in: Capsule())
            .overlay(Capsule().strokeBorder(Theme.line))
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(t("phone.change", computer.name, state))
    }
}

struct MouseButton: View {
    let title: String
    let button: UInt8
    let model: PhoneModel
    @State private var isHeld = false

    var body: some View {
        Text(title)
            .modifier(KeyFace(isPressed: isHeld, minHeight: 52))
            .overlay {
                HoldArea { isDown in
                    isHeld = isDown
                    model.steer(.button(button: button, down: isDown))
                }
            }
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(title)
            .accessibilityAddTraits(.isButton)
            .accessibilityAction { model.click(button) }
    }
}
