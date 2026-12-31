package io.github.hlgaukll.lazycontrol.notices

import io.github.hlgaukll.lazycontrol.link.refuse
import java.nio.ByteBuffer
import java.nio.ByteOrder

internal object NoticeGone {
    const val ALL = 0
    private const val SIZE = 4

    fun write(id: Int): ByteArray = ByteBuffer.allocate(SIZE).order(ByteOrder.LITTLE_ENDIAN).putInt(id).array()

    fun read(content: ByteArray): Int {
        val id = ByteBuffer.wrap(content).order(ByteOrder.LITTLE_ENDIAN).getInt()
        return if (id >= ALL) id else refuse("The number of a notification is not valid.")
    }
}
