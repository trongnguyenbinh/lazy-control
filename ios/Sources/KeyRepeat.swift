import Foundation

@MainActor final class KeyRepeat {
    private let wait: Duration
    private let gap: Duration
    private var running: Task<Void, Never>?

    init(wait: Duration = .milliseconds(400), gap: Duration = .milliseconds(60)) {
        (self.wait, self.gap) = (wait, gap)
    }

    func start(_ press: @escaping @MainActor () -> Bool) {
        stop()
        guard press() else { return }
        running = Task { [wait, gap] in
            try? await Task.sleep(for: wait)
            while !Task.isCancelled, press() { try? await Task.sleep(for: gap) }
        }
    }

    func stop() {
        running?.cancel()
        running = nil
    }
}

struct DeleteRun {
    static let pause: TimeInterval = 0.4
    private var last: TimeInterval?

    mutating func reachesOtherSide(isEmpty: Bool, at time: TimeInterval) -> Bool {
        let isSameRun = last.map { time - $0 < Self.pause } ?? false
        guard isEmpty, !isSameRun else {
            last = time
            return false
        }
        return true
    }
}
