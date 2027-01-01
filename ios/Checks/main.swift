import Foundation

func same(_ left: PhoneTouch?, _ right: PhoneTouch?, line: UInt = #line) {
    precondition(left == right, "\(String(describing: left)) is not \(String(describing: right))", line: line)
}

precondition("azAZ190 \n".map(Usage.of) == [0x04, 0x1d, 0x04, 0x1d, 0x1e, 0x26, 0x27, 0x2c, 0x28])
precondition(Usage.of("ắ") == nil && Usage.of("🙂") == nil && Usage.of(",") == nil)
precondition(Usage.onlyInserted(in: "abc", since: "ac") == "b")
precondition(Usage.onlyInserted(in: "a", since: "ab") == nil)
precondition(Usage.onlyInserted(in: "â", since: "a") == nil)
precondition(Usage.onlyInserted(in: "dán cả câu", since: "") == nil)

precondition(Usage.strokes(for: "b") == [.key(0x05, isShifted: false)] && Usage.strokes(for: "B") == [.key(0x05, isShifted: true)])
precondition(Usage.strokes(for: "\n") == [.key(0x28, isShifted: false)] && Usage.strokes(for: " ") == [.key(0x2c, isShifted: false)])
precondition(Usage.strokes(for: "1!0)-_/?") == [(0x1e, false), (0x1e, true), (0x27, false), (0x27, true), (0x2d, false), (0x2d, true), (0x38, false), (0x38, true)].map { .key($0.0, isShifted: $0.1) })
precondition((0x21...0x7e).allSatisfy { if case .key = Usage.strokes(for: String(UnicodeScalar(UInt8($0))))[0] { true } else { false } }, "every printable ASCII sign has a key")
precondition(Set((0x20...0x7e).map { "\(Usage.strokes(for: String(UnicodeScalar(UInt8($0)))))" }).count == 95, "no two signs share a key")
for other in ["ắ", "🙂", "’", "tiếng", "\u{212a}"] { precondition(Usage.strokes(for: other) == [.text(other)]) }

for (old, new, deleted, inserted) in [("a ", "a b", 0, "b"), ("a b", "a ", 1, ""), ("a tie", "a tiê", 1, "ê"), ("a tiêng", "a tiếng", 3, "ếng"), ("a b", "a b", 0, ""), ("a hai ba", "a hai ", 2, "")] {
    let change = TypedChange(from: old, to: new)
    precondition(change.deleted == deleted && change.inserted == inserted, "\(old) to \(new): \(change)")
}

var run = DeleteRun()
precondition(run.reachesOtherSide(isEmpty: true, at: 1) && run.reachesOtherSide(isEmpty: true, at: 1.1), "an empty field passes every delete on")
precondition(!run.reachesOtherSide(isEmpty: false, at: 2) && !run.reachesOtherSide(isEmpty: true, at: 2.1) && !run.reachesOtherSide(isEmpty: true, at: 2.4), "a run that cleared the field stays here")
precondition(run.reachesOtherSide(isEmpty: true, at: 3))

@MainActor final class Line {
    var count = 0
    var refused = 0
    var isLinked = true

    func press() -> Bool {
        if isLinked { count += 1 } else { refused += 1 }
        return isLinked
    }
}

@MainActor func checkRepeat() async throws {
    let keys = KeyRepeat(wait: .milliseconds(40), gap: .milliseconds(10))
    let line = Line()
    keys.start(line.press)
    precondition(line.count == 1, "the first press goes at once")
    try await Task.sleep(for: .milliseconds(300))
    precondition(line.count > 3, "a held key repeats")
    keys.stop()
    var seen = line.count
    try await Task.sleep(for: .milliseconds(100))
    precondition(line.count == seen, "nothing after the finger lifts")
    keys.start(line.press)
    line.isLinked = false
    seen = line.count
    for _ in 0..<1000 where line.refused == 0 { try await Task.sleep(for: .milliseconds(10)) }
    precondition(line.refused == 1, "the run notices the lost link")
    line.isLinked = true
    try await Task.sleep(for: .milliseconds(100))
    precondition(line.count == seen, "a lost link ends the run for good")
    line.isLinked = false
    keys.start(line.press)
    line.isLinked = true
    try await Task.sleep(for: .milliseconds(100))
    precondition(line.count == seen, "no run starts without a link")
}
try await checkRepeat()
precondition(KeyNames.likely(for: "MacBook of a friend") == .mac && KeyNames.likely(for: "Ubuntu desk") == .ubuntu)
precondition(KeyNames.allCases.allSatisfy { $0.modifiers.reduce(0) { $0 | $1.bit } == 0x0f })
precondition(KeyNames.mac.modifiers.map(\.bit) == [8, 4, 1, 2] && KeyNames.ubuntu.modifiers.map(\.bit) == [1, 4, 8, 2])

let slow = PointerSpeed.scaled(dx: 1, dy: 0, seconds: 0.016)
let fast = PointerSpeed.scaled(dx: 40, dy: 0, seconds: 0.016)
precondition(slow.dx > 0.8 && slow.dx < 1 && fast.dx == 160 && fast.dy == 0)
precondition(PointerSpeed.scaled(dx: 1, dy: 1, seconds: 0).dx.isFinite)

struct Hand {
    var tracker = PadTracker()
    var time = 10.0
    var acts: [PadAct] = []

    mutating func fingers(_ from: [Spot], to: [Spot], taking seconds: Double, liftAfter: Double = 0) {
        for (id, place) in from.enumerated() { acts += tracker.down(id, at: place, time: time) }
        let steps = max(Int(seconds / 0.008), 1)
        for step in 1...steps where from != to {
            time += 0.008
            let share = Double(step) / Double(steps)
            let places = zip(from, to).map { Spot(x: $0.x + ($1.x - $0.x) * share, y: $0.y + ($1.y - $0.y) * share) }
            acts += tracker.moved(Dictionary(uniqueKeysWithValues: places.enumerated().map { ($0, $1) }), time: time)
        }
        time += from == to ? seconds : liftAfter
        for id in from.indices { acts += tracker.up(id, time: time) }
    }

    mutating func wait(_ seconds: Double) {
        for _ in 0..<Int(seconds / 0.016) {
            time += 0.016
            if tracker.needsTick { acts += tracker.tick(time: time) }
        }
    }

    mutating func take() -> [PadAct] {
        defer { acts = [] }
        return acts
    }

    mutating func gestures() -> [Gesture] {
        take().compactMap { if case let .touch(.gesture(gesture)) = $0 { gesture } else { nil } }
    }

    mutating func scrolled() -> (vertical: Int, horizontal: Int, times: Int) {
        take().reduce((0, 0, 0)) { sum, act in
            guard case let .touch(.scroll(vertical, horizontal)) = act else { return sum }
            return (sum.0 + Int(vertical), sum.1 + Int(horizontal), sum.2 + 1)
        }
    }
}

func row(_ count: Int, x: Double = 100, y: Double = 300) -> [Spot] { (0..<count).map { Spot(x: x + Double($0) * 60, y: y) } }
func shifted(_ row: [Spot], _ x: Double, _ y: Double) -> [Spot] { row.map { Spot(x: $0.x + x, y: $0.y + y) } }
func ring(_ count: Int, _ radius: Double) -> [Spot] {
    (0..<count).map { Spot(x: 200 + radius * cos(Double($0) * 2 * .pi / Double(count)), y: 300 + radius * sin(Double($0) * 2 * .pi / Double(count))) }
}
let (down, up) = (PadAct.touch(.button(button: 1, down: true)), PadAct.touch(.button(button: 1, down: false)))
let right = [PadAct.touch(.button(button: 2, down: true)), .touch(.button(button: 2, down: false)), .feel]
var hand = Hand()

hand.fingers(row(1), to: row(1), taking: 0.08)
precondition(hand.take() == [down, .feel])
hand.wait(0.3)
precondition(hand.take() == [up] && !hand.tracker.needsTick, "one tap is one click")

for _ in 0..<2 {
    hand.fingers(row(1), to: row(1), taking: 0.06)
    hand.time += 0.08
}
hand.wait(0.3)
precondition(hand.take() == [down, .feel, up, down, .feel, up], "two taps are two clicks")

hand.fingers(row(1), to: row(1), taking: 0.06)
hand.time += 0.1
hand.fingers(row(1), to: shifted(row(1), 80, 0), taking: 0.2)
let dragged = hand.take()
precondition(dragged.first == down && dragged.last == up && dragged.filter { $0 == down || $0 == up }.count == 2, "tap and hold drags")
precondition(dragged.dropFirst(2).dropLast().allSatisfy { if case .touch(.move) = $0 { true } else { false } } && dragged.count > 10)

hand.fingers(row(1), to: row(1), taking: 0.5)
hand.wait(0.3)
precondition(hand.take().isEmpty, "a long still touch is no click")
hand.fingers(row(1), to: shifted(row(1), 0, 90), taking: 0.3)
precondition(hand.take().allSatisfy { if case .touch(.move) = $0 { true } else { false } })

hand.fingers(row(2), to: row(2), taking: 0.08)
precondition(hand.take() == right, "two fingers click right")
hand.fingers(row(1), to: row(1), taking: 0.06)
hand.time += 0.05
hand.fingers(row(2), to: row(2), taking: 0.06)
precondition(hand.take() == [down, .feel, up] + right)

hand.fingers(row(2), to: shifted(row(2), 0, 140), taking: 0.4, liftAfter: 0.2)
hand.wait(1)
precondition(hand.scrolled() == (10, 0, 10) && !hand.tracker.needsTick, "a finger that rests does not glide")
hand.fingers(row(2), to: shifted(row(2), 0, -140), taking: 0.12)
let before = hand.scrolled()
hand.wait(5)
let glide = hand.scrolled()
precondition(before.vertical <= -9 && glide.vertical < -15 && glide.vertical > -80 && !hand.tracker.needsTick, "a flick glides on: \(glide)")
hand.fingers(row(2), to: shifted(row(2), 0, 140), taking: 0.12)
hand.wait(0.05)
_ = hand.take()
hand.acts += hand.tracker.down(0, at: row(1)[0], time: hand.time)
hand.wait(0.5)
precondition(hand.take().isEmpty && !hand.tracker.needsTick, "a touch stops the glide")
hand.acts += hand.tracker.up(0, time: hand.time)
_ = hand.take()
hand.fingers(row(2), to: shifted(row(2), 140, 0), taking: 0.6, liftAfter: 0.2)
let sideways = hand.scrolled()
precondition(sideways.vertical == 0 && sideways.horizontal == -10 && !hand.tracker.needsTick, "slow and sideways scrolls: \(sideways)")

hand.fingers(row(2), to: shifted(row(2), 100, 5), taking: 0.15)
precondition(hand.gestures() == [.back])
hand.fingers(row(2), to: shifted(row(2), -100, 5), taking: 0.15)
precondition(hand.gestures() == [.forward])
hand.wait(1)
precondition(hand.take().isEmpty, "a page swipe does not scroll")

hand.fingers(ring(2, 40), to: ring(2, 80), taking: 0.4)
let opened = hand.gestures()
hand.fingers(ring(2, 80), to: ring(2, 40), taking: 0.4)
let closed = hand.gestures()
precondition(opened == Array(repeating: .zoomIn, count: 6) && closed == Array(repeating: .zoomOut, count: 6), "\(opened) \(closed)")

for count in [3, 4] {
    for (x, y, wanted) in [(90.0, 6.0, Gesture.spaceLeft), (-90, 6, .spaceRight), (6, -90, .overview), (6, 90, .appWindows)] {
        hand.fingers(row(count), to: shifted(row(count), x, y), taking: 0.25)
        precondition(hand.gestures() == [wanted], "\(count) fingers \(x),\(y)")
    }
}
for count in [4, 5] {
    hand.fingers(ring(count, 110), to: ring(count, 50), taking: 0.3)
    precondition(hand.gestures() == [.apps])
    hand.fingers(ring(count, 50), to: ring(count, 110), taking: 0.3)
    precondition(hand.gestures() == [.showDesktop])
}
hand.fingers(row(1), to: row(1), taking: 0.06)
_ = hand.take()
precondition(hand.tracker.cancel() == [up] && !hand.tracker.needsTick, "a cancel releases the button")

precondition(Demo.allCases.map(\.rawValue) == ["tour", "pad", "full", "type", "keys", "computers", "settings", "journal", "coach", "denied", "lost", "stuck", "unpaired", "pair", "compare"])
precondition(Demo.tour.page == .pad && Demo.tour.snapshot.devices.count == 1 && Demo.tour.snapshot.devices.allSatisfy { $0.link == .connected && $0.takesClipboard })
precondition(Demo.unpaired.snapshot.devices.isEmpty && Demo.denied.snapshot.devices.allSatisfy { $0.permission == .denied })
precondition(Demo.lost.snapshot.devices.allSatisfy { $0.link == .lost } && Demo.keys.page == .keys)
guard case .compare = Demo.compare.snapshot.pairing else { preconditionFailure() }
print("ok")
