package io.github.hlgaukll.lazycontrol.link

internal class RateLimit(private val most: Int, private val window: Long = SECOND) {
    private val times = ArrayDeque<Long>()

    fun take(now: Long): Boolean {
        if (freeAt(now) > now) return false
        times.addLast(now)
        return true
    }

    fun freeAt(now: Long): Long {
        while (times.isNotEmpty() && now - times.first() >= window) times.removeFirst()
        return if (times.size < most) now else times.first() + window
    }

    private companion object {
        const val SECOND = 1_000L
    }
}
