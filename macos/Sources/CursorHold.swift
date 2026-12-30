import CoreGraphics
import Foundation

struct CursorCalls: Sendable {
    var place: @Sendable () -> CGPoint
    var warp: @Sendable (CGPoint) -> Void
    var warpLater: @Sendable (CGPoint) -> Void
    var hide: @Sendable (Bool) -> Void
    var screens: @Sendable () -> [CGRect]
    var time: @Sendable () -> Double

    static let system: CursorCalls = {
        let queue = DispatchQueue(label: "pointer", qos: .userInteractive)
        let warp: @Sendable (CGPoint) -> Void = {
            CGWarpMouseCursorPosition($0)
            CGAssociateMouseAndMouseCursorPosition(1)
        }
        return CursorCalls(
            place: { CGEvent(source: nil)?.location ?? .zero },
            warp: { place in queue.sync { warp(place) } },
            warpLater: { place in queue.async { warp(place) } },
            hide: { _ = $0 ? CGDisplayHideCursor(CGMainDisplayID()) : CGDisplayShowCursor(CGMainDisplayID()) },
            screens: {
                var count: UInt32 = 0
                var displays = [CGDirectDisplayID](repeating: 0, count: 16)
                CGGetActiveDisplayList(16, &displays, &count)
                return displays.prefix(Int(count)).map(CGDisplayBounds)
            },
            time: { ProcessInfo.processInfo.systemUptime * 1000 })
    }()
}

struct CursorHold {
    static let leash = 40.0
    private static let patience = 40.0
    private static let pause = 300.0
    private static let rawKept = 400

    private let calls: CursorCalls
    private let start: Double
    let spot: CGPoint
    private(set) var moves = 0
    private(set) var warps = 0
    private(set) var jumps = 0
    private(set) var furthest = 0.0
    private(set) var raw: [String] = []
    private var last = CGVector.zero
    private var pending: (jump: CGVector, since: Double)?
    private var warpedAt = -Double.infinity

    init(calls: CursorCalls) {
        let from = calls.place()
        self.calls = calls
        start = calls.time()
        spot = Self.spot(calls.screens(), awayFrom: from)
        pending = (Self.way(from, spot), start)
        calls.hide(true)
        calls.warp(spot)
    }

    static func spot(_ screens: [CGRect], awayFrom place: CGPoint) -> CGPoint {
        guard let last = screens.max(by: { $0.maxX < $1.maxX }) else { return place }
        let heights = [last.minY + last.height / 3, last.minY + last.height * 2 / 3].map { $0.rounded() }
        return CGPoint(x: (last.maxX - 1).rounded(), y: heights.max { abs($0 - place.y) < abs($1 - place.y) } ?? place.y.rounded())
    }

    private static func way(_ from: CGPoint, _ to: CGPoint) -> CGVector { CGVector(dx: to.x - from.x, dy: to.y - from.y) }
    private static func apart(_ a: CGVector, _ b: CGVector) -> Double { hypot(a.dx - b.dx, a.dy - b.dy) }

    mutating func moved(to place: CGPoint, by change: CGVector) -> CGVector {
        let now = calls.time()
        var hand = change
        if let waiting = pending {
            let left = CGVector(dx: change.dx - waiting.jump.dx, dy: change.dy - waiting.jump.dy)
            let hasArrived = Self.apart(Self.way(place, spot), .zero) < Self.apart(waiting.jump, .zero) / 2
            if hasArrived, Self.apart(left, last) < Self.apart(change, last) {
                (hand, pending, warpedAt) = (left, nil, -.infinity)
                jumps += 1
            } else if warps > 0, now - waiting.since > Self.patience {
                pending = nil
            }
        }
        (moves, last) = (moves + 1, hand)
        let back = Self.way(place, spot)
        let drift = Self.apart(back, .zero)
        furthest = max(furthest, drift)
        var isWarped = false
        if let waiting = pending {
            pending = (back, waiting.since)
        } else if drift > max(Self.leash, 3 * Self.apart(hand, .zero)), now - warpedAt > Self.pause {
            (pending, warpedAt) = ((back, now), now)
            (warps, isWarped) = (warps + 1, true)
            calls.warpLater(spot)
        }
        if raw.count < Self.rawKept {
            raw.append(String(
                format: "%.1f at %.2f,%.2f by %.0f,%.0f sent %.2f,%.2f%@", now - start, place.x, place.y, change.dx, change.dy, hand.dx, hand.dy,
                isWarped ? " warp" : ""))
        }
        return hand
    }

    func end(at place: CGPoint?) {
        if let place { calls.warp(place) }
        calls.hide(false)
    }
}
