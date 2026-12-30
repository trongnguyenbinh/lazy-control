import SwiftUI

struct ControlPage: View {
    @Bindable var model: PhoneModel
    private let choices = Choices()
    @State private var held: UInt8 = 0
    @State private var lesson = 0
    @State private var isStuck = false
    @Environment(\.verticalSizeClass) private var height
    @Environment(\.accessibilityVoiceOverEnabled) private var hasVoiceOver
    @Environment(\.accessibilitySwitchControlEnabled) private var hasSwitchControl

    private var isWide: Bool { height == .compact }
    private var isReady: Bool { model.target.map { $0.link == .connected && $0.permission == .granted } ?? false }
    private var isLearning: Bool { isReady && (model.isLearning || !choices.knowsGestures) }
    private var page: Page { isReady && !isLearning ? model.page : .pad }
    private var showsMouse: Bool { isReady && !isLearning && page == .pad && (choices.showsMouseButtons || hasVoiceOver || hasSwitchControl) }

    var body: some View {
        VStack(spacing: 8) {
            if !isWide, page != .full { topBar }
            HStack(spacing: 10) {
                if isWide, page != .full, choices.hand == .left { rail }
                pad
                if isWide, page == .keys { KeyGrid(model: model, held: $held, isWide: true).frame(width: 260) }
                if isWide, page != .full, choices.hand == .right { rail }
            }
            if showsMouse { mouse }
            if page == .type { TypeBar(model: model, held: $held, showsKeys: !isWide) }
            if page == .keys, !isWide { KeyGrid(model: model, held: $held, isWide: false) }
            if !isWide, page == .pad || page == .keys { bottom }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, isWide ? 8 : 4)
        .frame(maxWidth: isWide ? .infinity : 700, maxHeight: .infinity)
        .frame(maxWidth: .infinity)
        .background { PageBackground() }
        .overlay(alignment: choices.hand == .right ? .bottomTrailing : .bottomLeading) {
            if page == .full { RoundButton(symbol: "arrow.down.right.and.arrow.up.left", name: "Thoát toàn màn hình", size: 52) { model.page = .pad }.padding(18) }
        }
        .statusBarHidden(page == .full)
        .persistentSystemOverlays(page == .full ? .hidden : .automatic)
        .sheet(item: $model.panel) { panel in PanelView(panel: panel, model: model) }
        .onChange(of: isReady && choices.staysAwake, initial: true) { UIApplication.shared.isIdleTimerDisabled = $1 }
        .onChange(of: model.target?.id) { held = 0 }
        .task(id: model.target.map { "\($0.id) \($0.link)" }) {
            isStuck = model.startsStuck
            guard model.target?.link == .lost else { return }
            try? await Task.sleep(for: .seconds(30))
            if !Task.isCancelled { isStuck = true }
        }
    }

    private var topBar: some View {
        HStack(spacing: 8) {
            if let target = model.target {
                ComputerButton(computer: target, isStuck: isStuck) { model.panel = .computers }
            } else {
                Image("Logo").resizable().frame(width: 36, height: 36).accessibilityHidden(true)
                Text("Lazy Control").font(.title3.weight(.semibold)).accessibilityAddTraits(.isHeader)
            }
            Spacer(minLength: 0)
            if page == .type {
                DirectToggle()
                RoundButton(symbol: "keyboard.chevron.compact.down", name: "Ẩn bàn phím") { model.page = .pad }
            } else {
                RoundButton(symbol: "gearshape", name: "Tùy chỉnh") { model.panel = .settings }
            }
        }
    }

    private var rail: some View {
        VStack(spacing: 8) {
            if page == .type {
                RoundButton(symbol: "keyboard.chevron.compact.down", name: "Ẩn bàn phím") { model.page = .pad }
                RoundButton(symbol: "command", name: "Phím tắt") { model.page = .keys }
            } else {
                Button { model.panel = .computers } label: { LinkDot(link: model.target?.link, isStuck: isStuck).modifier(RoundFace()) }
                    .buttonStyle(.plain).accessibilityLabel("Đổi máy. \(model.target?.name ?? "Chưa ghép máy nào")")
                Group {
                    RoundButton(symbol: "keyboard", name: "Gõ chữ") { model.page = .type }
                    RoundButton(symbol: "command", name: "Phím tắt", isOn: page == .keys) { model.page = page == .keys ? .pad : .keys }
                    ClipboardButton(model: model, isSmall: true)
                }
                .disabled(!isReady || isLearning)
                RoundButton(symbol: "gearshape", name: "Tùy chỉnh") { model.panel = .settings }
            }
        }
    }

    private var pad: some View {
        ZStack {
            RoundedRectangle(cornerRadius: 24).fill(Theme.panel)
            RoundedRectangle(cornerRadius: 24).strokeBorder(Theme.line)
            if isLearning {
                LessonView(step: lesson)
            } else if !isReady {
                PadMessage(model: model, isStuck: isStuck)
            } else if page == .pad {
                Text("Rê ở đây để di chuột").font(.subheadline).foregroundStyle(Theme.muted).padding(24).accessibilityHidden(true)
            }
            if isReady {
                PadArea(send: touched, feel: choices.feel, speed: choices.speed.factor)
                    .accessibilityElement()
                    .accessibilityLabel("Bàn di chuột")
                    .accessibilityHint(Lesson.all.map(\.title).joined(separator: ". "))
                    .accessibilityDirectTouch()
                    .accessibilityAction(named: "Bấm chuột trái") { model.click(1) }
                    .accessibilityAction(named: "Bấm chuột phải") { model.click(2) }
                    .defersSystemGestures(on: .all)
                    .onDisappear(perform: model.stopSteering)
            }
        }
        .overlay(alignment: choices.hand == .right ? .topTrailing : .topLeading) {
            if isReady, !isLearning, page != .full {
                Button { model.page = .full } label: {
                    Image(systemName: "arrow.up.left.and.arrow.down.right").font(.system(size: 17)).foregroundStyle(Theme.muted).frame(width: Theme.touch, height: Theme.touch).contentShape(Rectangle())
                }
                .buttonStyle(.plain).padding(6).accessibilityLabel("Trackpad toàn màn hình")
            }
        }
    }

    private var mouse: some View {
        HStack(spacing: 8) {
            MouseButton(title: "Chuột trái", button: 1, model: model)
            MouseButton(title: "Chuột phải", button: 2, model: model)
        }
    }

    @ViewBuilder private var bottom: some View {
        if isLearning {
            HStack(spacing: 8) {
                Button("Bỏ qua", action: learned).buttonStyle(DockButton())
                Button(lesson < Lesson.all.count - 1 ? "Tiếp" : "Bắt đầu dùng", action: nextLesson).buttonStyle(DockButton(isMain: true))
            }
            .fontWeight(.semibold)
        } else if model.target == nil {
            Button("Nhập địa chỉ", action: model.openPairing).fontWeight(.semibold).buttonStyle(DockButton(isMain: true))
        } else {
            HStack(spacing: 8) {
                if choices.hand == .right { clipboard; shortcuts; typing } else { typing; shortcuts; clipboard }
            }
            .disabled(!isReady)
        }
    }

    private var clipboard: some View { ClipboardButton(model: model, isSmall: false) }

    private var shortcuts: some View {
        Button { model.page = page == .keys ? .pad : .keys } label: { DockLabel(symbol: "command", title: "Phím tắt") }
            .buttonStyle(DockButton(isMain: page == .keys))
            .accessibilityAddTraits(page == .keys ? [.isToggle, .isSelected] : .isToggle)
    }

    private var typing: some View {
        Button { model.page = .type } label: { DockLabel(symbol: "keyboard", title: "Gõ chữ") }.buttonStyle(DockButton(isMain: page != .keys))
    }

    private func touched(_ touch: PhoneTouch) {
        guard isLearning else { return model.steer(touch) }
        if Lesson.all[lesson].isDone(touch) { model.notice = "Đúng rồi" }
    }

    private func nextLesson() {
        if lesson < Lesson.all.count - 1 { lesson += 1 } else { learned() }
    }

    private func learned() {
        choices.knowsGestures = true
        (model.isLearning, lesson) = (false, 0)
    }
}

struct Lesson: Sendable {
    let fingers: Int
    let title: String
    let more: String
    let isDone: @Sendable (PhoneTouch) -> Bool

    static let all = [
        Lesson(fingers: 1, title: "Rê một ngón để di chuột", more: "Chạm để bấm, chạm hai lần để mở. Chạm rồi chạm giữ và rê để kéo.") { if case .move = $0 { true } else { false } },
        Lesson(fingers: 2, title: "Rê hai ngón để cuộn", more: "Chạm hai ngón để bấm chuột phải. Chụm để thu nhỏ. Vuốt ngang nhanh để về trang trước.") { if case .scroll = $0 { true } else { false } },
        Lesson(fingers: 3, title: "Vuốt ba ngón để đổi màn hình", more: "Vuốt lên để xem mọi cửa sổ. Chụm bốn ngón để mở danh sách ứng dụng.") { if case .gesture = $0 { true } else { false } },
    ]
}

struct LessonView: View {
    let step: Int

    var body: some View {
        let lesson = Lesson.all[step]
        CenteredScroll {
            HStack(spacing: 14) {
                ForEach(0..<lesson.fingers, id: \.self) { _ in Circle().fill(Theme.accentSoft).strokeBorder(Theme.accent, lineWidth: 2).frame(width: 34, height: 34) }
            }
            .accessibilityHidden(true)
            Text(lesson.title).font(.headline)
            Text(lesson.more).font(.subheadline).foregroundStyle(Theme.muted)
            HStack(spacing: 6) {
                ForEach(Lesson.all.indices, id: \.self) { Capsule().fill($0 == step ? Theme.accent : Theme.muted.opacity(0.4)).frame(width: $0 == step ? 22 : 8, height: 8) }
            }
            .accessibilityLabel("Bước \(step + 1) trên \(Lesson.all.count)")
        }
    }
}

struct CenteredScroll<Content: View>: View {
    @ViewBuilder let content: Content

    var body: some View {
        GeometryReader { space in
            ScrollView {
                VStack(spacing: 10) { content }
                    .multilineTextAlignment(.center)
                    .frame(maxWidth: 340)
                    .padding(16)
                    .frame(maxWidth: .infinity, minHeight: space.size.height)
            }
            .scrollBounceBehavior(.basedOnSize)
        }
    }
}

struct PadMessage: View {
    let model: PhoneModel
    let isStuck: Bool

    var body: some View {
        CenteredScroll {
            if let target = model.target { state(target) } else { unpaired }
        }
    }

    @ViewBuilder private var unpaired: some View {
        Text("Ghép máy đầu tiên").font(.headline)
        VStack(alignment: .leading, spacing: 6) {
            Text("1. Trên máy tính, mở Lazy Control và vào Thêm máy.")
            Text("2. Gõ địa chỉ hiện ở đó vào đây.")
            Text("3. So 6 số trên hai máy.")
        }
        .multilineTextAlignment(.leading).font(.subheadline).foregroundStyle(Theme.muted)
    }

    @ViewBuilder private func state(_ target: DeviceView) -> some View {
        switch (target.link, target.permission) {
        case (.connected, .denied):
            message("lock", "\(target.name) chưa cho phép", "Trên \(target.name): mở Lazy Control, vào Quyền, chọn \(Own.device) này, bật Được điều khiển máy này. Trang này tự đổi khi bật xong.")
        case (.connected, .locked): message("lock.display", "\(target.name) đang khóa màn hình", "Mở khóa máy đó rồi dùng tiếp.")
        case (.connected, _): ProgressView("Đang hỏi quyền…")
        case (_, _) where target.isReplaced:
            message("exclamationmark.shield", "Máy khác đang trả lời thay \(target.name)", "App không nối vì đó không phải máy đã ghép. Nếu bạn vừa cài lại \(target.name) thì ghép lại máy đó.")
            Button("Chọn máy khác") { model.panel = .computers }.frame(minHeight: Theme.touch)
        case (_, _) where !isStuck:
            message("arrow.triangle.2.circlepath", "Đang nối lại với \(target.name)", "App tự thử lại, không cần bấm gì. Chữ đang gõ vẫn giữ nguyên.")
        default:
            message("wifi.exclamationmark", "Chưa nối được \(target.name)", "Kiểm tra máy đó đang bật và Lazy Control đang chạy. Nếu dùng Tailscale, bật Tailscale trên \(Own.device) này.")
            Button("Thử lại ngay") { model.reconnect(target.id) }.buttonStyle(LazyButton(look: .primary, fills: true))
            Button("Chọn máy khác") { model.panel = .computers }.frame(minHeight: Theme.touch)
        }
    }

    @ViewBuilder private func message(_ symbol: String, _ title: String, _ more: String) -> some View {
        Image(systemName: symbol).font(.title2).foregroundStyle(Theme.accentText).accessibilityHidden(true)
        Text(title).font(.headline)
        Text(more).font(.subheadline).foregroundStyle(Theme.muted)
    }
}
