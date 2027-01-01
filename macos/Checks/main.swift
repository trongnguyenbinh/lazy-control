import CoreGraphics
import Foundation

final class FakeTap: TapHandle, @unchecked Sendable {
    var isOn = true
    var isClosed = false
    let answer: TapAnswer
    init(_ answer: @escaping TapAnswer) { self.answer = answer }
    func turnOn() { isOn = !isClosed }
    func close() { (isOn, isClosed) = (false, true) }
}

final class System: @unchecked Sendable {
    var made: [TapLevel: FakeTap] = [:]
    var isRefusing = false

    func make(_ level: TapLevel, _ answer: @escaping TapAnswer) -> TapHandle? {
        if level == .keyboard, isRefusing { return nil }
        let tap = FakeTap(answer)
        made[level] = tap
        return tap
    }

    func press(_ code: UInt16, down: Bool, flags: CGEventFlags = [], from app: Int64 = 0, type: CGEventType? = nil) -> Bool {
        let event = CGEvent(keyboardEventSource: nil, virtualKey: code, keyDown: down)!
        event.flags = flags
        event.setIntegerValueField(.eventSourceUnixProcessID, value: app)
        expect(event.getIntegerValueField(.eventSourceUnixProcessID) == app, "the event tells who made it")
        for level in app == 0 ? [TapLevel.keyboard, .session] : [.session] {
            if let tap = made[level], tap.isOn, tap.answer(type ?? (down ? .keyDown : .keyUp), event) { return true }
        }
        return false
    }
}

enum Warps: CaseIterable { case work, doNothing, freeze }

final class Screen: @unchecked Sendable {
    let bounds = CGRect(x: 0, y: 0, width: 1600, height: 1000)
    var place = CGPoint(x: 0, y: 400)
    var hidden = 0
    var jump = CGVector.zero
    var warps = Warps.work
    var isFrozen = false
    var clock = 0.0

    var calls: CursorCalls {
        CursorCalls(
            place: { self.place }, warp: { self.warp($0) },
            warpLater: { place in
                switch self.warps {
                case .work: self.warp(place)
                case .doNothing: break
                case .freeze: self.isFrozen = true
                }
            },
            hide: { self.hidden += $0 ? 1 : -1 }, screens: { [self.bounds] }, time: { self.clock })
    }

    private func warp(_ to: CGPoint) {
        jump = CGVector(dx: jump.dx + to.x - place.x, dy: jump.dy + to.y - place.y)
        (place, isFrozen) = (to, false)
    }

    func hand(_ dx: Double, _ dy: Double) -> CGEvent {
        clock += 8
        if !isFrozen {
            place = CGPoint(x: min(max(place.x + dx, 0), bounds.maxX - 1), y: min(max(place.y + dy, 0), bounds.maxY - 1))
        }
        defer { jump = .zero }
        return moveEvent(place, dx + jump.dx, dy + jump.dy)
    }
}

func moveEvent(_ place: CGPoint, _ dx: Double, _ dy: Double) -> CGEvent {
    let event = CGEvent(mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: place, mouseButton: .left)!
    event.setDoubleValueField(.mouseEventDeltaX, value: dx)
    event.setDoubleValueField(.mouseEventDeltaY, value: dy)
    return event
}

func change(_ event: CGEvent) -> CGVector {
    CGVector(dx: event.getDoubleValueField(.mouseEventDeltaX), dy: event.getDoubleValueField(.mouseEventDeltaY))
}

final class Desktop: Platform, @unchecked Sendable {
    let lock = NSLock()
    var tap: InputTap?
    var isAway = false
    var keys: [String] = []
    var moved = (0.0, 0.0)
    func changed() {}
    func capture() {
        tap?.grab()
        lock.withLock { isAway = true }
    }
    func free(x: Double, y: Double) {
        tap?.release(at: CGPoint(x: x, y: y))
        lock.withLock { isAway = false }
    }
    func play(played: Played, ticket: Ticket) {
        if case let .move(_, _, dx, dy) = played { lock.withLock { moved = (moved.0 + dx, moved.1 + dy) } }
        if case let .key(usage, down) = played { lock.withLock { keys.append("\(String(usage, radix: 16))\(down ? "+" : "-")") } }
    }
    func setClipboard(text _: String) {}
    var seen: [String] { lock.withLock { keys } }
    var away: Bool { lock.withLock { isAway } }
}

func expect(_ holds: Bool, _ what: String) {
    guard !holds else { return }
    print("FAILED: \(what)")
    exit(1)
}

func until(_ what: String, _ holds: () -> Bool) {
    let limit = Date.now.addingTimeInterval(8)
    while !holds() {
        expect(Date.now < limit, what)
        usleep(2000)
    }
}

let folder = FileManager.default.temporaryDirectory.appending(path: "lazy-tap-\(UUID().uuidString)")
let (mac, other, system, screen) = (Desktop(), Desktop(), System(), Screen())
func open(_ name: String, _ desktop: Desktop, side: Side?) throws -> Engine {
    let engine = try Engine(
        setup: Setup(
            folder: folder.appending(path: name).path, name: name, kind: .computer, listen: "127.0.0.1:0", defaultSide: side,
            certificate: nil, key: nil),
        platform: desktop)
    engine.setHost(host: .ready)
    engine.setScreens(screens: [ScreenRect(x: 0, y: 0, width: 1600, height: 1000)])
    return engine
}
let (here, there) = (try open("Mac", mac, side: .left), try open("Ubuntu", other, side: nil))
let tap = InputTap(engine: here, make: { system.make($0, $1) }, cursor: screen.calls)
mac.tap = tap

func digits(_ engine: Engine) -> String? {
    if case let .compare(_, digits, _, true, _) = engine.snapshot().pairing { digits } else { nil }
}
here.openPairing(isOpen: true)
there.call(typed: "127.0.0.1:\(here.port())")
until("both show digits") { digits(here) != nil && digits(there) != nil }
expect(here.confirm(digits: digits(there)!) && there.confirm(digits: digits(here) ?? digits(there)!), "the digits agree")
until("connected") { [here, there].allSatisfy { $0.snapshot().devices.first?.link == .connected } }
there.allow(id: there.snapshot().devices[0].id, right: .controls, isOn: true)
until("the right is given") { there.snapshot().devices[0].rights.controls }
tap.start()

func cross() {
    until("the pointer crosses") {
        if !mac.away {
            screen.place = CGPoint(x: 0, y: 400)
            _ = here.localMoved(x: 0, y: 400, dx: -30, dy: 0)
        }
        return mac.away
    }
}
func home(_ what: String) {
    until(what) { !mac.away && here.snapshot().control == .here && there.snapshot().control == .here }
    expect(screen.hidden == 0, "\(what): the pointer is shown again")
    expect(screen.place.x == 40 && abs(screen.place.y - 400) < 2, "\(what): the pointer is back where it left: \(screen.place)")
    screen.jump = .zero
    expect(system.made[.keyboard]?.isClosed != false, "\(what): the keyboard tap is gone")
    expect(system.made[.session]?.isOn == true, "\(what): the session tap is on")
    expect(!system.press(0, down: true) && !system.press(0, down: false), "\(what): keys stay on the Mac")
    expect(!system.press(0, down: true, from: 921) && !system.press(0, down: false, from: 921), "\(what): the input method works on the Mac")
}
func home2() { until("both are home") { here.snapshot().control == .here && there.snapshot().control == .here } }
let (a, e, backspace, q, control, option): (UInt16, UInt16, UInt16, UInt16, UInt16, UInt16) = (0, 14, 51, 12, 59, 58)
let both: CGEventFlags = [.maskControl, .maskAlternate]
let controlDown = CGEventFlags(rawValue: CGEventFlags.maskControl.rawValue | 0x1)
let bothDown = CGEventFlags(rawValue: both.rawValue | 0x1 | 0x20)

checkGestures()
expect(system.made[.keyboard] == nil, "no keyboard tap before a visit")
cross()
expect(system.made[.keyboard]?.isOn == true, "the keyboard tap stands first during a visit")
for down in [true, false] { expect(system.press(e, down: down), "a real key is taken") }
for code in [backspace, a] {
    for down in [true, false] { expect(system.press(code, down: down, from: 921), "a key from another app is dropped") }
}
for down in [true, false] { expect(system.press(e, down: down), "a real key is taken") }
until("four keys arrive") { other.seen.count >= 4 }
usleep(100_000)
expect(other.seen == ["8+", "8-", "8+", "8-"], "only real keys arrive: \(other.seen)")
print("ok: keys made by another app are not sent")

expect(system.press(control, down: true, flags: controlDown, type: .flagsChanged), "control is taken")
expect(system.press(option, down: true, flags: bothDown, type: .flagsChanged), "option is taken")
expect(system.press(control, down: false, flags: [], from: 921, type: .flagsChanged), "a made-up release is dropped")
expect(system.press(q, down: true, flags: both), "the shortcut is taken")
until("the shortcut brings the mouse home") { !mac.away }
_ = system.press(q, down: false, flags: both)
_ = system.press(option, down: false, flags: controlDown, type: .flagsChanged)
_ = system.press(control, down: false, flags: [], type: .flagsChanged)
home("after the shortcut")
cross()
_ = system.press(q, down: true, flags: both, from: 921)
home("after the shortcut made by another app")
print("ok: the shortcut always brings the mouse home")

system.isRefusing = true
_ = here.localMoved(x: 0, y: 400, dx: -30, dy: 0)
until("the refusal is written") {
    here.journalText().contains("did not let the app take the keyboard")
}
home("after macOS refuses the tap")
system.isRefusing = false
print("ok: a tap that cannot be made gives the mouse back")

for level in [TapLevel.keyboard, .session] {
    for kind in [CGEventType.tapDisabledByTimeout, .tapDisabledByUserInput] {
        cross()
        system.made[level]!.isOn = false
        expect(!system.made[level]!.answer(kind, CGEvent(source: nil)!), "nothing is swallowed")
        home("after \(level) is turned off")
    }
    cross()
    system.made[level]!.isOn = false
    tap.check()
    home("after \(level) dies in silence")
}
print("ok: a tap that is turned off gives the mouse back")
let spot = CGPoint(x: 1599, y: 667)
for warps in Warps.allCases {
    screen.warps = warps
    cross()
    other.lock.withLock { other.moved = (0, 0) }
    expect(screen.place == spot && screen.hidden == 1, "the pointer waits at the outer edge, away from the corners: \(screen.place)")
    var hand = (0.0, 0.0)
    for step in 0..<600 {
        let (dx, dy) = (step < 300 ? -3.0 : 2.0, step % 60 < 30 ? 7.0 : -6.0)
        hand = (hand.0 + dx, hand.1 + dy)
        expect(system.made[.session]!.answer(.mouseMoved, screen.hand(dx, dy)), "the movement is taken")
        if warps != .doNothing {
            expect(hypot(screen.place.x - spot.x, screen.place.y - spot.y) <= CursorHold.leash + 20, "the pointer stays near its spot: \(screen.place)")
        }
        usleep(400)
    }
    until("the whole movement arrives, warps \(warps): \(other.lock.withLock { other.moved }) of \(hand)") { other.lock.withLock { other.moved == hand } }
    here.comeHome()
    until("home") { !mac.away }
    expect(screen.hidden == 0 && screen.place.x == 40, "the pointer is back and shown")
    for _ in 0..<20 { expect(!system.made[.session]!.answer(.mouseMoved, screen.hand(5, 1)), "the mouse moves the Mac again") }
    usleep(50_000)
    expect(!mac.away, "the jump home does not cross again")
    home2()
}
for warps in Warps.allCases {
    for (x, y) in [(1.0, 0.0), (-1.0, 0.0), (0.0, 1.0), (0.0, -1.0)] {
        let desk = Screen()
        (desk.warps, desk.place) = (warps, CGPoint(x: 0, y: 400))
        var hold = CursorHold(calls: desk.calls)
        for pace in [1.0, 60.0, 1.0, 20.0, 5.0, -3.0, -20.0, -4.0, 2.0] {
            for step in 0..<120 {
                let event = desk.hand(x * pace, y * pace)
                let real = hold.moved(to: event.location, by: change(event))
                expect(real.dx == x * pace && real.dy == y * pace, "warps \(warps), pace \(pace) to \(x),\(y), step \(step): sent \(real)")
            }
        }
    }
}
print("ok: slow and fast movement arrives whole in all four directions")
for (name, from) in [("drifting", CGPoint(x: 0.77, y: 648.84)), ("frozen", CGPoint(x: 0, y: 373))] {
    let text = try String(contentsOfFile: "macos/Checks/raw/\(name).txt", encoding: .utf8)
    let rows = text.split(separator: "\n").map { $0.split(separator: " ").compactMap { Double($0) } }
    let desk = Screen()
    let bounds = [CGRect(x: 0, y: 0, width: 1512, height: 982)]
    let calls = CursorCalls(place: { from }, warp: { _ in }, warpLater: { _ in }, hide: { _ in }, screens: { bounds }, time: { desk.clock })
    var hold = CursorHold(calls: calls)
    var (hand, sent, first) = (CGVector.zero, CGVector.zero, CGVector.zero)
    for (number, row) in rows.enumerated() {
        desk.clock += 8
        let given = CGVector(dx: row[2], dy: row[3])
        let real = hold.moved(to: CGPoint(x: row[0], y: row[1]), by: given)
        if number == 0 {
            first = real
            continue
        }
        expect(real == given, "\(name) \(number): hand \(given), sent \(real)")
        hand = CGVector(dx: hand.dx + given.dx, dy: hand.dy + given.dy)
        sent = CGVector(dx: sent.dx + real.dx, dy: sent.dy + real.dy)
    }
    expect(hand == sent && abs(first.dx) < 100 && abs(first.dy) < 100, "\(name): all of the hand arrives and the first jump does not")
    print("ok: replay \(name), \(rows.count) moves: hand \(Int(hand.dx)),\(Int(hand.dy)) sent \(Int(sent.dx)),\(Int(sent.dy)), first \(Int(first.dx.rounded())),\(Int(first.dy.rounded())), warps \(hold.warps)")
}
expect(CursorHold.spot([CGRect(x: 0, y: 0, width: 1512, height: 982)], awayFrom: .zero) == CGPoint(x: 1511, y: 655), "the spot has whole coordinates")
print("ok: the pointer waits on the Mac while the hand moves the other one")
expect(Finding.matches("thiet bi", "Thêm thiết bị") && Finding.matches("BI them", "Thêm thiết bị"), "words are found without accents and in any order")
expect(Finding.matches("dong", "Hoạt động") && Finding.matches("", "Home") && !Finding.matches("home x", "Home"), "đ is found as d, and every word has to match")
expect(Finding.next(0, by: -1, of: 3) == 2 && Finding.next(2, by: 1, of: 3) == 0 && Finding.next(0, by: 1, of: 0) == 0, "the choice goes around")
expect(Finding.next(to: 2, by: 1, in: [1, 2, 3, 4]) { $0 == 1 || $0 == 4 } == 4 && Finding.next(to: 3, by: -1, in: [1, 2, 3, 4]) { $0 == 1 || $0 == 4 } == 1, "arrows leave a folded group to the page next to it")
print("ok: search")
tap.stop()
here.close()
there.close()
try? FileManager.default.removeItem(at: folder)
