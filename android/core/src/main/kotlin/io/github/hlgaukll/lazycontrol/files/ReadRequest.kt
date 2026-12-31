package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.refuse
import java.nio.ByteBuffer
import java.nio.ByteOrder

data class ReadRequest(val request: UInt, val id: String, val item: Int, val position: Long, val length: Int) {
    init {
        require(OfferId.isValid(id) && isValid(item, position, length)) { "The request for a piece is not valid." }
    }

    fun write(): ByteArray = ByteBuffer.allocate(SIZE).order(ByteOrder.LITTLE_ENDIAN)
        .putInt(request.toInt()).put(id.hexToByteArray()).putInt(item).putLong(position).putInt(length).array()

    companion object {
        const val MAX_LENGTH = 1_048_576
        internal const val SIZE = 36
        internal val LENGTHS = 1..MAX_LENGTH
        private val ITEMS = 0 until FileList.MAX_ITEMS

        fun read(content: ByteArray): ReadRequest {
            if (content.size != SIZE) refuse("The request for a piece has the wrong length.")
            val values = ByteBuffer.wrap(content).order(ByteOrder.LITTLE_ENDIAN)
            val request = values.getInt().toUInt()
            val id = ByteArray(OfferId.SIZE).also { values.get(it) }.toHexString()
            val item = values.getInt()
            val position = values.getLong()
            val length = values.getInt()
            if (!isValid(item, position, length)) refuse("The request for a piece is not valid.")
            return ReadRequest(request, id, item, position, length)
        }

        private fun isValid(item: Int, position: Long, length: Int) = item in ITEMS && position >= 0 && length in LENGTHS
    }
}
