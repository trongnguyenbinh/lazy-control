import CoreGraphics
import Foundation

enum TapLevel: Sendable {
    case session, keyboard

    private static let keys: [CGEventType] = [.keyDown, .keyUp, .flagsChanged]
    private static let mouse: [CGEventType] = [
        .mouseMoved, .leftMouseDragged, .rightMouseDragged, .otherMouseDragged, .leftMouseDown, .leftMouseUp, .rightMouseDown, .rightMouseUp,
        .otherMouseDown, .otherMouseUp, .scrollWheel,
    ]

    var place: CGEventTapLocation { self == .session ? .cgSessionEventTap : .cghidEventTap }

    var mask: CGEventMask {
        let keys = Self.keys.reduce(CGEventMask(0)) { $0 | CGEventMask(1) << $1.rawValue }
        return self == .keyboard ? keys : Self.mouse.reduce(keys | CGEventMask(1) << InputTap.systemDefined) { $0 | CGEventMask(1) << $1.rawValue }
    }
}

protocol TapHandle: AnyObject {
    var isOn: Bool { get }
    func turnOn()
    func close()
}

typealias TapAnswer = @Sendable (CGEventType, CGEvent) -> Bool
typealias TapMaker = @Sendable (TapLevel, @escaping TapAnswer) -> TapHandle?

final class SystemTap: TapHandle {
    nonisolated(unsafe) private static let loop: CFRunLoop = {
        nonisolated(unsafe) var found: CFRunLoop?
        let ready = DispatchSemaphore(value: 0)
        let thread = Thread {
            found = CFRunLoopGetCurrent()
            CFRunLoopAddTimer(found, CFRunLoopTimerCreateWithHandler(nil, .greatestFiniteMagnitude, 0, 0, 0) { _ in }, .commonModes)
            ready.signal()
            CFRunLoopRun()
        }
        thread.qualityOfService = .userInteractive
        thread.start()
        ready.wait()
        return found!
    }()

    private final class Listener: Sendable {
        let answer: TapAnswer
        init(_ answer: @escaping TapAnswer) { self.answer = answer }
    }

    private let port: CFMachPort

    private init(port: CFMachPort) { self.port = port }

    static func make(_ level: TapLevel, _ answer: @escaping TapAnswer) -> TapHandle? {
        let listener = Unmanaged.passRetained(Listener(answer))
        let created = CGEvent.tapCreate(
            tap: level.place, place: .headInsertEventTap, options: .defaultTap, eventsOfInterest: level.mask,
            callback: { _, type, event, info in
                guard let info else { return Unmanaged.passUnretained(event) }
                let listener = Unmanaged<Listener>.fromOpaque(info).takeUnretainedValue()
                return listener.answer(type, event) ? nil : Unmanaged.passUnretained(event)
            },
            userInfo: listener.toOpaque())
        guard let created, let source = CFMachPortCreateRunLoopSource(nil, created, 0) else {
            listener.release()
            return nil
        }
        CFRunLoopAddSource(loop, source, .commonModes)
        let tap = SystemTap(port: created)
        tap.turnOn()
        return tap
    }

    var isOn: Bool { CFMachPortIsValid(port) && CGEvent.tapIsEnabled(tap: port) }

    func turnOn() { CGEvent.tapEnable(tap: port, enable: true) }

    func close() {
        CGEvent.tapEnable(tap: port, enable: false)
        CFMachPortInvalidate(port)
    }
}
