package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.refuse

enum class ScreenEdge(val number: Int) {
    LEFT(0), TOP(1), RIGHT(2), BOTTOM(3);

    companion object {
        internal val numbers = 0..3

        internal fun of(number: Int): ScreenEdge = entries.first { it.number == number }

        fun read(content: ByteArray): ScreenEdge =
            entries.find { it.number == content.singleOrNull()?.toInt() } ?: refuse("The edge is not known.")
    }
}
