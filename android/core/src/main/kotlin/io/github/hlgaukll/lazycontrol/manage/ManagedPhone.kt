package io.github.hlgaukll.lazycontrol.manage

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.DueTime
import io.github.hlgaukll.lazycontrol.link.ManageCommand
import io.github.hlgaukll.lazycontrol.link.ManageReason
import io.github.hlgaukll.lazycontrol.link.ManageReply
import io.github.hlgaukll.lazycontrol.link.ManageResult
import io.github.hlgaukll.lazycontrol.link.ManageState
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.PcPeer
import io.github.hlgaukll.lazycontrol.link.RateLimit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

class ManagedPhone(private val player: RingPlayer, private val clock: Clock) {
    private data class Shown(val isAllowed: Boolean, val battery: Battery?, val isRinging: Boolean)

    private class Watcher {
        val limit = RateLimit(MAX_COMMANDS)
        var told: Shown? = null
        var toldAt = 0L
    }

    private class Asked(val peer: PcPeer, val request: Int)

    private class Ring(val number: Long, val peer: PcPeer, val endsAt: Long) {
        val asked = mutableListOf<Asked>()
        var isHeard = false
    }

    private val watchers = LinkedHashMap<PcPeer, Watcher>()
    private val shownRinging = MutableStateFlow<Ringing?>(null)
    private val watched = MutableStateFlow(false)
    private val due = DueTime(clock)
    private var battery: Battery? = null
    private var ring: Ring? = null
    private var lastNumber = 0L

    val ringing: StateFlow<Ringing?> = shownRinging.asStateFlow()
    val isWatched: StateFlow<Boolean> = watched.asStateFlow()

    @Synchronized
    fun batteryChanged(battery: Battery?) {
        this.battery = battery
        update()
    }

    @Synchronized
    fun answered(number: Long, isRinging: Boolean) {
        val current = ring?.takeIf { it.number == number } ?: return
        if (isRinging) {
            reply(current, ManageResult.ACCEPTED)
            current.isHeard = true
        } else {
            reply(current, ManageResult.REFUSED, ManageReason.UNAVAILABLE)
            ring = null
        }
        update()
    }

    @Synchronized
    fun stopRinging() {
        endRing()
        update()
    }

    @Synchronized
    internal fun connected(peer: PcPeer) {
        watchers[peer] = Watcher()
        update()
    }

    @Synchronized
    internal fun disconnected(peer: PcPeer) {
        watchers.remove(peer)
        if (ring?.peer === peer) endRing()
        update()
    }

    @Synchronized
    internal fun received(peer: PcPeer, command: ManageCommand) {
        val watcher = watchers[peer]
        when {
            watcher == null || !peer.managesPhone -> refuse(peer, command, ManageReason.NOT_ALLOWED)
            !watcher.limit.take(clock.milliseconds()) -> refuse(peer, command, ManageReason.BUSY)
            command.action == PcAction.RING.wireName -> ring(Asked(peer, command.request))
            command.action == PcAction.STOP_RING.wireName -> {
                endRing()
                post(peer, ManageReply(command.request, ManageResult.ACCEPTED))
            }
            else -> refuse(peer, command, ManageReason.UNAVAILABLE)
        }
        update()
    }

    internal suspend fun run(): Unit = due.run(::refresh)

    @Synchronized
    internal fun refresh() {
        val current = ring
        if (current != null && (!current.peer.managesPhone || clock.milliseconds() >= current.endsAt)) endRing()
        update()
    }

    private fun ring(asked: Asked) {
        val current = ring
        when {
            current == null -> {
                val started = Ring(++lastNumber, asked.peer, clock.milliseconds() + RING_LIMIT)
                started.asked += asked
                ring = started
                player.start(started.number)
            }
            current.isHeard -> post(asked.peer, ManageReply(asked.request, ManageResult.ACCEPTED))
            else -> current.asked += asked
        }
    }

    private fun endRing() {
        val ended = ring ?: return
        ring = null
        reply(ended, ManageResult.ACCEPTED)
        player.stop()
    }

    private fun reply(ring: Ring, result: ManageResult, reason: ManageReason? = null) {
        ring.asked.forEach { post(it.peer, ManageReply(it.request, result, reason)) }
        ring.asked.clear()
    }

    private fun refuse(peer: PcPeer, command: ManageCommand, reason: ManageReason) = post(peer, command.refused(reason))

    private fun post(peer: PcPeer, reply: ManageReply) = peer.post(Message(MessageType.MANAGE_REPLY, reply.write()))

    private fun update() {
        val now = clock.milliseconds()
        var next = ring?.endsAt
        for ((peer, watcher) in watchers) {
            val state = shownTo(peer)
            if (state == watcher.told) continue
            val at = if (watcher.told?.isAllowed == state.isAllowed) watcher.toldAt + STATE_INTERVAL else now
            if (now >= at) tell(peer, watcher, state, now) else next = minOf(next ?: at, at)
        }
        due.set(next)
        watched.value = watchers.keys.any { it.managesPhone }
        shownRinging.value = ring?.let { Ringing(it.peer.name, it.isHeard) }
    }

    private fun shownTo(peer: PcPeer) =
        if (peer.managesPhone) Shown(true, battery, ring?.isHeard == true) else Shown(isAllowed = false, battery = null, isRinging = false)

    private fun tell(peer: PcPeer, watcher: Watcher, state: Shown, now: Long) {
        val content = if (state.isAllowed) ManageState.ofPhone(state.battery, state.isRinging) else ManageState.NOT_ALLOWED
        peer.post(Message(MessageType.MANAGE_STATE, content))
        watcher.told = state
        watcher.toldAt = now
    }

    private companion object {
        const val RING_LIMIT = 30_000L
        const val MAX_COMMANDS = 20
        const val STATE_INTERVAL = 1_000L
    }
}
