package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.refuse
import java.nio.ByteBuffer
import java.nio.ByteOrder

enum class ReadFailureReason(internal val number: Byte) {
    GONE(1),
    CHANGED(2),
    UNREADABLE(3)
}

data class ReadFailure(val request: UInt, val reason: ReadFailureReason) {
    fun write(): ByteArray =
        ByteBuffer.allocate(SIZE).order(ByteOrder.LITTLE_ENDIAN).putInt(request.toInt()).put(reason.number).array()

    companion object {
        internal const val SIZE = 5

        fun read(content: ByteArray): ReadFailure {
            if (content.size != SIZE) refuse("The answer has the wrong length.")
            val values = ByteBuffer.wrap(content).order(ByteOrder.LITTLE_ENDIAN)
            val request = values.getInt().toUInt()
            val number = values.get()
            val reason = ReadFailureReason.entries.find { it.number == number } ?: refuse("The reason is not known.")
            return ReadFailure(request, reason)
        }
    }
}
