package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.channels.ReceiveChannel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.selects.select

internal class PairingRun(private val ownId: String, private val view: MutableStateFlow<PairingView?>, private val events: LinkEvents) {
    private val confirmed = Job()
    private val stopped = CompletableDeferred<PairingResult>()

    @Volatile
    private var shownDigits: String? = null

    @Volatile
    var hasPeerHash = false
        private set

    fun confirm(digits: String) {
        if (digits == shownDigits) confirmed.complete()
    }

    fun stop(result: PairingResult) {
        stopped.complete(result)
    }

    suspend fun perform(work: suspend () -> PairingResult): PairingResult {
        view.value = PairingView()
        var result = PairingResult.FAILED
        try {
            ignoringLostConnection(events::failed) { result = firstOf({ stopped.await() }) { work() } }
        } finally {
            view.value = null
        }
        return result
    }

    suspend fun exchange(connection: Connection, name: String) {
        val exchange = PairingExchange(ownId, connection.peerId)
        connection.send(exchange.start())
        val hash = connection.read(types)
        hasPeerHash = hash.type == MessageType.PAIR_HASH
        exchange.receive(hash)?.let { connection.send(it) }
        exchange.receive(connection.read(types))
        shownDigits = exchange.digits
        view.value = PairingView(name, exchange.digits)
        confirmBoth(connection, exchange)
    }

    private suspend fun confirmBoth(connection: Connection, exchange: PairingExchange) = coroutineScope {
        val messages = Channel<Message>()
        val reading = launch { readInto(messages, connection) }
        var isConfirmed = false
        while (!exchange.isComplete) {
            val message = nextMessage(messages, isConfirmed)
            if (message == null) {
                isConfirmed = true
                connection.send(exchange.confirm())
                view.value = view.value?.copy(isConfirmed = true)
            } else {
                exchange.receive(message)
            }
        }
        reading.cancel()
    }

    private suspend fun nextMessage(messages: ReceiveChannel<Message>, isConfirmed: Boolean): Message? = select {
        messages.onReceive { it }
        if (!isConfirmed) confirmed.onJoin { null }
    }

    private suspend fun readInto(messages: Channel<Message>, connection: Connection) {
        try {
            while (true) messages.send(connection.read(types))
        } catch (error: IOException) {
            messages.close(error)
        }
    }

    private companion object {
        val types = MessageType.on(Purpose.PAIR)
    }
}
