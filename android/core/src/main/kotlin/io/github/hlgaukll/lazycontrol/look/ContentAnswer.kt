package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.writeJson
import java.nio.ByteBuffer
import java.nio.ByteOrder
import kotlinx.serialization.json.put

internal enum class FailReason(val number: Byte) {
    NOT_ALLOWED(1), UNKNOWN_ENTRY(2), NOT_READABLE(3), LOCKED(4), TOO_MANY(5), CANCELLED(6), WRONG_KIND(7), UNKNOWN_PAGE(8)
}

internal object ContentFailed {
    private const val SIZE = 5

    fun of(request: Int, reason: FailReason): Message = Message(
        MessageType.CONTENT_FAILED, ByteBuffer.allocate(SIZE).order(ByteOrder.LITTLE_ENDIAN).putInt(request).put(reason.number).array()
    )
}

internal object ContentDone {
    fun unavailable(request: Int): Message = Message(
        MessageType.CONTENT_DONE,
        writeJson {
            put("request", request)
            put("result", "refused")
            put("reason", "unavailable")
        }
    )
}
