import Foundation

enum PointerSpeed {
    static func scaled(dx: Double, dy: Double, seconds: Double) -> (dx: Double, dy: Double) {
        let speed = hypot(dx, dy) / max(seconds, 0.001)
        let gain = min(0.75 + speed / 450, 4)
        return (dx * gain, dy * gain)
    }
}

struct Spot: Equatable {
    var x: Double
    var y: Double

    static func - (left: Spot, right: Spot) -> Spot { Spot(x: left.x - right.x, y: left.y - right.y) }
    var length: Double { hypot(x, y) }
}

enum PadAct: Equatable {
    case touch(PhoneTouch)
    case feel
}

struct PadTracker {
    private enum Mode { case undecided, point, drag, scroll, pages, zoom, many, spent }

    private static let slop = 6.0
    private static let choice = 10.0
    private static let tapTime = 0.3
    private static let secondTap = 0.2
    private static let pageTime = 0.25
    private static let pageTravel = 50.0
    private static let manyTravel = 45.0
    private static let manySpread = 0.2
    private static let zoomStep = 0.12
    private static let pointsPerNotch = 14.0
    private static let slowdownPerMillisecond = 0.998
    private static let slowest = 25.0
    private static let fastest = 6000.0
    private static let restTime = 0.06

    private var fingers: [Int: Spot] = [:]
    private var most = 0
    private var mode = Mode.undecided
    private var travel = 0.0
    private var net = Spot(x: 0, y: 0)
    private var startedAt = 0.0
    private var movedAt = 0.0
    private var firstSpread = 0.0
    private var lastSpread = 0.0
    private var rest = Spot(x: 0, y: 0)
    private var speed = Spot(x: 0, y: 0)
    private var glidedAt: Double?
    private var heldAt: Double?
    private var isSecond = false

    var needsTick: Bool { glidedAt != nil || heldAt != nil && fingers.isEmpty }

    mutating func down(_ id: Int, at place: Spot, time: Double) -> [PadAct] {
        var acts: [PadAct] = []
        if fingers.isEmpty {
            glidedAt = nil
            (most, mode, travel, net, startedAt, movedAt) = (0, .undecided, 0, Spot(x: 0, y: 0), time, time)
            (rest, speed) = (Spot(x: 0, y: 0), Spot(x: 0, y: 0))
            isSecond = heldAt.map { time - $0 <= Self.secondTap } ?? false
            if heldAt != nil, !isSecond { acts += release() }
        }
        fingers[id] = place
        if fingers.count > most {
            most = fingers.count
            if most > 1, isSecond, mode != .drag {
                acts += release()
                isSecond = false
            }
            if mode != .drag, mode != .spent, most > 1 {
                (mode, travel, net) = (.undecided, 0, Spot(x: 0, y: 0))
            }
            (firstSpread, lastSpread) = (spread, spread)
        }
        return acts
    }

    mutating func moved(_ places: [Int: Spot], time: Double) -> [PadAct] {
        let steps = places.compactMap { id, place in fingers[id].map { place - $0 } }
        guard !steps.isEmpty else { return [] }
        for (id, place) in places where fingers[id] != nil { fingers[id] = place }
        let count = Double(max(fingers.count, 1))
        let step = Spot(x: steps.reduce(0) { $0 + $1.x } / count, y: steps.reduce(0) { $0 + $1.y } / count)
        let seconds = max(time - movedAt, 0.001)
        movedAt = time
        travel += step.length
        net = Spot(x: net.x + step.x, y: net.y + step.y)
        guard fingers.count == most else { return [] }
        if mode == .undecided { choose() }
        switch mode {
        case .undecided, .spent: return []
        case .point, .drag:
            let scaled = PointerSpeed.scaled(dx: step.x, dy: step.y, seconds: seconds)
            return [.touch(.move(dx: scaled.dx, dy: scaled.dy))]
        case .scroll, .pages:
            let share = min(seconds / 0.04, 1)
            speed = Spot(x: speed.x + (step.x / seconds - speed.x) * share, y: speed.y + (step.y / seconds - speed.y) * share)
            rest = Spot(x: rest.x + step.x, y: rest.y + step.y)
            if mode == .pages {
                guard time - startedAt > Self.pageTime || abs(net.y) > abs(net.x) else { return [] }
                mode = .scroll
            }
            return notches()
        case .zoom: return zoomed()
        case .many: return manyMoved()
        }
    }

    mutating func up(_ id: Int, time: Double) -> [PadAct] {
        guard fingers.removeValue(forKey: id) != nil, fingers.isEmpty else { return [] }
        defer { isSecond = false }
        let isTap = mode == .undecided && travel < Self.choice && time - startedAt < Self.tapTime
        switch (mode, most) {
        case (.drag, _): return release()
        case (.undecided, 1) where isTap:
            let before: [PadAct] = isSecond ? release() : []
            heldAt = time
            return before + [.touch(.button(button: 1, down: true)), .feel]
        case (.undecided, 1): return release()
        case (.undecided, 2) where isTap:
            return [.touch(.button(button: 2, down: true)), .touch(.button(button: 2, down: false)), .feel]
        case (.pages, _) where abs(net.x) >= Self.pageTravel:
            return [.touch(.gesture(gesture: net.x > 0 ? .back : .forward)), .feel]
        case (.scroll, _), (.pages, _):
            if time - movedAt < Self.restTime, speed.length > Self.slowest * 2 {
                let cut = min(1, Self.fastest / speed.length)
                speed = Spot(x: speed.x * cut, y: speed.y * cut)
                glidedAt = time
            }
            return notches()
        default: return []
        }
    }

    mutating func tick(time: Double) -> [PadAct] {
        if fingers.isEmpty, let heldAt, time - heldAt > Self.secondTap { return release() }
        guard let last = glidedAt else { return [] }
        let milliseconds = max(time - last, 0) * 1000
        let kept = pow(Self.slowdownPerMillisecond, milliseconds)
        let reach = (kept - 1) / log(Self.slowdownPerMillisecond) / 1000
        rest = Spot(x: rest.x + speed.x * reach, y: rest.y + speed.y * reach)
        speed = Spot(x: speed.x * kept, y: speed.y * kept)
        glidedAt = speed.length > Self.slowest ? time : nil
        return notches()
    }

    mutating func cancel() -> [PadAct] {
        let acts = release()
        self = PadTracker()
        return acts
    }

    private var middle: Spot {
        let count = Double(max(fingers.count, 1))
        return Spot(x: fingers.values.reduce(0) { $0 + $1.x } / count, y: fingers.values.reduce(0) { $0 + $1.y } / count)
    }

    private var spread: Double {
        let middle = middle
        return fingers.values.reduce(0) { $0 + ($1 - middle).length } / Double(max(fingers.count, 1))
    }

    private mutating func choose() {
        switch most {
        case 1: if travel >= Self.slop { mode = isSecond ? .drag : .point }
        case 2:
            let opened = abs(spread - firstSpread) * 2
            guard max(net.length, opened) >= Self.choice else { return }
            mode = opened > net.length * 1.2 ? .zoom : abs(net.x) > abs(net.y) * 1.5 ? .pages : .scroll
            if mode != .zoom { rest = Spot(x: net.x, y: net.y) }
        default: mode = .many
        }
    }

    private mutating func release() -> [PadAct] {
        guard heldAt != nil else { return [] }
        heldAt = nil
        return [.touch(.button(button: 1, down: false))]
    }

    private mutating func notches() -> [PadAct] {
        let (down, across) = ((rest.y / Self.pointsPerNotch).rounded(.towardZero), (rest.x / Self.pointsPerNotch).rounded(.towardZero))
        guard down != 0 || across != 0 else { return [] }
        rest = Spot(x: rest.x - across * Self.pointsPerNotch, y: rest.y - down * Self.pointsPerNotch)
        return [.touch(.scroll(vertical: Int32(down), horizontal: Int32(-across)))]
    }

    private mutating func zoomed() -> [PadAct] {
        guard lastSpread > 1, spread > 1 else { return [] }
        let steps = (log(spread / lastSpread) / log(1 + Self.zoomStep)).rounded(.towardZero)
        guard steps != 0 else { return [] }
        lastSpread *= pow(1 + Self.zoomStep, steps)
        return Array(repeating: .touch(.gesture(gesture: steps > 0 ? .zoomIn : .zoomOut)), count: min(Int(abs(steps)), 8))
    }

    private mutating func manyMoved() -> [PadAct] {
        let opened = firstSpread > 1 ? spread / firstSpread - 1 : 0
        let found: Gesture
        if most > 3, abs(opened) >= Self.manySpread, abs(opened) * firstSpread > net.length {
            found = opened < 0 ? .apps : .showDesktop
        } else if net.length >= Self.manyTravel {
            if abs(net.x) > abs(net.y) {
                found = net.x > 0 ? .spaceLeft : .spaceRight
            } else {
                found = net.y < 0 ? .overview : .appWindows
            }
        } else {
            return []
        }
        mode = .spent
        return [.touch(.gesture(gesture: found)), .feel]
    }
}
