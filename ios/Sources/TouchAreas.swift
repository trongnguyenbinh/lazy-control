import SwiftUI
import UIKit

final class PadView: UIView {
    var send: (PhoneTouch) -> Void = { _ in }
    var speed = 1.0
    var strength = Feel.light { didSet { if strength != oldValue { feel = UIImpactFeedbackGenerator(style: strength == .strong ? .heavy : .light) } } }
    private var tracker = PadTracker()
    private var clock: CADisplayLink?
    private var feel = UIImpactFeedbackGenerator(style: .light)

    override var editingInteractionConfiguration: UIEditingInteractionConfiguration { .none }

    override func touchesBegan(_ touches: Set<UITouch>, with event: UIEvent?) {
        feel.prepare()
        for touch in touches { play(tracker.down(id(touch), at: spot(touch), time: touch.timestamp)) }
    }

    override func touchesMoved(_ touches: Set<UITouch>, with event: UIEvent?) {
        let places = Dictionary(uniqueKeysWithValues: touches.map { (id($0), spot($0)) })
        play(tracker.moved(places, time: event?.timestamp ?? CACurrentMediaTime()))
    }

    override func touchesEnded(_ touches: Set<UITouch>, with event: UIEvent?) {
        for touch in touches { play(tracker.up(id(touch), time: touch.timestamp)) }
    }

    override func touchesCancelled(_ touches: Set<UITouch>, with event: UIEvent?) { stop() }

    override func willMove(toWindow window: UIWindow?) {
        super.willMove(toWindow: window)
        if window == nil { stop() }
    }

    private func stop() { play(tracker.cancel()) }
    private func id(_ touch: UITouch) -> Int { ObjectIdentifier(touch).hashValue }

    private func spot(_ touch: UITouch) -> Spot {
        let place = touch.preciseLocation(in: nil)
        return Spot(x: place.x, y: place.y)
    }

    private func play(_ acts: [PadAct]) {
        for act in acts {
            switch act {
            case let .touch(.move(dx, dy)): send(.move(dx: dx * speed, dy: dy * speed))
            case let .touch(touch): send(touch)
            case .feel: if strength != .off { feel.impactOccurred() }
            }
        }
        if tracker.needsTick, clock == nil {
            clock = CADisplayLink(target: self, selector: #selector(tick))
            clock?.add(to: .main, forMode: .common)
        } else if !tracker.needsTick {
            clock?.invalidate()
            clock = nil
        }
    }

    @objc private func tick() { play(tracker.tick(time: CACurrentMediaTime())) }
}

final class TouchKeeper: UIGestureRecognizer {
    override func touchesBegan(_ touches: Set<UITouch>, with event: UIEvent) {
        if state == .possible { state = .began }
    }

    override func touchesEnded(_ touches: Set<UITouch>, with event: UIEvent) {
        if event.allTouches?.allSatisfy({ $0.phase == .ended || $0.phase == .cancelled }) != false { state = .ended }
    }

    override func touchesCancelled(_ touches: Set<UITouch>, with event: UIEvent) { state = .cancelled }
}

struct PadArea: UIViewRepresentable {
    let send: (PhoneTouch) -> Void
    let feel: Feel
    let speed: Double

    func makeUIView(context: Context) -> PadView {
        let view = PadView()
        view.isMultipleTouchEnabled = true
        view.isExclusiveTouch = true
        let keeper = TouchKeeper()
        (keeper.cancelsTouchesInView, keeper.delaysTouchesEnded) = (false, false)
        view.addGestureRecognizer(keeper)
        return view
    }

    func updateUIView(_ view: PadView, context: Context) { (view.send, view.strength, view.speed) = (send, feel, speed) }
}

struct HoldArea: UIViewRepresentable {
    let held: (Bool) -> Void

    @MainActor final class Coordinator: NSObject {
        private let held: (Bool) -> Void

        init(held: @escaping (Bool) -> Void) {
            self.held = held
        }

        @objc func changed(_ gesture: UIGestureRecognizer) {
            switch gesture.state {
            case .began: held(true)
            case .ended, .cancelled, .failed: held(false)
            default: break
            }
        }
    }

    func makeCoordinator() -> Coordinator {
        Coordinator(held: held)
    }

    func makeUIView(context: Context) -> UIView {
        let view = UIView()
        let press = UILongPressGestureRecognizer(target: context.coordinator, action: #selector(Coordinator.changed))
        press.minimumPressDuration = 0
        view.addGestureRecognizer(press)
        return view
    }

    func updateUIView(_ view: UIView, context: Context) {}
}
