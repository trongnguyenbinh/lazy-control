import AppKit
import SwiftUI

struct ShortcutTable: SwiftUI.View {
    private enum Waiting: Equatable { case from(Int?), to(Int) }

    private struct Known: Hashable {
        let title: String
        let modifiers: UInt8
        let usage: UInt8?
    }

    private static var known: [Known] {[
        Known(title: t("keys.activities"), modifiers: 0x08, usage: nil),
        Known(title: t("keys.apps"), modifiers: 0x08, usage: 0x04),
        Known(title: t("keys.workspaceLeft"), modifiers: 0x0c, usage: 0x50),
        Known(title: t("keys.workspaceRight"), modifiers: 0x0c, usage: 0x4f),
        Known(title: t("keys.switchApp"), modifiers: 0x04, usage: 0x2b),
        Known(title: t("keys.closeWindow"), modifiers: 0x04, usage: 0x3d),
    ]}

    let model: Model
    let device: DeviceView
    @State private var rows: [KeyShortcut] = []
    @State private var waiting: Waiting?
    @State private var monitor: Any?
    @State private var fault: String?

    var body: some SwiftUI.View {
        Card {
            RowLabel(symbol: "arrow.left.arrow.right", title: t("keys.table", device.name), hint: hint)
            ForEach(Array(rows.enumerated()), id: \.offset) { place, row in
                Divider()
                line(place, row)
            }
            if let fault { Banner(tone: .warning, text: fault) }
            Divider()
            HStack {
                Button(waiting == .from(nil) ? t("keys.waiting") : t("keys.add")) { waiting == .from(nil) ? stop() : wait(.from(nil)) }.buttonStyle(LazyButton())
                Spacer()
                Button(t("keys.reset")) { keep(usualKeyShortcuts()) }.buttonStyle(LazyButton()).disabled(rows == usualKeyShortcuts())
            }
            Divider()
            Text(t("keys.functions", device.name))
                .font(.callout).foregroundStyle(.secondary)
        }
        .onAppear { rows = model.keyShortcuts(device.id) }
        .onDisappear(perform: stop)
    }

    private var hint: String {
        switch waiting {
        case nil: t("keys.tableHint", device.name)
        case .from: t("keys.tableFrom")
        case .to: t("keys.tableTo")
        }
    }

    private func line(_ place: Int, _ row: KeyShortcut) -> some SwiftUI.View {
        let from = Shortcut.here(row.fromModifiers, row.fromUsage)
        return HStack {
            Toggle(isOn: Binding(get: { row.isOn }, set: { isOn in change(place) { $0.isOn = isOn } })) { Text(t("keys.use", from)) }
                .toggleStyle(.switch).tint(Theme.accent).labelsHidden()
            Button(waiting == .from(place) ? t("keys.waiting") : from) { waiting == .from(place) ? stop() : wait(.from(place)) }
                .buttonStyle(LazyButton()).accessibilityLabel(t("keys.changeFrom", from))
            Image(systemName: "arrow.right").foregroundStyle(.secondary).accessibilityHidden(true)
            Menu(waiting == .to(place) ? t("keys.waiting") : title(row)) {
                ForEach(Self.known, id: \.self) { known in
                    Button("\(known.title) (\(Shortcut.there(known.modifiers, known.usage)))") {
                        change(place) { ($0.toModifiers, $0.toUsage) = (known.modifiers, known.usage) }
                    }
                }
                Divider()
                Button(t("keys.other")) { wait(.to(place)) }
            }
            .accessibilityLabel(t("keys.does", from))
            Button { keep(rows.enumerated().filter { $0.offset != place }.map(\.element)) } label: { Image(systemName: "trash") }
                .buttonStyle(LazyButton()).accessibilityLabel(t("keys.remove", from))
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
            fault = t("keys.taken")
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
