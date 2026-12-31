import SwiftUI

struct RootView: View {
    @Bindable var model: PhoneModel

    var body: some View {
        content
            .foregroundStyle(Theme.text)
            .tint(Theme.accentText)
            .overlay(alignment: .bottom) { NoticeView(notice: $model.notice) }
    }

    @ViewBuilder private var content: some View {
        if model.hasFailedToOpen {
            PageFrame { OpenFaultCard(retry: model.open) }
        } else if model.isPairing {
            PageFrame { PairingScreen(model: model) }
        } else {
            ControlPage(model: model)
        }
    }
}

struct PageFrame<Content: View>: View {
    @ViewBuilder let content: Content

    var body: some View {
        GeometryReader { space in
            ScrollView {
                VStack(alignment: .leading, spacing: 12) { content }
                    .padding(16)
                    .frame(maxWidth: 560, minHeight: space.size.height, alignment: .top)
                    .frame(maxWidth: .infinity)
            }
            .scrollBounceBehavior(.basedOnSize)
            .scrollDismissesKeyboard(.interactively)
        }
        .background { PageBackground() }
    }
}

struct PairingScreen: View {
    let model: PhoneModel

    var body: some View {
        HStack {
            Text(t("page.add")).font(.title3.weight(.semibold)).accessibilityAddTraits(.isHeader)
            Spacer()
            Button(action: model.closePairing) { Label(t("do.back"), systemImage: "chevron.left").lineLimit(1).minimumScaleFactor(0.5) }
                .buttonStyle(LazyButton())
        }
        PairingPage(snapshot: model.snapshot, ownAddress: nil, actions: model.pairing)
            .task {
                while !Task.isCancelled {
                    model.refresh()
                    try? await Task.sleep(for: .milliseconds(250))
                }
            }
    }
}

struct OpenFaultCard: View {
    let retry: () -> Void

    var body: some View {
        Card {
            Banner(tone: .bad, text: t("open.failedPhone"))
            Text(t("open.failedPhoneHint"))
            Button(t("do.retry"), action: retry).buttonStyle(LazyButton(look: .primary))
        }
    }
}

struct NoticeView: View {
    @Binding var notice: String?

    var body: some View {
        if let notice {
            Text(notice)
                .font(.subheadline)
                .foregroundStyle(.white)
                .padding(.horizontal, 18)
                .padding(.vertical, 10)
                .background(Color(rgb: 0x2a2540), in: RoundedRectangle(cornerRadius: 22))
                .padding(.horizontal, 16)
                .padding(.bottom, 84)
                .allowsHitTesting(false)
                .task(id: notice) {
                    AccessibilityNotification.Announcement(notice).post()
                    try? await Task.sleep(for: .seconds(4))
                    if !Task.isCancelled { self.notice = nil }
                }
        }
    }
}
