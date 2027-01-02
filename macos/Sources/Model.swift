import AppKit
import SwiftUI

enum MacPage: String, CaseIterable, Identifiable {
    case home, devices, pair, rights, journal, keys, setup

    var id: Self { self }

    var title: String {
        switch self {
        case .home: t("page.home")
        case .devices: t("page.devices")
        case .pair: t("page.add")
        case .rights: t("page.permissions")
        case .keys: t("page.shortcuts")
        case .setup: t("page.settings")
        case .journal: t("page.journal")
        }
    }

    var symbol: String {
        switch self {
        case .home: "house"
        case .devices: "macbook.and.iphone"
        case .pair: "plus"
        case .rights: "checkmark.shield"
        case .keys: "keyboard"
        case .setup: "gearshape"
        case .journal: "clock.arrow.circlepath"
        }
    }
}

enum PageGroup: String, CaseIterable, Identifiable {
    case devices, app

    var id: Self { self }

    var title: String { self == .devices ? t("group.devices") : t("group.app") }

    var pages: [MacPage] { self == .devices ? [.devices, .pair, .rights] : [.journal, .keys] }
}

struct SystemRights: Equatable {
    var input = false
    var control = false
    var clipboard = false

    var missing: Int { [input, control].filter { !$0 }.count }

    @MainActor static var now: SystemRights {
        SystemRights(input: CGPreflightListenEventAccess(), control: AXIsProcessTrusted() && CGPreflightPostEventAccess(), clipboard: ClipboardWatch.isAllowed)
    }
}

@MainActor @Observable
final class Model {
    private static let foldedKey = "foldedGroups"
    var page = MacPage.home { didSet { pageChanged(from: oldValue) } }
    var folded = Set((UserDefaults.standard.stringArray(forKey: foldedKey) ?? []).compactMap(PageGroup.init)) {
        didSet { UserDefaults.standard.set(folded.map(\.rawValue).sorted(), forKey: Self.foldedKey) }
    }
    var isFinding = false
    var rightsOf: String?
    private(set) var snapshot: Snapshot
    private(set) var system = SystemRights()
    private(set) var fault: String?
    let ownAddress: String?
    @ObservationIgnored private var engine: Engine?
    @ObservationIgnored private var tap: InputTap?
    @ObservationIgnored private var clipboard: ClipboardWatch?
    @ObservationIgnored private var clock: Timer?
    @ObservationIgnored private var isLocked = ScreenLock.isOn

    init(demo: Snapshot, system: SystemRights, page: MacPage) {
        (snapshot, ownAddress) = (demo, "192.0.2.10")
        self.system = system
        self.page = page
    }

    init(folder: URL, listen: String) {
        snapshot = Snapshot.empty
        let host = String(listen.prefix { $0 != ":" })
        ownAddress = host == "0.0.0.0" ? Addresses.first : host
        let name = Host.current().localizedName ?? "Mac"
        let platform = MacPlatform()
        do {
            let engine = try Engine(
                setup: Setup(folder: folder.path, name: name, kind: .computer, listen: listen, defaultSide: .left, certificate: nil, key: nil),
                platform: platform)
            self.engine = engine
            tap = InputTap(engine: engine)
            platform.tap = tap
            clipboard = ClipboardWatch { [weak engine] in engine?.copied(text: $0) }
            platform.model = self
            follow()
        } catch {
            fault = error.localizedDescription
        }
    }

    var isBusy: Bool { snapshot.control != .here || snapshot.isFinishing }
    var computers: [DeviceView] { snapshot.devices.filter { $0.kind == .computer } }
    var connected: [DeviceView] { snapshot.devices.filter { $0.link == .connected } }

    func refresh() {
        guard let engine else { return }
        snapshot = engine.snapshot()
        system = .now
        engine.setHost(host: isLocked ? .locked : system.control ? .ready : .notAllowed)
        clipboard?.watch(system.clipboard && connected.contains { $0.rights.getsClipboard })
        tap?.check()
        guard let tap, tap.isRunning == connected.isEmpty, system.missing == 0 else { return }
        if connected.isEmpty { tap.stop() } else { tap.start() }
    }

    func received(_ text: String) { clipboard?.put(text) }
    func connect(_ id: String, _ isWanted: Bool) { engine?.connect(id: id, isWanted: isWanted) }
    func openRights(_ id: String) {
        rightsOf = id
        page = .rights
    }

    func comeHome() { engine?.comeHome() }
    func close() { engine?.close() }
    func allow(_ id: String, _ right: Right, _ isOn: Bool) { engine?.allow(id: id, right: right, isOn: isOn) }
    func forget(_ id: String) { engine?.forget(id: id) }
    func put(_ id: String, _ side: Side) { engine?.put(id: id, side: side) }
    func set(_ options: Options) { _ = engine?.setOptions(options: options) }
    func keyShortcuts(_ id: String) -> [KeyShortcut] { engine?.keyShortcuts(id: id) ?? usualKeyShortcuts() }
    func set(_ shortcuts: [KeyShortcut], for id: String) -> Bool { engine?.setKeyShortcuts(id: id, shortcuts: shortcuts) ?? false }

    var journal: [JournalLine] { engine?.journal() ?? (Start.shots == nil ? [] : Shots.journal) }
    var journalText: String { engine?.journalText() ?? "" }
    var isDetailed: Bool { engine?.isDetailed() ?? false }
    func setDetailed(_ isOn: Bool) { engine?.setDetailed(isOn: isOn) }

    var pairing: PairingActions {
        PairingActions(
            call: { [engine] in engine?.call(typed: $0) }, confirm: { [engine] in _ = engine?.confirm(digits: $0) },
            cancel: { [engine] in engine?.cancelPairing() }, finish: { [weak self] in self?.page = .devices },
            openRights: { [weak self] in self?.openRights($0) })
    }

    private func pageChanged(from old: MacPage) {
        for group in folded where group.pages.contains(page) { folded.remove(group) }
        guard page != old, page == .pair || old == .pair else { return }
        engine?.openPairing(isOpen: page == .pair)
    }

    private func follow() {
        setScreens()
        refresh()
        let center = NotificationCenter.default
        center.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.setScreens() }
        }
        for (name, isLocked) in [("com.apple.screenIsLocked", true), ("com.apple.screenIsUnlocked", false)] {
            DistributedNotificationCenter.default().addObserver(forName: .init(name), object: nil, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated { self?.locked(isLocked) }
            }
        }
        clock = .scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in MainActor.assumeIsolated { self?.refresh() } }
    }

    private func locked(_ isLocked: Bool) {
        self.isLocked = isLocked
        if isLocked { comeHome() }
        refresh()
    }

    private func setScreens() {
        var count: UInt32 = 0
        var displays = [CGDirectDisplayID](repeating: 0, count: 16)
        CGGetActiveDisplayList(16, &displays, &count)
        engine?.setScreens(screens: displays.prefix(Int(count)).map { display in
            let bounds = CGDisplayBounds(display)
            return ScreenRect(x: bounds.minX, y: bounds.minY, width: bounds.width, height: bounds.height)
        })
    }
}

enum ScreenLock {
    static var isOn: Bool { (CGSessionCopyCurrentDictionary() as? [String: Any])?["CGSSessionScreenIsLocked"] as? Bool ?? false }
}

final class MacPlatform: Platform, @unchecked Sendable {
    @MainActor weak var model: Model?
    nonisolated(unsafe) weak var tap: InputTap?
    private let player = InputPlayer()

    func changed() { Task { @MainActor in model?.refresh() } }
    func capture() { tap?.grab() }
    func free(x: Double, y: Double) { tap?.release(at: CGPoint(x: x, y: y)) }
    func play(played: Played, ticket: Ticket) { player.play(played, ticket) }
    func setClipboard(text: String) { Task { @MainActor in model?.received(text) } }
}

enum Addresses {
    static var first: String? {
        var list: UnsafeMutablePointer<ifaddrs>?
        guard getifaddrs(&list) == 0 else { return nil }
        defer { freeifaddrs(list) }
        return sequence(first: list, next: { $0?.pointee.ifa_next }).lazy.compactMap { entry -> String? in
            guard let entry, let address = entry.pointee.ifa_addr, address.pointee.sa_family == UInt8(AF_INET),
                  String(cString: entry.pointee.ifa_name).hasPrefix("en") else { return nil }
            var host = [CChar](repeating: 0, count: Int(NI_MAXHOST))
            guard getnameinfo(address, socklen_t(address.pointee.sa_len), &host, socklen_t(host.count), nil, 0, NI_NUMERICHOST) == 0 else { return nil }
            return String(decoding: host.prefix { $0 != 0 }.map(UInt8.init(bitPattern:)), as: UTF8.self)
        }.first
    }
}

extension Snapshot {
    static let empty = Snapshot(
        name: "Mac", devices: [], pairing: .closed, control: .here, trustWaitSeconds: 0,
        options: Options(swapsCommand: true, speedPercent: 100, shortcutModifiers: 5, shortcutUsage: 0x14), isSaved: true, isFinishing: false)
}
