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
            Text(t("pair.address")).font(.headline)
            TextField(t("pair.example", Texts.exampleAddress), text: $address)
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
                .accessibilityLabel(t("pair.address"))
                .onSubmit(call)
                .disabled(isLocked)
            if let fault { Banner(tone: .bad, text: Texts.fault(fault)) }
            Text(t("pair.how"))
                .font(.footnote).foregroundStyle(Theme.muted)
            Button(t("pair.go"), action: call).buttonStyle(LazyButton(look: .primary)).disabled(isLocked || address.isEmpty)
        }
        if let ownAddress {
            Card {
                RowLabel(symbol: "number", title: t("pair.own", ownAddress), hint: t("pair.ownHint"))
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
                Text(t("pair.calling", address)).font(.headline)
            }
            Text(t("pair.waiting")).font(.footnote).foregroundStyle(Theme.muted)
            Button(t("do.cancel"), action: actions.cancel).buttonStyle(LazyButton())
        }
    }

    private func compare(name: String, digits: String, isConfirmed: Bool, canConfirm: Bool, secondsLeft: UInt32) -> some SwiftUI.View {
        Card {
            Text(t("pair.with", name)).font(.headline)
            Text(isConfirmed ? t("pair.confirmed", name) : t("pair.compare"))
            Text(Texts.spaced(digits))
                .font(.system(size: 44, weight: .semibold))
                .monospacedDigit()
                .kerning(4)
                .minimumScaleFactor(0.6)
                .lineLimit(1)
                .frame(maxWidth: .infinity)
                .accessibilityLabel(t("pair.digits", digits.map(String.init).joined(separator: " ")))
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 8) { choices(digits: digits, isConfirmed: isConfirmed, canConfirm: canConfirm) }
                VStack(spacing: 8) { choices(digits: digits, isConfirmed: isConfirmed, canConfirm: canConfirm) }
            }
            ProgressView(value: Double(min(secondsLeft, 60)), total: 60).tint(Theme.accent).accessibilityLabel(t("pair.timeLeft"))
            Text(t("pair.secondsLeft", "\(secondsLeft)"))
                .font(.footnote).foregroundStyle(Theme.muted)
        }
    }

    @ViewBuilder private func choices(digits: String, isConfirmed: Bool, canConfirm: Bool) -> some SwiftUI.View {
        Button(isConfirmed ? t("pair.stop") : t("pair.differ"), action: actions.cancel).lineLimit(1).buttonStyle(LazyButton(look: .danger, fills: true))
        Button(isConfirmed ? t("pair.isConfirmed") : t("pair.match", Texts.spaced(digits))) { actions.confirm(digits) }
            .lineLimit(1)
            .minimumScaleFactor(0.6)
            .buttonStyle(LazyButton(look: .primary, fills: true))
            .disabled(isConfirmed || !canConfirm)
    }

    private func paired(id: String, name: String) -> some SwiftUI.View {
        Card {
            Banner(tone: .good, text: t("pair.done", name))
            Text(actions.openRights == nil
                ? t("pair.donePhone", name)
                : t("pair.doneHint"))
            HStack(spacing: 8) {
                if let openRights = actions.openRights {
                    Button(t("pair.openRights")) { openRights(id) }.buttonStyle(LazyButton(look: .primary))
                    Button(t("do.later"), action: actions.finish).buttonStyle(LazyButton())
                } else {
                    Button(t("do.done"), action: actions.finish).buttonStyle(LazyButton(look: .primary))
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
