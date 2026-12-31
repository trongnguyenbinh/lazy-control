package io.github.hlgaukll.lazycontrol.playing

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Flag
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.MirrorPeer
import io.github.hlgaukll.lazycontrol.link.RateLimit
import io.github.hlgaukll.lazycontrol.pictures.HeldPictures
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

class PlayerViewer internal constructor(private val clock: Clock, private val pictures: HeldPictures) {
    private class Screen(var pcName: String) {
        var flood = RateLimit(MAX_STATES, FLOOD_WINDOW)
        val acts = RateLimit(MAX_ACTS)
        var peer: MirrorPeer? = null
        var told: Boolean? = null
        var state: PlayingState? = null
        var receivedAt = 0L
        var endedAt: Long? = null
        var isStopped = false
        var isRemoved = false

        val view: PlayerView get() = PlayerView(pcName, state, receivedAt, endedAt, isStopped)
    }

    private val screens = LinkedHashMap<String, Screen>()
    private val shown = MutableStateFlow(emptyMap<String, PlayerView>())
    private var isOn = false

    val view: StateFlow<Map<String, PlayerView>> = shown.asStateFlow()
    internal val isWanted: Boolean @Synchronized get() = isOn

    internal fun setWanted(isWanted: Boolean) = change { isOn = isWanted }

    fun showAgain(pcId: String) = change {
        val screen = screens[pcId] ?: return@change
        screen.isStopped = false
        screen.flood = RateLimit(MAX_STATES, FLOOD_WINDOW)
    }

    fun act(pcId: String, action: PlayerAction, position: Int? = null) = change {
        val screen = screens[pcId] ?: return@change
        val peer = screen.peer?.takeIf { action in screen.view.actions } ?: return@change
        val track = screen.state?.track?.number.takeIf { action == PlayerAction.SEEK }
        if ((track == null) != (position == null) || !screen.acts.take(clock.milliseconds())) return@change
        peer.post(Message(MessageType.PLAYING_ACT, PlayerCommand(action, track, position).write()))
    }

    internal fun connected(peer: MirrorPeer) = change {
        val screen = screens.getOrPut(peer.id) { Screen(peer.name) }
        screen.pcName = peer.name
        screen.peer = peer
        screen.told = null
    }

    internal fun disconnected(peer: MirrorPeer) = change {
        val screen = screenOf(peer) ?: return@change
        screen.peer = null
        if (screen.isRemoved) screens.remove(peer.id)
        if (screen.endedAt == null) screen.endedAt = clock.milliseconds()
    }

    internal fun received(peer: MirrorPeer, state: PlayingState) = change {
        val screen = screenOf(peer)?.takeIf { isOn && !it.isStopped && !it.isRemoved } ?: return@change
        val now = clock.milliseconds()
        if (!screen.flood.take(now)) {
            screen.isStopped = true
            return@change
        }
        screen.state = state
        screen.receivedAt = now
        screen.endedAt = null
        state.track?.cover?.let { pictures.want(peer.id, it) }
    }

    internal fun keepOnly(pcIds: Set<String>) = change {
        screens.entries.removeAll { (pcId, screen) -> pcId !in pcIds && screen.peer == null }
        for ((pcId, screen) in screens) screen.isRemoved = pcId !in pcIds
    }

    private fun screenOf(peer: MirrorPeer) = screens[peer.id]?.takeIf { it.peer === peer }

    @Synchronized
    private fun change(change: () -> Unit) {
        change.invoke()
        for (screen in screens.values) {
            val takes = isOn && !screen.isStopped && !screen.isRemoved
            if (!takes) screen.state = null
            val peer = screen.peer ?: continue
            if (screen.told == takes) continue
            screen.told = takes
            peer.post(Message(MessageType.PLAYING_ON, Flag.write(takes)))
        }
        shown.value = screens.filterValues { isOn && !it.isRemoved && (it.isStopped || it.state?.track != null) }.mapValues { it.value.view }
    }

    private companion object {
        const val MAX_STATES = 150
        const val FLOOD_WINDOW = 10_000L
        const val MAX_ACTS = 10
    }
}
