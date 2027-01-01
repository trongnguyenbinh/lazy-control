import SwiftUI

struct MainWindow: SwiftUI.View {
    let model: Model

    var body: some SwiftUI.View {
        HStack(spacing: 0) {
            Sidebar(model: model)
            Rectangle().fill(Theme.line).frame(width: 1).ignoresSafeArea()
            VStack(spacing: 0) {
                Header(model: model)
                ScrollView {
                    VStack(alignment: .leading, spacing: 12) {
                        if let fault = model.fault { Banner(tone: .bad, text: t("open.failed", fault)) }
                        if !model.snapshot.isSaved { Banner(tone: .bad, text: Texts.unsaved) }
                        page
                    }
                    .padding(.horizontal, 24)
                    .padding(.bottom, 24)
                    .frame(maxWidth: 1040, alignment: .topLeading)
                    .frame(maxWidth: .infinity, alignment: .topLeading)
                }
            }
        }
        .disabled(model.isFinding)
        .accessibilityHidden(model.isFinding)
        .overlay { if model.isFinding { FindPanel(model: model) } }
        .foregroundStyle(Theme.text)
        .background(PageBackground())
        .frame(minWidth: 780, minHeight: 600)
    }

    @ViewBuilder private var page: some SwiftUI.View {
        switch model.page {
        case .home: HomePage(model: model)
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

struct KeyCap: SwiftUI.View {
    let text: String

    var body: some SwiftUI.View {
        Text(text)
            .font(.caption)
            .padding(.horizontal, 6).padding(.vertical, 2)
            .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(.foreground.opacity(0.35)))
    }
}

struct Header: SwiftUI.View {
    let model: Model

    var body: some SwiftUI.View {
        HStack(spacing: 8) {
            VStack(alignment: .leading, spacing: 2) {
                Text(model.page.title).font(.title2.weight(.semibold)).accessibilityAddTraits(.isHeader)
                StatusLine(text: Words.control(model.snapshot), isActive: model.isBusy)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            Button { model.isFinding = true } label: {
                HStack(spacing: 8) {
                    Image(systemName: "magnifyingglass")
                    Text(t("find.short"))
                    KeyCap(text: "⌘K")
                }
                .fixedSize()
            }
            .buttonStyle(LazyButton())
            .keyboardShortcut("k")
            .accessibilityLabel(t("find.title"))
            Button(action: model.comeHome) {
                HStack(spacing: 8) {
                    Image(systemName: "arrow.uturn.backward")
                    Text(t("control.back"))
                    KeyCap(text: Shortcut.text(model.snapshot.options))
                }
                .fixedSize()
            }
            .buttonStyle(LazyButton(look: model.isBusy ? .primary : .plain))
            .disabled(!model.isBusy)
            .accessibilityLabel(t("control.takeBackKeys", Shortcut.text(model.snapshot.options)))
        }
        .padding(.horizontal, 24)
        .padding(.top, 4)
        .padding(.bottom, 12)
    }
}

struct Sidebar: SwiftUI.View {
    let model: Model
    @FocusState private var isFocused: Bool
    @State private var hadKeys = false
    @Environment(\.accessibilityReduceMotion) private var isCalm

    var body: some SwiftUI.View {
        VStack(alignment: .leading, spacing: 2) {
            HStack(spacing: 10) {
                if let logo = Brand.logo { Image(nsImage: logo).resizable().frame(width: 30, height: 30).accessibilityHidden(true) }
                Text("Lazy Control").font(.headline)
            }
            .padding(.horizontal, 10).padding(.bottom, 10)
            item(.home)
            ForEach(PageGroup.allCases) { group in
                heading(group)
                if !model.folded.contains(group) { ForEach(group.pages) { item($0) } }
            }
            Spacer()
            Divider().padding(.bottom, 6)
            item(.setup)
        }
        .padding(10)
        .frame(width: 212)
        .focusable()
        .focusEffectDisabled()
        .focused($isFocused)
        .onMoveCommand(perform: move)
        .onChange(of: model.isFinding) { _, isFinding in
            if isFinding { hadKeys = isFocused } else if hadKeys { Task { await takeKeys() } }
        }
        .accessibilityElement(children: .contain)
    }

    private func item(_ page: MacPage) -> some SwiftUI.View {
        let isOpen = model.page == page
        return Button { model.page = page } label: {
            HStack(spacing: 12) {
                Image(systemName: page.symbol).frame(width: 20).foregroundStyle(isOpen ? Theme.accentText : Theme.text).accessibilityHidden(true)
                Text(page.title).fontWeight(isOpen ? .semibold : .regular)
            }
            .frame(maxWidth: .infinity, minHeight: 34, alignment: .leading)
            .padding(.horizontal, 10)
            .background(isOpen ? Theme.control : .clear, in: RoundedRectangle(cornerRadius: 10))
            .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(isOpen ? isFocused ? Theme.accentText : Theme.line : .clear, lineWidth: isFocused ? 2 : 1))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isOpen ? .isSelected : [])
    }

    private func heading(_ group: PageGroup) -> some SwiftUI.View {
        let isOpen = !model.folded.contains(group)
        return Button { fold(group, isOpen) } label: {
            HStack {
                Text(group.title).font(.caption.weight(.semibold))
                Spacer()
                Image(systemName: "chevron.right").font(.caption2.weight(.semibold)).rotationEffect(.degrees(isOpen ? 90 : 0)).accessibilityHidden(true)
            }
            .foregroundStyle(Theme.muted)
            .padding(.horizontal, 10)
            .frame(minHeight: 30)
            .background(!isOpen && group.pages.contains(model.page) ? Theme.control : .clear, in: RoundedRectangle(cornerRadius: 10))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .padding(.top, 6)
        .accessibilityAddTraits(.isHeader)
        .accessibilityValue(isOpen ? t("group.open") : t("group.folded"))
    }

    private func fold(_ group: PageGroup, _ isFolded: Bool) {
        withAnimation(isCalm ? nil : .easeOut(duration: 0.15)) {
            if isFolded { model.folded.insert(group) } else { model.folded.remove(group) }
        }
    }

    private func takeKeys() async {
        isFocused = true
        try? await Task.sleep(for: .milliseconds(50))
        let window = NSApp.keyWindow
        window?.makeFirstResponder(window?.contentView)
    }

    private func move(_ direction: MoveCommandDirection) {
        let hidden = model.folded.flatMap(\.pages)
        let group = PageGroup.allCases.first { $0.pages.contains(model.page) }
        switch direction {
        case .up, .down:
            let all = [.home] + PageGroup.allCases.flatMap(\.pages) + [.setup]
            model.page = Finding.next(to: model.page, by: direction == .up ? -1 : 1, in: all) { !hidden.contains($0) }
        case .left: if let group { fold(group, true) }
        case .right: if let group { fold(group, false) }
        default: break
        }
    }
}

struct FindPanel: SwiftUI.View {
    let model: Model
    @State var typed = ""
    @State private var place = 0
    @FocusState private var isTyping: Bool

    private struct Found: Identifiable {
        let id: String
        let title: String
        let kind: String
        let symbol: String
        let open: () -> Void
    }

    var body: some SwiftUI.View {
        let found = all.filter { Finding.matches(typed, $0.title) }
        ZStack(alignment: .top) {
            Color.black.opacity(0.35).ignoresSafeArea().onTapGesture(perform: close).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 10) {
                    Image(systemName: "magnifyingglass").foregroundStyle(Theme.muted).accessibilityHidden(true)
                    TextField(t("find.hint"), text: $typed)
                        .textFieldStyle(.plain).font(.title3).focused($isTyping)
                        .accessibilityLabel(t("find.title"))
                        .onSubmit { if found.indices.contains(place) { choose(found[place]) } }
                        .onKeyPress(.downArrow) { step(1, found) }
                        .onKeyPress(.upArrow) { step(-1, found) }
                }
                .padding(.horizontal, 10).padding(.vertical, 8)
                Divider()
                if found.isEmpty { Text(t("find.none")).foregroundStyle(Theme.muted).padding(10) }
                ScrollViewReader { reader in
                    ScrollView {
                        VStack(spacing: 2) { ForEach(Array(found.enumerated()), id: \.element.id) { row($1, isChosen: $0 == place) } }
                    }
                    .frame(maxHeight: 340)
                    .fixedSize(horizontal: false, vertical: true)
                    .onChange(of: place) { if found.indices.contains(place) { reader.scrollTo(found[place].id) } }
                }
            }
            .padding(10)
            .frame(width: 520)
            .background(Theme.sheet, in: RoundedRectangle(cornerRadius: 16))
            .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(Theme.line))
            .shadow(color: .black.opacity(0.3), radius: 30, y: 20)
            .padding(.top, 60)
        }
        .foregroundStyle(Theme.text)
        .onAppear { isTyping = true }
        .onExitCommand(perform: close)
        .onChange(of: typed) { place = 0 }
        .accessibilityAddTraits(.isModal)
    }

    private func row(_ found: Found, isChosen: Bool) -> some SwiftUI.View {
        Button { choose(found) } label: {
            HStack(spacing: 12) {
                Image(systemName: found.symbol).frame(width: 20).foregroundStyle(Theme.accentText).accessibilityHidden(true)
                Text(found.title)
                Spacer()
                Text(found.kind).font(.footnote).foregroundStyle(Theme.muted)
            }
            .padding(.horizontal, 10)
            .frame(minHeight: 36)
            .background(isChosen ? Theme.accentSoft : .clear, in: RoundedRectangle(cornerRadius: 10))
            .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(isChosen ? Theme.accentText : .clear))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isChosen ? .isSelected : [])
    }

    private var all: [Found] {
        let back = Found(id: "back", title: t("control.back"), kind: t("find.command"), symbol: "arrow.uturn.backward", open: model.comeHome)
        let devices = model.snapshot.devices.map { device in
            Found(id: device.id, title: device.name, kind: t("page.devices"), symbol: Words.symbol(device.kind)) { model.openRights(device.id) }
        }
        let pages = MacPage.allCases.map { page in Found(id: page.rawValue, title: page.title, kind: t("find.page"), symbol: page.symbol) { model.page = page } }
        let quit = Found(id: "quit", title: t("do.quit"), kind: t("find.command"), symbol: "power") { NSApp.terminate(nil) }
        return (model.isBusy ? [back] : []) + devices + pages + [quit]
    }

    private func step(_ step: Int, _ found: [Found]) -> KeyPress.Result {
        place = Finding.next(place, by: step, of: found.count)
        if found.indices.contains(place) { AccessibilityNotification.Announcement(found[place].title).post() }
        return .handled
    }

    private func choose(_ found: Found) {
        close()
        found.open()
    }

    private func close() { model.isFinding = false }
}
