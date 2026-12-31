package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.RateLimit
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

internal class ContentDesk(private val clock: Clock, private val open: MutableStateFlow<Int>, private val photos: () -> AreaState) {
    class Asked(val request: ContentRequest, val isTooMany: Boolean)

    private val requests = OpenRequests()
    private val lists = RateLimit(MAX_LISTS)
    private val writing = Mutex()

    suspend fun serve(read: suspend () -> Message, send: suspend (Message) -> Unit): Unit = try {
        coroutineScope {
            val waiting = Channel<Asked>(Channel.UNLIMITED)
            launch { for (asked in waiting) answer(asked, send) }
            while (true) received(read())?.let(waiting::trySend)
        }
    } finally {
        open.update { it - requests.size }
    }

    suspend fun received(message: Message): Asked? {
        if (message.type == MessageType.CONTENT_CANCEL) {
            requests.cancel(ContentRequest.readCancel(message.content))
            return null
        }
        val request = ContentRequest.read(message)
        if (!requests.hasRoomFor(request.kind)) writing.withLock { }
        requests.begin(request)
        open.update { it + 1 }
        return Asked(request, isTooMany = request.kind == RequestKind.LIST && !lists.take(clock.milliseconds()))
    }

    suspend fun answer(asked: Asked, send: suspend (Message) -> Unit): Unit = writing.withLock {
        send(answerTo(asked))
        requests.end(asked.request.number)
        open.update { it - 1 }
    }

    private fun answerTo(asked: Asked): Message {
        val request = asked.request
        if (request.kind == RequestKind.ACTION) return ContentDone.unavailable(request.number)
        return ContentFailed.of(request.number, if (requests.isCancelled(request.number)) FailReason.CANCELLED else reasonFor(asked))
    }

    private fun reasonFor(asked: Asked): FailReason = when {
        asked.request.kind != RequestKind.LIST -> FailReason.UNKNOWN_ENTRY
        asked.isTooMany -> FailReason.TOO_MANY
        asked.request.area != null && photos() == AreaState.LOCKED -> FailReason.LOCKED
        else -> FailReason.NOT_ALLOWED
    }

    private companion object {
        const val MAX_LISTS = 10
    }
}
