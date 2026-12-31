package io.github.hlgaukll.lazycontrol.files

internal class Silence {
    private val silent = mutableSetOf<Long>()
    private var answered = 0L

    @Synchronized
    fun note(link: Long) {
        if (link >= answered) silent += link
        if (silent.size == MAX_LINKS) throw SilentPcException()
    }

    @Synchronized
    fun end(link: Long) {
        answered = maxOf(answered, link)
        silent.removeAll { it < answered }
    }

    private companion object {
        const val MAX_LINKS = 3
    }
}
