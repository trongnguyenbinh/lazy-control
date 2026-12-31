@file:OptIn(kotlinx.coroutines.ExperimentalCoroutinesApi::class)

package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.link.Flag
import io.github.hlgaukll.lazycontrol.link.KnownPc
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.Purpose
import java.io.ByteArrayInputStream
import java.io.IOException
import java.util.concurrent.CopyOnWriteArrayList
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.cancelChildren
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout

const val PHONE = "1111111111111111111111111111111111111111111111111111111111111111"
const val PC = "2222222222222222222222222222222222222222222222222222222222222222"

fun transferTest(limit: Long = 20_000, test: suspend CoroutineScope.() -> Unit) = runBlocking(Dispatchers.Default) {
    withTimeout(limit) {
        test()
        coroutineContext.cancelChildren()
    }
}

suspend fun until(condition: () -> Boolean) {
    while (!condition()) delay(2)
}

class TestDevice(scope: CoroutineScope, private val otherId: String, val folder: ReceivingFolder = MemoryFolder()) {
    val known = MutableStateFlow(listOf(KnownPc(otherId, "Other", getsFiles = true, sendsFiles = true)))
    val isOn = MutableStateFlow(true)
    val timer = TestTimer()
    val sent = CopyOnWriteArrayList<String>()
    val sentMessages = Channel<Message>(Channel.UNLIMITED)
    val transfers = Transfers(scope, known, isOn, { _, message ->
        note(message)
        sentMessages.send(message)
    }, folder, timer)

    val memory get() = folder as MemoryFolder
    val view get() = transfers.view.value

    private fun note(message: Message) {
        sent += when (message.type) {
            MessageType.OFFER -> Offer.read(message.content).let { "offer ${it.kind.wireName} ${it.again}" }
            MessageType.OFFER_STATE -> OfferState.read(message.content).status.wireName
            else -> message.type.name
        }
    }

    fun allow(getsFiles: Boolean = true, sendsFiles: Boolean = true) =
        known.update { pcs -> pcs.map { it.copy(getsFiles = getsFiles, sendsFiles = sendsFiles) } }

    suspend fun receive(message: Message) = transfers.received(otherId, message)

    suspend fun receive(offer: Offer) = receive(Message(MessageType.OFFER, offer.write()))

    suspend fun receive(id: String, status: OfferStatus) = receive(Message(MessageType.OFFER_STATE, OfferState(id, status).write()))

    suspend fun receiveFilesOn(isOn: Boolean) = receive(Message(MessageType.FILES_ON, Flag.write(isOn)))

    suspend fun transfer(condition: (TransferView) -> Boolean): TransferView =
        transfers.view.first { it.transfers.any(condition) }.transfers.first(condition)

    suspend fun awaitState(state: TransferState) = transfer { it.state == state }
}

class MemoryChannel(private val output: Channel<Message>, private val input: Channel<Message>) : FilesChannel {
    override suspend fun send(message: Message) {
        output.send(message)
    }

    override suspend fun receive(): Message {
        val bytes = input.receive().write()
        return Message.read(ByteArrayInputStream(bytes), MessageType.on(Purpose.FILES))
    }
}

class Wire(private val scope: CoroutineScope, private val phone: TestDevice, private val pc: TestDevice) {
    private val session = mutableListOf<Job>()
    private val files = mutableListOf<Job>()
    private var channels = emptyList<Channel<Message>>()

    @Volatile
    var allowedPieces = Int.MAX_VALUE

    suspend fun connect() {
        phone.transfers.started(PC)
        pc.transfers.started(PHONE)
        phone.receiveFilesOn(pc.isOn.value)
        pc.receiveFilesOn(phone.isOn.value)
        session += scope.launch { for (message in phone.sentMessages) pc.receive(message) }
        session += scope.launch { for (message in pc.sentMessages) phone.receive(message) }
        openFiles()
    }

    fun openFiles() {
        val toPc = Channel<Message>(8)
        val toPhone = Channel<Message>(8)
        channels = listOf(toPc, toPhone)
        serve(phone.transfers, PC, Counting(MemoryChannel(toPc, toPhone)))
        serve(pc.transfers, PHONE, Counting(MemoryChannel(toPhone, toPc)))
    }

    private fun serve(transfers: Transfers, otherId: String, channel: FilesChannel) {
        files += scope.launch {
            try {
                transfers.serveFiles(otherId, channel)
            } catch (_: IOException) {
                closeChannels()
            }
        }
    }

    private fun closeChannels() = channels.forEach { it.close(IOException("Lost.")) }

    suspend fun closeFiles() {
        closeChannels()
        files.forEach { it.cancelAndJoin() }
        files.clear()
    }

    suspend fun disconnect() {
        closeFiles()
        session.forEach { it.cancelAndJoin() }
        session.clear()
        phone.transfers.ended(PC)
        pc.transfers.ended(PHONE)
        drain(phone.sentMessages)
        drain(pc.sentMessages)
    }

    private fun drain(messages: Channel<Message>) {
        while (!messages.isEmpty) messages.tryReceive()
    }

    private inner class Counting(private val channel: FilesChannel) : FilesChannel {
        override suspend fun send(message: Message) {
            if (message.type == MessageType.BYTES) {
                synchronized(this@Wire) { if (allowedPieces == 0) null else allowedPieces-- } ?: throw IOException("Lost.")
            }
            channel.send(message)
        }

        override suspend fun receive() = channel.receive()
    }
}
