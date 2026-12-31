package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.JsonFields

data class Entry(val edge: ScreenEdge?, val fraction: Double) {
    companion object {
        fun read(content: ByteArray): Entry {
            val fields = JsonFields.read(content)
            return Entry(fields.wholeOrNull("edge", ScreenEdge.numbers)?.let(ScreenEdge::of), fields.fraction("fraction"))
        }
    }
}
