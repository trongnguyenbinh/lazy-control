import AppKit
import SwiftUI

struct ShortcutTable: SwiftUI.View {
    private enum Waiting: Equatable { case from(Int?), to(Int) }

    private struct Known: Hashable {
        let title: String
        let modifiers: UInt8
        let usage: UInt8?
    }

    private static let known = [
        Known(title: "Mở Activities", modifiers: 0x08, usage: nil),
        Known(title: "Danh sách ứng dụng", modifiers: 0x08, usage: 0x04),
        Known(title: "Workspace bên trái", modifiers: 0x0c, usage: 0x50),
        Known(title: "Workspace bên phải", modifiers: 0x0c, usage: 0x4f),
        Known(title: "Đổi ứng dụng", modifiers: 0x04, usage: 0x2b),
        Known(title: "Đóng cửa sổ", modifiers: 0x04, usage: 0x3d),
    ]

    let model: Model
    let device: DeviceView
    @State private var rows: [KeyShortcut] = []
    @State private var waiting: Waiting?
    @State private var monitor: Any?
    @State private var fault: String?

    var body: some SwiftUI.View {
        Card {
            RowLabel(symbol: "arrow.left.arrow.right", title: "Phím tắt sang \(device.name)", hint: hint)
            ForEach(Array(rows.enumerated()), id: \.offset) { place, row in
                Divider()
                line(place, row)
            }
            if let fault { Banner(tone: .warning, text: fault) }
            Divider()
            HStack {
                Button(waiting == .from(nil) ? "Đang chờ phím…" : "Thêm tổ hợp") { waiting == .from(nil) ? stop() : wait(.from(nil)) }.buttonStyle(LazyButton())
                Spacer()
                Button("Về mặc định") { keep(usualKeyShortcuts()) }.buttonStyle(LazyButton()).disabled(rows == usualKeyShortcuts())
            }
            Divider()
            Text("Phím F1 đến F12 gửi sang đúng như trên bàn phím. Phím âm lượng và phát nhạc có tác dụng ở \(device.name). Phím độ sáng vẫn chỉnh Mac.")
                .font(.callout).foregroundStyle(.secondary)
        }
        .onAppear { rows = model.keyShortcuts(device.id) }
        .onDisappear(perform: stop)
    }

    private var hint: String {
        switch waiting {
        case nil: "Khi đang điều khiển \(device.name), tổ hợp bên trái được đổi thành việc bên phải. Tắt thì gửi như thường."
        case .from: "Nhấn tổ hợp trên bàn phím Mac, gồm ít nhất 1 phím bổ trợ hoặc một phím F. Esc để thôi."
        case .to: "Nhấn tổ hợp sẽ gửi sang: ⌃ là Ctrl, ⌥ là Alt, ⌘ là Super. Esc để thôi."
        }
    }

    private func line(_ place: Int, _ row: KeyShortcut) -> some SwiftUI.View {
        let from = Shortcut.here(row.fromModifiers, row.fromUsage)
        return HStack {
            Toggle(isOn: Binding(get: { row.isOn }, set: { isOn in change(place) { $0.isOn = isOn } })) { Text("Dùng \(from)") }
                .toggleStyle(.switch).tint(Theme.accent).labelsHidden()
            Button(waiting == .from(place) ? "Đang chờ phím…" : from) { waiting == .from(place) ? stop() : wait(.from(place)) }
                .buttonStyle(LazyButton()).accessibilityLabel("Đổi tổ hợp \(from)")
            Image(systemName: "arrow.right").foregroundStyle(.secondary).accessibilityHidden(true)
            Menu(waiting == .to(place) ? "Đang chờ phím…" : title(row)) {
                ForEach(Self.known, id: \.self) { known in
                    Button("\(known.title) (\(Shortcut.there(known.modifiers, known.usage)))") {
                        change(place) { ($0.toModifiers, $0.toUsage) = (known.modifiers, known.usage) }
                    }
                }
                Divider()
                Button("Tổ hợp khác…") { wait(.to(place)) }
            }
            .accessibilityLabel("Việc của \(from)")
            Button { keep(rows.enumerated().filter { $0.offset != place }.map(\.element)) } label: { Image(systemName: "trash") }
                .buttonStyle(LazyButton()).accessibilityLabel("Xoá \(from)")
        }
    }

    private func title(_ row: KeyShortcut) -> String {
        let keys = Shortcut.there(row.toModifiers, row.toUsage)
        return Self.known.first { $0.modifiers == row.toModifiers && $0.usage == row.toUsage }.map { "\($0.title) (\(keys))" } ?? keys
    }

    private func change(_ place: Int, _ apply: (inout KeyShortcut) -> Void) {
        guard rows.indices.contains(place) else { return }
        var changed = rows
        apply(&changed[place])
        keep(changed)
    }

    private func keep(_ changed: [KeyShortcut]) {
        guard model.set(changed, for: device.id) else {
            fault = "Tổ hợp này đang dùng ở một dòng khác, hoặc không gửi được."
            return
        }
        (rows, fault) = (changed, nil)
    }

    private func wait(_ wanted: Waiting) {
        stop()
        (waiting, fault) = (wanted, nil)
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            if event.keyCode == 53, event.modifierFlags.isDisjoint(with: [.command, .option, .control, .shift]) {
                stop()
            } else if let read = Shortcut.readAny(event) {
                stop()
                take(read, wanted)
            }
            return nil
        }
    }

    private func take(_ read: (modifiers: UInt8, usage: UInt8), _ wanted: Waiting) {
        switch wanted {
        case let .to(place): change(place) { ($0.toModifiers, $0.toUsage) = (read.modifiers, read.usage) }
        case let .from(place?): change(place) { ($0.fromModifiers, $0.fromUsage) = (read.modifiers, read.usage) }
        case .from(nil):
            keep(rows + [KeyShortcut(isOn: true, fromModifiers: read.modifiers, fromUsage: read.usage, toModifiers: 0x08, toUsage: nil)])
        }
    }

    private func stop() {
        if let monitor { NSEvent.removeMonitor(monitor) }
        (monitor, waiting) = (nil, nil)
    }
}
