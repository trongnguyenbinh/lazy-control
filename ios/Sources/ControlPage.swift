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
            if model.isTouring, page != .full { TourBar(leave: model.endTour) }
            HStack(spacing: 10) {
                if isWide, page != .full, choices.hand == .left { rail }
                pad
                if isWide, page == .keys { KeyGrid(model: model, held: $held, isWide: true).frame(width: 260) }
                if isWide, page != .full, choices.hand == .right { rail }
            }
            if showsMouse { mouse }
            if page == .type { TypeBar(model: model, held: $held, showsKeys: !isWide) }
            if page == .keys, !isWide { KeyGrid(model: model, held: $held, isWide: false) }
            if isWide ? isLearning || model.target == nil : page == .pad || page == .keys { bottom }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, isWide ? 8 : 4)
        .frame(maxWidth: isWide ? .infinity : 700, maxHeight: .infinity)
        .frame(maxWidth: .infinity)
        .background { PageBackground() }
        .overlay(alignment: choices.hand == .right ? .bottomTrailing : .bottomLeading) {
            if page == .full { RoundButton(symbol: "arrow.down.right.and.arrow.up.left", name: t("phone.leaveFull"), size: 52) { model.page = .pad }.padding(18) }
        }
        .statusBarHidden(page == .full)
        .persistentSystemOverlays(page == .full ? .hidden : .automatic)
        .sheet(item: $model.panel) { panel in PanelView(panel: panel, model: model) }
        .onChange(of: isReady && choices.staysAwake, initial: true) { UIApplication.shared.isIdleTimerDisabled = $1 }
        .onChange(of: model.target?.id) { held = 0 }
        .onChange(of: model.isTouring) { lesson = 0 }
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
                    .dynamicTypeSize(...(page == .type ? DynamicTypeSize.xxLarge : .accessibility5))
            } else {
                Image("Logo").resizable().frame(width: 36, height: 36).accessibilityHidden(true)
                Text("Lazy Control").font(.title3.weight(.semibold)).accessibilityAddTraits(.isHeader)
            }
            Spacer(minLength: 0)
            if page == .type {
                DirectToggle()
                RoundButton(symbol: "keyboard.chevron.compact.down", name: t("phone.hideKeyboard")) { model.page = .pad }
            } else {
                RoundButton(symbol: "gearshape", name: t("page.phoneSettings")) { model.panel = .settings }
            }
        }
    }

    private var rail: some View {
        VStack(spacing: 8) {
            if page == .type {
                RoundButton(symbol: "keyboard.chevron.compact.down", name: t("phone.hideKeyboard")) { model.page = .pad }
                RoundButton(symbol: "command", name: t("page.shortcuts")) { model.page = .keys }
            } else {
                Button { model.panel = .computers } label: { LinkDot(link: model.target?.link, isStuck: isStuck).modifier(RoundFace()) }
                    .buttonStyle(.plain).accessibilityLabel(t("phone.changeShort", model.target?.name ?? t("devices.noneShort")))
                Group {
                    RoundButton(symbol: "keyboard", name: t("page.type")) { model.page = .type }
                    RoundButton(symbol: "command", name: t("page.shortcuts"), isOn: page == .keys) { model.page = page == .keys ? .pad : .keys }
                    ClipboardButton(model: model, isSmall: true)
                }
                .disabled(!isReady || isLearning)
                RoundButton(symbol: "gearshape", name: t("page.phoneSettings")) { model.panel = .settings }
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
                Text(t("phone.padHint")).font(.subheadline).foregroundStyle(Theme.muted).padding(24).accessibilityHidden(true)
            }
            if isReady {
                PadArea(send: touched, feel: choices.feel, speed: choices.speed.factor)
                    .accessibilityElement()
                    .accessibilityLabel(t("phone.pad"))
                    .accessibilityHint(Lesson.all.map(\.title).joined(separator: ". "))
                    .accessibilityDirectTouch()
                    .accessibilityAction(named: t("phone.clickLeft")) { model.click(1) }
                    .accessibilityAction(named: t("phone.clickRight")) { model.click(2) }
                    .defersSystemGestures(on: .all)
                    .onDisappear(perform: model.stopSteering)
            }
        }
        .overlay(alignment: choices.hand == .right ? .topTrailing : .topLeading) {
            if isReady, !isLearning, page != .full {
                Button { model.page = .full } label: {
                    Image(systemName: "arrow.up.left.and.arrow.down.right").font(.system(size: 17)).foregroundStyle(Theme.muted).frame(width: Theme.touch, height: Theme.touch).contentShape(Rectangle())
                }
                .buttonStyle(.plain).padding(6).accessibilityLabel(t("phone.full"))
            }
        }
    }

    private var mouse: some View {
        HStack(spacing: 8) {
            MouseButton(title: t("phone.leftButton"), button: 1, model: model)
            MouseButton(title: t("phone.rightButton"), button: 2, model: model)
        }
    }

    @ViewBuilder private var bottom: some View {
        if isLearning {
            HStack(spacing: 8) {
                Button(t("lesson.skip"), action: learned).buttonStyle(DockButton())
                Button(lesson < Lesson.all.count - 1 ? t("lesson.next") : t("lesson.start"), action: nextLesson).buttonStyle(DockButton(isMain: true))
            }
            .fontWeight(.semibold)
        } else if model.target == nil {
            let layout = isWide ? AnyLayout(HStackLayout(spacing: 8)) : AnyLayout(VStackLayout(spacing: 8))
            layout {
                Button(t("phone.enterAddress"), action: model.openPairing).buttonStyle(DockButton(isMain: true))
                Button(t("tour.start"), action: model.startTour).buttonStyle(DockButton())
            }
            .fontWeight(.semibold)
        } else {
            HStack(spacing: 8) {
                if choices.hand == .right { clipboard; shortcuts; typing } else { typing; shortcuts; clipboard }
            }
            .disabled(!isReady)
        }
    }

    private var clipboard: some View { ClipboardButton(model: model, isSmall: false) }

    private var shortcuts: some View {
        Button { model.page = page == .keys ? .pad : .keys } label: { DockLabel(symbol: "command", title: t("page.shortcuts")) }
            .buttonStyle(DockButton(isMain: page == .keys))
            .accessibilityAddTraits(page == .keys ? [.isToggle, .isSelected] : .isToggle)
    }

    private var typing: some View {
        Button { model.page = .type } label: { DockLabel(symbol: "keyboard", title: t("page.type")) }.buttonStyle(DockButton(isMain: page != .keys))
    }

    private func touched(_ touch: PhoneTouch) {
        guard isLearning else { return model.steer(touch) }
        if Lesson.all[lesson].isDone(touch) { model.notice = t("lesson.right") }
    }

    private func nextLesson() {
        if lesson < Lesson.all.count - 1 { lesson += 1 } else { learned() }
    }

    private func learned() {
        choices.knowsGestures = true
        (model.isLearning, lesson) = (false, 0)
    }
}

struct TourBar: View {
    let leave: () -> Void

    var body: some View {
        HStack(spacing: 12) {
            Text(t("tour.about")).font(.footnote).foregroundStyle(Theme.muted).frame(maxWidth: .infinity, alignment: .leading)
            Button(t("tour.end"), action: leave).font(.subheadline.weight(.semibold)).frame(minHeight: Theme.touch)
        }
        .padding(.horizontal, 6)
    }
}

struct Lesson: Sendable {
    let fingers: Int
    let title: String
    let more: String
    let isDone: @Sendable (PhoneTouch) -> Bool

    static var all: [Lesson] {[
        Lesson(fingers: 1, title: t("lesson.one"), more: t("lesson.oneMore")) { if case .move = $0 { true } else { false } },
        Lesson(fingers: 2, title: t("lesson.two"), more: t("lesson.twoMore")) { if case .scroll = $0 { true } else { false } },
        Lesson(fingers: 3, title: t("lesson.three"), more: t("lesson.threeMore")) { if case .gesture = $0 { true } else { false } },
    ]}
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
            .accessibilityLabel(t("lesson.step", "\(step + 1)", "\(Lesson.all.count)"))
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
        Text(t("first.title")).font(.headline)
        VStack(alignment: .leading, spacing: 6) {
            Text(t("first.one"))
            Text(t("first.two"))
            Text(t("first.three"))
        }
        .multilineTextAlignment(.leading).font(.subheadline).foregroundStyle(Theme.muted)
    }

    @ViewBuilder private func state(_ target: DeviceView) -> some View {
        switch (target.link, target.permission) {
        case (.connected, .denied):
            message("lock", t("pad.denied", target.name), t("pad.deniedHint", target.name, Own.device))
        case (.connected, .locked): message("lock.display", t("pad.locked", target.name), t("pad.lockedHint"))
        case (.connected, _): ProgressView(t("pad.asking"))
        case (_, _) where target.isReplaced:
            message("exclamationmark.shield", t("pad.replaced", target.name), t("pad.replacedHint", target.name))
            Button(t("phone.another")) { model.panel = .computers }.frame(minHeight: Theme.touch)
        case (_, _) where !isStuck:
            message("arrow.triangle.2.circlepath", t("pad.again", target.name), t("pad.againHint"))
        default:
            message("wifi.exclamationmark", t("pad.stuck", target.name), t("pad.stuckHint", Own.device))
            Button(t("do.retryNow")) { model.reconnect(target.id) }.buttonStyle(LazyButton(look: .primary, fills: true))
            Button(t("phone.another")) { model.panel = .computers }.frame(minHeight: Theme.touch)
        }
    }

    @ViewBuilder private func message(_ symbol: String, _ title: String, _ more: String) -> some View {
        Image(systemName: symbol).font(.title2).foregroundStyle(Theme.accentText).accessibilityHidden(true)
        Text(title).font(.headline)
        Text(more).font(.subheadline).foregroundStyle(Theme.muted)
    }
}
