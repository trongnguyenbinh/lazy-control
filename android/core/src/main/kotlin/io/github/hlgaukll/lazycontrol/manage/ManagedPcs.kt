package io.github.hlgaukll.lazycontrol.manage

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.DueTime
import io.github.hlgaukll.lazycontrol.link.ManageCommand
import io.github.hlgaukll.lazycontrol.link.ManageReply
import io.github.hlgaukll.lazycontrol.link.ManageResult
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.PcPeer
import io.github.hlgaukll.lazycontrol.link.PcState
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow

class ManagedPcs(private val clock: Clock) {
    private class Order(val action: PcAction, var confirmUntil: Long?)

    private class Countdown(val request: Int, val action: PcAction) {
        var isOpen = true
    }

    private class Managed(val peer: PcPeer) {
        val orders = LinkedHashMap<Int, Order>()
        var state: PcState? = null
        var lastRequest = 0
        var countdown: Countdown? = null
        var volumeSentAt: Long? = null
        var nextVolume: Int? = null
        var notice: PcNotice? = null

        val openCountdown: Countdown? get() = countdown?.takeIf { it.isOpen }
        val nextVolumeAt: Long? get() = if (nextVolume == null) null else volumeSentAt?.plus(VOLUME_INTERVAL)
    }

    private val managed = LinkedHashMap<PcPeer, Managed>()
    private val shown = MutableStateFlow(emptyMap<String, PcView>())
    private val interrupted = MutableSharedFlow<String>(extraBufferCapacity = 1, onBufferOverflow = BufferOverflow.DROP_OLDEST)
    private val due = DueTime(clock)

    val view: StateFlow<Map<String, PcView>> = shown.asStateFlow()
    val interruptedCountdowns: SharedFlow<String> = interrupted.asSharedFlow()

    @Synchronized
    fun order(pcId: String, action: PcAction) {
        val pc = allowed(pcId) ?: return
        val isPossible = when {
            action == PcAction.VOLUME -> false
            action == PcAction.CANCEL -> pc.openCountdown != null
            action.hasCountdown -> pc.openCountdown == null
            else -> true
        }
        if (isPossible) send(pc, action)
        update()
    }

    @Synchronized
    fun setVolume(pcId: String, percent: Int) {
        allowed(pcId)?.nextVolume = percent
        refresh()
    }

    @Synchronized
    internal fun connected(peer: PcPeer) {
        managed[peer] = Managed(peer)
        update()
    }

    @Synchronized
    internal fun disconnected(peer: PcPeer) {
        val lost = managed.remove(peer) ?: return
        if (lost.openCountdown != null) interrupted.tryEmit(peer.name)
        update()
    }

    @Synchronized
    internal fun stateChanged(peer: PcPeer, state: PcState?) {
        val pc = managed[peer] ?: return
        pc.state = state
        if (state == null) pc.nextVolume = null
        update()
    }

    @Synchronized
    internal fun replied(peer: PcPeer, reply: ManageReply) {
        val pc = managed[peer] ?: return
        val order = pc.orders[reply.request]
        val countdown = pc.countdown?.takeIf { it.request == reply.request }
        val action = order?.action ?: countdown?.action ?: return
        order?.confirmUntil = null
        if (reply.result != ManageResult.ACCEPTED && countdown?.isOpen == true) end(pc, countdown)
        when (reply.result) {
            ManageResult.ACCEPTED -> if (pc.notice == PcNotice(action, NoticeKind.NOT_CONFIRMED)) pc.notice = null
            ManageResult.ENDING -> pc.notice = PcNotice(action, NoticeKind.ENDING)
            ManageResult.REFUSED -> pc.notice = PcNotice(action, NoticeKind.REFUSED, reply.reason)
            ManageResult.FAILED -> pc.notice = PcNotice(action, NoticeKind.FAILED, reply.reason)
            ManageResult.CANCELLED -> pc.notice = PcNotice(action, NoticeKind.CANCELLED)
        }
        update()
    }

    internal suspend fun run(): Unit = due.run(::refresh)

    @Synchronized
    internal fun refresh() {
        val now = clock.milliseconds()
        for (pc in managed.values) {
            for (order in pc.orders.values) {
                if ((order.confirmUntil ?: continue) > now) continue
                order.confirmUntil = null
                pc.notice = PcNotice(order.action, NoticeKind.NOT_CONFIRMED)
            }
            val volume = pc.nextVolume ?: continue
            if (now < (pc.nextVolumeAt ?: now)) continue
            pc.nextVolume = null
            pc.volumeSentAt = now
            send(pc, PcAction.VOLUME, volume)
        }
        update()
    }

    private fun allowed(pcId: String): Managed? = managed.values.find { it.peer.id == pcId && it.state != null }

    private fun send(pc: Managed, action: PcAction, value: Int? = null) {
        val request = ++pc.lastRequest
        pc.notice = null
        pc.orders[request] = Order(action, clock.milliseconds() + REPLY_LIMIT)
        if (pc.orders.size > MAX_ORDERS) pc.orders.remove(pc.orders.keys.first())
        pc.peer.post(Message(MessageType.MANAGE, ManageCommand(request, action.wireName, value).write()))
        if (!action.hasCountdown) return
        pc.countdown = Countdown(request, action)
        pc.peer.setCountdown(true)
    }

    private fun end(pc: Managed, countdown: Countdown) {
        countdown.isOpen = false
        pc.peer.setCountdown(false)
    }

    private fun update() {
        due.set(managed.values.flatMap { pc -> pc.orders.values.map { it.confirmUntil } + pc.nextVolumeAt }.filterNotNull().minOrNull())
        shown.value = managed.values.associate { it.peer.id to PcView(it.state, it.openCountdown?.action, it.notice) }
    }

    private companion object {
        const val REPLY_LIMIT = 5_000L
        const val VOLUME_INTERVAL = 100L
        const val MAX_ORDERS = 64
    }
}
