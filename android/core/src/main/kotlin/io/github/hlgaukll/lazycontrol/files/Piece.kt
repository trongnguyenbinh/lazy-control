package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.refuse
import java.nio.ByteBuffer
import java.nio.ByteOrder

class Piece(val request: UInt, data: ByteBuffer) {
    val data: ByteBuffer = data.slice()
        get() = field.duplicate()

    fun write(): ByteArray {
        val content = data
        return ByteBuffer.allocate(HEADER_SIZE + content.remaining()).order(ByteOrder.LITTLE_ENDIAN)
            .putInt(request.toInt()).put(content).array()
    }

    companion object {
        internal const val HEADER_SIZE = 4

        fun read(content: ByteArray): Piece {
            if (content.size <= HEADER_SIZE) refuse("A piece has no content.")
            val values = ByteBuffer.wrap(content).order(ByteOrder.LITTLE_ENDIAN)
            return Piece(values.getInt().toUInt(), values)
        }
    }
}
