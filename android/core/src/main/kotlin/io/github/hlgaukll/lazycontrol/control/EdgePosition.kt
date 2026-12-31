package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.refuse
import java.nio.ByteBuffer
import java.nio.ByteOrder

object EdgePosition {
    private val range = 0.0..1.0

    fun write(fraction: Double): ByteArray {
        require(fraction in range) { "The position on the edge is outside 0 to 1." }
        return ByteBuffer.allocate(Double.SIZE_BYTES).order(ByteOrder.LITTLE_ENDIAN).putDouble(fraction).array()
    }

    fun read(content: ByteArray): Double {
        if (content.size != Double.SIZE_BYTES) refuse("The position on the edge has the wrong length.")
        val fraction = ByteBuffer.wrap(content).order(ByteOrder.LITTLE_ENDIAN).getDouble()
        return if (fraction in range) fraction else refuse("The position on the edge is outside 0 to 1.")
    }
}
