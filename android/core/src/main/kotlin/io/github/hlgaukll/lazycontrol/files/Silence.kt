package io.github.hlgaukll.lazycontrol.files

internal class Silence {
    private var last: FileLink? = null
    private var links = 0

    @Synchronized
    fun note(link: FileLink) {
        if (link !== last) links++
        last = link
        if (links == MAX_LINKS) throw SilentPcException()
    }

    @Synchronized
    fun end() {
        links = 0
    }

    private companion object {
        const val MAX_LINKS = 3
    }
}
