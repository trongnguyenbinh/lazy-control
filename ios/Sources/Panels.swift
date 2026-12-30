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

    var body: some View {
        PanelTitle(text: "Điều khiển máy nào?")
        ForEach(model.computers, id: \.id) { computer in
            let isChosen = computer.id == model.target?.id
            Button {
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
        Button("Thêm máy") {
            model.panel = nil
            model.openPairing()
        }
        .fontWeight(.semibold).frame(maxWidth: .infinity, minHeight: Theme.touch)
    }

    private func state(_ computer: DeviceView) -> String {
        guard computer.link != .connected else { return computer.permission == .denied ? "Đã kết nối, chưa cho phép" : "Đã kết nối" }
        guard let seen = model.lastSeen(computer.id) else { return "Không thấy máy" }
        return "Không thấy máy, lần cuối \(seen.formatted(.dateTime.day().month().hour().minute()))"
    }
}

struct SettingsPanel: View {
    let model: PhoneModel
    private let choices = Choices()

    var body: some View {
        PanelTitle(text: "Tùy chỉnh")
        picker("Tay cầm", choices.$hand)
        picker("Rung khi bấm", choices.$feel)
        picker("Tốc độ con trỏ", choices.$speed)
        if let target = model.target {
            picker("Tên phím của \(target.name)", Binding(get: { model.names }, set: { model.names = $0 }))
        }
        toggle("Hiện nút chuột trái, phải", "Luôn hiện khi bật VoiceOver hoặc Điều khiển công tắc.", choices.$showsMouseButtons)
        toggle("Giữ màn hình sáng", "Khi đang kết nối với máy tính.", choices.$staysAwake)
        link("Xem lại cử chỉ", "hand.draw") {
            (model.page, model.isLearning, model.panel) = (.pad, true, nil)
        }
        link("Nhật ký", "list.bullet.rectangle") { model.panel = .journal }
        Text("Rời app hoặc tắt màn hình là kết nối dừng. Mở lại app thì tự nối lại.").font(.footnote).foregroundStyle(Theme.muted)
    }

    private func picker<Value: RawRepresentable & CaseIterable & Hashable>(_ title: String, _ value: Binding<Value>) -> some View
    where Value.RawValue == String, Value.AllCases: RandomAccessCollection {
        PanelRow {
            ViewThatFits(in: .horizontal) {
                HStack { Text(title).fixedSize(); Spacer(); segments(title, value).fixedSize() }
                VStack(alignment: .leading) { Text(title); segments(title, value) }
            }
        }
    }

    private func segments<Value: RawRepresentable & CaseIterable & Hashable>(_ title: String, _ value: Binding<Value>) -> some View
    where Value.RawValue == String, Value.AllCases: RandomAccessCollection {
        Picker(title, selection: value) { ForEach(Value.allCases, id: \.self) { Text($0.rawValue) } }.pickerStyle(.segmented)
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

struct JournalPanel: View {
    let model: PhoneModel

    var body: some View {
        PanelTitle(text: "Nhật ký")
        JournalView(lines: model.journal, text: model.journalText, fileName: "lazy-control-nhat-ky-iphone.json")
    }
}
