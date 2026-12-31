package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.Hex
import io.github.hlgaukll.lazycontrol.link.JsonFields
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.WireNamed
import io.github.hlgaukll.lazycontrol.link.refuse
import java.nio.ByteBuffer
import java.nio.ByteOrder

internal enum class RequestKind(val mostOpen: Int) { LIST(4), SMALL_PICTURE(8), LARGE_PICTURE(2), ACTION(4) }

internal enum class ContentArea(override val wireName: String) : WireNamed { ALBUMS("albums"), PHOTOS("photos") }

internal data class ContentRequest(val number: Int, val kind: RequestKind, val area: ContentArea? = null) {
    companion object {
        val names = 1..32
        private val numbers = 1..Int.MAX_VALUE
        private val entries = 1L..4_294_967_295L
        private val counts = 1..200
        private val times = 0L..253_402_300_799_999L
        private const val TOKEN_LENGTH = 32
        private const val GET = "get"
        private const val MAX_ENTRIES = 1000
        private const val LARGE: Byte = 2

        fun read(message: Message): ContentRequest = when (message.type) {
            MessageType.CONTENT_ASK -> readList(JsonFields.read(message.content))
            MessageType.PICTURE_ASK -> readPicture(ByteBuffer.wrap(message.content).order(ByteOrder.LITTLE_ENDIAN))
            MessageType.CONTENT_ACT -> readAction(JsonFields.read(message.content))
            else -> refuse("The message is no request.")
        }

        fun readCancel(content: ByteArray): Int = numberIn(ByteBuffer.wrap(content).order(ByteOrder.LITTLE_ENDIAN))

        private fun readList(fields: JsonFields): ContentRequest {
            val number = fields.whole("request", numbers)
            val name = fields.text("area", names)
            val area = ContentArea.entries.find { it.wireName == name }
            if (area != null) check(fields, area)
            return ContentRequest(number, RequestKind.LIST, area)
        }

        private fun check(fields: JsonFields, area: ContentArea) {
            fields.whole("count", counts)
            if (fields.has("after") && !Hex.isLowerCase(fields.text("after"), TOKEN_LENGTH)) refuse("The token of a page is not valid.")
            if (area != ContentArea.PHOTOS) return
            if (fields.has("place")) fields.whole("place", entries)
            if (fields.has("before")) fields.whole("before", times)
        }

        private fun readPicture(values: ByteBuffer): ContentRequest {
            val number = numberIn(values)
            if (values.getInt() == 0) refuse("The number of an entry is not valid.")
            return ContentRequest(number, if (values.get() == LARGE) RequestKind.LARGE_PICTURE else RequestKind.SMALL_PICTURE)
        }

        private fun readAction(fields: JsonFields): ContentRequest {
            val number = fields.whole("request", numbers)
            if (fields.text("action", names) == GET && fields.wholes("entries", entries).size !in 1..MAX_ENTRIES) {
                refuse("The number of entries is not allowed.")
            }
            return ContentRequest(number, RequestKind.ACTION)
        }

        private fun numberIn(values: ByteBuffer): Int =
            values.getInt().also { if (it !in numbers) refuse("The number of a request is not valid.") }
    }
}
