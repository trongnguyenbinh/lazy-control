import AppKit
import CoreGraphics

final class InputPlayer: @unchecked Sendable {
    private static let flags: [UInt8: CGEventFlags] = [
        0xe0: .maskControl, 0xe1: .maskShift, 0xe2: .maskAlternate, 0xe3: .maskCommand,
        0xe4: .maskControl, 0xe5: .maskShift, 0xe6: .maskAlternate, 0xe7: .maskCommand,
    ]
    private static let buttons: [UInt8: (CGMouseButton, CGEventType, CGEventType, CGEventType)] = [
        1: (.left, .leftMouseDown, .leftMouseUp, .leftMouseDragged), 2: (.right, .rightMouseDown, .rightMouseUp, .rightMouseDragged),
        4: (.center, .otherMouseDown, .otherMouseUp, .otherMouseDragged),
    ]
    private static let textPiece = 20
    private static let sameSpot = 4.0

    private let queue = DispatchQueue(label: "input", qos: .userInteractive)
    private let source = CGEventSource(stateID: .hidSystemState)
    private var held: Set<UInt8> = []
    private var heldButton: UInt8?
    private var last = (button: UInt8(0), at: Date.distantPast, place: CGPoint.zero, count: 0)
    private var repeating: DispatchSourceTimer?
    private var isPhone = false
    private var smooth = SmoothScroll()
    private var scrolling: DispatchSourceTimer?

    func play(_ played: Played, _ ticket: Ticket) {
        queue.async { [self] in
            guard CGPreflightPostEventAccess(), ticket.starts() else { return }
            switch played {
            case .stay: isPhone = true
            case let .gesture(gesture): perform(gesture)
            case let .place(x, y):
                isPhone = false
                move(to: CGPoint(x: x, y: y), dx: 0, dy: 0)
            case let .move(x, y, dx, dy): move(to: CGPoint(x: x, y: y), dx: dx, dy: dy)
            case let .button(button, down, x, y): press(button, down, at: CGPoint(x: x, y: y))
            case let .scroll(vertical, horizontal) where isPhone: glide(Int(vertical), Int(horizontal))
            case let .scroll(vertical, horizontal):
                post(CGEvent(
                    scrollWheelEvent2Source: source, units: .line, wheelCount: 2, wheel1: Int32(vertical), wheel2: -Int32(horizontal), wheel3: 0))
            case let .key(usage, down): key(usage, down)
            case let .media(usage, down): media(usage, down)
            case let .text(text): write(text, ticket)
            }
        }
    }

    private func post(_ event: CGEvent?) {
        event?.setIntegerValueField(.eventSourceUserData, value: InputTap.ownMark)
        event?.post(tap: .cghidEventTap)
    }

    private func move(to place: CGPoint, dx: Double, dy: Double) {
        let button = heldButton.flatMap { Self.buttons[$0] }
        let event = CGEvent(mouseEventSource: source, mouseType: button?.3 ?? .mouseMoved, mouseCursorPosition: place, mouseButton: button?.0 ?? .left)
        event?.setDoubleValueField(.mouseEventDeltaX, value: dx)
        event?.setDoubleValueField(.mouseEventDeltaY, value: dy)
        post(event)
    }

    private func press(_ button: UInt8, _ down: Bool, at place: CGPoint) {
        guard let kind = Self.buttons[button] else { return }
        if down {
            let isAgain = last.button == button && Date.now.timeIntervalSince(last.at) < NSEvent.doubleClickInterval
                && abs(last.place.x - place.x) < Self.sameSpot && abs(last.place.y - place.y) < Self.sameSpot
            last = (button, .now, place, isAgain ? last.count + 1 : 1)
        }
        heldButton = down ? button : nil
        let event = CGEvent(mouseEventSource: source, mouseType: down ? kind.1 : kind.2, mouseCursorPosition: place, mouseButton: kind.0)
        event?.setIntegerValueField(.mouseEventClickState, value: Int64(last.count))
        event?.flags = flags
        post(event)
    }

    private var flags: CGEventFlags {
        held.reduce(into: []) { $0.formUnion(Self.flags[$1] ?? []) }
    }

    private func key(_ usage: UInt8, _ down: Bool) {
        repeating?.cancel()
        repeating = nil
        if down { held.insert(usage) } else { held.remove(usage) }
        send(usage, down, isRepeat: false)
        guard down, Self.flags[usage] == nil, NSEvent.keyRepeatInterval > 0 else { return }
        let timer = DispatchSource.makeTimerSource(queue: queue)
        timer.schedule(deadline: .now() + NSEvent.keyRepeatDelay, repeating: NSEvent.keyRepeatInterval)
        timer.setEventHandler { [weak self] in self?.send(usage, true, isRepeat: true) }
        timer.resume()
        repeating = timer
    }

    private func send(_ usage: UInt8, _ down: Bool, isRepeat: Bool) {
        guard let code = macKeyOfUsage(usage: usage) else { return }
        let event = CGEvent(keyboardEventSource: source, virtualKey: code, keyDown: down)
        if Self.flags[usage] != nil { event?.type = .flagsChanged }
        event?.flags = flags
        event?.setIntegerValueField(.keyboardEventAutorepeat, value: isRepeat ? 1 : 0)
        post(event)
    }

    private func perform(_ gesture: Gesture) {
        guard let shortcut = SystemShortcut.of(gesture, in: SystemShortcut.saved) else {
            if let app = SystemShortcut.app(for: gesture) { NSWorkspace.shared.open(app) }
            return
        }
        for down in [true, false] {
            let event = CGEvent(keyboardEventSource: source, virtualKey: shortcut.code, keyDown: down)
            event?.flags = shortcut.flags
            post(event)
        }
    }

    private func glide(_ vertical: Int, _ horizontal: Int) {
        smooth.add(vertical: vertical, horizontal: horizontal)
        guard scrolling == nil else { return }
        let timer = DispatchSource.makeTimerSource(queue: queue)
        timer.schedule(deadline: .now(), repeating: .milliseconds(8))
        timer.setEventHandler { [weak self] in self?.scrollOn() }
        timer.resume()
        scrolling = timer
    }

    private func scrollOn() {
        guard let part = smooth.next() else {
            scrolling?.cancel()
            scrolling = nil
            return
        }
        post(CGEvent(scrollWheelEvent2Source: source, units: .pixel, wheelCount: 2, wheel1: part.vertical, wheel2: -part.horizontal, wheel3: 0))
    }

    private func media(_ usage: UInt16, _ down: Bool) {
        guard let key = macMediaKeyOfUsage(usage: usage) else { return }
        let state = down ? 0xa : 0xb
        let event = NSEvent.otherEvent(
            with: .systemDefined, location: .zero, modifierFlags: NSEvent.ModifierFlags(rawValue: UInt(state) << 8), timestamp: 0, windowNumber: 0,
            context: nil, subtype: 8, data1: Int(key) << 16 | state << 8, data2: -1)
        post(event?.cgEvent)
    }

    private func write(_ text: String, _ ticket: Ticket) {
        var units: [UniChar] = []
        func flush() {
            guard !ticket.isOver() else { return }
            for down in [true, false] {
                let event = CGEvent(keyboardEventSource: source, virtualKey: 0, keyDown: down)
                event?.flags = []
                event?.keyboardSetUnicodeString(stringLength: units.count, unicodeString: units)
                post(event)
            }
            units = []
        }
        for letter in text.precomposedStringWithCanonicalMapping {
            let next = Array(String(letter).utf16)
            if !units.isEmpty, units.count + next.count > Self.textPiece { flush() }
            units += next
        }
        if !units.isEmpty { flush() }
    }
}
