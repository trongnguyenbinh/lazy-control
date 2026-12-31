package io.github.hlgaukll.lazycontrol.control

import kotlin.math.abs

internal class Pointer(private var screen: Screen) {
    data class Push(val edge: ScreenEdge, val fraction: Double, val overshoot: Double)

    var position = screen.center
        private set

    fun enter(entry: Entry) {
        val along = Point(entry.fraction * screen.right, entry.fraction * screen.bottom)
        position = when (entry.edge) {
            null -> position
            ScreenEdge.LEFT -> screen.clamp(along.copy(x = INSET))
            ScreenEdge.TOP -> screen.clamp(along.copy(y = INSET))
            ScreenEdge.RIGHT -> screen.clamp(along.copy(x = screen.right - INSET))
            ScreenEdge.BOTTOM -> screen.clamp(along.copy(y = screen.bottom - INSET))
        }
    }

    fun move(x: Int, y: Int): Push? {
        val target = Point(position.x + x * screen.density, position.y + y * screen.density)
        position = screen.clamp(target)
        val beyondX = (target.x - position.x) / screen.density
        val beyondY = (target.y - position.y) / screen.density
        return when {
            beyondX == 0.0 && beyondY == 0.0 -> null
            abs(beyondX) >= abs(beyondY) ->
                Push(if (beyondX < 0) ScreenEdge.LEFT else ScreenEdge.RIGHT, position.y / screen.bottom, abs(beyondX))
            else -> Push(if (beyondY < 0) ScreenEdge.TOP else ScreenEdge.BOTTOM, position.x / screen.right, abs(beyondY))
        }
    }

    fun turnTo(screen: Screen) {
        position = screen.clamp(Point(position.x / this.screen.right * screen.right, position.y / this.screen.bottom * screen.bottom))
        this.screen = screen
    }

    private companion object {
        const val INSET = 3.0
    }
}
