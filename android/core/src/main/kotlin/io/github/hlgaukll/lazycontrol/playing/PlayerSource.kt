package io.github.hlgaukll.lazycontrol.playing

import io.github.hlgaukll.lazycontrol.link.Clock
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MirrorPeer
import io.github.hlgaukll.lazycontrol.link.Pump
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

class PlayerSource internal constructor(private val clock: Clock, private val actor: PlayerActor) {
    private val lines = LinkedHashMap<MirrorPeer, SentPlayer>()
    private val watched = MutableStateFlow(false)
    private val pump = Pump(clock)
    private var hasAccess = false
    private var hidden = emptySet<String>()
    private var player: LocalPlayer? = null
    private var trackNumber = 0

    val isWatched: StateFlow<Boolean> = watched.asStateFlow()

    fun accessChanged(isGiven: Boolean) = change {
        hasAccess = isGiven
        if (!isGiven) player = null
    }

    fun changed(player: LocalPlayer?) = change {
        if (player != null && !player.isSameTrack(this.player)) trackNumber++
        this.player = player
    }

    fun setHidden(appIds: Set<String>) = change { hidden = appIds }

    internal fun connected(peer: MirrorPeer) = change { lines[peer] = SentPlayer() }

    internal fun disconnected(peer: MirrorPeer) = change { lines.remove(peer) }

    internal fun turned(peer: MirrorPeer, isOn: Boolean) = change { lines[peer]?.turn(isOn) }

    internal fun refresh() = change { }

    internal fun received(peer: MirrorPeer, command: PlayerCommand) {
        val action = command.action ?: return
        if (isPossible(peer, command)) actor.act(action, command.position?.let(::cut))
    }

    internal suspend fun serve(peer: MirrorPeer, send: suspend (Message, () -> Boolean) -> Unit) =
        pump.run({ next(peer) }, { mayGo(peer, it) }, send)

    @Synchronized
    internal fun next(peer: MirrorPeer): Pump.Step {
        val line = lines[peer] ?: return Pump.Step()
        val now = clock.milliseconds()
        val current = playerFor(peer)
        val state = when {
            !mayGet(peer) -> PlayingState(PlayerPhase.OFF)
            current == null -> PlayingState(PlayerPhase.NONE)
            else -> current.stateAt(now, trackNumber)
        }
        val step = line.next(now, state)
        if (step.message == null || current == null) return step
        current.cover?.let(line.covers::add)
        return Pump.Step(step.message, appId = current.appId)
    }

    @Synchronized
    internal fun mayGo(peer: MirrorPeer, appId: String): Boolean {
        val line = lines[peer] ?: return false
        if (line.isOn && mayGet(peer) && appId !in hidden) return true
        line.forget()
        pump.wake()
        return false
    }

    @Synchronized
    internal fun coverFor(peer: MirrorPeer, name: PictureName): SmallPicture? =
        lines[peer]?.takeIf { it.isOn && mayGet(peer) }?.covers?.find(name)

    @Synchronized
    private fun isPossible(peer: MirrorPeer, command: PlayerCommand): Boolean {
        val line = lines[peer] ?: return false
        val current = playerFor(peer) ?: return false
        return line.takeAct(clock.milliseconds()) && command.action in current.can && (command.track ?: trackNumber) == trackNumber
    }

    @Synchronized
    private fun cut(position: Int): Int {
        val end = player?.length?.takeIf { it > 0 } ?: return position
        return position.toLong().coerceAtMost(end).toInt()
    }

    private fun mayGet(peer: MirrorPeer) = hasAccess && peer.mirrorRights.controlsPlayer

    private fun playerFor(peer: MirrorPeer) = player?.takeIf { mayGet(peer) && it.appId !in hidden }

    @Synchronized
    private fun change(change: () -> Unit) {
        change.invoke()
        watched.value = lines.any { (peer, line) -> line.isOn && peer.mirrorRights.controlsPlayer }
        pump.wake()
    }
}
