import SwiftUI
#if os(macOS)
import AppKit
#else
import UIKit
#endif

enum Tone {
    case plain, good, warning, bad

    var text: Color {
        switch self {
        case .plain: Theme.accentText
        case .good: Theme.good
        case .warning: Theme.warning
        case .bad: Theme.bad
        }
    }

    var fill: Color {
        switch self {
        case .plain: Theme.accentSoft
        case .good: Theme.goodSoft
        case .warning: Theme.warningSoft
        case .bad: Theme.badSoft
        }
    }

    var symbol: String {
        switch self {
        case .plain: "info.circle"
        case .good: "checkmark"
        case .warning: "exclamationmark.triangle"
        case .bad: "exclamationmark.circle"
        }
    }
}

enum Theme {
    static let text = pair(0x1d1a2b, 0xf3f1fb)
    static let muted = pair(0x5b5670, 0xb3adc9)
    static let page = pair(0xece8f8, 0x14121d)
    static let glowA = pair(0xd5cbff, 0x34246e)
    static let glowB = pair(0xffdcec, 0x1d2f57)
    static let panel = pair(0xffffff, 0x262338, 0.72, 0.6)
    static let control = pair(0xffffff, 0x353049)
    static let line = pair(0x1d1a2b, 0xffffff, 0.12, 0.14)
    static let accent = Color(rgb: 0x7a5cf0)
    static let accentText = pair(0x5134c4, 0xc3b7ff)
    static let accentSoft = pair(0x7a5cf0, 0xa08bff, 0.12, 0.18)
    static let good = pair(0x17663a, 0x8fdcae)
    static let goodSoft = pair(0xdcf3e5, 0x1c3a2b)
    static let warning = pair(0x7a4a00, 0xf3c77a)
    static let warningSoft = pair(0xfdeccb, 0x40311a)
    static let bad = pair(0xa3192b, 0xffb0b8)
    static let badSoft = pair(0xfde0e3, 0x4a2029)
    static let linked = pair(0x1f9d55, 0x5fd08d)
    static let idle = Color(rgb: 0x6f6a85)
    static let sheet = pair(0xfbfaff, 0x221f31)
    static let touch: CGFloat = 44

    private static func pair(_ light: UInt32, _ dark: UInt32, _ lightOpacity: Double = 1, _ darkOpacity: Double = 1) -> Color {
        #if os(macOS)
        Color(nsColor: NSColor(name: nil) { appearance in
            let isDark = appearance.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua
            return NSColor(Color(rgb: isDark ? dark : light, opacity: isDark ? darkOpacity : lightOpacity))
        })
        #else
        Color(uiColor: UIColor { traits in
            let isDark = traits.userInterfaceStyle == .dark
            return UIColor(Color(rgb: isDark ? dark : light, opacity: isDark ? darkOpacity : lightOpacity))
        })
        #endif
    }
}

extension Color {
    init(rgb: UInt32, opacity: Double = 1) {
        let part = { (shift: UInt32) in Double(rgb >> shift & 0xff) / 255 }
        self.init(.sRGB, red: part(16), green: part(8), blue: part(0), opacity: opacity)
    }
}

struct PageBackground: SwiftUI.View {
    var body: some SwiftUI.View {
        ZStack {
            Theme.page
            RadialGradient(colors: [Theme.glowA, .clear], center: UnitPoint(x: 0.12, y: 0), startRadius: 0, endRadius: 420)
            RadialGradient(colors: [Theme.glowB, .clear], center: UnitPoint(x: 0.92, y: 0.24), startRadius: 0, endRadius: 400)
        }
        .ignoresSafeArea()
    }
}

struct Card<Content: SwiftUI.View>: SwiftUI.View {
    var spacing: CGFloat = 12
    var fills = false
    @ViewBuilder var content: Content

    var body: some SwiftUI.View {
        VStack(alignment: .leading, spacing: spacing) { content }
            .frame(maxWidth: .infinity, maxHeight: fills ? .infinity : nil, alignment: .topLeading)
            .padding(.horizontal, 16)
            .padding(.vertical, 12)
            .background(Theme.panel, in: RoundedRectangle(cornerRadius: 16))
            .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(Theme.line))
    }
}

struct Banner<Action: SwiftUI.View>: SwiftUI.View {
    let tone: Tone
    let text: String
    @ViewBuilder var action: Action

    var body: some SwiftUI.View {
        HStack(spacing: 10) {
            Image(systemName: tone.symbol).accessibilityHidden(true)
            Text(text).frame(maxWidth: .infinity, alignment: .leading).fixedSize(horizontal: false, vertical: true)
            action
        }
        .foregroundStyle(tone.text)
        .padding(.horizontal, 14)
        .padding(.vertical, 10)
        .background(tone.fill, in: RoundedRectangle(cornerRadius: 12))
        .accessibilityElement(children: .contain)
    }
}

extension Banner where Action == EmptyView {
    init(tone: Tone, text: String) {
        self.init(tone: tone, text: text) { EmptyView() }
    }
}

struct LazyButton: ButtonStyle {
    enum Look { case plain, primary, danger, quiet }

    var look = Look.plain
    var fills = false
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some SwiftUI.View {
        configuration.label
            .multilineTextAlignment(.center)
            .frame(maxWidth: fills ? .infinity : nil, minHeight: Theme.touch - 12)
            .padding(.horizontal, 14)
            .padding(.vertical, 6)
            .foregroundStyle(text)
            .background(isEnabled ? fill : .clear, in: RoundedRectangle(cornerRadius: 10))
            .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(look == .quiet || isEnabled && look == .primary ? .clear : Theme.line))
            .contentShape(RoundedRectangle(cornerRadius: 10))
            .scaleEffect(configuration.isPressed ? 0.97 : 1)
    }

    private var text: Color {
        guard isEnabled else { return Theme.muted }
        switch look {
        case .plain: return Theme.text
        case .primary: return .white
        case .danger, .quiet: return Theme.bad
        }
    }

    private var fill: Color {
        switch look {
        case .primary: Theme.accent
        case .quiet: .clear
        case .plain, .danger: Theme.control
        }
    }
}

struct StatusLine: SwiftUI.View {
    let text: String
    let isActive: Bool

    var body: some SwiftUI.View {
        HStack(spacing: 8) {
            Circle().frame(width: 7, height: 7).accessibilityHidden(true)
            Text(text)
        }
        .font(.footnote)
        .foregroundStyle(isActive ? Theme.accentText : Theme.muted)
    }
}

struct RowLabel: SwiftUI.View {
    var symbol: String?
    let title: String
    var hint: String?

    var body: some SwiftUI.View {
        HStack(spacing: 12) {
            if let symbol {
                Image(systemName: symbol).frame(width: 20).foregroundStyle(Theme.accentText).accessibilityHidden(true)
            }
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                if let hint { Text(hint).font(.footnote).foregroundStyle(Theme.muted) }
            }
            .fixedSize(horizontal: false, vertical: true)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}
