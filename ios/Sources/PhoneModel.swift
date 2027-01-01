import Observation
import SwiftUI
import UIKit

@MainActor @Observable final class PhoneModel {
    private(set) var snapshot: Snapshot
    private(set) var isPairing: Bool
    private(set) var hasFailedToOpen = false
    var page: Page
    var panel: Panel?
    var isLearning = false
    var isDemo: Bool { opener == nil }
    private(set) var isTouring = false
    let startsStuck: Bool
    private var chosenNames: [String: KeyNames] = [:]
    private var seen = UserDefaults.standard.dictionary(forKey: "lastSeen") as? [String: Double] ?? [:]
    @ObservationIgnored private var crashes: CrashReports?
    var draft = ""
    private(set) var hasJustSent = false
    private(set) var caretMoves = 0
    @ObservationIgnored private var sendPause: Task<Void, Never>?
    @ObservationIgnored private let deleting = KeyRepeat()
    var notice: String?
    private var chosen: String?
    @ObservationIgnored private let opener: EngineOpener?
    @ObservationIgnored private var engine: Engine?

    init(opener: EngineOpener) {
        self.opener = opener
        let empty = Demo.unpaired
        (snapshot, page, isPairing, startsStuck) = (empty.snapshot, empty.page, empty.isPairing, false)
    }

    init(demo: Demo) {
        opener = nil
        (snapshot, page, isPairing, startsStuck) = (demo.snapshot, demo.page, demo.isPairing, demo == .stuck)
        (panel, isLearning) = (demo.panel, demo == .coach)
    }

    var computers: [DeviceView] { snapshot.devices.filter { $0.kind == .computer } }
    var target: DeviceView? { computers.first { $0.id == chosen } ?? computers.first }

    func open() {
        guard let opener, engine == nil else { return }
        let platform = PhonePlatform(
            onChange: { [weak self] in Task { @MainActor in self?.refresh() } },
            onClipboard: { text in Task { @MainActor in UIPasteboard.general.string = text } }
        )
        engine = try? opener.open(platform)
        hasFailedToOpen = engine == nil
        crashes = engine.map { engine in CrashReports { engine.toldCrash(reason: $0) } }
        refresh()
    }

    func refresh() {
        guard !isTouring else { return }
        if let unsent = engine?.takeUnsent() {
            draft = unsent + draft
            notice = t("type.failed")
        }
        guard let now = engine?.snapshot(), now != snapshot else { return }
        remember(from: snapshot, to: now)
        snapshot = now
        if !canType { stopDeleting() }
    }

    func startTour() {
        guard computers.isEmpty else { return }
        isTouring = true
        (snapshot, page, isLearning, draft) = (Demo.tour.snapshot, .pad, true, "")
    }

    func endTour() {
        stopDeleting()
        isTouring = false
        (snapshot, page, panel, isLearning, draft, notice) = (Demo.unpaired.snapshot, .pad, nil, false, "", nil)
        refresh()
    }

    func becameActive() {
        open()
        engine?.setInUse(isInUse: true)
        guard !isTouring else { return }
        for computer in computers { engine?.connect(id: computer.id, isWanted: true) }
    }

    func leftScreen() {
        stopDeleting()
        engine?.stopSteering()
        for computer in computers { engine?.connect(id: computer.id, isWanted: false) }
        engine?.setInUse(isInUse: false)
    }

    var journal: [JournalLine] { engine?.journal() ?? (isDemo ? Demo.lines : []) }
    var journalText: String { engine?.journalText() ?? "" }

    func lastSeen(_ id: String) -> Date? { seen[id].map(Date.init(timeIntervalSince1970:)) }

    private func remember(from old: Snapshot, to new: Snapshot) {
        let wereLinked = Set(old.devices.filter { $0.link == .connected }.map(\.id))
        let left = new.devices.filter { $0.link != .connected && wereLinked.contains($0.id) }
        guard !left.isEmpty else { return }
        for device in left { seen[device.id] = Date.now.timeIntervalSince1970 }
        UserDefaults.standard.set(seen.filter { id, _ in new.devices.contains { $0.id == id } }, forKey: "lastSeen")
    }

    var names: KeyNames {
        get {
            guard let target else { return .mac }
            let saved = UserDefaults.standard.string(forKey: "keyNames.\(target.id)").flatMap(KeyNames.init)
            return chosenNames[target.id] ?? saved ?? .likely(for: target.name)
        }
        set {
            guard let target else { return }
            chosenNames[target.id] = newValue
            guard !isTouring else { return }
            UserDefaults.standard.set(newValue.rawValue, forKey: "keyNames.\(target.id)")
        }
    }

    func combine(_ old: String, _ new: String, held: Binding<UInt8>) {
        guard let typed = Usage.onlyInserted(in: new, since: old), let usage = Usage.of(typed) else { return }
        if held.wrappedValue == 0, old.isEmpty, usage == Usage.enter {
            draft = old
            return pressEnter(held: held)
        }
        guard held.wrappedValue != 0 else { return }
        draft = old
        tap(usage, name: typed == "\n" ? "Enter" : typed.uppercased(), held: held)
    }

    func tap(_ usage: UInt8, name: String, held: Binding<UInt8>) {
        steer(.tap(modifiers: held.wrappedValue, usage: usage))
        caretMoves += 1
        if held.wrappedValue != 0 {
            let keys = names.modifiers.filter { held.wrappedValue & $0.bit != 0 }.map(\.name).joined(separator: "+")
            notice = isTouring ? t("tour.nothingSent") : t("type.keysSent", keys, name, target?.name ?? t("word.otherDevice"))
        }
        held.wrappedValue = 0
    }

    func pressEnter(held: Binding<UInt8>) {
        guard let target else { return }
        notice = isTouring ? t("tour.nothingSent") : t("type.enterSent", target.name)
        tap(Usage.enter, name: "Enter", held: held)
    }

    var canType: Bool { page == .type && target?.link == .connected && target?.permission == .granted }

    func type(_ change: TypedChange, held: Binding<UInt8>) {
        guard canType else { return }
        for _ in 0..<change.deleted {
            if held.wrappedValue != 0 { delete(held: held) } else { steer(.tap(modifiers: 0, usage: Usage.delete)) }
        }
        let typed = change.inserted
        for stroke in Usage.strokes(for: typed) {
            switch stroke {
            case let .key(usage, isShifted):
                if isShifted, held.wrappedValue != 0 { held.wrappedValue |= Usage.shift }
                if held.wrappedValue != 0 { tap(usage, name: Usage.name(of: typed), held: held) } else { steer(.tap(modifiers: isShifted ? Usage.shift : 0, usage: usage)) }
            case let .text(text):
                held.wrappedValue = 0
                steer(.text(text: text))
            }
        }
    }

    func delete(held: Binding<UInt8>) {
        guard canType else { return }
        tap(Usage.delete, name: t("key.delete"), held: held)
    }

    func startDeleting(held: Binding<UInt8>) {
        let modifiers = held.wrappedValue
        guard canType else { return }
        var isFirst = true
        deleting.start { [weak self] in
            guard let self, canType else { return false }
            if isFirst { tap(Usage.delete, name: t("key.delete"), held: held) } else { steer(.tap(modifiers: modifiers, usage: Usage.delete)) }
            isFirst = false
            return true
        }
    }

    func stopDeleting() {
        deleting.stop()
    }

    func leftTyping() {
        if page == .type { page = .pad }
    }

    func forget(_ id: String) {
        if id == target?.id {
            stopDeleting()
            stopSteering()
            draft = ""
            _ = engine?.takeUnsent()
        }
        engine?.forget(id: id)
        chosenNames[id] = nil
        UserDefaults.standard.removeObject(forKey: "keyNames.\(id)")
    }

    func choose(_ id: String) {
        guard id != target?.id else { return }
        stopDeleting()
        stopSteering()
        chosen = id
    }

    func reconnect(_ id: String) {
        engine?.connect(id: id, isWanted: true)
    }

    func steer(_ touch: PhoneTouch) {
        guard let target, !isTouring else { return }
        engine?.steer(id: target.id, touch: touch)
    }

    func click(_ button: UInt8) {
        steer(.button(button: button, down: true))
        steer(.button(button: button, down: false))
    }

    func stopSteering() {
        engine?.stopSteering()
    }

    func sendDraft() {
        guard let target, !draft.isEmpty else { return }
        steer(.text(text: draft))
        draft = ""
        hasJustSent = true
        sendPause?.cancel()
        sendPause = Task {
            try? await Task.sleep(for: .milliseconds(700))
            if !Task.isCancelled { hasJustSent = false }
        }
        notice = isTouring ? t("tour.nothingSent") : t("type.sent", target.name)
    }

    func sendClipboard(_ text: String) async {
        if isTouring { return notice = t("tour.nothingSent") }
        guard let engine, let target else { return }
        let isSent = await Task.detached { engine.sendClipboard(id: target.id, text: text) }.value
        notice = isSent
            ? t("phone.clipboardSent", target.name)
            : t("phone.clipboardFailed", target.name, Own.device)
    }

    func openPairing() {
        if isTouring { endTour() }
        stopSteering()
        engine?.openPairing(isOpen: false)
        refresh()
        isPairing = true
    }

    func closePairing() {
        if case let .paired(id, _) = snapshot.pairing { chosen = id }
        engine?.openPairing(isOpen: false)
        isPairing = false
        refresh()
    }

    var pairing: PairingActions {
        PairingActions(
            call: { self.engine?.call(typed: $0) },
            confirm: { _ = self.engine?.confirm(digits: $0) },
            cancel: { self.engine?.cancelPairing() },
            finish: closePairing
        )
    }
}

@MainActor enum Own {
    static let device = UIDevice.current.model
}
