import SwiftUI

struct PairingPage: SwiftUI.View {
    let snapshot: Snapshot
    let ownAddress: String?
    let actions: PairingActions
    @State private var address = ""
    @FocusState private var isTyping: Bool

    var body: some SwiftUI.View {
        switch snapshot.pairing {
        case .closed, .waiting: form(fault: nil)
        case let .failed(fault): form(fault: fault)
        case let .calling(address): calling(address)
        case let .compare(name, digits, isConfirmed, canConfirm, secondsLeft):
            compare(name: name, digits: digits, isConfirmed: isConfirmed, canConfirm: canConfirm, secondsLeft: secondsLeft)
        case let .paired(id, name): paired(id: id, name: name)
        }
    }

    private var isLocked: Bool { snapshot.trustWaitSeconds > 0 }

    @ViewBuilder private func form(fault: PairingFault?) -> some SwiftUI.View {
        Card {
            Text("Địa chỉ của máy kia").font(.headline)
            TextField("Ví dụ 192.0.2.20", text: $address)
                .textFieldStyle(.plain)
                .font(.body)
                .padding(.horizontal, 14)
                .frame(minHeight: Theme.touch)
                .background(Theme.control, in: RoundedRectangle(cornerRadius: 10))
                .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(isTyping ? Theme.accentText : Theme.muted))
                .focused($isTyping)
                .autocorrectionDisabled()
                #if os(iOS)
                .textInputAutocapitalization(.never)
                .keyboardType(.URL)
                #endif
                .accessibilityLabel("Địa chỉ của máy kia")
                .onSubmit(call)
                .disabled(isLocked)
            if let fault { Banner(tone: .bad, text: Texts.fault(fault)) }
            Text("Trên máy kia, mở Lazy Control, vào Thêm máy. Địa chỉ hiện ở đó, và máy kia chỉ trả lời khi trang đó đang mở.")
                .font(.footnote).foregroundStyle(Theme.muted)
            Button("Ghép", action: call).buttonStyle(LazyButton(look: .primary)).disabled(isLocked || address.isEmpty)
        }
        if let ownAddress {
            Card {
                RowLabel(symbol: "number", title: "Địa chỉ máy này: \(ownAddress)", hint: "Nhập địa chỉ này trên máy kia nếu muốn ghép từ bên đó.")
                    .textSelection(.enabled)
            }
        }
    }

    private func call() {
        actions.call(address)
    }

    private func calling(_ address: String) -> some SwiftUI.View {
        Card {
            HStack(spacing: 10) {
                ProgressView().controlSize(.small)
                Text("Đang gọi \(address)…").font(.headline)
            }
            Text("Chờ máy kia trả lời.").font(.footnote).foregroundStyle(Theme.muted)
            Button("Hủy", action: actions.cancel).buttonStyle(LazyButton())
        }
    }

    private func compare(name: String, digits: String, isConfirmed: Bool, canConfirm: Bool, secondsLeft: UInt32) -> some SwiftUI.View {
        Card {
            Text("Ghép với \(name)").font(.headline)
            Text(isConfirmed ? "Đã xác nhận trên máy này. Chờ xác nhận trên \(name)." : "Hai máy có hiện cùng dãy số này không?")
            Text(Texts.spaced(digits))
                .font(.system(size: 44, weight: .semibold))
                .monospacedDigit()
                .kerning(4)
                .minimumScaleFactor(0.6)
                .lineLimit(1)
                .frame(maxWidth: .infinity)
                .accessibilityLabel("Dãy số \(digits.map(String.init).joined(separator: " "))")
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 8) { choices(digits: digits, isConfirmed: isConfirmed, canConfirm: canConfirm) }
                VStack(spacing: 8) { choices(digits: digits, isConfirmed: isConfirmed, canConfirm: canConfirm) }
            }
            ProgressView(value: Double(min(secondsLeft, 60)), total: 60).tint(Theme.accent).accessibilityLabel("Thời gian còn lại")
            Text("Còn \(secondsLeft) giây. Dãy số đổi thì phải so lại. Số khác nhau thì có thể có máy lạ chen vào.")
                .font(.footnote).foregroundStyle(Theme.muted)
        }
    }

    @ViewBuilder private func choices(digits: String, isConfirmed: Bool, canConfirm: Bool) -> some SwiftUI.View {
        Button(isConfirmed ? "Hủy ghép" : "Số khác nhau", action: actions.cancel).lineLimit(1).buttonStyle(LazyButton(look: .danger, fills: true))
        Button(isConfirmed ? "Đã xác nhận" : "Khớp \(Texts.spaced(digits))") { actions.confirm(digits) }
            .lineLimit(1)
            .buttonStyle(LazyButton(look: .primary, fills: true))
            .disabled(isConfirmed || !canConfirm)
    }

    private func paired(id: String, name: String) -> some SwiftUI.View {
        Card {
            Banner(tone: .good, text: "Đã ghép với \(name).")
            Text(actions.openRights == nil
                ? "Mọi quyền đang tắt. Trên \(name), mở Quyền, chọn iPhone này rồi bật quyền cần dùng."
                : "Mọi quyền đang tắt trên cả hai máy. Bật quyền cần dùng ở từng máy.")
            HStack(spacing: 8) {
                if let openRights = actions.openRights {
                    Button("Mở phần quyền") { openRights(id) }.buttonStyle(LazyButton(look: .primary))
                    Button("Để sau", action: actions.finish).buttonStyle(LazyButton())
                } else {
                    Button("Xong", action: actions.finish).buttonStyle(LazyButton(look: .primary))
                }
            }
        }
    }
}

struct PairingActions {
    let call: (String) -> Void
    let confirm: (String) -> Void
    let cancel: () -> Void
    let finish: () -> Void
    var openRights: ((String) -> Void)?
}
