import SwiftUI

struct PanelView: View {
    let panel: Panel
    let model: PhoneModel

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 10) {
                switch panel {
                case .computers: ComputersPanel(model: model)
                case .settings: SettingsPanel(model: model)
                case .journal: JournalPanel(model: model)
                case .licences: LicencesPanel()
                }
            }
            .padding(16).padding(.top, 8)
            .frame(maxWidth: 560).frame(maxWidth: .infinity)
        }
        .foregroundStyle(Theme.text).tint(Theme.accentText)
        .presentationDetents(panel == .computers ? [.medium, .large] : [.large])
        .presentationDragIndicator(.visible)
        .presentationBackground(Theme.sheet)
    }
}

struct PanelTitle: View {
    let text: String

    var body: some View { Text(text).font(.title3.weight(.semibold)).accessibilityAddTraits(.isHeader) }
}

struct PanelRow<Content: View>: View {
    var isChosen = false
    @ViewBuilder let content: Content

    var body: some View {
        HStack(spacing: 12) { content }
            .padding(.horizontal, 14).padding(.vertical, 8)
            .frame(maxWidth: .infinity, minHeight: 60, alignment: .leading)
            .background(Theme.control, in: RoundedRectangle(cornerRadius: 16))
            .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(isChosen ? Theme.accent : Theme.line, lineWidth: isChosen ? 2 : 1))
            .contentShape(RoundedRectangle(cornerRadius: 16))
    }
}

struct ComputersPanel: View {
    let model: PhoneModel
    @State private var removing: DeviceView?

    var body: some View {
        PanelTitle(text: t("phone.which"))
        ForEach(model.computers, id: \.id) { computer in
            HStack(spacing: 8) {
                choice(computer)
                Button { removing = computer } label: {
                    Image(systemName: "trash").foregroundStyle(Theme.bad).frame(width: Theme.touch, height: 60).contentShape(Rectangle())
                }
                .buttonStyle(.plain).accessibilityLabel(t("do.unpairName", computer.name))
            }
        }
        .confirmationDialog(
            t("unpair.ask", removing?.name ?? ""), isPresented: Binding(get: { removing != nil }, set: { if !$0 { removing = nil } }), titleVisibility: .visible
        ) {
            Button(t("do.unpair"), role: .destructive) { if let removing { model.forget(removing.id) } }
            Button(t("do.cancel"), role: .cancel) {}
        } message: {
            Text(t("unpair.hint"))
        }
        Button(t("page.add")) {
            model.panel = nil
            model.openPairing()
        }
        .fontWeight(.semibold).frame(maxWidth: .infinity, minHeight: Theme.touch)
    }

    private func choice(_ computer: DeviceView) -> some View {
        let isChosen = computer.id == model.target?.id
        return Button {
            model.choose(computer.id)
            model.panel = nil
        } label: {
            PanelRow(isChosen: isChosen) {
                Image(systemName: KeyNames.likely(for: computer.name) == .mac ? "laptopcomputer" : "desktopcomputer").font(.system(size: 20)).frame(width: 28).accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 1) {
                    Text(computer.name)
                    Text(state(computer)).font(.footnote).foregroundStyle(Theme.muted)
                }
                Spacer(minLength: 0)
                if isChosen { Image(systemName: "checkmark").foregroundStyle(Theme.accentText).accessibilityHidden(true) }
            }
        }
        .buttonStyle(.plain).accessibilityAddTraits(isChosen ? .isSelected : [])
    }

    private func state(_ computer: DeviceView) -> String {
        guard computer.link != .connected else { return computer.permission == .denied ? t("link.connectedNotAllowed") : t("link.connected") }
        guard let seen = model.lastSeen(computer.id) else { return t("phone.notSeen") }
        return t("phone.notSeenSince", seen.formatted(.dateTime.day().month().hour().minute().locale(Speech.shared.locale)))
    }
}

struct SettingsPanel: View {
    let model: PhoneModel
    private let choices = Choices()
    @Environment(\.openURL) private var open

    var body: some View {
        PanelTitle(text: t("page.settings"))
        picker(t("choice.hand"), choices.$hand)
        picker(t("choice.feel"), choices.$feel)
        picker(t("choice.speed"), choices.$speed)
        if let target = model.target {
            picker(t("choice.keyNames", target.name), Binding(get: { model.names }, set: { model.names = $0 }))
        }
        toggle(t("choice.mouse"), t("choice.mouseHint"), choices.$showsMouseButtons)
        toggle(t("choice.awake"), t("choice.awakeHint"), choices.$staysAwake)
        picker(t("language.title"), Binding(get: { Speech.shared.language }, set: { Speech.shared.language = $0 }))
        link(t("choice.lesson"), "hand.draw") {
            (model.page, model.isLearning, model.panel) = (.pad, true, nil)
        }
        link(t("page.journal"), "clock.arrow.circlepath") { model.panel = .journal }
        link(t("page.privacy"), "hand.raised") { open(Site.privacy) }
        link(t("page.help"), "questionmark.circle") { open(Site.help) }
        link(t("page.licences"), "doc.text") { model.panel = .licences }
        Text(t("choice.about")).font(.footnote).foregroundStyle(Theme.muted)
    }

    private func picker<Value: Choice>(_ title: String, _ value: Binding<Value>) -> some View {
        PanelRow {
            ViewThatFits(in: .horizontal) {
                HStack { Text(title).fixedSize(); Spacer(); segments(title, value).fixedSize() }
                VStack(alignment: .leading) { Text(title); segments(title, value) }
            }
        }
    }

    private func segments<Value: Choice>(_ title: String, _ value: Binding<Value>) -> some View {
        Picker(title, selection: value) { ForEach(Value.allCases, id: \.self) { Text($0.title) } }.pickerStyle(.segmented)
    }

    private func toggle(_ title: String, _ hint: String, _ value: Binding<Bool>) -> some View {
        PanelRow { Toggle(isOn: value) { RowLabel(title: title, hint: hint) }.tint(Theme.accent) }
    }

    private func link(_ title: String, _ symbol: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            PanelRow {
                RowLabel(symbol: symbol, title: title)
                Image(systemName: "chevron.right").foregroundStyle(Theme.muted).accessibilityHidden(true)
            }
        }
        .buttonStyle(.plain)
    }
}

@MainActor enum Site {
    private static var home: String { "https://lazycontrol.veasy.vn/" + (Speech.shared.isVietnamese ? "vi/" : "") }
    static var privacy: URL { URL(string: home + "privacy/")! }
    static var help: URL { URL(string: home + "support/")! }
}

struct LicencesPanel: View {
    private static let blocks = Bundle.main.url(forResource: "Licences", withExtension: "txt")
        .flatMap { try? String(contentsOf: $0, encoding: .utf8) }?.components(separatedBy: "\n\n") ?? []

    var body: some View {
        PanelTitle(text: t("page.licences"))
        LazyVStack(alignment: .leading, spacing: 10) {
            ForEach(Self.blocks.indices, id: \.self) { Text(Self.blocks[$0]).font(.footnote) }
        }
    }
}

struct JournalPanel: View {
    let model: PhoneModel

    var body: some View {
        PanelTitle(text: t("page.journal"))
        JournalView(lines: model.journal, text: model.journalText, fileName: "lazy-control-journal-iphone.json")
    }
}
