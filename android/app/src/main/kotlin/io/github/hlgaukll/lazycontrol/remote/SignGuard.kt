package io.github.hlgaukll.lazycontrol.remote

import kotlin.math.abs

internal class SignGuard(private val isCancelling: () -> Boolean) {
    private val ownTouches = ArrayDeque<Pair<Float, Float>>()

    fun began(x: Float, y: Float) {
        ownTouches += x to y
        if (ownTouches.size > REMEMBERED) ownTouches.removeFirst()
    }

    fun mayStop(x: Float, y: Float): Boolean =
        !isCancelling() || ownTouches.none { (ownX, ownY) -> abs(ownX - x) < SAME_PLACE && abs(ownY - y) < SAME_PLACE }

    fun mayMove(): Boolean = !isCancelling()

    private companion object {
        const val REMEMBERED = 2
        const val SAME_PLACE = 1f
    }
}
