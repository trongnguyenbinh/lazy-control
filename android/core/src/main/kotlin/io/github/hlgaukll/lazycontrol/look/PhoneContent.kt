package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.RateLimit
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map

class PhoneContent(private val clock: Clock, val hasPhotos: Boolean, private val access: () -> ContentAccess, private val sign: LookSign) {
    private class Line(var moment: LookMoment) {
        var told: AreaState? = null
        val turns = RateLimit(MAX_TURNS)
    }

    private val lines = LinkedHashMap<ContentPeer, Line>()
    private val stops = MutableStateFlow(emptySet<String>())
    private val open = MutableStateFlow(0)
    private val shown = MutableStateFlow(emptyList<Looker>())

    val lookers: StateFlow<List<Looker>> = shown.asStateFlow()
    val stopped: StateFlow<Set<String>> = stops.asStateFlow()
    val isAnswering: Flow<Boolean> = open.map { it > 0 }.distinctUntilChanged()

    @Synchronized
    fun refresh() = update()

    @Synchronized
    fun stop(pcId: String) {
        stops.value += pcId
        update()
    }

    @Synchronized
    fun allowAgain(pcId: String) {
        stops.value -= pcId
        update()
    }

    @Synchronized
    internal fun refresh(known: Set<String>) {
        stops.value = stops.value intersect known
        update()
    }

    @Synchronized
    internal fun connected(peer: ContentPeer) {
        lines[peer] = Line(peer.look.value)
        update()
    }

    @Synchronized
    internal fun disconnected(peer: ContentPeer) {
        lines.remove(peer)
        update()
    }

    internal suspend fun received(peer: ContentPeer, number: Int) {
        while (true) {
            val wait = waitFor(peer)
            if (wait <= 0) return turned(peer, number)
            delay(wait)
        }
    }

    @Synchronized
    private fun waitFor(peer: ContentPeer): Long {
        val turns = lines[peer]?.turns ?: return 0
        val now = clock.milliseconds()
        return if (turns.take(now)) 0 else turns.freeAt(now) - now
    }

    @Synchronized
    internal fun turned(peer: ContentPeer, number: Int) {
        val line = lines[peer] ?: return
        line.moment = line.moment.turned(number)
        update()
    }

    internal suspend fun serve(peer: ContentPeer, read: suspend () -> Message, send: suspend (Message) -> Unit) =
        ContentDesk(clock, open) { photosFor(peer) }.serve(read, send)

    @Synchronized
    private fun photosFor(peer: ContentPeer): AreaState {
        update()
        return lines[peer]?.told ?: AreaState.OFF
    }

    private fun update() {
        val now = access()
        val states = lines.keys.associateWith { stateFor(it, now) }
        for ((peer, line) in lines) line.moment = line.moment.opened(states.getValue(peer).isOpen)
        val looking = lines.filterValues { it.moment.current != null }.keys.map { Looker(it.id, it.name) }
        if (looking != shown.value) {
            sign.show(looking)
            shown.value = looking
        }
        for ((peer, line) in lines) {
            val state = states.getValue(peer)
            if (state != line.told) peer.post(ContentState.of(state))
            line.told = state
            peer.look.value = line.moment
        }
    }

    private fun stateFor(peer: ContentPeer, now: ContentAccess): AreaState =
        if (!hasPhotos || peer.id in stops.value) AreaState.OFF else now.photosFor(peer.contentRights)

    internal companion object {
        private const val MAX_TURNS = 20
        val asked = setOf(MessageType.CONTENT_ASK, MessageType.CONTENT_CANCEL, MessageType.PICTURE_ASK, MessageType.CONTENT_ACT)
    }
}
