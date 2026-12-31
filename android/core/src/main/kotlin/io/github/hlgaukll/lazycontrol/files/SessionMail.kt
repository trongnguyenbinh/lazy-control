package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.Message
import java.io.IOException
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update

internal class SessionMail(private val send: suspend (Message) -> Unit) {
    private val queue = Channel<Message>(Channel.UNLIMITED)
    private val count = MutableStateFlow(0)

    fun post(message: Message) {
        count.update { it + 1 }
        queue.trySend(message)
    }

    suspend fun run() {
        for (message in queue) {
            try {
                send(message)
            } catch (_: IOException) {
                continue
            } finally {
                count.update { it - 1 }
            }
        }
    }

    suspend fun awaitRoom() {
        count.first { it <= MAX_WAITING }
    }

    private companion object {
        const val MAX_WAITING = 300
    }
}
