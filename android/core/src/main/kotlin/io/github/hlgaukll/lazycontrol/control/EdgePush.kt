package io.github.hlgaukll.lazycontrol.control

internal class EdgePush {
    private var edge: ScreenEdge? = null
    private var pushed = 0.0
    private var lastPush = 0L

    fun feed(edge: ScreenEdge, overshoot: Double, now: Long): Boolean {
        if (edge != this.edge || now - lastPush > REST) pushed = 0.0
        this.edge = edge
        lastPush = now
        pushed += overshoot
        if (pushed < THRESHOLD) return false
        pushed = 0.0
        return true
    }

    private companion object {
        const val THRESHOLD = 15.0
        const val REST = 500L
    }
}
