package io.github.hlgaukll.lazycontrol.clipboard

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.DueTime
import io.github.hlgaukll.lazycontrol.link.Flag
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.PcPeer
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitAll
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

class SharedClipboard(private val clock: Clock, private val receiver: ClipboardReceiver) {
    private class Entry(val connectedAt: Long, var answer: ClipboardAnswer) {
        var told: Boolean? = null
    }

    private val entries = LinkedHashMap<PcPeer, Entry>()
    private val shown = MutableStateFlow(emptyMap<String, ClipboardAnswer>())
    private val due = DueTime(clock)

    val answers: StateFlow<Map<String, ClipboardAnswer>> = shown.asStateFlow()

    suspend fun send(pcIds: Set<String>, content: ClipboardContent): Set<String> {
        require(content.fault == null) { "The content cannot be sent." }
        val message = content.toMessage()
        return coroutineScope {
            receiversOf(pcIds).map { peer -> async { if (peer.outgoing.send(message)) peer.id else null } }.awaitAll()
        }.filterNotNull().toSet()
    }

    @Synchronized
    internal fun connected(peer: PcPeer) {
        entries[peer] = Entry(clock.milliseconds(), if (peer.hasClipboard) ClipboardAnswer.WAITING else ClipboardAnswer.MISSING)
        update()
    }

    @Synchronized
    internal fun disconnected(peer: PcPeer) {
        peer.outgoing.end()
        entries.remove(peer)
        update()
    }

    @Synchronized
    internal fun answered(peer: PcPeer, isOn: Boolean) {
        val entry = entries[peer]?.takeIf { peer.hasClipboard } ?: return
        entry.answer = if (isOn) ClipboardAnswer.TAKES else ClipboardAnswer.REFUSES
        if (!isOn) peer.outgoing.drop()
        update()
    }

    @Synchronized
    internal fun mayGet(peer: PcPeer): Boolean = peer.getsClipboard && entries[peer]?.answer == ClipboardAnswer.TAKES

    internal fun received(peer: PcPeer, message: Message) {
        if (peer.hasClipboard && peer.sendsClipboard) receiver.received(peer.id, ClipboardContent.read(message))
    }

    internal suspend fun run(): Unit = due.run(::refresh)

    @Synchronized
    internal fun refresh() = update()

    @Synchronized
    private fun receiversOf(pcIds: Set<String>): List<PcPeer> = entries.keys.filter { it.id in pcIds && mayGet(it) }

    private fun update() {
        val now = clock.milliseconds()
        for ((peer, entry) in entries) {
            if (!peer.getsClipboard) peer.outgoing.drop()
            if (entry.answer == ClipboardAnswer.WAITING && now >= entry.connectedAt + ANSWER_LIMIT) entry.answer = ClipboardAnswer.MISSING
            if (peer.hasClipboard && entry.told != peer.sendsClipboard) tell(peer, entry)
        }
        due.set(entries.values.filter { it.answer == ClipboardAnswer.WAITING }.minOfOrNull { it.connectedAt + ANSWER_LIMIT })
        shown.value = entries.entries.associate { (peer, entry) -> peer.id to entry.answer }
    }

    private fun tell(peer: PcPeer, entry: Entry) {
        val takes = peer.sendsClipboard
        peer.post(Message(MessageType.CLIPBOARD_ON, Flag.write(takes)))
        entry.told = takes
    }

    private companion object {
        const val ANSWER_LIMIT = 5_000L
    }
}
