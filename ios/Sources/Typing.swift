import SwiftUI

struct TypeBar: View {
    let model: PhoneModel
    @Binding var held: UInt8
    let showsKeys: Bool
    private let choices = Choices()

    private var place: String { model.target?.name ?? "máy kia" }

    var body: some View {
        VStack(spacing: 8) {
            HStack(alignment: .bottom, spacing: 8) {
                if !showsKeys { DirectToggle() }
                if choices.typesDirectly {
                    status
                } else {
                    field
                    if !showsKeys { deleteKey }
                    sendButton
                }
            }
            if showsKeys {
                HStack(spacing: 6) {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 6) {
                            key("Esc", 0x29)
                            key("Tab", 0x2b)
                            ForEach(model.names.modifiers, id: \.self) { ModifierKey(modifier: $0, held: $held).fixedSize() }
                            ForEach(ArrowKey.all, id: \.usage) { key($0.name, $0.usage, symbol: $0.symbol) }
                        }
                    }
                    .scrollBounceBehavior(.basedOnSize, axes: .horizontal)
                    deleteKey
                }
            }
        }
        .padding(.bottom, 4)
        .onDisappear(perform: model.stopDeleting)
    }

    private var field: some View {
        DraftField(
            text: model.draft,
            lines: showsKeys ? 3 : 1,
            label: "Gõ trên \(place)",
            takesFocus: !model.isDemo,
            typed: { typed in
                let old = model.draft
                model.draft = typed
                model.combine(old, typed, held: $held)
                return model.draft
            },
            deletedNothing: { model.delete(held: $held) },
            left: model.leftTyping
        )
        .background(alignment: .leading) {
            if model.draft.isEmpty { Text(DraftField.hint).lineLimit(1).foregroundStyle(Theme.muted).padding(.horizontal, 14).accessibilityHidden(true) }
        }
        .background(Theme.control, in: RoundedRectangle(cornerRadius: 14))
        .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(Theme.muted, lineWidth: 1.5).allowsHitTesting(false))
    }

    private var status: some View {
        HStack(spacing: 8) {
            Image(systemName: "keyboard").font(.system(size: 17))
            Text("Đang gõ thẳng sang \(place)").fontWeight(.semibold).lineLimit(1).minimumScaleFactor(0.6)
            Spacer(minLength: 0)
        }
        .foregroundStyle(Theme.accentText)
        .padding(.horizontal, 14)
        .frame(minHeight: Theme.touch)
        .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: 14))
        .accessibilityHidden(true)
        .overlay {
            DirectKeys(
                label: "Đang gõ thẳng sang \(place)",
                takesFocus: !model.isDemo,
                caretMoves: model.caretMoves,
                changed: { model.type($0, held: $held) },
                left: model.leftTyping
            )
        }
    }

    private var sendButton: some View {
        let isEnter = model.draft.isEmpty && !model.hasJustSent
        return Button {
            if !model.draft.isEmpty { model.sendDraft() } else if isEnter { model.pressEnter(held: $held) }
        } label: {
            Text("Enter").hidden().overlay { Text(isEnter ? "Enter" : "Gửi") }.fontWeight(.semibold).lineLimit(1).fixedSize()
        }
        .buttonStyle(LazyButton(look: .primary))
        .accessibilityLabel(isEnter ? "Gửi phím Enter" : "Gửi chữ")
    }

    private var deleteKey: some View { DeleteKey(model: model, held: $held) }

    private func key(_ name: String, _ usage: UInt8, symbol: String? = nil) -> some View {
        KeyCap(name: name, symbol: symbol) { model.tap(usage, name: name, held: $held) }.frame(minWidth: 50).fixedSize()
    }
}

struct DirectToggle: View {
    private let choices = Choices()

    var body: some View {
        Button("Gõ thẳng") { choices.typesDirectly.toggle() }
            .buttonStyle(KeyButton(isOn: choices.typesDirectly))
            .fixedSize()
            .dynamicTypeSize(...DynamicTypeSize.xxLarge)
            .accessibilityAddTraits(choices.typesDirectly ? [.isToggle, .isSelected] : .isToggle)
            .accessibilityHint("Mỗi phím gõ được gửi đi ngay, không qua ô chữ")
    }
}

struct DeleteKey: View {
    let model: PhoneModel
    @Binding var held: UInt8
    @State private var isPressed = false

    var body: some View {
        Text("Xóa")
            .padding(.horizontal, 6)
            .modifier(KeyFace(isPressed: isPressed))
            .fixedSize()
            .overlay {
                HoldArea { isDown in
                    isPressed = isDown
                    isDown ? model.startDeleting(held: $held) : model.stopDeleting()
                }
            }
            .accessibilityElement(children: .ignore)
            .accessibilityLabel("Xóa")
            .accessibilityAddTraits([.isButton, .isKeyboardKey])
            .accessibilityAction { model.delete(held: $held) }
    }
}

struct ArrowKey {
    let name: String
    let usage: UInt8
    let symbol: String

    static let all = [
        ArrowKey(name: "Mũi tên trái", usage: 0x50, symbol: "arrow.left"), ArrowKey(name: "Mũi tên xuống", usage: 0x51, symbol: "arrow.down"),
        ArrowKey(name: "Mũi tên lên", usage: 0x52, symbol: "arrow.up"), ArrowKey(name: "Mũi tên phải", usage: 0x4f, symbol: "arrow.right"),
    ]
}

struct ModifierKey: View {
    let modifier: Modifier
    @Binding var held: UInt8

    var body: some View {
        let isOn = held & modifier.bit != 0
        Button(modifier.name) { held ^= modifier.bit }
            .buttonStyle(KeyButton(isOn: isOn))
            .accessibilityAddTraits(isOn ? [.isToggle, .isSelected] : .isToggle)
    }
}

struct KeyGrid: View {
    let model: PhoneModel
    @Binding var held: UInt8
    let isWide: Bool
    @Environment(\.dynamicTypeSize) private var textSize

    var body: some View {
        let columns = isWide || textSize.isAccessibilitySize ? 3 : 4
        ViewThatFits(in: .vertical) {
            keys(columns)
            ScrollView { keys(columns) }
        }
        .frame(maxHeight: isWide ? .infinity : textSize.isAccessibilitySize ? 300 : nil)
        .fixedSize(horizontal: false, vertical: !isWide && !textSize.isAccessibilitySize)
    }

    private func keys(_ columns: Int) -> some View {
        VStack(spacing: 8) {
            LazyVGrid(columns: Array(repeating: GridItem(spacing: 8), count: columns), spacing: 8) {
                ForEach(model.names.modifiers, id: \.self) { ModifierKey(modifier: $0, held: $held) }
                key("Esc", 0x29)
                key("Tab", 0x2b)
                key("Xóa", 0x2a)
                key("Enter", Usage.enter)
                ForEach(ArrowKey.all, id: \.usage) { key($0.name, $0.usage, symbol: $0.symbol) }
            }
            LazyVGrid(columns: Array(repeating: GridItem(spacing: 8), count: 3), spacing: 8) {
                media("Bài trước", 0xb6, symbol: "backward.end")
                media("Phát hoặc dừng", 0xcd, symbol: "playpause")
                media("Bài sau", 0xb5, symbol: "forward.end")
                media("Giảm âm lượng", 0xea, symbol: "speaker.minus")
                media("Tắt tiếng", 0xe2, symbol: "speaker.slash")
                media("Tăng âm lượng", 0xe9, symbol: "speaker.plus")
            }
        }
    }

    private func key(_ name: String, _ usage: UInt8, symbol: String? = nil) -> some View {
        KeyCap(name: name, symbol: symbol) { model.tap(usage, name: name, held: $held) }
    }

    private func media(_ name: String, _ usage: UInt16, symbol: String) -> some View {
        KeyCap(name: name, symbol: symbol) { model.steer(.media(usage: usage)) }
    }
}

struct KeyCap: View {
    let name: String
    let symbol: String?
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            if let symbol { Image(systemName: symbol) } else { Text(name) }
        }
        .buttonStyle(KeyButton())
        .accessibilityLabel(name)
    }
}
