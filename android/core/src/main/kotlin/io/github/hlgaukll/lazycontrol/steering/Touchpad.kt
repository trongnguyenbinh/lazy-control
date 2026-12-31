package io.github.hlgaukll.lazycontrol.steering

import kotlin.math.abs
import kotlin.math.hypot

data class Spot(val x: Double, val y: Double)

internal interface PadOutput {
    fun move(x: Int, y: Int)

    fun scroll(wheel: Int, pan: Int)

    fun press(button: MouseButton)

    fun release(button: MouseButton)
}

internal class Touchpad(private val output: PadOutput) {
    private enum class Stroke { NONE, ONE_FINGER, MOVING, DRAGGING, TWO_FINGERS, SCROLLING, LIFTING, IGNORED }

    private val fingers = LinkedHashMap<Long, Spot>()
    private var stroke = Stroke.NONE
    private var start = Spot(0.0, 0.0)
    private var last = start
    private var lastAt = 0L
    private var beganAt = 0L
    private var canTap = false
    private var isLeftDown = false
    private var isVertical = false
    private var restX = 0.0
    private var restY = 0.0

    var speed = 1.0
    var isReversed = false
    var releaseAt: Long? = null
        private set

    fun down(id: Long, spot: Spot, now: Long) {
        fingers[id] = spot
        when {
            fingers.size == 1 -> begin(spot, now)
            stroke == Stroke.IGNORED || stroke == Stroke.DRAGGING -> return
            fingers.size == 2 && (stroke == Stroke.ONE_FINGER || stroke == Stroke.MOVING) -> {
                canTap = canTap && stroke == Stroke.ONE_FINGER
                stroke = Stroke.TWO_FINGERS
                setStart(middle())
                releaseLeft()
            }
            else -> {
                stroke = Stroke.LIFTING
                canTap = false
            }
        }
    }

    fun moved(spots: Map<Long, Spot>, at: Long) {
        for ((id, spot) in spots) if (id in fingers) fingers[id] = spot
        if (fingers.isEmpty()) return
        when (stroke) {
            Stroke.ONE_FINGER -> if (hasLeft(fingers.values.first(), at)) stroke = if (isLeftDown) Stroke.DRAGGING else Stroke.MOVING
            Stroke.MOVING, Stroke.DRAGGING -> move(fingers.values.first(), at)
            Stroke.TWO_FINGERS -> if (hasLeft(middle(), at)) {
                stroke = Stroke.SCROLLING
                isVertical = abs(last.y - start.y) >= abs(last.x - start.x)
            }
            Stroke.SCROLLING -> scroll(middle())
            Stroke.NONE, Stroke.LIFTING, Stroke.IGNORED -> return
        }
    }

    fun up(id: Long, now: Long) {
        val wasFirst = fingers.keys.firstOrNull() == id
        if (fingers.remove(id) == null) return
        if (fingers.isEmpty()) return finish(now)
        when (stroke) {
            Stroke.TWO_FINGERS -> stroke = Stroke.LIFTING
            Stroke.DRAGGING -> if (wasFirst) {
                stroke = Stroke.IGNORED
                releaseLeft()
            }
            Stroke.SCROLLING -> stroke = Stroke.IGNORED
            else -> return
        }
    }

    fun cancel() {
        fingers.clear()
        stroke = Stroke.NONE
        releaseLeft()
    }

    fun forget() {
        stroke = if (fingers.isEmpty()) Stroke.NONE else Stroke.IGNORED
        isLeftDown = false
        releaseAt = null
    }

    fun releaseDue(now: Long) {
        if (now >= (releaseAt ?: return)) releaseLeft()
    }

    private fun begin(spot: Spot, now: Long) {
        stroke = Stroke.ONE_FINGER
        beganAt = now
        canTap = true
        releaseAt = null
        setStart(spot)
    }

    private fun finish(now: Long) {
        val ended = stroke
        val isTap = canTap && now - beganAt <= TAP_LIMIT
        stroke = Stroke.NONE
        releaseLeft()
        if (!isTap) return
        if (ended == Stroke.LIFTING) {
            output.press(MouseButton.RIGHT)
            output.release(MouseButton.RIGHT)
        } else if (ended == Stroke.ONE_FINGER) {
            isLeftDown = true
            releaseAt = now + HOLD_AFTER_TAP
            output.press(MouseButton.LEFT)
        }
    }

    private fun releaseLeft() {
        releaseAt = null
        if (!isLeftDown) return
        isLeftDown = false
        output.release(MouseButton.LEFT)
    }

    private fun setStart(spot: Spot) {
        start = spot
        last = spot
        restX = 0.0
        restY = 0.0
    }

    private fun hasLeft(spot: Spot, at: Long): Boolean {
        if (hypot(spot.x - start.x, spot.y - start.y) <= SLOP) return false
        last = spot
        lastAt = at
        canTap = false
        return true
    }

    private fun move(spot: Spot, at: Long) {
        val x = spot.x - last.x
        val y = spot.y - last.y
        val perSecond = hypot(x, y) * SECOND / (at - lastAt).coerceAtLeast(1)
        val gain = speed * (1 + (MAX_GAIN - 1) * (perSecond / FAST).coerceAtMost(1.0))
        last = spot
        lastAt = at
        restX += x * gain
        restY += y * gain
        val wholeX = restX.toInt()
        val wholeY = restY.toInt()
        restX -= wholeX
        restY -= wholeY
        if (wholeX != 0 || wholeY != 0) output.move(wholeX, wholeY)
    }

    private fun scroll(spot: Spot) {
        val distance = if (isVertical) spot.y - last.y else last.x - spot.x
        last = spot
        restY += if (isReversed) -distance else distance
        val steps = (restY / STEP).toInt()
        restY -= steps * STEP
        if (steps != 0) output.scroll(if (isVertical) steps else 0, if (isVertical) 0 else steps)
    }

    private fun middle() = fingers.values.take(2).let { (one, other) -> Spot((one.x + other.x) / 2, (one.y + other.y) / 2) }

    private companion object {
        const val SLOP = 8.0
        const val TAP_LIMIT = 300L
        const val HOLD_AFTER_TAP = 200L
        const val MAX_GAIN = 3.0
        const val FAST = 600.0
        const val STEP = 40.0
        const val SECOND = 1_000.0
    }
}
