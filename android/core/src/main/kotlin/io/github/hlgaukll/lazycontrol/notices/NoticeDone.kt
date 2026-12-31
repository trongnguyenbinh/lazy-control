package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.refuse
import java.nio.ByteBuffer
import java.nio.ByteOrder

internal enum class NoticeResult(val number: Byte) { DONE(1), NOT_ALLOWED(2), NOT_POSSIBLE(3) }

internal data class NoticeDone(val request: Int, val result: NoticeResult) {
    fun write(): ByteArray = ByteBuffer.allocate(SIZE).order(ByteOrder.LITTLE_ENDIAN).putInt(request).put(result.number).array()

    companion object {
        const val SIZE = 5

        fun read(content: ByteArray): NoticeDone {
            val values = ByteBuffer.wrap(content).order(ByteOrder.LITTLE_ENDIAN)
            val request = values.getInt()
            val number = values.get()
            if (request !in Notice.ids) refuse("The number of a request is not valid.")
            return NoticeDone(request, NoticeResult.entries.find { it.number == number } ?: refuse("The result is unknown."))
        }
    }
}
