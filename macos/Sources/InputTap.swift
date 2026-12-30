import AppKit
import CoreGraphics

final class InputTap: @unchecked Sendable {
    static let ownMark: Int64 = 0x4c5a_4354
    private static let deviceBits: [UInt16: UInt64] = [59: 0x1, 56: 0x2, 60: 0x4, 55: 0x8, 54: 0x10, 58: 0x20, 61: 0x40, 62: 0x2000]
    private static let capsLock: UInt16 = 57
    private static let pixelsPerStep = 10.0
    static let systemDefined: UInt32 = 14
    private static let mediaKeys: [Int: UInt16] = [16: 0xcd, 17: 0xb5, 18: 0xb6, 7: 0xe2, 0: 0xe9, 1: 0xea]

    private let engine: Engine
    private let make: TapMaker
    private let cursor: CursorCalls
    private var hold: CursorHold?
    private let lock = NSLock()
    private var session: TapHandle?
    private var keyboard: TapHandle?
    private var isAway = false
    private var scrolled = (vertical: 0.0, horizontal: 0.0)

    static var isAllowed: Bool { CGPreflightListenEventAccess() && CGPreflightPostEventAccess() }

    init(engine: Engine, make: @escaping TapMaker = SystemTap.make, cursor: CursorCalls = .system) {
        (self.engine, self.make, self.cursor) = (engine, make, cursor)
    }

    var isRunning: Bool { lock.withLock { session != nil } }

    func start() {
        guard !isRunning else { return }
        let made = make(.session) { [weak self] in self?.takes(.session, $0, $1) ?? false }
        lock.withLock { session = made }
    }

    func stop() {
        release()
        lock.withLock {
            session?.close()
            session = nil
        }
    }

    func grab() {
        let made = make(.keyboard) { [weak self] in self?.takes(.keyboard, $0, $1) ?? false }
        lock.withLock {
            keyboard?.close()
            (keyboard, isAway) = (made, true)
            if hold == nil { hold = CursorHold(calls: cursor) }
        }
        if made?.isOn != true || !lock.withLock({ session?.isOn == true }) { giveUp("macOS did not let the app take the keyboard") }
    }

    func release(at place: CGPoint? = nil) {
        let ended = lock.withLock {
            let ended = hold
            keyboard?.close()
            (keyboard, isAway, hold) = (nil, false, nil)
            if let ended { ended.end(at: place) } else if let place { cursor.warp(place) }
            return ended
        }
        guard let ended else { return }
        engine.detail(what: "pointer held: \(ended.moves) moves, spot \(Int(ended.spot.x)),\(Int(ended.spot.y)), furthest \(Int(ended.furthest)), \(ended.warps) warps, \(ended.jumps) jumps seen")
        engine.detail(what: "first pointer moves: \(ended.raw.joined(separator: "; "))")
    }

    func check() {
        let isLost = lock.withLock { isAway && (keyboard?.isOn != true || session?.isOn != true) }
        if isLost { giveUp("macOS turned a tap off") }
    }

    private func giveUp(_ why: String) {
        engine.note(what: why)
        release()
        engine.comeHome()
        lock.withLock { session }?.turnOn()
    }

    func takes(_ level: TapLevel, _ type: CGEventType, _ event: CGEvent) -> Bool {
        let (isAway, hasKeyboard) = lock.withLock { (isAway, keyboard != nil) }
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            let why = type == .tapDisabledByTimeout ? "the tap was too slow" : "the tap was turned off"
            if isAway {
                giveUp(why)
            } else if level == .session {
                engine.note(what: why)
                lock.withLock { session }?.turnOn()
            }
            return false
        }
        if event.getIntegerValueField(.eventSourceUserData) == Self.ownMark { return false }
        if isAway, [.keyDown, .keyUp, .flagsChanged].contains(type) {
            if event.getIntegerValueField(.eventSourceUnixProcessID) != 0 {
                if type == .keyDown, Shortcut.isPressed(event, engine.snapshot().options) { engine.comeHome() }
                return true
            }
            if level == .session, hasKeyboard { return false }
        }
        switch type {
        case .mouseMoved, .leftMouseDragged, .rightMouseDragged, .otherMouseDragged:
            let change = CGVector(dx: event.getDoubleValueField(.mouseEventDeltaX), dy: event.getDoubleValueField(.mouseEventDeltaY))
            let (real, isHeld) = lock.withLock { (hold?.moved(to: event.location, by: change) ?? change, hold != nil) }
            return engine.localMoved(x: event.location.x, y: event.location.y, dx: real.dx, dy: real.dy) || isHeld
        case .leftMouseDown: return engine.localButton(button: 1, down: true)
        case .leftMouseUp: return engine.localButton(button: 1, down: false)
        case .rightMouseDown: return engine.localButton(button: 2, down: true)
        case .rightMouseUp: return engine.localButton(button: 2, down: false)
        case .otherMouseDown, .otherMouseUp:
            guard let button = [2: UInt8(4), 3: 8, 4: 16][event.getIntegerValueField(.mouseEventButtonNumber)] else { return false }
            return engine.localButton(button: button, down: type == .otherMouseDown)
        case .scrollWheel: return scroll(event)
        case .keyDown, .keyUp:
            guard let usage = usageOfMacKey(code: code(event)) else { return false }
            return engine.localKey(usage: usage, down: type == .keyDown)
        case .flagsChanged: return modifier(event)
        default: return type.rawValue == Self.systemDefined && media(event)
        }
    }

    private func code(_ event: CGEvent) -> UInt16 {
        UInt16(truncatingIfNeeded: event.getIntegerValueField(.keyboardEventKeycode))
    }

    private func modifier(_ event: CGEvent) -> Bool {
        let code = code(event)
        guard let usage = usageOfMacKey(code: code) else { return false }
        if code == Self.capsLock {
            let isTaken = engine.localKey(usage: usage, down: true)
            return engine.localKey(usage: usage, down: false) || isTaken
        }
        guard let bit = Self.deviceBits[code] else { return false }
        return engine.localKey(usage: usage, down: event.flags.rawValue & bit != 0)
    }

    private func scroll(_ event: CGEvent) -> Bool {
        if event.getIntegerValueField(.scrollWheelEventIsContinuous) == 0 {
            return engine.localScrolled(
                vertical: Int32(clamping: event.getIntegerValueField(.scrollWheelEventDeltaAxis1)),
                horizontal: Int32(clamping: -event.getIntegerValueField(.scrollWheelEventDeltaAxis2)))
        }
        scrolled.vertical += Double(event.getIntegerValueField(.scrollWheelEventPointDeltaAxis1)) / Self.pixelsPerStep
        scrolled.horizontal -= Double(event.getIntegerValueField(.scrollWheelEventPointDeltaAxis2)) / Self.pixelsPerStep
        let steps = (scrolled.vertical.rounded(.towardZero), scrolled.horizontal.rounded(.towardZero))
        scrolled.vertical -= steps.0
        scrolled.horizontal -= steps.1
        return engine.localScrolled(vertical: Int32(steps.0), horizontal: Int32(steps.1))
    }

    private func media(_ event: CGEvent) -> Bool {
        guard let key = NSEvent(cgEvent: event), key.subtype.rawValue == 8, let usage = Self.mediaKeys[key.data1 >> 16] else { return false }
        let isDown = key.data1 >> 8 & 0xff == 0xa
        return isDown ? engine.localMedia(usage: usage) : engine.localScrolled(vertical: 0, horizontal: 0)
    }
}
