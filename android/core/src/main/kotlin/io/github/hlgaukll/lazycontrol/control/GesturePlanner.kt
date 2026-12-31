package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.Clock

internal class GesturePlanner(
    private val player: GesturePlayer,
    private val clock: Clock,
    private val blockedChanged: (Boolean) -> Unit,
    private val typed: (TypingStep) -> Unit = { }
) {
    private sealed interface Step {
        data class Press(val at: Point) : Step
        data class Move(val to: Point) : Step
        data class Release(val at: Point) : Step
        data class LongPress(val at: Point) : Step
        data class Scroll(val vertical: Int, val horizontal: Int, val at: Point) : Step
        data class Act(val action: DeviceAction) : Step
        class Type(val step: TypingStep) : Step
    }

    private val waiting = ArrayDeque<Step>()
    private var screen: Screen? = null
    private var running: Gesture? = null
    private var finger: Point? = null
    private var downSince = 0L
    private var isPressed = false
    private var isBlocked = false
    private var quietSince: Long? = null
    private var lastId = 0L

    private val isQuiet: Boolean get() = quietSince?.let { clock.milliseconds() - it < QUIET_TIME } == true
    private val isHolding: Boolean get() = finger != null && (running as? Gesture.Stroke)?.staysDown != false

    val isInjecting: Boolean get() = running != null || finger != null
    val isIdle: Boolean get() = running == null && waiting.isEmpty()
    val isOverfull: Boolean get() = waiting.count { it !is Step.Move && it !is Step.Scroll } > MAX_WAITING

    fun begin(screen: Screen) {
        this.screen = screen
        isBlocked = false
    }

    fun press(at: Point) {
        if (screen == null || isQuiet) return
        isPressed = true
        add(Step.Press(at))
    }

    fun release(at: Point) {
        if (!isPressed) return
        isPressed = false
        add(Step.Release(at))
    }

    fun pressLong(at: Point) {
        if (!isPressed) add(Step.LongPress(at))
    }

    fun moveTo(point: Point) {
        if (!isPressed) return
        if (waiting.lastOrNull() is Step.Move) waiting.removeLast()
        add(Step.Move(point))
    }

    fun scroll(vertical: Int, horizontal: Int, at: Point) {
        if (isPressed) return
        val last = waiting.lastOrNull() as? Step.Scroll
        if (last != null) waiting.removeLast()
        add(Step.Scroll(vertical + (last?.vertical ?: 0), horizontal + (last?.horizontal ?: 0), at))
    }

    fun act(action: DeviceAction) = add(Step.Act(action))

    fun type(step: TypingStep): Boolean {
        if (screen == null || isQuiet) return false
        add(Step.Type(step))
        return true
    }

    fun played(id: Long, result: GestureResult) {
        val gesture = running?.takeIf { it.id == id } ?: return
        running = null
        when (gesture) {
            is Gesture.Stroke -> strokePlayed(gesture, result)
            is Gesture.CancelFinger -> if (result == GestureResult.CANCELLED) pause()
            is Gesture.Action -> Unit
        }
        playNext()
    }

    fun turnTo(screen: Screen) {
        this.screen = screen
        if (!isHolding) return
        dropHold()
        cancelFinger()
    }

    fun end() {
        waiting.clear()
        isPressed = false
        screen = null
        if (finger != null || running is Gesture.Stroke) cancelFinger()
    }

    fun forget() {
        waiting.clear()
        isPressed = false
        finger = null
        running = null
    }

    private fun add(step: Step) {
        if (screen == null || isQuiet) return
        waiting += step
        playNext()
    }

    private fun strokePlayed(stroke: Gesture.Stroke, result: GestureResult) {
        if (result == GestureResult.CANCELLED) return pause()
        val isRefused = result == GestureResult.REFUSED
        tellBlocked(isRefused)
        if (isRefused && stroke.staysDown) dropHold()
        if (isRefused && stroke.isContinuation) cancelFinger() else if (isRefused || !stroke.staysDown) finger = null
    }

    private fun pause() {
        forget()
        quietSince = clock.milliseconds()
        typed(TypingStep.Pause)
    }

    private fun tellBlocked(isBlocked: Boolean) {
        if (screen == null || isBlocked == this.isBlocked) return
        this.isBlocked = isBlocked
        blockedChanged(isBlocked)
    }

    private fun dropHold() {
        val release = waiting.indexOfFirst { it is Step.Release }
        if (release < 0) isPressed = false else waiting.removeAt(release)
        val end = if (release < 0) waiting.size else release
        val kept = waiting.filterIndexed { index, step -> index >= end || step !is Step.Move }
        waiting.clear()
        waiting += kept
    }

    private fun cancelFinger() {
        finger = null
        play(Gesture.CancelFinger(++lastId))
    }

    private fun playNext() {
        val screen = screen ?: return
        while (running == null) {
            val step = waiting.removeFirstOrNull() ?: return
            if (leavesField(step)) typed(TypingStep.Break)
            gestureOf(step, screen)?.let(::play)
        }
    }

    private fun leavesField(step: Step) = when (step) {
        is Step.Press, is Step.LongPress, is Step.Scroll -> true
        is Step.Act -> step.action.leavesField
        is Step.Move, is Step.Release, is Step.Type -> false
    }

    private fun play(gesture: Gesture) {
        running = gesture
        player.play(gesture)
    }

    private fun gestureOf(step: Step, screen: Screen): Gesture? = when (step) {
        is Step.Press -> {
            val at = screen.clamp(step.at)
            finger = at
            downSince = clock.milliseconds()
            stroke(at, at, STROKE_TIME, isContinuation = false, staysDown = true)
        }
        is Step.Move -> finger?.let { from -> continued(from, screen.clamp(step.to), STROKE_TIME, staysDown = true) }?.takeIf { it.from != it.to }
        is Step.Release -> finger?.let { from ->
            val rest = downSince + SHORTEST_PRESS - clock.milliseconds()
            continued(from, screen.clamp(step.at), rest.coerceIn(STROKE_TIME, SHORTEST_PRESS), staysDown = false)
        }
        is Step.LongPress -> screen.clamp(step.at).let { tap(it to it, screen.longPressTime + LONG_PRESS_EXTRA) }
        is Step.Scroll -> swipe(step, screen)
        is Step.Act -> Gesture.Action(++lastId, step.action)
        is Step.Type -> {
            typed(step.step)
            null
        }
    }

    private fun swipe(step: Step.Scroll, screen: Screen): Gesture? {
        val swipe = Swipe(screen)
        if (step.vertical == 0 && step.horizontal == 0) return null
        if (step.vertical == 0) return tap(swipe.horizontal(step.horizontal, step.at), SWIPE_TIME)
        if (step.horizontal != 0) waiting.addFirst(step.copy(vertical = 0))
        return tap(swipe.vertical(step.vertical, step.at), SWIPE_TIME)
    }

    private fun tap(path: Pair<Point, Point>, duration: Long) =
        stroke(path.first, path.second, duration, isContinuation = false, staysDown = false)

    private fun continued(from: Point, to: Point, duration: Long, staysDown: Boolean): Gesture.Stroke {
        finger = to
        return stroke(from, to, duration, isContinuation = true, staysDown)
    }

    private fun stroke(from: Point, to: Point, duration: Long, isContinuation: Boolean, staysDown: Boolean) =
        Gesture.Stroke(++lastId, from, to, duration, isContinuation, staysDown)

    private companion object {
        const val STROKE_TIME = 16L
        const val SHORTEST_PRESS = 40L
        const val LONG_PRESS_EXTRA = 100L
        const val SWIPE_TIME = 80L
        const val QUIET_TIME = 1_000L
        const val MAX_WAITING = 256
    }
}
