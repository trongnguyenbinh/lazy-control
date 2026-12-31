package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.selects.select

internal class Outbox(private val connection: Connection) {
    private class Entry(val message: Message, val mayGo: () -> Boolean)

    private val waiting = Channel<Entry>(CAPACITY)
    private val ended = Job()
    private val unsent = MutableStateFlow(0)

    suspend fun send(message: Message, mayGo: () -> Boolean = { true }) {
        unsent.update { it + 1 }
        var isTaken = false
        try {
            select {
                ended.onJoin { throw IOException("The connection has ended.") }
                waiting.onSend(Entry(message, mayGo)) { isTaken = true }
            }
        } finally {
            if (!isTaken) unsent.update { it - 1 }
        }
    }

    fun offer(message: Message) {
        unsent.update { it + 1 }
        if (waiting.trySend(Entry(message) { true }).isFailure) unsent.update { it - 1 }
    }

    suspend fun run() {
        for (entry in waiting) {
            connection.send(entry.message, entry.mayGo)
            unsent.update { it - 1 }
        }
    }

    suspend fun awaitSent() {
        unsent.first { it == 0 }
    }

    fun end() {
        ended.complete()
    }

    private companion object {
        const val CAPACITY = 8
    }
}
