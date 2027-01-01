import SwiftUI

struct MainWindow: SwiftUI.View {
    @Bindable var model: Model

    var body: some SwiftUI.View {
        HStack(spacing: 0) {
            sidebar
            Divider()
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    header
                    if let fault = model.fault { Banner(tone: .bad, text: t("open.failed", fault)) }
                    if !model.snapshot.isSaved { Banner(tone: .bad, text: Texts.unsaved) }
                    page
                }
                .padding(20)
                .frame(maxWidth: .infinity, alignment: .topLeading)
            }
        }
        .foregroundStyle(Theme.text)
        .background(PageBackground())
        .frame(minWidth: 780, minHeight: 600)
    }

    private var sidebar: some SwiftUI.View {
        VStack(alignment: .leading, spacing: 2) {
            HStack(spacing: 8) {
                if let logo = Brand.logo { Image(nsImage: logo).resizable().frame(width: 32, height: 32).accessibilityHidden(true) }
                Text("Lazy Control").fontWeight(.semibold)
            }
            .padding(.horizontal, 10).padding(.bottom, 10)
            ForEach(MacPage.allCases) { page in
                Button { model.page = page } label: {
                    Label(page.title, systemImage: page.symbol)
                        .frame(maxWidth: .infinity, minHeight: 36, alignment: .leading)
                        .padding(.horizontal, 12)
                        .fontWeight(model.page == page ? .semibold : .regular)
                        .background(model.page == page ? Theme.control : .clear, in: RoundedRectangle(cornerRadius: 10))
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(model.page == page ? .isSelected : [])
            }
            Spacer()
        }
        .padding(12)
        .frame(width: 190)
    }

    private var header: some SwiftUI.View {
        HStack {
            Text(model.page.title).font(.title2.weight(.semibold)).accessibilityAddTraits(.isHeader)
            Spacer()
            StatusLine(text: Words.control(model.snapshot), isActive: model.isBusy)
            if model.isBusy {
                Button(t("control.takeBackKeys", Shortcut.text(model.snapshot.options)), action: model.comeHome).buttonStyle(LazyButton(look: .primary))
            }
        }
        .frame(minHeight: Theme.touch)
    }

    @ViewBuilder private var page: some SwiftUI.View {
        switch model.page {
        case .devices: DevicesPage(model: model)
        case .pair:
            TrustBanner(model: model)
            PairingPage(snapshot: model.snapshot, ownAddress: model.ownAddress, actions: model.pairing)
        case .rights: RightsPage(model: model)
        case .keys: KeysPage(model: model)
        case .setup: SetupPage(model: model)
        case .journal: JournalPage(model: model)
        }
    }
}

enum Words {
    static func control(_ snapshot: Snapshot) -> String {
        switch snapshot.control {
        case .here where snapshot.isFinishing: t("control.finishing")
        case .here: t("control.here")
        case let .there(_, name): t("control.there", name)
        case let .guest(_, name): t("control.guest", name)
        }
    }

    static func sides(_ side: Side) -> (there: String, back: String) {
        switch side {
        case .left: (t("word.left"), t("word.right"))
        case .right: (t("word.right"), t("word.left"))
        case .top: (t("word.top"), t("word.bottom"))
        case .bottom: (t("word.bottom"), t("word.top"))
        }
    }

    static func symbol(_ kind: DeviceKind) -> String { kind == .phone ? "iphone" : "desktopcomputer" }
}

struct TrustBanner: SwiftUI.View {
    let model: Model

    var body: some SwiftUI.View {
        if case let .guest(_, name) = model.snapshot.control {
            Banner(tone: .warning, text: t("trust.guest", name)) {
                Button(t("control.takeBack"), action: model.comeHome).buttonStyle(LazyButton())
            }
        } else if model.snapshot.trustWaitSeconds > 0 {
            Banner(tone: .plain, text: t("trust.wait", "\(model.snapshot.trustWaitSeconds)"))
        }
    }
}

struct DevicesPage: SwiftUI.View {
    let model: Model
    @State private var removing: DeviceView?

    var body: some SwiftUI.View {
        if model.system.missing > 0 {
            Banner(tone: .warning, text: t("system.missing", "\(model.system.missing)")) {
                Button(t("do.openSettings")) { model.page = .setup }.buttonStyle(LazyButton())
            }
        }
        ForEach(model.computers, id: \.id) { place($0) }
        Card(spacing: 0) {
            Text(t("devices.paired")).font(.headline).padding(.bottom, 6)
            if model.snapshot.devices.isEmpty { Text(t("devices.none")).padding(.vertical, 10) }
            ForEach(model.snapshot.devices, id: \.id) { device in
                Divider()
                HStack {
                    RowLabel(
                        symbol: Words.symbol(device.kind), title: device.name,
                        hint: device.kind == .phone && device.link == .connected ? t("link.connectedPhone") : Texts.link(device))
                    Button(t("page.permissions")) {
                        model.rightsOf = device.id
                        model.page = .rights
                    }
                    .buttonStyle(LazyButton()).accessibilityLabel(t("rights.of", device.name))
                    Button(t("do.unpair")) { removing = device }.buttonStyle(LazyButton(look: .quiet)).accessibilityLabel(t("do.unpairName", device.name))
                }
                .padding(.vertical, 8)
            }
            Divider()
            Button { model.page = .pair } label: { Label(t("page.add"), systemImage: "plus") }.buttonStyle(LazyButton()).padding(.top, 10)
        }
        .confirmationDialog(t("unpair.ask", removing?.name ?? ""), isPresented: Binding(get: { removing != nil }, set: { if !$0 { removing = nil } })) {
            Button(t("do.unpair"), role: .destructive) { if let removing { model.forget(removing.id) } }
            Button(t("do.cancel"), role: .cancel) {}
        } message: {
            Text(t("unpair.hint"))
        }
    }

    private func place(_ device: DeviceView) -> some SwiftUI.View {
        Card {
            DeviceMap(own: model.snapshot.name, device: device) { model.put(device.id, $0) }
            if let side = device.side {
                let words = Words.sides(side)
                Text(t("devices.edges", words.there, model.snapshot.name, device.name, words.back))
            }
            HStack {
                RowLabel(symbol: "arrow.up.and.down.and.arrow.left.and.right", title: t("devices.place", device.name), hint: t("devices.placeHint"))
                Picker(t("devices.place", device.name), selection: Binding(get: { device.side }, set: { if let side = $0 { model.put(device.id, side) } })) {
                    Text(t("side.left")).tag(Side?.some(.left))
                    Text(t("side.top")).tag(Side?.some(.top))
                    Text(t("side.right")).tag(Side?.some(.right))
                }
                .pickerStyle(.segmented).labelsHidden().fixedSize()
            }
            if device.permission == .denied {
                Banner(tone: .plain, text: t("devices.denied", device.name, model.snapshot.name))
            }
        }
    }
}

struct RightsPage: SwiftUI.View {
    let model: Model

    var body: some SwiftUI.View {
        TrustBanner(model: model)
        if let device = model.snapshot.devices.first(where: { $0.id == model.rightsOf }) ?? model.snapshot.devices.first {
            if model.snapshot.devices.count > 1 {
                Picker(t("page.devices"), selection: Binding(get: { device.id }, set: { model.rightsOf = $0 })) {
                    ForEach(model.snapshot.devices, id: \.id) { Label($0.name, systemImage: Words.symbol($0.kind)).tag($0.id) }
                }
                .pickerStyle(.segmented).labelsHidden().fixedSize()
            }
            Card(spacing: 0) {
                Text(device.name).font(.headline).padding(.bottom, 6)
                let isPhone = device.kind == .phone
                right(device, .controls, device.rights.controls, "cursorarrow", t("rights.control"), isPhone
                    ? t("rights.controlPhone")
                    : t("rights.controlHint"))
                right(device, .getsClipboard, device.rights.getsClipboard, "square.and.arrow.up.on.square", t("rights.gets"), isPhone
                    ? t("rights.getsPhone")
                    : t("rights.getsHint"))
                right(device, .sendsClipboard, device.rights.sendsClipboard, "square.and.arrow.down.on.square", t("rights.sends"), isPhone
                    ? t("rights.sendsPhone")
                    : t("rights.sendsHint"))
            }
            if device.rights.getsClipboard, !model.system.clipboard {
                Banner(tone: .warning, text: t("system.clipboardOff")) {
                    Button(t("do.openSettings")) { model.page = .setup }.buttonStyle(LazyButton())
                }
            }
        } else {
            Card { Text(t("devices.none")) }
        }
    }

    private func right(_ device: DeviceView, _ right: Right, _ isOn: Bool, _ symbol: String, _ title: String, _ hint: String) -> some SwiftUI.View {
        VStack(spacing: 0) {
            Divider()
            Toggle(isOn: Binding(get: { isOn }, set: { model.allow(device.id, right, $0) })) { RowLabel(symbol: symbol, title: title, hint: hint) }
            .toggleStyle(.switch)
            .tint(Theme.accent)
            .disabled(model.snapshot.trustWaitSeconds > 0 && !isOn)
            .padding(.vertical, 10)
        }
    }
}

struct KeysPage: SwiftUI.View {
    let model: Model
    @State private var monitor: Any?

    var body: some SwiftUI.View {
        let options = model.snapshot.options
        Card {
            HStack {
                RowLabel(symbol: "arrow.uturn.backward", title: t("control.takeBack"), hint: monitor == nil
                    ? t("keys.takeBackHint")
                    : t("keys.takeBackPress"))
                Text(monitor == nil ? Shortcut.text(options) : t("keys.waiting"))
                    .padding(.horizontal, 10).padding(.vertical, 4)
                    .background(Theme.control, in: RoundedRectangle(cornerRadius: 8))
                    .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.line))
                Button(monitor == nil ? t("do.change") : t("do.stop")) { monitor == nil ? record() : stop() }.buttonStyle(LazyButton())
            }
            Divider()
            Toggle(isOn: Binding(get: { options.swapsCommand }, set: { change { $0.swapsCommand = $1 } ($0) })) {
                RowLabel(symbol: "command", title: t("keys.swap"), hint: options.swapsCommand
                    ? t("keys.swapOn") : t("keys.swapOff"))
            }
            .toggleStyle(.switch).tint(Theme.accent)
            Divider()
            HStack {
                RowLabel(symbol: "speedometer", title: t("keys.speed"), hint: t("keys.speedHint"))
                Slider(value: Binding(get: { Double(options.speedPercent) }, set: { change { $0.speedPercent = $1 } (UInt32($0)) }), in: 50...200, step: 10)
                    .frame(width: 220).tint(Theme.accent).accessibilityLabel(t("keys.speed"))
                Text("\(options.speedPercent)%").monospacedDigit().frame(width: 48, alignment: .trailing)
            }
        }
        .onDisappear(perform: stop)
        ForEach(model.computers, id: \.id) { ShortcutTable(model: model, device: $0) }
    }

    private func change<Value>(_ apply: @escaping (inout Options, Value) -> Void) -> (Value) -> Void {
        { value in
            var options = model.snapshot.options
            apply(&options, value)
            model.set(options)
        }
    }

    private func record() {
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            if event.keyCode == 53 {
                stop()
            } else if let read = Shortcut.read(event) {
                change { ($0.shortcutModifiers, $0.shortcutUsage) = $1 } (read)
                stop()
            }
            return nil
        }
    }

    private func stop() {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
    }
}

struct JournalPage: SwiftUI.View {
    let model: Model
    @State private var lines: [JournalLine] = []
    @State private var text = ""
    @State private var isDetailed = false

    var body: some SwiftUI.View {
        JournalView(lines: lines, text: text, fileName: "lazy-control-journal-mac.json")
            .task {
                while !Task.isCancelled {
                    (lines, text, isDetailed) = (model.journal, model.journalText, model.isDetailed)
                    try? await Task.sleep(for: .seconds(2))
                }
            }
        Card {
            Toggle(isOn: Binding(get: { isDetailed }, set: {
                model.setDetailed($0)
                isDetailed = $0
            })) {
                RowLabel(symbol: "ladybug", title: t("journal.detail"), hint: t("journal.detailHint"))
            }
            .toggleStyle(.switch).tint(Theme.accent)
        }
    }
}

struct ControlNotice: SwiftUI.View {
    let go: () -> Void
    let close: () -> Void

    private var steps: String {
        if #available(macOS 27.3, *) { t("system.askNew") } else { t("system.askOld") }
    }

    var body: some SwiftUI.View {
        VStack(alignment: .leading, spacing: 14) {
            Text(t("system.askTitle")).font(.title2.weight(.semibold)).accessibilityAddTraits(.isHeader)
            Banner(tone: .warning, text: t("system.askWide"))
            ForEach([t("system.askUse"), steps, t("system.askUndo")], id: \.self) { Text($0).fixedSize(horizontal: false, vertical: true) }
            HStack {
                Spacer()
                Button(t("do.later"), action: close).buttonStyle(LazyButton()).keyboardShortcut(.cancelAction)
                Button(t("system.askGo"), action: go).buttonStyle(LazyButton(look: .primary))
            }
        }
        .padding(24)
        .frame(width: 520)
        .foregroundStyle(Theme.text)
        .background(Theme.page)
    }
}

struct SetupPage: SwiftUI.View {
    let model: Model
    @State private var isAsking = false

    var body: some SwiftUI.View {
        Text(t("system.about"))
        Card(spacing: 0) {
            row(model.system.input, "keyboard", t("system.input"), t("system.inputHint"), "Privacy_ListenEvent")
            Divider()
            row(model.system.control, "cursorarrow", t("system.control"), t("system.controlHint"), "Privacy_Accessibility", asks: !model.system.control)
            Divider()
            row(model.system.clipboard, "doc.on.clipboard", t("system.clipboard"), t("system.clipboardHint"), "Privacy_Pasteboard")
        }
        .sheet(isPresented: $isAsking) {
            ControlNotice {
                isAsking = false
                open("Privacy_Accessibility")
            } close: {
                isAsking = false
            }
        }
        if model.system.missing > 0 {
            Banner(tone: .warning, text: t("system.left", "\(model.system.missing)"))
        } else {
            Banner(tone: .good, text: t("system.enough")) { Button(t("system.toDevices")) { model.page = .devices }.buttonStyle(LazyButton()) }
        }
        Card {
            HStack {
                RowLabel(symbol: "globe", title: t("language.title"))
                Picker(t("language.title"), selection: Binding(get: { Speech.shared.language }, set: { Speech.shared.language = $0 })) {
                    ForEach(Language.allCases, id: \.self) { Text($0.title) }
                }
                .pickerStyle(.segmented).labelsHidden().fixedSize()
            }
        }
        if let licences = Bundle.main.url(forResource: "Licences", withExtension: "txt") {
            Card {
                HStack {
                    RowLabel(symbol: "doc.text", title: t("page.licences"), hint: t("licences.hint"))
                    Button(t("do.open")) { NSWorkspace.shared.open(licences) }.buttonStyle(LazyButton()).accessibilityLabel(t("page.licences"))
                }
            }
        }
    }

    private func row(_ isOn: Bool, _ symbol: String, _ title: String, _ hint: String, _ pane: String, asks: Bool = false) -> some SwiftUI.View {
        HStack {
            RowLabel(symbol: symbol, title: title, hint: hint)
            StatusLine(text: isOn ? t("system.on") : t("system.off"), isActive: isOn)
            Button(t("do.openSystem")) { if asks { isAsking = true } else { open(pane) } }
            .buttonStyle(LazyButton(look: isOn ? .plain : .primary)).accessibilityLabel(t("do.openSystemFor", title))
        }
        .padding(.vertical, 10)
    }

    private func open(_ pane: String) {
        guard let page = URL(string: "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?\(pane)") else { return }
        NSWorkspace.shared.open(page)
    }
}
