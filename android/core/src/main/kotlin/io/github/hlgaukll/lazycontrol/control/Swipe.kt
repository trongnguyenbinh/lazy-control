package io.github.hlgaukll.lazycontrol.control

import kotlin.math.abs
import kotlin.math.min

internal class Swipe(private val screen: Screen) {
    fun vertical(steps: Int, at: Point): Pair<Point, Point> {
        val (from, to) = along(steps, at.y, screen.bottom, screen.height)
        val x = inside(at.x, screen.right)
        return Point(x, from) to Point(x, to)
    }

    fun horizontal(steps: Int, at: Point): Pair<Point, Point> {
        val (from, to) = along(-steps, at.x, screen.right, screen.width)
        val y = inside(at.y, screen.bottom)
        return Point(from, y) to Point(to, y)
    }

    private fun along(steps: Int, at: Double, last: Double, size: Int): Pair<Double, Double> {
        val longest = min(size / 2.0, last - 2 * margin(last))
        val distance = (steps * STEP * screen.density).coerceIn(-longest, longest)
        val start = inside(at, last)
        val from = if (distance < 0) start.coerceAtLeast(margin(last) + abs(distance)) else start.coerceAtMost(last - margin(last) - distance)
        return from to from + distance
    }

    private fun inside(at: Double, last: Double) = at.coerceIn(margin(last), last - margin(last))

    private fun margin(last: Double) = min(MARGIN * screen.density, last / 4)

    private companion object {
        const val STEP = 64.0
        const val MARGIN = 32.0
    }
}
